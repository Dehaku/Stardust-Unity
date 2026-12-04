using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Physics root of a voxel body. The Voxelica generator is a child, and its hull pieces' mesh
/// colliders make up this Rigidbody's compound collider; Unity recalculates the centre of mass and
/// inertia whenever the hull rebuilds (for example after a cut).
///
/// The body keeps a ledger of what it's made of: the Mass of each palette slot in its visible rock
/// (only density above the surface level counts, the same rule the grinder uses). It's counted in
/// full (a Burst job) after generation and after cuts; the grinder subtracts what it takes, so
/// grinding never needs a full recount. The Rigidbody's mass is the ledger's total. When no visible
/// rock is left the body is removed.
///
/// A full count reads every voxel. Small bodies finish in one frame; a big one (the planet, 16.7 million
/// voxels) is counted a few z-slices per frame within Count Budget Ms, so it doesn't stall the game.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AsteroidBody : MonoBehaviour
{
    /// <summary>Density where Voxelica draws the surface (the hull's Surface Point). At or below it there's no mesh and no collider.</summary>
    public const int SurfaceLevel = 128;
    /// <summary>Density span above the surface level; a voxel at 255 holds its full Mass.</summary>
    public const float VisibleRange = 255 - SurfaceLevel;
    const int Stride = AsteroidOres.MaxSlots + 2; // per z-slice result: slot sums, visible sum, voxel count

    [Tooltip("Velocity given when play starts, in units per second. Ignored for static bodies.")]
    [SerializeField] Vector3 startVelocity = new Vector3(4f, 0f, 0f);
    [Tooltip("Spin given when play starts, in degrees per second. Ignored for static bodies.")]
    [SerializeField] Vector3 startSpin = new Vector3(0f, 3f, 1f);
    [Tooltip("Remove the body once its visible rock is gone.")]
    [SerializeField] bool removeWhenEmpty = true;
    [Tooltip("Shortest time between full recounts, in seconds. A full count reads every voxel, which takes a while on big bodies.")]
    [SerializeField, Range(0.1f, 10f)] float minRecountInterval = 0.5f;
    [Tooltip("Main-thread milliseconds a recount may use per frame. A big body is counted a few slices at a time over several frames instead of stalling one; small bodies still finish in a single frame.")]
    [SerializeField, Range(0.5f, 30f)] float countBudgetMs = 4f;

    [Header("Readout")]
    [SerializeField] float visibleMass;
    [SerializeField] int visibleVoxels;
    [Tooltip("Main-thread time the last full count took, summed over its frames.")]
    [SerializeField] float lastCountMs;
    [Tooltip("Frames the last full count was spread over.")]
    [SerializeField] int lastCountFrames;

    readonly float[] slotMass = new float[AsteroidOres.MaxSlots];
    Rigidbody body;
    VoxelGenerator generator;
    AsteroidPalette palette;
    Counter counter; // the count in progress, if any
    bool needsRecount = true, hadRock, counted;
    float nextRecount, emptySince = -1f;

    public float VisibleMass => visibleMass;
    /// <summary>True once the ledger has been counted at least once.</summary>
    public bool HasComposition => counted;
    /// <summary>True while a recount is waiting or under way: the ledger may be out of date.</summary>
    public bool Recounting => needsRecount || counter != null;
    public int SlotCount => palette != null ? palette.Count : Mathf.Min(3, AsteroidOres.MaxSlots);
    public float SlotMass(int slot) => slotMass[slot];
    public Matter SlotMatter(int slot) => palette != null && slot < palette.Slots.Count ? palette.Slots[slot] : (Matter)slot;
    public VoxelGenerator Generator => generator;

    void Start()
    {
        body = GetComponent<Rigidbody>();
        generator = GetComponentInChildren<VoxelGenerator>();
        palette = GetComponent<AsteroidPalette>();

        // Voxelica won't Generate On Start a world whose passes are over 10 million voxels (a planet;
        // see AsteroidPoly), so start it here.
        WorldGenerator world = generator != null ? generator.GetComponent<WorldGenerator>() : null;
        if (world != null && world.GenerateOnStart && !generator.IsInitialized && !world.IsSafe()
            && (generator.savesystem == null || !generator.savesystem.LoadOnStart || !generator.savesystem.enabled))
            world.InitializeGeneratorAndApplyWorld();

        if (!body.isKinematic)
        {
            body.linearVelocity = startVelocity;
            body.angularVelocity = startSpin * Mathf.Deg2Rad;
        }
    }

    /// <summary>Sets the velocity (units per second) and spin (degrees per second) given when play starts. Call before Start.</summary>
    public void SetStartMotion(Vector3 velocity, Vector3 spinDegrees)
    {
        startVelocity = velocity;
        startSpin = spinDegrees;
    }

    /// <summary>Asks for a full recount once the voxels settle (after cuts, additions, regeneration).</summary>
    public void MarkForRecount()
    {
        needsRecount = true;
        counter = null; // what it had summed may already be out of date
    }

    /// <summary>The grinder took this much Mass from each palette slot; keeps the ledger current without a recount.</summary>
    public void RemoveMass(float[] perSlot, int slots)
    {
        float total = 0f;
        for (int s = 0; s < slots && s < slotMass.Length; s++)
        {
            slotMass[s] = Mathf.Max(0f, slotMass[s] - perSlot[s]);
            total += perSlot[s];
        }
        visibleMass = Mathf.Max(0f, visibleMass - total);
        if (visibleMass < 0.01f) MarkForRecount(); // confirm it's really empty
        ApplyMass();
    }

    void Update()
    {
        if (generator == null || !generator.IsInitialized || generator.Data == null) { counter = null; return; }
        // The trees may be changing (an edit being applied, world generation, regeneration): carry on later.
        if (generator.VoxelTreeDirty || generator.Locked || AsteroidPoly.Regenerating) return;

        if (counter == null)
        {
            if (!needsRecount || Time.time < nextRecount) return;
            needsRecount = false;
            nextRecount = Time.time + minRecountInterval;
            counter = new Counter(generator);
        }

        // Some slices this frame. Slices counted on earlier frames don't see what the grinder took since;
        // the grinder subtracts that from the ledger, and the finished count replaces the ledger, so the
        // error is at most what was ground while a big body was being counted (a second or two).
        counter.StepWithin(countBudgetMs);
        if (!counter.Done) return;

        visibleVoxels = counter.Finish(slotMass, out visibleMass);
        lastCountMs = counter.Milliseconds;
        lastCountFrames = counter.Frames;
        counter = null;

        if (visibleVoxels > 0)
        {
            hadRock = true;
            counted = true;
            emptySince = -1f;
            ApplyMass();
            return;
        }

        // Empty. Before it ever had rock it may still be generating, so keep checking.
        // After, only remove it if it stays empty for a moment.
        needsRecount = true;
        if (!hadRock || !removeWhenEmpty) return;
        if (emptySince < 0f) emptySince = Time.time;
        else if (Time.time - emptySince > 1.5f) Destroy(gameObject);
    }

    void ApplyMass()
    {
        if (body != null && !body.isKinematic) body.mass = Mathf.Max(0.01f, visibleMass);
    }

    /// <summary>Mass of the rock above the surface level, at the depth the hull meshes at.</summary>
    public static float CountVisibleMass(VoxelGenerator generator, out int voxels)
    {
        var scratch = new float[AsteroidOres.MaxSlots];
        var all = new Counter(generator);
        all.Step(all.Width);
        voxels = all.Finish(scratch, out float mass);
        return mass;
    }

    /// <summary>
    /// Counts visible voxels and the Mass of each palette slot in them, a run of z-slices at a time.
    /// Each run is scheduled and completed inside one call, so Voxelica's own jobs never overlap it.
    /// </summary>
    sealed class Counter
    {
        const int FirstStepVoxels = 1 << 18; // a 64³ body (all asteroids) is counted in its first frame

        readonly VoxelGenerator generator;
        readonly int depth, width, slots;
        readonly float voxelSize, fullVoxelMass;
        readonly double[] slotSums = new double[AsteroidOres.MaxSlots];
        double visibleSum, voxels;
        int next, slicesPerStep;

        public int Width => width;
        public bool Done => next >= width;
        public int Frames { get; private set; }
        public float Milliseconds { get; private set; }

        public Counter(VoxelGenerator generator)
        {
            this.generator = generator;
            depth = AsteroidCutter.EditDepth(generator);
            width = generator.GetBlockWidth(depth);
            voxelSize = generator.GetVoxelSize(depth);
            float metres = voxelSize * generator.transform.lossyScale.x;
            fullVoxelMass = AsteroidOres.MassPerCubicMetre * metres * metres * metres;
            slots = Mathf.Clamp(generator.Data.Length - 1, 0, AsteroidOres.MaxSlots);
            slicesPerStep = Mathf.Clamp(FirstStepVoxels / Mathf.Max(1, width * width), 1, width);
        }

        /// <summary>Counts as many slices as fit in about budgetMs, judged from how long the last run took.</summary>
        public void StepWithin(float budgetMs)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            int ran = Step(slicesPerStep);
            float ms = (float)timer.Elapsed.TotalMilliseconds;
            Milliseconds += ms;
            Frames++;
            if (ran == slicesPerStep) // a full run, so its time says how many fit (at most double each frame)
                slicesPerStep = Mathf.Clamp(Mathf.FloorToInt(slicesPerStep * budgetMs / Mathf.Max(ms, 0.01f)), 1, Mathf.Min(width, slicesPerStep * 2));
        }

        /// <summary>Counts up to count more slices. Returns how many it counted.</summary>
        public int Step(int count)
        {
            count = Mathf.Min(count, width - next);
            if (count <= 0) return 0;

            // The trees are read fresh each run: a regeneration in between replaces them (and calls MarkForRecount).
            var results = new NativeArray<float>(count * Stride, Allocator.TempJob);
            NativeVoxelTree Tree(int slot) => slot < slots ? generator.Data[slot + 1] : default;
            var job = new CompositionCountJob
            {
                Results = results, ZStart = next, Width = width, Depth = (byte)depth, VoxelSize = voxelSize, RootSize = generator.RootSize, Slots = slots,
                Density = generator.Data[0],
                S0 = Tree(0), S1 = Tree(1), S2 = Tree(2), S3 = Tree(3), S4 = Tree(4), S5 = Tree(5),
                S6 = Tree(6), S7 = Tree(7), S8 = Tree(8), S9 = Tree(9), S10 = Tree(10), S11 = Tree(11),
            };
            job.Schedule(count, 1).Complete(); // done before Voxelica's own jobs can touch the trees

            for (int i = 0; i < count; i++)
            {
                int o = i * Stride;
                for (int s = 0; s < slots; s++) slotSums[s] += results[o + s];
                visibleSum += results[o + AsteroidOres.MaxSlots];
                voxels += results[o + AsteroidOres.MaxSlots + 1];
            }
            results.Dispose();
            next += count;
            return count;
        }

        /// <summary>Writes the Mass of each slot and the total. Returns the visible voxel count.</summary>
        public int Finish(float[] perSlot, out float total)
        {
            System.Array.Clear(perSlot, 0, perSlot.Length);
            double scale = fullVoxelMass / VisibleRange;
            for (int s = 0; s < slots; s++) perSlot[s] = (float)(slotSums[s] * scale);
            total = (float)(visibleSum * scale);
            return (int)voxels;
        }
    }

    /// <summary>One z-slice per job index, starting at ZStart: sums visible density, and visible density split by each slot's share.</summary>
    [BurstCompile]
    struct CompositionCountJob : IJobParallelFor
    {
        [NativeDisableParallelForRestriction] public NativeArray<float> Results;
        [NativeDisableParallelForRestriction] public NativeVoxelTree Density;
        [NativeDisableParallelForRestriction] public NativeVoxelTree S0, S1, S2, S3, S4, S5, S6, S7, S8, S9, S10, S11;
        public int ZStart, Width, Slots;
        public byte Depth;
        public float VoxelSize, RootSize;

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

        public void Execute(int index)
        {
            int zIndex = ZStart + index;
            int o = index * Stride;
            int iz = NativeVoxelTree.ConvertLocalToInner((zIndex + 0.5f) * VoxelSize, RootSize);
            float visibleSum = 0f, voxels = 0f;
            var sums = new FixedList64Bytes<float>();
            var share = new FixedList64Bytes<float>();
            for (int s = 0; s < AsteroidOres.MaxSlots; s++) { sums.Add(0f); share.Add(0f); }

            for (int x = 0; x < Width; x++)
            {
                int ix = NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * VoxelSize, RootSize);
                for (int y = 0; y < Width; y++)
                {
                    int iy = NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * VoxelSize, RootSize);
                    int d = Density._PeekVoxelId_InnerCoordinate(ix, iy, iz, Depth);
                    if (d <= SurfaceLevel) continue;
                    float visible = d - SurfaceLevel;
                    visibleSum += visible;
                    voxels += 1f;

                    // Shares, normalised so the slots split the voxel's Mass exactly.
                    float sum = 0f;
                    for (int s = 0; s < Slots; s++) { share[s] = Share(s, ix, iy, iz); sum += share[s]; }
                    if (sum <= 0f) { sums[0] += visible; continue; }
                    float k = visible / sum;
                    for (int s = 0; s < Slots; s++) sums[s] += share[s] * k;
                }
            }

            for (int s = 0; s < AsteroidOres.MaxSlots; s++) Results[o + s] = sums[s];
            Results[o + AsteroidOres.MaxSlots] = visibleSum;
            Results[o + AsteroidOres.MaxSlots + 1] = voxels;
        }
    }
}
