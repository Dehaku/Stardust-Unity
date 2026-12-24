using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Finer voxels where a tool touches a body, and only there. A moon's or planet's voxels are 1 to 50 m wide, so a drill's hole or a crater could not be
/// narrower than that. Before a tool digs it calls Prepare: the wide voxels its dig reaches are split into ones of 0.4 to 0.8 m, about an asteroid's own
/// (BodyResolution.HalvingsFor), whatever the size of the body. Asteroids stay as they are.
///
/// How it is stored: Voxelica's tree is an octree, so a voxel can simply have children, down to as many levels as it takes. The value at a fine voxel's
/// lower corner, where the hull draws it, is how deep it lies under the surface drawn through the wide voxel (ModularUniformVisualHull.WideVoxel), solid two
/// voxels down, so the ground doesn't move when it is split. Whatever is all rock or all empty stays one big leaf, so only the surface costs memory. The first child has the
/// wide voxel's own value and position, so the wide voxels next to a split one read the same as they did.
///
/// How it is drawn: the hull leaves split voxels out of its cells and draws them as patches (ModularUniformVisualHull.Patches), blocks of 16 fine voxels a
/// side with their own mesh and collider. A dig meshes the one or two patches it touches. Patches are added as surface appears in them (FindPatches).
/// ChunkSkirts hides the crack where fine meets wide.
///
/// Rules for tools:
/// - never edit a fine voxel at the wide depth: that wipes its children, and an additive edit then starts from a stale value. Ask DepthAt;
/// - Prepare queues the new voxels and returns false until they are in the tree. Dig only once it returns true: an edit queued before then is lost;
/// - a slice (AsteroidCutter.CutAway) never makes voxels fine, but keeps what is.
///
/// All of it is in the body's own grid, so a floating-origin shift or a moving, spinning body changes nothing.
/// </summary>
public static class LocalDetail
{
    /// <summary>Switches new fine voxels off (what is fine already stays fine).</summary>
    public static bool Enabled = true;
    /// <summary>The most patches one body may have before tools dig its wide voxels again. Each is a mesh of its own to draw.</summary>
    public static int MaxPatches = Application.platform == RuntimePlatform.WebGLPlayer ? 250 : 600;
    /// <summary>How far past a dig the voxels are split, in fine voxels: the hole's wall has to end among fine ones.</summary>
    const float Margin = 2.5f;

    /// <summary>What of a chunk is split.</summary>
    sealed class Map
    {
        public ModularUniformVisualHull Hull;
        public int Depth, Width, Levels;
        /// <summary>A bit for every wide voxel (x + y * Width + z * Width²) that is split. Null: none. The hull has the same array.</summary>
        public ulong[] Mask;
        /// <summary>Fine voxels are queued but not in the tree yet.</summary>
        public bool Pending;
        /// <summary>It stays split less far than it may be (see Upgrade).</summary>
        public bool Kept;
        /// <summary>The patches the hull has, by their place among the chunk's blocks of 16 fine voxels.</summary>
        public readonly HashSet<int> Patches = new HashSet<int>();

        public bool Fine(int x, int y, int z)
        {
            if (Mask == null || (uint)x >= (uint)Width || (uint)y >= (uint)Width || (uint)z >= (uint)Width) return false;
            int i = (z * Width + y) * Width + x;
            return (Mask[i >> 6] & (1UL << (i & 63))) != 0;
        }

        public void Set(int x, int y, int z)
        {
            if (Mask == null) { Mask = new ulong[(Width * Width * Width + 63) >> 6]; Share(); }
            int i = (z * Width + y) * Width + x;
            Mask[i >> 6] |= 1UL << (i & 63);
        }

        public void Share() { Hull.Covered = Mask; Hull.CoveredWidth = Width; Hull.CoveredLevels = Levels; }
    }

