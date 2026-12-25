using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Splits a voxel body in two along a plane (the laser cannon's cut). Works the same on every body: the cost
/// follows the area of the cut, not the size of the body.
///
/// The body's chunks (see AsteroidBody) are sorted by which side of the plane they're on:
///  - Wholly on the kept side: stay where they are, untouched.
///  - Wholly on the other side: move to the new body as they are (no copying, no regeneration).
///  - Crossed by the plane: copied, voxel data included (Voxelica's own raw format, the one it uses when you
///    duplicate a generator in the editor; every layer read at once, see ReadLayers), then each copy clears the other's side with AsteroidCutter.CutAway,
///    leaving a slab Kerf wide removed between them. The fill and both cuts are queued in the same frame, and
///    Voxelica applies queued edits in order, so the copy never shows the whole chunk.
/// The new body's root is a fresh object with copies of the original's components (not its chunks).
///
/// No flood fill: each side of the plane becomes one body. A body cut through a bend (a C shape) can
/// leave two separate pieces on one side, and they move as one body.
/// </summary>
public static class AsteroidSplitter
{
    static Transform holder;
    static int splits;
    static readonly Vector3[] corners = new Vector3[8];
    static readonly HashSet<VoxelPiece> staleHidden = new HashSet<VoxelPiece>();
    static readonly List<VoxelPiece> pieces = new List<VoxelPiece>();

    // A piece hidden at a split (wholly on the side cut away) shows again once its cell is rebuilt.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        staleHidden.Clear();
        ModularUniformVisualHull.AfterCellApplied -= ShowRebuiltPiece;
        ModularUniformVisualHull.AfterCellApplied += ShowRebuiltPiece;
    }

    static void ShowRebuiltPiece(ModularUniformVisualHull hull, int cellIndex, NativeMeshData data)
    {
        if (staleHidden.Count == 0 || hull == null || cellIndex < 0 || cellIndex >= hull.VoxelMeshes.Count) return;
        VoxelPiece piece = hull.VoxelMeshes[cellIndex];
        if (piece == null || !staleHidden.Remove(piece) || piece.meshrenderer == null) return;
        if (!BodyStandIn.IsHiding(hull.engine != null ? hull.engine.transform.parent : null)) piece.meshrenderer.forceRenderingOff = false;
    }

    /// <summary>Switch moved chunks' colliders off while they change body (see Split). For comparison.</summary>
    public static bool DisableCollidersWhileMoving = true;
    static readonly List<Collider> movingColliders = new List<Collider>();
    /// <summary>Of LastSplitMs, the part spent moving whole chunks to the new body.</summary>
    public static float LastReparentMs { get; private set; }

    /// <summary>Main-thread milliseconds of the last split.</summary>
    public static float LastSplitMs { get; private set; }
    /// <summary>Voxels (tree leaves, all layers) copied by the last split: only the chunks the plane crossed.</summary>
    public static int LastCopiedVoxels { get; private set; }
    /// <summary>Chunks the last split moved whole, and chunks it copied and cut.</summary>
    public static int LastMovedChunks { get; private set; }

    static readonly Unity.Profiling.ProfilerMarker SplitMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split");
    static readonly Unity.Profiling.ProfilerMarker ReparentMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.Reparent");
    static readonly Unity.Profiling.ProfilerMarker ReadMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.ReadVoxels");
    static readonly Unity.Profiling.ProfilerMarker CloneMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.CloneChunk");
    static readonly Unity.Profiling.ProfilerMarker FillMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.FillCopy");
    static readonly Unity.Profiling.ProfilerMarker CutMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.Cut");
    static readonly Unity.Profiling.ProfilerMarker StaleMarker = new Unity.Profiling.ProfilerMarker("Stardust.Split.DropStale");
    static readonly HashSet<VoxelGenerator> movingSet = new HashSet<VoxelGenerator>();

    /// <summary>The narrowest kerf a split uses, in voxels.</summary>
    public const float MinKerfVoxels = 2f;

    public static int LastCutChunks { get; private set; }

    /// <summary>
    /// Splits the body along the plane through World Point with World Normal. The original keeps the side
    /// opposite the normal; the new body, which is returned, gets the side the normal points to. Returns null
    /// if the body can't be split this frame (not generated yet, or edits still being applied: try again later)
    /// or if the plane misses it (everything is on one side).
    /// </summary>
    /// <param name="kerf">Width of the slab the cut removes, in world units; at least MinKerfVoxels voxels.</param>
    /// <param name="separationSpeed">Half the speed the halves part at, in units per second; shared by mass (the lighter half moves faster).</param>
    /// <param name="ignoreSeconds">Least time the two halves ignore each other's colliders near the cut (0: not at all). They keep ignoring them until SplitCollisionGuard.ClearDistance apart.</param>
    public static AsteroidBody Split(AsteroidBody source, Vector3 worldPoint, Vector3 worldNormal,
                                     float kerf = 0.5f, float separationSpeed = 0.5f, float ignoreSeconds = 1.5f)
    {
        if (source == null || !source.Settled || AsteroidPoly.Regenerating) return null; // pending edits wouldn't be in the copies
        Vector3 n = worldNormal.normalized;
        if (n.sqrMagnitude < 0.5f) return null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var splitMarker = SplitMarker.Auto();

        // 1. Sort the chunks. A chunk within half a kerf of the plane counts as crossed, so the slab is cut from it.
        // Less than two voxels and the halves' surfaces (and their colliders, thickened where thin) can still touch
        // across the cut: PhysX pushes them apart once the guard ends, and they drift off and never sleep.
        kerf = Mathf.Max(kerf, MinKerfVoxels * AsteroidPoly.VoxelSize(source.Chunks.Count > 0 ? source.Chunks[0] : null));
        float margin = kerf * 0.5f + 1e-4f;
        var move = new List<VoxelGenerator>();
        var cross = new List<VoxelGenerator>();
        int keep = 0;
        foreach (VoxelGenerator chunk in source.Chunks)
        {
            BodyChunks.WorldCorners(chunk, corners);
            float min = float.MaxValue, max = float.MinValue;
            foreach (Vector3 c in corners) { float d = Vector3.Dot(c - worldPoint, n); min = Mathf.Min(min, d); max = Mathf.Max(max, d); }
            if (max < -margin) keep++;
            else if (min > margin) move.Add(chunk);
            else cross.Add(chunk);
        }
        if (cross.Count == 0 && (move.Count == 0 || keep == 0)) return null; // the plane misses the body
        // A hull batch in progress on a chunk about to be cut was started from its uncut voxels and would land after
        // the cut: uncut meshes and colliders poking into the other half (they show as the rock duplicated into
        // itself, and PhysX shoves the halves apart once the guard ends). Batches take a few frames; try again then.
        foreach (VoxelGenerator chunk in cross)
            if (HullBusy(chunk)) return null;

        // 2. The new body's root.
        GameObject root = CloneRoot(source.gameObject, $"{BaseName(source.name)} (split {++splits})");
        AsteroidBody half = root.GetComponent<AsteroidBody>();
        half.NoStandIn = true; // its chunks are cut from this body, not generated from noise

        // 3. Motion. Each half keeps the velocity its side had (spin included) and is pushed off the plane. The push
        // is one impulse shared by mass: the halves part at 2 x Separation Speed, the lighter one taking more of it
        // (a sliver flies off, the big side barely moves). Mass is guessed from the chunks on each side (a crossed
        // chunk counts half) since the halves aren't counted yet. Big halves stop drifting once well apart (see
        // SplitCollisionGuard): an awake body costs PhysX time for every one of its collider pieces each step.
        Rigidbody rb = source.GetComponent<Rigidbody>();
        Vector3 keptPush = Vector3.zero, newPush = Vector3.zero;
        float size = source.ChunksPerAxis * source.Generator.RootSize * source.transform.lossyScale.x;
        if (rb != null && !rb.isKinematic)
        {
            Vector3 centre = rb.worldCenterOfMass;
            float reach = size * 0.25f; // rough distance from the centre to a half's centre
            float newShare = Mathf.Clamp((move.Count + 0.5f * cross.Count) / Mathf.Max(1f, keep + move.Count + cross.Count), 0.05f, 0.95f);
            float parting = 2f * separationSpeed;
            newPush = n * (parting * (1f - newShare));
            keptPush = -n * (parting * newShare);
            Vector3 keptVelocity = rb.GetPointVelocity(centre - n * reach) + keptPush;
            Vector3 newVelocity = rb.GetPointVelocity(centre + n * reach) + newPush;
            SplitCollisionGuard.InheritDrift(source, half); // its share of any drift the source still has
            half.SetStartMotion(newVelocity, rb.angularVelocity * Mathf.Rad2Deg);
            rb.linearVelocity = keptVelocity;
        }
        else half.SetStartMotion(Vector3.zero, Vector3.zero);
        if (BodyWeld.FreePiece(source, root, out Vector3 along, out Vector3 turning, out Transform home))
        {
            // Cut while a ship holds it: the ship keeps this body, and the new half floats free of it.
            newPush = n * separationSpeed;
            half.SetStartMotion(along + newPush, turning * Mathf.Rad2Deg);
        }
        root.transform.SetParent(home, true);
        root.SetActive(true);

        // 4. Whole chunks on the other side move across as they are. Their links to the chunks left behind go.
        var reparentClock = System.Diagnostics.Stopwatch.StartNew();
        using var reparentMarker = ReparentMarker.Auto();
        movingSet.Clear();
        movingSet.UnionWith(move);
        foreach (VoxelGenerator chunk in move)
        {
            BodyChunks.DetachFrom(chunk, movingSet);
            // PhysX moves every live collider piece from one body to the other one at a time; with hundreds per
            // chunk that's slow. Switched off, a piece has nothing in PhysX to move; switching it back on adds it
            // to the new body directly.
            if (DisableCollidersWhileMoving)
            {
                chunk.GetComponentsInChildren(false, movingColliders);
                movingColliders.RemoveAll(c => !c.enabled);
                foreach (Collider c in movingColliders) c.enabled = false;
                chunk.transform.SetParent(root.transform, true);
                foreach (Collider c in movingColliders) c.enabled = true;
            }
            else chunk.transform.SetParent(root.transform, true);
        }
        LastReparentMs = (float)reparentClock.Elapsed.TotalMilliseconds;
        reparentMarker.Dispose();

        // 5. Chunks the plane crosses: copy, fill, cut both. All queued now, applied together.
        int copied = 0;
        foreach (VoxelGenerator chunk in cross)
        {
            if (!chunk.IsInitialized) continue;
            using (ReadMarker.Auto()) copied += ReadLayers(chunk);

            VoxelGenerator copy;
            using (CloneMarker.Auto()) copy = CopyChunk(chunk, root.transform);
            LocalDetail.Copy(chunk, copy);
            using (FillMarker.Auto()) FillLayers(copy);
            using (CutMarker.Auto())
            {
                AsteroidCutter.CutAway(chunk, worldPoint - n * (kerf * 0.5f), n, allLayers: true);
                AsteroidCutter.CutAway(copy, worldPoint + n * (kerf * 0.5f), -n, allLayers: true);
            }
            using (StaleMarker.Auto()) DropStalePieces(chunk, worldPoint - n * (kerf * 0.5f), n);
            // One rebuild per cell is enough: Voxelica's own second pass over every changed cell came out the same each time, for twice the work.
            chunk.SupressPostProcess = copy.SupressPostProcess = true;
        }
        FreeLayers();
        staleHidden.RemoveWhere(p => p == null);

        source.RefreshChunks();
        source.RemoveEmptyChunksAfterCount();
        half.RefreshChunks();
        half.RemoveEmptyChunksAfterCount();
        if (ignoreSeconds > 0f) SplitCollisionGuard.Watch(source, half, ignoreSeconds, worldPoint, n, kerf, keptPush, newPush, size);

        LastCopiedVoxels = copied;
        LastMovedChunks = move.Count;
        LastCutChunks = cross.Count;
        LastSplitMs = (float)clock.Elapsed.TotalMilliseconds;
        return half;
    }

    /// <summary>
    /// A cut chunk keeps showing (and colliding with) its old, uncut meshes until its hull cells are rebuilt, which
    /// can take a while when many chunks are queued. Meanwhile the halves drift apart and the old geometry pokes
    /// into the other half: it looks duplicated, and thousands of overlapping collider pieces bog PhysX down. So
    /// right away: pieces that reach past the cut lose their colliders, and pieces wholly past it are hidden. The
    /// cut dirtied all their cells, so each gets a fresh mesh and colliders when it's rebuilt.
    /// </summary>
    static bool HullBusy(VoxelGenerator chunk)
    {
        chunk.GetComponentsInChildren(true, hulls);
        foreach (ModularUniformVisualHull hull in hulls) if (hull.BatchInFlight) return true;
        return false;
    }
    static readonly List<ModularUniformVisualHull> hulls = new List<ModularUniformVisualHull>();

    static void DropStalePieces(VoxelGenerator chunk, Vector3 planePoint, Vector3 removedSide)
    {
        chunk.GetComponentsInChildren(false, pieces);
        foreach (VoxelPiece piece in pieces)
        {
            if (piece.meshrenderer == null || piece.voxelMesh == null || piece.voxelMesh.vertexCount == 0) continue;
            Bounds b = piece.meshrenderer.bounds;
            float centre = Vector3.Dot(b.center - planePoint, removedSide);
            float extent = Mathf.Abs(removedSide.x) * b.extents.x + Mathf.Abs(removedSide.y) * b.extents.y + Mathf.Abs(removedSide.z) * b.extents.z;
            if (centre + extent <= 0f) continue; // wholly on the kept side: unchanged by the cut
            ColliderBaker.DropColliders(piece);
            if (centre - extent > 0f) { piece.meshrenderer.forceRenderingOff = true; staleHidden.Add(piece); }
        }
    }

    // One reader per voxel layer (density, the ores, freshness), so a chunk's layers are read side by side on the worker threads.
    static NativeVoxelConverter_V2[] readers = new NativeVoxelConverter_V2[0];
    static JobHandle[] reading = new JobHandle[0];

    /// <summary>Reads every layer of a chunk's voxels into the readers. Returns how many voxels (tree leaves) that was.</summary>
    static int ReadLayers(VoxelGenerator chunk)
    {
        int layers = chunk.DimensionCount, count = 0;
        if (readers.Length < layers) { System.Array.Resize(ref readers, layers); System.Array.Resize(ref reading, layers); }
        for (int i = 0; i < layers; i++)
        {
            readers[i].Init();
            readers[i].data = chunk.Data[i];
            reading[i] = readers[i].Schedule();
        }
        JobHandle.ScheduleBatchedJobs();
        for (int i = 0; i < layers; i++) { reading[i].Complete(); count += readers[i].leafvoxels.Length; }
        return count;
    }

    /// <summary>Queues the voxels just read into a chunk copy (VoxelSaveSystem.ApplyRawVoxelData, without going through managed arrays: 16 MB of garbage on a planet).</summary>
    static void FillLayers(VoxelGenerator copy)
    {
        if (!copy.IsInitialized) copy.GenerateBlock();
        for (int i = 0; i < copy.DimensionCount; i++) copy._SetVoxels(readers[i].output.AsArray().Reinterpret<NativeVoxelModificationData>(1), i);
        copy.SetAllRegionsDirty();
    }

    /// <summary>Gives the readers' memory back: a planet's is tens of MB, and splits are rare.</summary>
    static void FreeLayers()
    {
        for (int i = 0; i < readers.Length; i++) readers[i].CleanUp();
        readers = new NativeVoxelConverter_V2[0];
        reading = new JobHandle[0];
    }

    /// <summary>
    /// A new, inactive body root: same place, layer and tag, with copies of the original's Rigidbody settings and
    /// scripts (their saved fields), but none of its children. Copying the whole object would copy every chunk.
    /// </summary>
    static GameObject CloneRoot(GameObject source, string name)
    {
        var root = new GameObject(name);
        root.SetActive(false); // nothing wakes until it's set up
        root.layer = source.layer;
        root.tag = source.tag;
        root.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        root.transform.localScale = source.transform.lossyScale;

        if (source.TryGetComponent(out Rigidbody from))
        {
            Rigidbody to = root.AddComponent<Rigidbody>();
            to.mass = from.mass;
            to.linearDamping = from.linearDamping;
            to.angularDamping = from.angularDamping;
            to.useGravity = from.useGravity;
            to.isKinematic = from.isKinematic;
            to.interpolation = from.interpolation;
            to.collisionDetectionMode = from.collisionDetectionMode;
            to.constraints = from.constraints;
            to.maxAngularVelocity = from.maxAngularVelocity;
            // Fixed mass properties (the original's, until the new body is counted). Left automatic, PhysX would
            // work out the centre of mass and inertia again over every collider piece each time one is added,
            // and the moved chunks add thousands, one at a time: seconds of freeze on a planet.
            to.automaticCenterOfMass = false;
            to.automaticInertiaTensor = false;
            to.centerOfMass = from.centerOfMass;
            to.inertiaTensor = from.inertiaTensor;
            to.inertiaTensorRotation = from.inertiaTensorRotation;
        }
        foreach (MonoBehaviour script in source.GetComponents<MonoBehaviour>())
        {
            if (script == null || script is SplitCollisionGuard || script is BodyStandIn) continue;
            System.Type type = script.GetType();
            Component copy = root.GetComponent(type);
            if (copy == null) copy = root.AddComponent(type);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(script), copy);
            ((MonoBehaviour)copy).enabled = script.enabled;
        }
        return root;
    }

    /// <summary>A copy of one chunk under the new body, without its hull pieces and with nothing set to generate or load on start.</summary>
    static VoxelGenerator CopyChunk(VoxelGenerator chunk, Transform parent)
    {
        if (holder == null)
        {
            holder = new GameObject("Asteroid Splitter (inactive)").transform;
            holder.gameObject.SetActive(false);
        }
        GameObject copy = Object.Instantiate(chunk.gameObject, holder);
        copy.name = chunk.name;
        foreach (VoxelPiece piece in copy.GetComponentsInChildren<VoxelPiece>(true))
        {
            // The pieces' meshes belong to the original; the copy's hull builds its own (see AsteroidSpawner).
            if (piece.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            if (piece.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = null;
            piece.voxelMesh = null;
            Object.DestroyImmediate(piece.gameObject);
        }
        foreach (WorldGenerator world in copy.GetComponentsInChildren<WorldGenerator>(true)) world.GenerateOnStart = false;
        foreach (VoxelSaveSystem save in copy.GetComponentsInChildren<VoxelSaveSystem>(true)) save.LoadOnStart = false;
        VoxelGenerator generator = copy.GetComponent<VoxelGenerator>();
        generator.Neighbours = new VoxelGenerator[27]; // the copied links point at the original's neighbours
        // The new root has the original body's pose, so the copy takes the chunk's local pose. (Instantiate under the
        // holder kept the local position relative to the holder, which is the wrong place in the world, and the
        // cuts that follow are placed in world space.)
        copy.transform.SetParent(parent, false); // wakes it up
        copy.transform.localPosition = chunk.transform.localPosition;
        copy.transform.localRotation = chunk.transform.localRotation;
        copy.transform.localScale = chunk.transform.localScale;
        return generator;
    }

    static string BaseName(string name)
    {
        int at = name.IndexOf(" (split ", System.StringComparison.Ordinal);
        return at > 0 ? name.Substring(0, at) : name;
    }
}
