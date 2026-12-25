using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Physics root of a voxel body. Every body works the same way, from a small asteroid to a planet.
///
/// The voxels live in chunks: Voxelica generators that are direct children of this object, laid out on a
/// grid (Chunk Hash = grid position). A small body is one chunk; a big one is split into many (see
/// AsteroidPoly), so an edit, a hull rebuild, a collider bake or a split only pays for the chunks it touches.
/// Neighbouring chunks are linked with Voxelica's neighbour system, so their surfaces join seamlessly; the
/// links are kept up here (they're dropped whenever a chunk regenerates or moves to another body).
///
/// The body keeps a ledger of what it's made of: the Mass of each palette slot in its visible rock (only
/// density above the surface level counts, the same rule the grinder uses). It's counted in full (a Burst
/// job per chunk, a few z-slices per frame within Count Budget Ms) after generation and after cuts; the
/// grinder subtracts what it takes, so grinding doesn't need a full recount. The count also gives the
/// centre of mass and inertia, which are set on the Rigidbody directly: they come from the voxels, not
/// from the colliders, so collider rebuilds and LOD changes don't shift them. When no visible rock is
/// left the body is removed.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AsteroidBody : MonoBehaviour
{
    /// <summary>Density where Voxelica draws the surface (the hull's Surface Point). At or below it there's no mesh and no collider.</summary>
    public const int SurfaceLevel = 128;
    /// <summary>Density span above the surface level; a voxel at 255 holds its full Mass.</summary>
    public const float VisibleRange = 255 - SurfaceLevel;
    // Per z-slice result: slot sums, visible sum, voxel count, then mass-weighted x, y, z, xx, yy, zz, xy, yz, zx.
    const int MomentsAt = AsteroidOres.MaxSlots + 2;
    const int Stride = MomentsAt + 9;

    [Tooltip("Velocity given when play starts, in units per second.")]
    [SerializeField] Vector3 startVelocity = new Vector3(4f, 0f, 0f);
    [Tooltip("Spin given when play starts, in degrees per second.")]
    [SerializeField] Vector3 startSpin = new Vector3(0f, 3f, 1f);
    [Tooltip("Remove the body once its visible rock is gone.")]
    [SerializeField] bool removeWhenEmpty = true;
    [Tooltip("Shortest time between full recounts, in seconds. A full count reads every voxel, which takes a while on big bodies.")]
    [SerializeField, Range(0.1f, 10f)] float minRecountInterval = 0.5f;
    [Tooltip("Main-thread milliseconds a recount may use per frame. A big body is counted a few slices at a time over several frames instead of stalling one; small bodies still finish in a single frame.")]
    [SerializeField, Range(0.5f, 30f)] float countBudgetMs = 4f;
    [Tooltip("Recount (for the centre of mass and inertia) once the grinder has taken this fraction of the body's Mass since the last count.")]
    [SerializeField, Range(0.01f, 1f)] float recountAfterGround = 0.1f;

    [Tooltip("Chunks per axis of the body's grid; set by Asteroid Poly. The grid is centred on this object.")]
    [SerializeField, HideInInspector] int chunksPerAxis = 1;

    [Header("Readout")]
    [SerializeField] float visibleMass;
    [SerializeField] int visibleVoxels;
    [SerializeField] int chunkCount;
    [Tooltip("Centre of mass from the last count, in this object's space.")]
    [SerializeField] Vector3 centreOfMass;
    [Tooltip("Main-thread time the last full count took, summed over its frames.")]
    [SerializeField] float lastCountMs;
    [Tooltip("Frames the last full count was spread over.")]
    [SerializeField] int lastCountFrames;

    readonly float[] slotMass = new float[AsteroidOres.MaxSlots];
    readonly List<VoxelGenerator> chunks = new List<VoxelGenerator>();
    readonly Dictionary<Vector3Int, VoxelGenerator> chunksByHash = new Dictionary<Vector3Int, VoxelGenerator>();
    Rigidbody body;
    AsteroidPalette palette;
    BodyCounter counter; // the count in progress, if any
    bool needsRecount = true, hadRock, counted, chunksDirty = true, pruneAfterCount;
    readonly List<VoxelGenerator> emptyChunks = new List<VoxelGenerator>();
    float nextRecount, emptySince = -1f, groundSinceCount;

    public float VisibleMass => visibleMass;
    /// <summary>True once the ledger has been counted at least once.</summary>
    public bool HasComposition => counted;
    /// <summary>Whether the body is removed once its visible rock is gone (off on the planet in the test scene).</summary>
    public bool RemoveWhenEmpty => removeWhenEmpty;
    /// <summary>True while a recount is waiting or under way: the ledger may be out of date.</summary>
    public bool Recounting => needsRecount || counter != null;
    public int SlotCount => palette != null ? palette.Count : Mathf.Min(3, AsteroidOres.MaxSlots);
    public float SlotMass(int slot) => slotMass[slot];
    public Matter SlotMatter(int slot) => palette != null && slot < palette.Slots.Count ? palette.Slots[slot] : (Matter)slot;
    /// <summary>The body's chunks (its voxel generators).</summary>
    public IReadOnlyList<VoxelGenerator> Chunks { get { RefreshChunksIfNeeded(); return chunks; } }
    /// <summary>The first chunk. Most code should go through Chunks instead.</summary>
    public VoxelGenerator Generator { get { RefreshChunksIfNeeded(); return chunks.Count > 0 ? chunks[0] : null; } }
    public int ChunksPerAxis { get => Mathf.Max(1, chunksPerAxis); set => chunksPerAxis = Mathf.Max(1, value); }
    /// <summary>True when every chunk is generated and has no edits waiting.</summary>
    public bool Settled
    {
        get
        {
            RefreshChunksIfNeeded();
            for (int i = 0; i < chunks.Count; i++) // an index loop: foreach over the IReadOnlyList boxed its enumerator (garbage every frame)
            {
                VoxelGenerator g = chunks[i];
                if (g == null || !g.IsInitialized || g.Data == null || g.VoxelTreeDirty || g.Locked || WorldPending(g)) return false;
            }
            return chunks.Count > 0;
        }
    }

    /// <summary>
    /// True while the chunk's world generator still has passes to run (queued, running, or not started yet).
    /// Between passes nothing on the generator itself is dirty, so without this a body could look settled, and be
    /// counted, halfway through being generated.
    /// </summary>
    public static bool WorldPending(VoxelGenerator g)
    {
        if (g == null || !g.TryGetComponent(out WorldGenerator world) || !world.enabled) return false;
        return world.IsInitialized ? world.workStack.Count > 0 : world.GenerateOnStart;
    }

    /// <summary>Set before Start on bodies that aren't generated from noise (split halves): no BodyStandIn while they build.</summary>
    [System.NonSerialized] public bool NoStandIn;

    /// <summary>Set before Start on a body whose stand-in is drawn elsewhere (the asteroid streamer's): the real pieces still stay hidden until the whole body is meshed, but no placeholder sphere shows.</summary>
    [System.NonSerialized] public bool QuietStandIn;

    /// <summary>
    /// The body's voxels were changed after it was made (ground, cut, added to or split), so it can no longer be made again from its seed. The
    /// asteroid streamer saves such a body's voxels when it unloads it.
    /// </summary>
    public bool Edited { get; private set; }

    /// <summary>Goes up with every change to the voxels: a save that takes several frames checks nothing changed in between.</summary>
    public int EditCount { get; private set; }

    /// <summary>Notes that the voxels were changed (see Edited).</summary>
    public void NoteEdited() { Edited = true; EditCount++; }

    void Awake() => chunksDirty = true;

    static readonly List<AsteroidBody> all = new List<AsteroidBody>();
    /// <summary>Every enabled body (for BodyRaycast and ColliderBaker's proximity check).</summary>
    public static IReadOnlyList<AsteroidBody> All => all;
    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    /// <summary>The chunk at this place in the body's grid, or null (never made, removed for being empty, or split off).</summary>
    public VoxelGenerator ChunkAt(Vector3Int hash)
    {
        RefreshChunksIfNeeded();
        return chunksByHash.TryGetValue(hash, out VoxelGenerator g) && g != null ? g : null;
    }

    void Start()
    {
        body = GetComponent<Rigidbody>();
        palette = GetComponent<AsteroidPalette>();
        RefreshChunks();
        // A body is made of hundreds to thousands of small convex collider pieces (ColliderBaker). Swept CCD
        // (Continuous Dynamic) costs PhysX work per piece every step; speculative contacts cost about as much as
        // plain discrete collision and still stop fast bodies tunnelling through each other.
        if (body.collisionDetectionMode != CollisionDetectionMode.ContinuousSpeculative)
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        // Voxelica won't Generate On Start a world whose passes are over 10 million voxels (see AsteroidPoly), so start those here.
        foreach (VoxelGenerator generator in chunks)
        {
            WorldGenerator world = generator.GetComponent<WorldGenerator>();
            if (world != null && world.GenerateOnStart && !generator.IsInitialized && !world.IsSafe()
                && (generator.savesystem == null || !generator.savesystem.LoadOnStart || !generator.savesystem.enabled))
                world.InitializeGeneratorAndApplyWorld();
        }

        // A low-detail copy stands in until every chunk is generated, so the body doesn't appear chunk by chunk.
        if (!NoStandIn && !TryGetComponent(out BodyStandIn _)) gameObject.AddComponent<BodyStandIn>().ShowPlaceholder = !QuietStandIn;
        HullBudgetController.Adopt(this);

        if (!body.isKinematic)
        {
            if (body.automaticCenterOfMass || body.automaticInertiaTensor) UsePlaceholderMassProperties();
            body.linearVelocity = startVelocity;
            body.angularVelocity = startSpin * Mathf.Deg2Rad;
        }

        if (savedCount != null && savedCount.visibleVoxels > 0) ApplySavedCount(savedCount);
        savedCount = null;
    }

    /// <summary>A finished count: what Body Saves keeps with a body's voxels, so a loaded body isn't counted again.</summary>
    [System.Serializable]
    public class SavedCount
    {
        public float[] slotMass;
        public float visibleMass;
        public int visibleVoxels;
        public Vector3 centreOfMass, inertia;
        public Quaternion inertiaRotation = Quaternion.identity;
    }

    SavedCount savedCount;

    /// <summary>Takes this count as the body's first, instead of counting once the voxels are in (Body Saves). Call before Start.</summary>
    public void UseSavedCount(SavedCount count) => savedCount = count;

    /// <summary>Counts the whole body now, in one call (Body Saves, when saving). Play spreads its counts over frames instead.</summary>
    public SavedCount CountNow()
    {
        RefreshChunks();
        var all = new BodyCounter(transform, chunks);
        while (!all.Done) all.StepWithin(1e6f);
        var result = new SavedCount { slotMass = new float[AsteroidOres.MaxSlots] };
        result.visibleVoxels = all.Finish(result.slotMass, out result.visibleMass, out result.centreOfMass, out result.inertia, out result.inertiaRotation);
        return result;
    }

    void ApplySavedCount(SavedCount count)
    {
        System.Array.Clear(slotMass, 0, slotMass.Length);
        if (count.slotMass != null) System.Array.Copy(count.slotMass, slotMass, Mathf.Min(slotMass.Length, count.slotMass.Length));
        visibleMass = count.visibleMass;
        visibleVoxels = count.visibleVoxels;
        hadRock = counted = true;
        needsRecount = false;
        emptySince = -1f;
        ApplyMass();
        ApplyMassProperties(count.centreOfMass, count.inertia, count.inertiaRotation);
    }

    /// <summary>
    /// Fixed mass properties until the first count: centre of mass at the body's centre, inertia of a solid ball
    /// the body's size. Left automatic, PhysX works them out again over every collider piece each time one is
    /// added: a generating planet adds ~13,000, which took 130-180 ms a frame. And each time the centre of mass
    /// moved, the body jumped to keep it in place (metres, over a planet's generation). Split halves already have
    /// fixed ones (AsteroidSplitter.CloneRoot).
    /// </summary>
    void UsePlaceholderMassProperties()
    {
        VoxelGenerator first = chunks.Count > 0 ? chunks[0] : null;
        float radius = first != null ? 0.5f * first.RootSize * ChunksPerAxis * first.transform.lossyScale.x : 1f;
        float i = 0.4f * body.mass * Mathf.Max(radius * radius, 1e-4f);
        body.automaticCenterOfMass = false;
        body.automaticInertiaTensor = false;
        body.centerOfMass = Vector3.zero; // the chunk grid is centred on the root (BodyChunks.ChunkOrigin)
        body.inertiaTensor = new Vector3(i, i, i);
        body.inertiaTensorRotation = Quaternion.identity;
    }

    void OnTransformChildrenChanged() => chunksDirty = true;

    void RefreshChunksIfNeeded() { if (chunksDirty) RefreshChunks(); }

    /// <summary>Finds the chunks again (after chunks were added, removed or moved to another body).</summary>
    public void RefreshChunks()
    {
        chunksDirty = false;
        chunks.Clear();
        chunksByHash.Clear();
        foreach (Transform child in transform)
            if (child.TryGetComponent(out VoxelGenerator generator))
            {
                chunks.Add(generator);
                chunksByHash[generator.ChunkHash] = generator;
            }
        chunkCount = chunks.Count;
    }

    /// <summary>Sets the velocity (units per second) and spin (degrees per second) given when play starts. Call before Start.</summary>
    public void SetStartMotion(Vector3 velocity, Vector3 spinDegrees)
    {
        startVelocity = velocity;
        startSpin = spinDegrees;
    }

    /// <summary>
    /// After the next count, removes the chunks it finds no rock in (see RemoveEmptyChunks). A split asks for this on
    /// both halves: a plane through a grid of chunks leaves chunks on each side that the cut emptied completely.
    /// </summary>
    public void RemoveEmptyChunksAfterCount()
    {
        Edited = true;
        EditCount++;
        pruneAfterCount = true;
        MarkForRecount();
    }

    /// <summary>Chunks removed for being empty since play started (all bodies).</summary>
    public static int RemovedEmptyChunks { get; private set; }

    // An empty chunk still costs memory (Voxelica's tree, pools and queues for every layer, its hull and pieces) and
    // a little time every frame, and copies of it would cost the same again on the next split. With no rock in it,
    // nothing is lost by removing it: its neighbours' hulls treat the missing side as empty, which it was. Waits for
    // the body's hull work to finish, since a batch on a neighbour may be reading the chunk's voxels.
    void RemoveEmptyChunks()
    {
        foreach (VoxelGenerator g in Chunks)
            if (g == null || g.HullGeneratorsWorking || g.HullsDirty || g.VoxelTreeDirty) return;
        if (emptyChunks.Count >= chunks.Count) { emptyChunks.Clear(); return; } // nothing left would be odd; leave it to the empty-body check
        foreach (VoxelGenerator g in emptyChunks)
        {
            if (g == null || g.transform.parent != transform) continue; // moved to another body since
            BodyChunks.Forget(g);
            // Out of the body now: Destroy waits for the end of the frame, and RefreshChunks would find it again.
            g.gameObject.SetActive(false);
            g.transform.SetParent(null, false);
            Destroy(g.gameObject);
            RemovedEmptyChunks++;
        }
        emptyChunks.Clear();
        RefreshChunks();
    }

    /// <summary>Asks for a full recount once the voxels settle (after cuts, additions, regeneration).</summary>
    public void MarkForRecount()
    {
        needsRecount = true;
        counter = null; // what it had summed may already be out of date
        if (emptyChunks.Count > 0) { emptyChunks.Clear(); pruneAfterCount = true; } // so may what it found empty: rock may have been added there since
    }

    /// <summary>
    /// Cells turned fine (LocalDetail) and count for this much more or less Mass than their coarse voxels did. No rock came or went, so nobody is paid for it:
    /// every slot changes in proportion.
    /// </summary>
    public void AdjustForDetail(float change)
    {
        NoteEdited();
        if (counter != null) MarkForRecount(); // what it has summed is out of date
        if (!counted || visibleMass <= 0f || change == 0f) return;
        float factor = Mathf.Max(0f, visibleMass + change) / visibleMass;
        for (int s = 0; s < slotMass.Length; s++) slotMass[s] *= factor;
        visibleMass *= factor;
        ApplyMass();
    }

    /// <summary>The grinder took this much Mass from each palette slot; keeps the ledger current without a recount.</summary>
    public void RemoveMass(float[] perSlot, int slots)
    {
        Edited = true;
        EditCount++;
        float total = 0f;
        for (int s = 0; s < slots && s < slotMass.Length; s++)
        {
            slotMass[s] = Mathf.Max(0f, slotMass[s] - perSlot[s]);
            total += perSlot[s];
        }
        visibleMass = Mathf.Max(0f, visibleMass - total);
        groundSinceCount += total;
        if (visibleMass < 0.01f) MarkForRecount(); // confirm it's really empty
        else if (groundSinceCount > recountAfterGround * (visibleMass + groundSinceCount) && counter == null) needsRecount = true; // the centre of mass has moved
        ApplyMass();
    }

    /// <summary>Links neighbouring chunks that aren't linked yet (see BodyChunks). Runs every frame in play; Asteroid Poly calls it in edit mode.</summary>
    public void MaintainChunkLinks()
    {
        RefreshChunksIfNeeded();
        BodyChunks.MaintainLinks(chunks, chunksByHash);
    }

    // Until its first count a body has a placeholder mass (the scene's), while its colliders appear chunk by chunk
    // as it generates; whatever they land on (the ship, an asteroid) would shove it like a light body, and the
    // velocity would outlast the real mass arriving: a planet left drifting off at metres per second. So until
    // then it keeps its start motion: it pushes, but isn't pushed.
    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Body.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (counted || body == null || body.isKinematic || body.IsSleeping()) return;
        // Only when something changed it: setting the velocity wakes the body, and an awake planet costs PhysX
        // every one of its collider pieces each step.
        Vector3 spin = startSpin * Mathf.Deg2Rad;
        if ((body.linearVelocity - startVelocity).sqrMagnitude > 1e-6f) body.linearVelocity = startVelocity;
        if ((body.angularVelocity - spin).sqrMagnitude > 1e-8f) body.angularVelocity = spin;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Body.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (emptyChunks.Count > 0) RemoveEmptyChunks();
        MaintainChunkLinks();

        if (chunks.Count == 0) { counter = null; if (hadRock && removeWhenEmpty) Remove("no chunks left"); return; }
        // The trees may be changing (an edit being applied, world generation, regeneration): carry on later.
        if (!Settled || AsteroidPoly.Regenerating) return;

        if (counter == null)
        {
            if (!needsRecount || Time.time < nextRecount) return;
            needsRecount = false;
            nextRecount = Time.time + minRecountInterval;
            counter = new BodyCounter(transform, chunks);
            groundSinceCount = 0f;
        }

        // Some slices this frame. Slices counted on earlier frames don't see what the grinder took since;
        // the grinder subtracts that from the ledger, and the finished count replaces the ledger, so the
        // error is at most what was ground while a big body was being counted (a second or two).
        counter.StepWithin(countBudgetMs);
        if (!counter.Done) return;

        visibleVoxels = counter.Finish(slotMass, out visibleMass, out Vector3 com, out Vector3 inertia, out Quaternion inertiaRotation);
        if (pruneAfterCount && visibleVoxels > 0)
        {
            pruneAfterCount = false;
            emptyChunks.Clear();
            emptyChunks.AddRange(counter.Empty);
        }
        lastCountMs = counter.Milliseconds;
        lastCountFrames = counter.Frames;
        counter = null;

        if (visibleVoxels > 0)
        {
            hadRock = true;
            counted = true;
            emptySince = -1f;
            ApplyMass();
            ApplyMassProperties(com, inertia, inertiaRotation);
            return;
        }

        // Empty. Before it ever had rock it may still be generating, so keep checking.
        // After, only remove it if it stays empty for a moment. A body that is kept when empty stops counting here:
        // the next edit (or an addition) asks for a count again.
        if (hadRock && !removeWhenEmpty) return;
        needsRecount = true;
        if (!hadRock) return;
        if (emptySince < 0f) emptySince = Time.time;
        else if (Time.time - emptySince > 1.5f) Remove($"empty for {Time.time - emptySince:0.0} s");
    }

    /// <summary>Destroys the body, noting why for the console line OnDestroy writes.</summary>
    public void Remove(string reason)
    {
        if (removeReason != null) return;
        removeReason = reason;
        Destroy(gameObject);
    }

    /// <summary>Destroys the body without the console line a removal prints: it is only being unloaded (the asteroid streamer saves it first if it changed).</summary>
    public void Unload()
    {
        if (removeReason != null) return;
        removeReason = UnloadedReason;
        Destroy(gameObject);
    }

    /// <summary>
    /// The first half of Unload, for a caller that destroys the object itself a few frames later (the streamer, which spaces the work):
    /// the body is switched off now (out of every list, physics and drawing; its hulls let go of their meshes), without the removal line.
    /// </summary>
    public void SwitchOffForUnload()
    {
        if (removeReason != null) return;
        removeReason = UnloadedReason;
        gameObject.SetActive(false);
    }

    const string UnloadedReason = "unloaded";
    string removeReason;
    static bool quitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void WatchQuit()
    {
        quitting = false;
        Application.quitting -= OnQuit;
        Application.quitting += OnQuit;
    }

    static void OnQuit() => quitting = true;

    // Every removal in play prints a line, whatever caused it; leaving play or unloading the scene doesn't.
    void OnDestroy()
    {
        if (!Application.isPlaying || quitting || !gameObject.scene.isLoaded || removeReason == UnloadedReason) return;
#if UNITY_EDITOR
        if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
#endif
        Debug.Log($"[Body removed] {name}: {removeReason ?? "destroyed by another script"}. Mass {visibleMass:N1}, {chunks.Count} chunks, at {Time.time:0.0} s.");
    }

    void ApplyMass()
    {
        if (body != null && !body.isKinematic) body.mass = Mathf.Max(0.01f, visibleMass);
    }

    void ApplyMassProperties(Vector3 com, Vector3 inertia, Quaternion rotation)
    {
        centreOfMass = com;
        countedInertia = inertia;
        countedRotation = rotation;
        if (body == null || body.isKinematic) return;
        body.centerOfMass = com;
        body.inertiaTensor = inertia;
        body.inertiaTensorRotation = rotation;
    }

    Vector3 countedInertia;
    Quaternion countedRotation = Quaternion.identity;

    /// <summary>The centre of mass from the last count, in this object's space (only once HasComposition).</summary>
    public Vector3 CentreOfMass => centreOfMass;

    /// <summary>
    /// Gives the Rigidbody the Mass, centre and inertia of the rock as it is now. While a ship holds the body it is kinematic and those aren't kept up
    /// (the ship counts the rock instead: BodyWeld), so whoever lets it go calls this, or it would fly off as heavy as when it was gripped.
    /// </summary>
    public void SyncRigidbody()
    {
        if (!counted || body == null || body.isKinematic) return;
        ApplyMass();
        if (countedInertia.x > 0f && countedInertia.y > 0f && countedInertia.z > 0f) ApplyMassProperties(centreOfMass, countedInertia, countedRotation);
    }

    /// <summary>Mass of the rock above the surface level, at the depth the hull meshes at.</summary>
    public static float CountVisibleMass(VoxelGenerator generator, out int voxels)
    {
        var scratch = new float[AsteroidOres.MaxSlots];
        var all = new BodyCounter(generator.transform.parent, new List<VoxelGenerator> { generator });
        all.StepWithin(1e6f);
        while (!all.Done) all.StepWithin(1e6f);
        voxels = all.Finish(scratch, out float mass, out _, out _, out _);
        return mass;
    }

    /// <summary>
    /// Counts visible voxels, the Mass of each palette slot in them and their mass moments, chunk by chunk and
    /// a run of z-slices at a time. Each run is scheduled and completed inside one call, so Voxelica's own jobs
    /// never overlap it.
    /// </summary>
    sealed class BodyCounter
    {
        const int FirstStepVoxels = 1 << 18; // a 64³ chunk is counted in its first frame

        readonly Transform root;
        readonly List<VoxelGenerator> chunks;
        readonly double[] sums = new double[Stride];
        int chunk, next, slicesPerStep = -1;
        int depth, width, slots;
        float voxelSize, fullVoxelMass;
        Vector3 offset;
        bool started;

        public bool Done => chunk >= chunks.Count;
        public int Frames { get; private set; }
        /// <summary>Chunks this count found no visible rock in.</summary>
        public readonly List<VoxelGenerator> Empty = new List<VoxelGenerator>();
        double chunkStartVoxels;
        public float Milliseconds { get; private set; }

        public BodyCounter(Transform root, List<VoxelGenerator> source)
        {
            this.root = root;
            chunks = new List<VoxelGenerator>(source);
        }

        void BeginChunk()
        {
            VoxelGenerator g = chunks[chunk];
            depth = AsteroidCutter.EditDepth(g);
            width = g.GetBlockWidth(depth);
            voxelSize = g.GetVoxelSize(depth);
            float metres = voxelSize * g.transform.lossyScale.x;
            fullVoxelMass = AsteroidOres.MassPerCubicMetre * metres * metres * metres;
            slots = BodyFresh.SlotCount(g); // the palette's dimensions; the freshness one after them is not a slot
            // Moments are taken in the body's space; chunks sit unrotated under it, so that's an offset.
            offset = root != null ? root.InverseTransformPoint(g.transform.position) : Vector3.zero;
            if (slicesPerStep < 0) slicesPerStep = Mathf.Clamp(FirstStepVoxels / Mathf.Max(1, width * width), 1, width);
            next = 0;
            chunkStartVoxels = sums[AsteroidOres.MaxSlots + 1];
            started = true;
        }

        /// <summary>Counts as many slices as fit in about budgetMs, judged from how long the last run took.</summary>
        public void StepWithin(float budgetMs)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Frames++;
            while (!Done)
            {
                VoxelGenerator g = chunks[chunk];
                if (g == null || !g.IsInitialized || g.Data == null) { chunk++; started = false; continue; } // before BeginChunk, which reads it: a chunk can go while a count waits
                if (!started) BeginChunk();

                int wanted = Mathf.Min(slicesPerStep, width - next);
                var run = System.Diagnostics.Stopwatch.StartNew();
                int ran = Step(g, wanted);
                float ms = (float)run.Elapsed.TotalMilliseconds;
                if (ran == slicesPerStep) // a full run, so its time says how many fit (at most double each time)
                    slicesPerStep = Mathf.Clamp(Mathf.FloorToInt(slicesPerStep * budgetMs / Mathf.Max(ms, 0.01f)), 1, slicesPerStep * 2);
                if (next >= width)
                {
                    if (sums[AsteroidOres.MaxSlots + 1] - chunkStartVoxels < 0.5) Empty.Add(g);
                    chunk++; started = false;
                }
                if (timer.Elapsed.TotalMilliseconds >= budgetMs) break;
            }
            Milliseconds += (float)timer.Elapsed.TotalMilliseconds;
        }

        int Step(VoxelGenerator g, int count)
        {
            if (count <= 0) return 0;
            var results = new NativeArray<float>(count * Stride, Allocator.TempJob);
            NativeVoxelTree Tree(int slot) => slot < slots ? g.Data[slot + 1] : default;
            var job = new CompositionCountJob
            {
                Results = results, ZStart = next, Width = width, Depth = (byte)depth, VoxelSize = voxelSize, RootSize = g.RootSize, Slots = slots,
                Offset = offset,
                Density = g.Data[0], Levels = LocalDetail.Any(g) ? LocalDetail.LevelsOf(g) : 0,
                S0 = Tree(0), S1 = Tree(1), S2 = Tree(2), S3 = Tree(3), S4 = Tree(4), S5 = Tree(5),
                S6 = Tree(6), S7 = Tree(7), S8 = Tree(8), S9 = Tree(9), S10 = Tree(10), S11 = Tree(11),
            };
            job.Schedule(count, 1).Complete(); // done before Voxelica's own jobs can touch the trees

            // Results are in density units (visible density, 0-127 per voxel); scaled to Mass per chunk, since
            // a chunk's voxel size could differ in future.
            double scale = fullVoxelMass / VisibleRange;
            for (int i = 0; i < count; i++)
            {
                int o = i * Stride;
                for (int s = 0; s < slots; s++) sums[s] += results[o + s] * scale;
                sums[AsteroidOres.MaxSlots] += results[o + AsteroidOres.MaxSlots] * scale;
                sums[AsteroidOres.MaxSlots + 1] += results[o + AsteroidOres.MaxSlots + 1];
                for (int m = 0; m < 9; m++) sums[MomentsAt + m] += results[o + MomentsAt + m] * scale;
            }
            results.Dispose();
            next += count;
            return count;
        }

        /// <summary>
        /// Writes the Mass of each slot and the total, the centre of mass and the principal inertia (with its
        /// rotation), all in the body's space. Returns the visible voxel count.
        /// </summary>
        public int Finish(float[] perSlot, out float total, out Vector3 com, out Vector3 inertia, out Quaternion inertiaRotation)
        {
            System.Array.Clear(perSlot, 0, perSlot.Length);
            for (int s = 0; s < AsteroidOres.MaxSlots; s++) perSlot[s] = (float)sums[s];
            double m = sums[AsteroidOres.MaxSlots];
            total = (float)m;

            com = Vector3.zero;
            inertia = Vector3.one;
            inertiaRotation = Quaternion.identity;
            if (m > 1e-6)
            {
                double cx = sums[MomentsAt] / m, cy = sums[MomentsAt + 1] / m, cz = sums[MomentsAt + 2] / m;
                com = new Vector3((float)cx, (float)cy, (float)cz);
                // Second moments about the centre of mass, then the inertia tensor I = tr(C)·1 − C.
                double xx = sums[MomentsAt + 3] - m * cx * cx, yy = sums[MomentsAt + 4] - m * cy * cy, zz = sums[MomentsAt + 5] - m * cz * cz;
                double xy = sums[MomentsAt + 6] - m * cx * cy, yz = sums[MomentsAt + 7] - m * cy * cz, zx = sums[MomentsAt + 8] - m * cz * cx;
                // Each voxel is a small cube, not a point: add its own inertia (m·s²/6 on each axis).
                double cube = m * voxelSize * voxelSize / 6.0;
                var tensor = new double[3, 3]
                {
                    { yy + zz + cube, -xy, -zx },
                    { -xy, xx + zz + cube, -yz },
                    { -zx, -yz, xx + yy + cube },
                };
                Principal(tensor, out inertia, out inertiaRotation);
            }
            return (int)sums[AsteroidOres.MaxSlots + 1];
        }

        /// <summary>Eigen-decomposition of a symmetric 3x3 (Jacobi rotations): principal values and the rotation to their axes.</summary>
        static void Principal(double[,] a, out Vector3 values, out Quaternion rotation)
        {
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 24; sweep++)
            {
                double off = a[0, 1] * a[0, 1] + a[0, 2] * a[0, 2] + a[1, 2] * a[1, 2];
                double diag = a[0, 0] * a[0, 0] + a[1, 1] * a[1, 1] + a[2, 2] * a[2, 2];
                if (off <= 1e-18 * diag) break;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (System.Math.Abs(a[p, q]) < 1e-30) continue;
                        double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                        double t = System.Math.Sign(theta) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1));
                        if (theta == 0) t = 1;
                        double c = 1 / System.Math.Sqrt(t * t + 1), s = t * c;
                        for (int k = 0; k < 3; k++)
                        {
                            double akp = a[k, p], akq = a[k, q];
                            a[k, p] = c * akp - s * akq;
                            a[k, q] = s * akp + c * akq;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double apk = a[p, k], aqk = a[q, k];
                            a[p, k] = c * apk - s * aqk;
                            a[q, k] = s * apk + c * aqk;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double vkp = v[k, p], vkq = v[k, q];
                            v[k, p] = c * vkp - s * vkq;
                            v[k, q] = s * vkp + c * vkq;
                        }
                    }
            }
            const float min = 1e-4f;
            values = new Vector3(Mathf.Max(min, (float)a[0, 0]), Mathf.Max(min, (float)a[1, 1]), Mathf.Max(min, (float)a[2, 2]));
            // Columns of v are the principal axes; make it a proper rotation (no mirror) before turning it into a quaternion.
            Vector3 x = new Vector3((float)v[0, 0], (float)v[1, 0], (float)v[2, 0]);
            Vector3 y = new Vector3((float)v[0, 1], (float)v[1, 1], (float)v[2, 1]);
            Vector3 z = Vector3.Cross(x, y);
            rotation = z.sqrMagnitude > 0.5f ? Quaternion.LookRotation(z, y) : Quaternion.identity;
        }
    }

    /// <summary>
    /// One z-slice per job index, starting at ZStart: sums visible density, visible density split by each slot's
    /// share, and the visible-density-weighted first and second moments of position (in the body's space).
    /// </summary>
    [BurstCompile]
    struct CompositionCountJob : IJobParallelFor
    {
        [NativeDisableParallelForRestriction] public NativeArray<float> Results;
        [NativeDisableParallelForRestriction] public NativeVoxelTree Density;
        [NativeDisableParallelForRestriction] public NativeVoxelTree S0, S1, S2, S3, S4, S5, S6, S7, S8, S9, S10, S11;
        public int ZStart, Width, Slots;
        public byte Depth;
        public float VoxelSize, RootSize;
        public Vector3 Offset;
        /// <summary>How many times a split voxel is halved at most (LocalDetail); 0 when the chunk has none.</summary>
        public int Levels;

        struct Part { public int X, Y, Z, Size; public byte Depth; }

        float Share(int slot, int x, int y, int z)
        {
            switch (slot)
            {
                case 0: return S0._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 1: return S1._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 2: return S2._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 3: return S3._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 4: return S4._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 5: return S5._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 6: return S6._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 7: return S7._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 8: return S8._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 9: return S9._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                case 10: return S10._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
                default: return S11._PeekVoxelId_InnerCoordinate(x, y, z, Depth);
            }
        }

        /// <summary>Adds one voxel's rock, Part of a coarse voxel big. False when it has none.</summary>
        bool Add(int ix, int iy, int iz, float px, float py, float pz, float part, ref FixedList64Bytes<float> sums, ref FixedList64Bytes<float> share, ref float visibleSum,
            ref double mx, ref double my, ref double mz, ref double mxx, ref double myy, ref double mzz, ref double mxy, ref double myz, ref double mzx)
        {
            int d = Density._PeekVoxelId_InnerCoordinate(ix, iy, iz, Depth);
            if (d <= SurfaceLevel) return false;
            float visible = (d - SurfaceLevel) * part;
            visibleSum += visible;
            mx += visible * px; my += visible * py; mz += visible * pz;
            mxx += visible * px * px; myy += visible * py * py; mzz += visible * pz * pz;
            mxy += visible * px * py; myz += visible * py * pz; mzx += visible * pz * px;

            // Shares, normalised so the slots split the voxel's Mass exactly.
            float sum = 0f;
            for (int s = 0; s < Slots; s++) { share[s] = Share(s, ix, iy, iz); sum += share[s]; }
            if (sum <= 0f) { sums[0] += visible; return true; }
            float k = visible / sum;
            for (int s = 0; s < Slots; s++) sums[s] += share[s] * k;
            return true;
        }

        public void Execute(int index)
        {
            int zIndex = ZStart + index;
            int o = index * Stride;
            // Positions are where the hull places each voxel's value: its lower corner (see Grinder.HarvestFrom).
            float pz = Offset.z + zIndex * VoxelSize;
            int iz = NativeVoxelTree.ConvertLocalToInner((zIndex + 0.5f) * VoxelSize, RootSize);
            float visibleSum = 0f, voxels = 0f;
            double mx = 0, my = 0, mz = 0, mxx = 0, myy = 0, mzz = 0, mxy = 0, myz = 0, mzx = 0;
            var sums = new FixedList64Bytes<float>();
            var share = new FixedList64Bytes<float>();
            for (int s = 0; s < AsteroidOres.MaxSlots; s++) { sums.Add(0f); share.Add(0f); }

            for (int x = 0; x < Width; x++)
            {
                int ix = NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * VoxelSize, RootSize);
                float px = Offset.x + x * VoxelSize;
                for (int y = 0; y < Width; y++)
                {
                    int iy = NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * VoxelSize, RootSize);
                    float py = Offset.y + y * VoxelSize;
                    if (Levels > 0 && LocalDetail.NodeAt(Density, ix, iy, iz, Depth).HasChildren())
                    {
                        // A split voxel: each leaf of the tree under it, as the share of a wide voxel it is. The voxel counts once if any of it is rock.
                        // Sizes are in the finest voxels; a bigger leaf's place is the mean of theirs.
                        int whole = NativeVoxelTree.INNERWIDTH / Width, across = 1 << Levels, part = whole / across;
                        float size = VoxelSize / across;
                        bool rock = false;
                        var stack = new FixedList4096Bytes<Part>();
                        stack.Add(new Part { Size = across, Depth = Depth });
                        while (stack.Length > 0)
                        {
                            Part p = stack[stack.Length - 1];
                            stack.RemoveAt(stack.Length - 1);
                            int sx = x * whole + p.X * part, sy = y * whole + p.Y * part, sz = zIndex * whole + p.Z * part;
                            if (p.Size > 1 && LocalDetail.NodeAt(Density, sx, sy, sz, p.Depth).HasChildren())
                            {
                                int h = p.Size / 2;
                                for (int c = 0; c < 8; c++)
                                    stack.Add(new Part { X = p.X + (c & 1) * h, Y = p.Y + ((c >> 1) & 1) * h, Z = p.Z + (c >> 2) * h, Size = h, Depth = (byte)(p.Depth + 1) });
                                continue;
                            }
                            float middle = (p.Size - 1) * 0.5f, side = p.Size / (float)across;
                            rock |= Add(sx + p.Size * part / 2, sy + p.Size * part / 2, sz + p.Size * part / 2, px + (p.X + middle) * size, py + (p.Y + middle) * size,
                                pz + (p.Z + middle) * size, side * side * side, ref sums, ref share, ref visibleSum,
                                ref mx, ref my, ref mz, ref mxx, ref myy, ref mzz, ref mxy, ref myz, ref mzx);
                        }
                        if (rock) voxels += 1f;
                        continue;
                    }
                    if (Add(ix, iy, iz, px, py, pz, 1f, ref sums, ref share, ref visibleSum, ref mx, ref my, ref mz, ref mxx, ref myy, ref mzz, ref mxy, ref myz, ref mzx))
                        voxels += 1f;
                }
            }

            for (int s = 0; s < AsteroidOres.MaxSlots; s++) Results[o + s] = sums[s];
            Results[o + AsteroidOres.MaxSlots] = visibleSum;
            Results[o + AsteroidOres.MaxSlots + 1] = voxels;
            Results[o + MomentsAt + 0] = (float)mx; Results[o + MomentsAt + 1] = (float)my; Results[o + MomentsAt + 2] = (float)mz;
            Results[o + MomentsAt + 3] = (float)mxx; Results[o + MomentsAt + 4] = (float)myy; Results[o + MomentsAt + 5] = (float)mzz;
            Results[o + MomentsAt + 6] = (float)mxy; Results[o + MomentsAt + 7] = (float)myz; Results[o + MomentsAt + 8] = (float)mzx;
        }
    }
}