    static readonly ConditionalWeakTable<VoxelGenerator, Map> maps = new ConditionalWeakTable<VoxelGenerator, Map>();

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        ModularUniformVisualHull.CoveredAt = CoveredAt;
        ModularUniformVisualHull.FindPatches = FindPatches;
    }

    // ------------------------------------------------------------------ readouts

    /// <summary>Milliseconds the last voxels took to split on the main thread, how many wide ones they were, and the edits queued for them.</summary>
    public static float LastMs { get; private set; }
    public static int LastCells { get; private set; }
    public static int LastVoxels { get; private set; }
    /// <summary>The Mass the body's count changed by when its last voxels were split (see Refine).</summary>
    public static float LastMassChange { get; private set; }
    static readonly Unity.Profiling.ProfilerMarker RefineMarker = new Unity.Profiling.ProfilerMarker("Stardust.LocalDetail.Refine");
    static readonly Unity.Profiling.ProfilerMarker PatchesMarker = new Unity.Profiling.ProfilerMarker("Stardust.LocalDetail.FindPatches");

    // ------------------------------------------------------------------ asking

    /// <summary>How many times voxels this wide (metres) may be halved.</summary>
    public static int LevelsFor(float metres) => BodyResolution.HalvingsFor(metres);

    /// <summary>How many times finer (as halvings) this chunk's fine voxels are.</summary>
    public static int LevelsOf(VoxelGenerator g) => g != null && maps.TryGetValue(g, out Map map) ? map.Levels : LevelsFor(AsteroidPoly.VoxelSize(g));

    /// <summary>Whether the chunk has any fine voxels.</summary>
    public static bool Any(VoxelGenerator g) => g != null && maps.TryGetValue(g, out Map map) && map.Mask != null;

    /// <summary>Whether the voxel holding this point (the chunk's own space) is split into fine ones.</summary>
    public static bool FineAt(VoxelGenerator g, Vector3 local)
    {
        if (g == null || !maps.TryGetValue(g, out Map map) || map.Mask == null) return false;
        float s = map.Width / g.RootSize;
        return map.Fine(Mathf.FloorToInt(local.x * s), Mathf.FloorToInt(local.y * s), Mathf.FloorToInt(local.z * s));
    }

    /// <summary>Whether the chunk's wide voxel (x, y, z) is split into fine ones.</summary>
    public static bool FineVoxel(VoxelGenerator g, int x, int y, int z) => g != null && maps.TryGetValue(g, out Map map) && map.Fine(x, y, z);

    /// <summary>FineVoxel, or a neighbouring chunk's when the voxel is past this one's edge.</summary>
    static bool CoveredAt(VoxelGenerator g, int x, int y, int z)
    {
        if (g == null || !maps.TryGetValue(g, out Map map)) return false;
        int w = map.Width, dx = x < 0 ? -1 : x >= w ? 1 : 0, dy = y < 0 ? -1 : y >= w ? 1 : 0, dz = z < 0 ? -1 : z >= w ? 1 : 0;
        if (dx == 0 && dy == 0 && dz == 0) return map.Fine(x, y, z);
        return g.Neighbours != null && FineVoxel(g.Neighbours[13 + dx + dy * 3 + dz * 9], x - dx * w, y - dy * w, z - dz * w);
    }

    /// <summary>The depth to edit at, at this point of the chunk's own space.</summary>
    public static int DepthAt(VoxelGenerator g, Vector3 local) => AsteroidCutter.EditDepth(g) + (FineAt(g, local) ? LevelsOf(g) : 0);

    /// <summary>The density at an inner coordinate as the fine voxels there have it, or would have it if they were split.</summary>
    public static float FineDensity(VoxelGenerator g, int x, int y, int z, int wide, int levels) => FineVoxel(g, x / wide, y / wide, z / wide)
        ? g.Data[0]._PeekVoxelId_InnerCoordinate(x, y, z, 16) : ModularUniformVisualHull.Unsplit(g.Data[0], x, y, z, wide, 1 << levels);

    /// <summary>The voxel spacing, in metres, a dig on this body gets (its fine one).</summary>
    public static float DigSpacing(AsteroidBody body)
    {
        float spacing = BodyRefill.SpacingOf(body);
        return Enabled ? spacing / (1 << LevelsFor(spacing)) : spacing;
    }

    /// <summary>Patches of fine voxels on the body now.</summary>
    public static int CountCells(AsteroidBody body)
    {
        int count = 0;
        if (body != null)
            foreach (VoxelGenerator g in body.Chunks) if (g != null && maps.TryGetValue(g, out Map map)) count += map.Patches.Count;
        return count;
    }

    // ------------------------------------------------------------------ splitting voxels

    static readonly List<Vector3Int> wanted = new List<Vector3Int>();
    static readonly Dictionary<VoxelGenerator, List<Vector3Int>> work = new Dictionary<VoxelGenerator, List<Vector3Int>>();

    /// <summary>
    /// Splits the wide voxels a sphere (world space) reaches. True when a tool may dig there now: they are split and in the tree, or this body can't
    /// or needn't have finer ones (its voxels are small, or it has as many patches as it may). False: ask again next step, and don't dig yet.
    /// </summary>
    public static bool Prepare(AsteroidBody body, Vector3 world, float radius) => Prepare(body, world, radius, out _);

    /// <summary>Prepare, and whether any voxel the sphere reaches is split.</summary>
    public static bool Prepare(AsteroidBody body, Vector3 world, float radius, out bool fine)
    {
        fine = false;
        if (body == null || !BodyRefill.GridOf(body, out BodyGrid grid)) return true;
        float scale = Mathf.Abs(body.transform.lossyScale.x);
        int levels = LevelsFor(grid.Voxel * scale);
        if (levels == 0 || body.Generator.SubdivisionPower != 2 || MapOf(body.Generator, levels) == null) return true;

        if (maps.TryGetValue(body.Generator, out Map known) && known.Kept) levels = known.Levels;

        // Wide voxels are split a block at a time, so that a patch (16 fine voxels) is all split or all not.
        int block = 1 << Mathf.Max(0, 4 - levels), across = grid.Total / block;
        float size = block * grid.Voxel;
        Vector3 centre = body.transform.InverseTransformPoint(world) + Vector3.one * grid.Half; // from the grid's corner
        float r = radius / Mathf.Max(1e-6f, scale) + Margin * grid.Voxel / (1 << levels);
        Vector3Int lo = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((centre - Vector3.one * r) / size));
        Vector3Int hi = Vector3Int.Min(Vector3Int.one * (across - 1), Vector3Int.FloorToInt((centre + Vector3.one * r) / size));

        wanted.Clear();
        bool old = false;
        for (int z = lo.z; z <= hi.z; z++)
        for (int y = lo.y; y <= hi.y; y++)
        for (int x = lo.x; x <= hi.x; x++)
        {
            Vector3 near = Vector3.Max(new Vector3(x, y, z) * size, Vector3.Min(centre, new Vector3(x + 1, y + 1, z + 1) * size));
            if ((near - centre).sqrMagnitude > r * r) continue;
            var from = new Vector3Int(x, y, z) * block;
            var hash = new Vector3Int(from.x / grid.Width, from.y / grid.Width, from.z / grid.Width);
            VoxelGenerator g = body.ChunkAt(hash);
            if (g == null) continue;
            Map map = MapOf(g, levels);
            if (map == null) return true;
            if (map.Pending)
            {
                if (g.VoxelTreeDirty || g.IsUpdatingVoxelTree) return false;
                map.Pending = false;
            }
            from -= hash * grid.Width;
            if (AllFine(map, from, block)) { fine = true; old |= map.Levels < levels; continue; }
            if (!BodyRaycast.Readable(g)) return false;
            if (IsEmpty(g, map, from, block)) continue; // nothing to dig, now or later
            old |= map.Mask != null && map.Levels < levels;
            wanted.Add(new Vector3Int(x, y, z));
        }
        if (!Enabled || (wanted.Count == 0 && !old)) return true;

        // The new voxels are worked out from the ones there now, so nothing may be waiting to change them.
        foreach (VoxelGenerator g in body.Chunks)
            if (g != null && (!BodyRaycast.Readable(g) || g.VoxelTreeDirty || g.Locked || AsteroidBody.WorldPending(g))) return false;
        if (old) { Upgrade(body, grid, levels); return false; }
        if (CountCells(body) >= MaxPatches) return true;
        Refine(body, grid, levels, block);
        fine = true;
        return false;
    }

    static bool AllFine(Map map, Vector3Int from, int block)
    {
        if (map.Mask == null) return false;
        for (int z = 0; z < block; z++)
        for (int y = 0; y < block; y++)
        for (int x = 0; x < block; x++)
            if (!map.Fine(from.x + x, from.y + y, from.z + z)) return false;
        return true;
    }

    static Map MapOf(VoxelGenerator g, int levels)
    {
        if (maps.TryGetValue(g, out Map map)) return map.Hull != null ? map : null;
        var hull = g.GetComponentInChildren<ModularUniformVisualHull>();
        if (hull == null) return null;
        int depth = AsteroidCutter.EditDepth(g), width = g.GetBlockWidth(depth);
        if (hull.Cell_Subdivision * hull.width != width || width << levels < ModularUniformVisualHull.PatchWidth) return null;
        map = new Map { Hull = hull, Depth = depth, Width = width, Levels = levels };
        maps.Add(g, map);
        return map;
    }

    /// <summary>The tree's node over a point (inner coordinates) at this depth, or the bigger leaf over it.</summary>
    public static NativeVoxelNode NodeAt(in NativeVoxelTree tree, int x, int y, int z, int depth)
    {
        NativeVoxelNode.PointerToNode(tree._ROOT, out NativeVoxelNode node);
        for (int i = 0; i < depth && node.HasChildren(); i++)
        {
            int shift = 15 - i;
            node = node.GetChildFast(((x >> shift) & 1) | (((y >> shift) & 1) << 1) | (((z >> shift) & 1) << 2));
        }
        return node;
    }

    /// <summary>Whether a block of wide voxels holds no rock at all, nor do the voxels past it that its cubes reach to.</summary>
    static bool IsEmpty(VoxelGenerator g, Map map, Vector3Int from, int block)
    {
        int size = NativeVoxelTree.INNERWIDTH / map.Width;
        for (int z = 0; z <= block; z++)
        for (int y = 0; y <= block; y++)
        for (int x = 0; x <= block; x++)
            if (g.Data[0]._PeekVoxelId_InnerCoordinate((from.x + x) * size, (from.y + y) * size, (from.z + z) * size, 16) > 0) return false;
        return true;
    }

    /// <summary>
    /// Splits the voxels of the blocks in Wanted; one that is split already is left as it is (it may have been dug).
    ///
    /// The drawn surface stays where it is, but a wide voxel counts as evenly solid across its whole width and the fine ones follow the surface drawn
    /// through it, so the body's count changes a little. That goes into the body's ledger at once, so it is never taken for rock a tool dug out.
    /// </summary>
    static void Refine(AsteroidBody body, in BodyGrid grid, int levels, int block)
    {
        using var marker = RefineMarker.Auto();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        work.Clear();
        foreach (Vector3Int b in wanted)
        {
            Vector3Int from = b * block;
            var hash = new Vector3Int(from.x / grid.Width, from.y / grid.Width, from.z / grid.Width);
            VoxelGenerator g = body.ChunkAt(hash);
            Map map = MapOf(g, levels);
            from -= hash * grid.Width;
            if (!work.TryGetValue(g, out List<Vector3Int> list)) work[g] = list = new List<Vector3Int>();
            for (int z = 0; z < block; z++)
            for (int y = 0; y < block; y++)
            for (int x = 0; x < block; x++)
            {
                Vector3Int v = from + new Vector3Int(x, y, z);
                if (map.Fine(v.x, v.y, v.z)) continue;
                map.Set(v.x, v.y, v.z);
                list.Add(v);
            }
        }
        double change = Split(work, grid.Depth, grid.Depth + levels);

        // The cells the voxels were in, and those beside them (their skirts follow the hole), are meshed again.
        foreach (Vector3Int b in wanted) Stale(body, grid, b * block, block);
        Finish(body, grid, block, change, clock);
    }

    /// <summary>
    /// Brings a body whose voxels are split less far than they may be now up to date: a save from the first version of this, which halved twice at most, and
    /// split a stretch of 32 voxels round every dig. What nobody dug there becomes wide voxels again; only what was dug is split the rest of the way. A
    /// body with more of that than it may have patches stays as it is, and tools go on digging it in the voxels it has.
    /// </summary>
    static void Upgrade(AsteroidBody body, in BodyGrid grid, int levels)
    {
        using var marker = RefineMarker.Auto();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double change = 0;
        int block = 1 << Mathf.Max(0, 4 - levels), dugBlocks = 0;
        var jobs = new List<(VoxelGenerator chunk, Map map, HashSet<Vector3Int> dug, NativeList<NativeVoxelModificationData_Inner> plain, double change)>();
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !maps.TryGetValue(g, out Map map) || map.Levels >= levels) continue;
            var dug = new HashSet<Vector3Int>();
            var plain = new NativeList<NativeVoxelModificationData_Inner>(1024, Allocator.TempJob);
            double back = 0;
            if (map.Mask != null)
            {
                var mask = new NativeArray<ulong>(map.Mask, Allocator.TempJob);
                var found = new NativeList<Vector3Int>(256, Allocator.TempJob);
                new FindDugJob { Tree = g.Data[0], Mask = mask, Dug = found, Width = map.Width, Across = 1 << map.Levels }.Run();
                for (int k = 0; k < found.Length; k++) dug.Add(found[k] / block);
                using var delta = new NativeReference<double>(Allocator.TempJob);
                var keep = new NativeHashSet<Vector3Int>(dug.Count + 1, Allocator.TempJob);
                foreach (Vector3Int d in dug) keep.Add(d);
                new JoinVoxelsJob { Tree = g.Data[0], Mask = mask, Keep = keep, Result = plain, Change = delta, Width = map.Width, Across = 1 << map.Levels, Block = block, Depth = (byte)map.Depth }.Run();
                back = delta.Value;
                keep.Dispose(); mask.Dispose(); found.Dispose();
            }
            dugBlocks += dug.Count;
            jobs.Add((g, map, dug, plain, back));
        }

        // A dug voxel takes about as many patches as a level sheet through it, and half again.
        int sheet = 1 << Mathf.Max(0, 2 * (levels - 4));
        if (dugBlocks * sheet * 3 / 2 > MaxPatches * 2)
        {
            int kept = levels;
            foreach (var job in jobs) { kept = Mathf.Min(kept, job.map.Levels); job.plain.Dispose(); }
            foreach (VoxelGenerator g in body.Chunks) if (g != null && maps.TryGetValue(g, out Map map)) { map.Kept = true; if (map.Mask == null) map.Levels = kept; }
            return;
        }

        wanted.Clear();
        foreach (var (g, map, dug, plain, back) in jobs)
        {
            change += back;
            int per = 1 << map.Levels;
            var fine = new List<Vector3Int>();
            var wide = new List<Vector3Int>();
            foreach (Vector3Int d in dug)
                for (int k = 0; k < block * block * block; k++)
                {
                    Vector3Int v = d * block + new Vector3Int(k % block, k / block % block, k / block / block);
                    if (map.Fine(v.x, v.y, v.z)) for (int c = 0; c < per * per * per; c++) fine.Add(v * per + new Vector3Int(c % per, c / per % per, c / per / per));
                    else wide.Add(v);
                }
            if (map.Mask != null)
                for (int i = 0; i < map.Width * map.Width * map.Width; i++)
                    if ((map.Mask[i >> 6] & (1UL << (i & 63))) != 0) wanted.Add(new Vector3Int(i % map.Width, i / map.Width % map.Width, i / map.Width / map.Width) + g.ChunkHash * grid.Width);
            work.Clear(); work[g] = fine;
            change += Split(work, grid.Depth + map.Levels, grid.Depth + levels);
            work.Clear(); work[g] = wide;
            change += Split(work, grid.Depth, grid.Depth + levels);
            if (plain.Length > 0) { g._SetVoxels_Inner(plain.AsArray(), 0); map.Pending = true; }
            plain.Dispose();

            map.Levels = levels;
            map.Patches.Clear();
            map.Hull.ResetPatches();
            if (map.Mask == null) continue;
            System.Array.Clear(map.Mask, 0, map.Mask.Length);
            foreach (Vector3Int d in dug)
                for (int k = 0; k < block * block * block; k++) { Vector3Int v = d * block + new Vector3Int(k % block, k / block % block, k / block / block); map.Set(v.x, v.y, v.z); wanted.Add(v + g.ChunkHash * grid.Width); }
            map.Share();
        }
        foreach (Vector3Int v in wanted) Stale(body, grid, v, 1);
        Finish(body, grid, 1, change, clock);
    }

    /// <summary>
    /// The split voxels of a first-version save that were dug since. It filled them with the blend of the wide corners, stretched round the surface level by
    /// one number a split; where no one number gives all a voxel's values, something took rock out.
    /// </summary>
    [BurstCompile]
    struct FindDugJob : IJob
    {
        [NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<ulong> Mask;
        public NativeList<Vector3Int> Dug;
        public int Width, Across;

        public void Execute()
        {
            int step = NativeVoxelTree.INNERWIDTH / Width, part = step / Across;
            const float surface = AsteroidBody.SurfaceLevel;
            for (int i = 0; i < Width * Width * Width; i++)
            {
                if ((Mask[i >> 6] & (1UL << (i & 63))) == 0) continue;
                var voxel = new Vector3Int(i % Width, i / Width % Width, i / Width / Width);
                Vector3Int v = voxel * step;
                float c000 = At(v.x, v.y, v.z), c100 = At(v.x + step, v.y, v.z), c010 = At(v.x, v.y + step, v.z), c110 = At(v.x + step, v.y + step, v.z);
                float c001 = At(v.x, v.y, v.z + step), c101 = At(v.x + step, v.y, v.z + step), c011 = At(v.x, v.y + step, v.z + step), c111 = At(v.x + step, v.y + step, v.z + step);
                float least = 0.65f, most = 4.1f;
                for (int n = 1; n < Across * Across * Across; n++)
                {
                    int x = n % Across, y = n / Across % Across, z = n / Across / Across;
                    float fx = x / (float)Across, fy = y / (float)Across, fz = z / (float)Across;
                    float off = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(c000, c100, fx), Mathf.Lerp(c010, c110, fx), fy), Mathf.Lerp(Mathf.Lerp(c001, c101, fx), Mathf.Lerp(c011, c111, fx), fy), fz) - surface;
                    float value = At(v.x + x * part, v.y + y * part, v.z + z * part), is1 = value - surface;
                    if (Mathf.Abs(off) < 1f) { if (Mathf.Abs(is1) > 5f) most = 0f; continue; }
                    float a = (is1 - 1f) / off, b = (is1 + 1f) / off;
                    least = Mathf.Max(least, Mathf.Min(a, b));
                    if (value > 0f && value < 255f) most = Mathf.Min(most, Mathf.Max(a, b)); // at either end the stretch may have been more
                    else if (value > 0f != off > 0f) most = 0f;
                }
                if (least > most) Dug.Add(voxel);
            }
        }

        float At(int x, int y, int z) => Tree._PeekVoxelId_InnerCoordinate(x, y, z, 16);
    }

    /// <summary>Makes every split voxel wide again but those in the blocks to keep. Its first fine voxel has the wide one's own value.</summary>
    [BurstCompile]
    struct JoinVoxelsJob : IJob
    {
        [NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<ulong> Mask;
        [ReadOnly] public NativeHashSet<Vector3Int> Keep;
        public NativeList<NativeVoxelModificationData_Inner> Result;
        public NativeReference<double> Change;
        public int Width, Across, Block;
        public byte Depth;

        public void Execute()
        {
            int step = NativeVoxelTree.INNERWIDTH / Width, part = step / Across, all = Across * Across * Across;
            double change = 0;
            for (int i = 0; i < Width * Width * Width; i++)
            {
                if ((Mask[i >> 6] & (1UL << (i & 63))) == 0) continue;
                var voxel = new Vector3Int(i % Width, i / Width % Width, i / Width / Width);
                if (Keep.Contains(voxel / Block)) continue;
                Vector3Int v = voxel * step;
                float sum = 0f;
                for (int n = 0; n < all; n++) sum += Mathf.Max(0f, Tree._PeekVoxelId_InnerCoordinate(v.x + n % Across * part, v.y + n / Across % Across * part, v.z + n / Across / Across * part, 16) - AsteroidBody.SurfaceLevel);
                int own = Tree._PeekVoxelId_InnerCoordinate(v.x, v.y, v.z, 16);
                change += Mathf.Max(0f, own - AsteroidBody.SurfaceLevel) - sum / all;
                Result.Add(new NativeVoxelModificationData_Inner { X = v.x + step / 2, Y = v.y + step / 2, Z = v.z + step / 2, Depth = Depth, ID = own });
            }
            Change.Value = change;
        }
    }

    /// <summary>Marks the hull cells of a block of wide voxels (body-wide), and of those round it, to be meshed again.</summary>
    static void Stale(AsteroidBody body, in BodyGrid grid, Vector3Int from, int block)
    {
        int total = grid.Total;
        Vector3Int lo = Vector3Int.Max(Vector3Int.zero, from - Vector3Int.one), hi = Vector3Int.Min(Vector3Int.one * (total - 1), from + Vector3Int.one * block);
        int cell = Mathf.Max(1, body.Generator.GetComponentInChildren<ModularUniformVisualHull>().width);
        for (int z = lo.z / cell; z <= hi.z / cell; z++)
        for (int y = lo.y / cell; y <= hi.y / cell; y++)
        for (int x = lo.x / cell; x <= hi.x / cell; x++)
        {
            int cells = grid.Width / cell;
            VoxelGenerator g = body.ChunkAt(new Vector3Int(x / cells, y / cells, z / cells));
            Map map = g != null ? MapOf(g, LevelsOf(g)) : null;
            map?.Hull.StaleCells.Add((z % cells * cells + y % cells) * cells + x % cells);
        }
    }

    /// <summary>Has what is in Wanted (blocks of this many wide voxels) drawn again, and puts the change of the count in the ledger.</summary>
    static void Finish(AsteroidBody body, in BodyGrid grid, int block, double change, System.Diagnostics.Stopwatch clock)
    {
        // One region for each chunk round all that changed.
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (Vector3Int b in wanted) { Vector3 at = (Vector3)(b * block) * grid.Voxel; min = Vector3.Min(min, at); max = Vector3.Max(max, at + Vector3.one * (block * grid.Voxel)); }
        if (wanted.Count > 0) Dirty(body, grid, min - Vector3.one * (0.5f * grid.Voxel), max + Vector3.one * (0.5f * grid.Voxel));

        float metres = grid.Voxel * Mathf.Abs(body.transform.lossyScale.x);
        LastMassChange = (float)(change / AsteroidBody.VisibleRange * AsteroidOres.MassPerCubicMetre * metres * metres * metres);
        body.AdjustForDetail(LastMassChange);
        LastCells = wanted.Count;
        LastMs = (float)clock.Elapsed.TotalMilliseconds;
        HitchLog.Tag("local detail");
    }

    /// <summary>Splits the listed voxels (of depth From) down to depth To, blending between voxels of depth From. Returns the change of the count, in whole wide voxels' units.</summary>
    static double Split(Dictionary<VoxelGenerator, List<Vector3Int>> lists, int from, int to)
    {
        // Every chunk is read before any is queued: they read each other's edges.
        var jobs = new List<(VoxelGenerator chunk, NativeArray<Vector3Int> voxels, NativeList<NativeVoxelModificationData_Inner> result, NativeReference<double> change)>();
        JobHandle all = default;
        double total = 0;
        LastVoxels = 0;
        foreach (var pair in lists)
        {
            if (pair.Value.Count == 0) continue;
            var voxels = new NativeArray<Vector3Int>(pair.Value.Count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < voxels.Length; i++) voxels[i] = pair.Value[i];
            var result = new NativeList<NativeVoxelModificationData_Inner>(4096, Allocator.TempJob);
            var delta = new NativeReference<double>(Allocator.TempJob);
            maps.TryGetValue(pair.Key, out Map map);
            all = JobHandle.CombineDependencies(all, new SplitVoxelsJob
            {
                Tree = pair.Key.Data[0], Voxels = voxels, Result = result, Change = delta, Across = 1 << (to - from), Depth = (byte)from, Step = NativeVoxelTree.INNERWIDTH >> from,
                Whole = 1.0 / (1L << (3 * (from - map.Depth))),
            }.Schedule());
            jobs.Add((pair.Key, voxels, result, delta));
        }
        JobHandle.ScheduleBatchedJobs();
        all.Complete();
        foreach (var (chunk, voxels, result, delta) in jobs)
        {
            if (result.Length > 0)
            {
                chunk._SetVoxels_Inner(result.AsArray(), 0);
                maps.TryGetValue(chunk, out Map map);
                map.Pending = true;
            }
            LastVoxels += result.Length;
            total += delta.Value;
            voxels.Dispose(); result.Dispose(); delta.Dispose();
        }
        return total;
    }

    /// <summary>Marks the patches and cells a box (from the body grid's corner, unscaled) reaches for one rebuild, in every chunk it touches.</summary>
    static void Dirty(AsteroidBody body, in BodyGrid grid, Vector3 min, Vector3 max)
    {
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !g.IsInitialized) continue;
            Vector3 corner = (Vector3)g.ChunkHash * grid.Root;
            Vector3 lo = Vector3.Max(min - corner, Vector3.zero), hi = Vector3.Min(max - corner, Vector3.one * (grid.Root * 0.9999f));
            if (lo.x >= hi.x || lo.y >= hi.y || lo.z >= hi.z) continue;
            g.SupressPostProcess = true; // Voxelica's second pass over every changed cell comes out the same (VOXELICA.md)
            g.SetRegionsDirty((lo + hi) * 0.5f, (hi - lo) * 0.5f, (hi - lo) * 0.5f, 0, true);
        }
    }

    [BurstCompile]
    struct SplitVoxelsJob : IJob
    {
        [NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<Vector3Int> Voxels;
        public NativeList<NativeVoxelModificationData_Inner> Result;
        /// <summary>By how much the visible density of the voxels changed, in whole wide voxels' density units (one listed voxel is Whole of one).</summary>
        public NativeReference<double> Change;
        public int Across, Step;
        public byte Depth;
        public double Whole;

        struct Block { public int X, Y, Z, Size; public byte Depth; }

        public void Execute()
        {
            int fine = Step / Across;
            double sum = 0, before = 0, share = 1.0 / ((double)Across * Across * Across);
            var stack = new NativeList<Block>(64, Allocator.Temp);
            for (int i = 0; i < Voxels.Length; i++)
            {
                Vector3Int v = Voxels[i] * Step;
                float c000 = At(v.x, v.y, v.z), c100 = At(v.x + Step, v.y, v.z), c010 = At(v.x, v.y + Step, v.z), c110 = At(v.x + Step, v.y + Step, v.z);
                float c001 = At(v.x, v.y, v.z + Step), c101 = At(v.x + Step, v.y, v.z + Step), c011 = At(v.x, v.y + Step, v.z + Step), c111 = At(v.x + Step, v.y + Step, v.z + Step);
                if (c000 == c100 && c000 == c010 && c000 == c110 && c000 == c001 && c000 == c101 && c000 == c011 && c000 == c111) continue;
                before += Mathf.Max(0f, c000 - AsteroidBody.SurfaceLevel);
                var wide = new ModularUniformVisualHull.WideVoxel(Tree, v.x, v.y, v.z, Step, 7);
                stack.Add(new Block { Size = Across, Depth = Depth });
                while (stack.Length > 0)
                {
                    Block b = stack[stack.Length - 1];
                    stack.RemoveAt(stack.Length - 1);
                    // All alike when the surface is further from the block's middle than its corners are, and a voxel or two more.
                    float half0 = (b.Size - 1) * 0.5f;
                    Vector3 middle = new Vector3(b.X + half0, b.Y + half0, b.Z + half0) / Across;
                    int faces = (b.X == 0 ? 1 : 0) | (b.Y == 0 ? 2 : 0) | (b.Z == 0 ? 4 : 0);
                    float value = wide.Value(middle, Across, b.Size == 1 ? faces : 0);
                    bool alike = b.Size == 1 || Mathf.Abs(wide.Depth(middle, faces)) * Across - half0 * 1.7321f >= ModularUniformVisualHull.WideVoxel.Band;
                    // The very first fine voxel is what the wide voxels beside it read, so it keeps the voxel's own value.
                    bool first = b.X == 0 && b.Y == 0 && b.Z == 0;
                    if (b.Size > 1 && (!alike || (first && value != c000)))
                    {
                        int h = b.Size / 2;
                        for (int c = 0; c < 8; c++)
                            stack.Add(new Block { X = b.X + (c & 1) * h, Y = b.Y + ((c >> 1) & 1) * h, Z = b.Z + (c >> 2) * h, Size = h, Depth = (byte)(b.Depth + 1) });
                        continue;
                    }
                    float id = first ? c000 : value;
                    int half = b.Size * fine / 2;
                    Result.Add(new NativeVoxelModificationData_Inner { X = v.x + b.X * fine + half, Y = v.y + b.Y * fine + half, Z = v.z + b.Z * fine + half, Depth = b.Depth, ID = (int)id });
                    sum += Mathf.Max(0f, id - AsteroidBody.SurfaceLevel) * ((double)b.Size * b.Size * b.Size) * share;
                }
            }
            Change.Value = (sum - before) * Whole;
        }

        float At(int x, int y, int z) => Tree._PeekVoxelId_InnerCoordinate(x, y, z, 16);
    }

    // ------------------------------------------------------------------ patches

    /// <summary>Gives the hull a patch for every block of 16 fine voxels in a region (the chunk's own space) that has surface in it and none yet.</summary>
    static void FindPatches(ModularUniformVisualHull hull, Vector3 min, Vector3 max)
    {
        VoxelGenerator g = hull.engine;
        if (g == null || !maps.TryGetValue(g, out Map map) || map.Mask == null || g.Data == null) return;
        using var marker = PatchesMarker.Auto();
        float voxel = g.RootSize / map.Width, fine = voxel / (1 << map.Levels), size = fine * ModularUniformVisualHull.PatchWidth;
        int across = (map.Width << map.Levels) / ModularUniformVisualHull.PatchWidth, per = Mathf.Max(1, (1 << map.Levels) / ModularUniformVisualHull.PatchWidth);
        // A patch also draws the cubes between its last voxels and the next patch's first.
        Vector3Int lo = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((min - Vector3.one * fine) / size)), hi = Vector3Int.Min(Vector3Int.one * (across - 1), Vector3Int.FloorToInt((max + Vector3.one * fine) / size));
        Vector3Int from = Vector3Int.FloorToInt((Vector3)lo * size / voxel + Vector3.one * 0.01f), to = Vector3Int.Min(Vector3Int.one * (map.Width - 1), Vector3Int.FloorToInt((Vector3)(hi + Vector3Int.one) * size / voxel - Vector3.one * 0.01f));
        var ask = new NativeList<Vector3Int>(64, Allocator.TempJob);
        var asked = new HashSet<int>();
        for (int z = from.z; z <= to.z; z++)
        for (int y = from.y; y <= to.y; y++)
        for (int x = from.x; x <= to.x; x++)
        {
            if (!map.Fine(x, y, z)) continue;
            Vector3Int b = new Vector3Int(x << map.Levels, y << map.Levels, z << map.Levels) / ModularUniformVisualHull.PatchWidth;
            for (int k = 0; k < per * per * per; k++)
            {
                Vector3Int p = b + new Vector3Int(k % per, k / per % per, k / per / per);
                if (p.x < lo.x || p.y < lo.y || p.z < lo.z || p.x > hi.x || p.y > hi.y || p.z > hi.z) continue;
                int key = (p.z * across + p.y) * across + p.x;
                if (map.Patches.Contains(key) || !asked.Add(key)) continue;
                ask.Add(p);
            }
        }
        if (ask.Length > 0)
        {
            int inner = NativeVoxelTree.INNERWIDTH / across;
            var mask = new NativeArray<ulong>(map.Mask, Allocator.TempJob);
            var show = new NativeArray<byte>(ask.Length, Allocator.TempJob);
            new ShowsSurfaceJob
            {
                Tree = g.Data[0], Mask = mask, Blocks = ask.AsArray(), Shows = show, Inner = inner, Step = inner / ModularUniformVisualHull.PatchWidth, Width = map.Width,
                Wide = NativeVoxelTree.INNERWIDTH / map.Width, Across = 1 << map.Levels,
            }.Schedule(ask.Length, 4).Complete();
            for (int i = 0; i < ask.Length; i++)
            {
                if (show[i] == 0) continue;
                map.Patches.Add((ask[i].z * across + ask[i].y) * across + ask[i].x);
                hull.AddPatch(ask[i] * inner, inner);
            }
            mask.Dispose(); show.Dispose();
        }
        ask.Dispose();
    }

    /// <summary>Whether any cube of a block has rock at some corners and none at others.</summary>
    [BurstCompile]
    struct ShowsSurfaceJob : IJobParallelFor
    {
        [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<ulong> Mask;
        [ReadOnly] public NativeArray<Vector3Int> Blocks;
        public NativeArray<byte> Shows;
        public int Inner, Step, Width, Wide, Across;

        public void Execute(int index)
        {
            Vector3Int from = Blocks[index] * Inner;
            bool rock = false, none = false;
            for (int z = 0; z <= Inner; z += Step)
            for (int y = 0; y <= Inner; y += Step)
            for (int x = 0; x <= Inner; x += Step)
            {
                int px = from.x + x, py = from.y + y, pz = from.z + z, vx = px / Wide, vy = py / Wide, vz = pz / Wide;
                bool outside = vx >= Width || vy >= Width || vz >= Width;
                int i = (vz * Width + vy) * Width + vx;
                bool split = !outside && (Mask[i >> 6] & (1UL << (i & 63))) != 0;
                // Past the chunk's edge either may be how the neighbour has it.
                if (split || outside) Note(Tree._PeekVoxelId_InnerCoordinate(px, py, pz, 16), ref rock, ref none);
                if (!split) Note(ModularUniformVisualHull.Unsplit(Tree, px, py, pz, Wide, Across), ref rock, ref none);
                if (rock && none) { Shows[index] = 1; return; }
            }
        }

        static void Note(float density, ref bool rock, ref bool none) { if (density > ModularUniformVisualHull.PatchSurface) rock = true; else none = true; }
    }

    // ------------------------------------------------------------------ copies and saves

    /// <summary>Gives a copy of a chunk (a split's other half) the same fine voxels. Call before its voxels are filled in.</summary>
    public static void Copy(VoxelGenerator from, VoxelGenerator to)
    {
        if (from == null || to == null || !maps.TryGetValue(from, out Map map) || map.Mask == null) return;
        SetState(to, map.Levels, (ulong[])map.Mask.Clone());
    }

    /// <summary>What a save keeps of a chunk's fine voxels besides their values: how many halvings, and the bit of every split voxel. False: it has none.</summary>
    public static bool TryGetState(VoxelGenerator g, out int levels, out ulong[] mask)
    {
        levels = 0; mask = null;
        if (g == null || !maps.TryGetValue(g, out Map map) || map.Mask == null || map.Hull == null) return false;
        levels = map.Levels;
        mask = map.Mask;
        return true;
    }

    /// <summary>Puts a save's fine voxels back (their values are the caller's to queue). False when they don't fit this chunk; nothing is changed then.</summary>
    public static bool SetState(VoxelGenerator g, int levels, ulong[] mask)
    {
        maps.Remove(g);
        Map map = MapOf(g, levels);
        if (map == null || mask.Length != (map.Width * map.Width * map.Width + 63) >> 6) { maps.Remove(g); return false; }
        map.Mask = mask;
        map.Hull.ResetPatches();
        map.Share();
        return true;
    }
}
