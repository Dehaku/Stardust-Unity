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
/// Finer voxels where a tool touches a body, and only there. A moon's or planet's voxels are 2 to 25 m wide, so a drill's hole or a crater could not be
/// narrower than that. Before a tool digs it calls Prepare: the hull cells (8 voxels a side, normally) its dig reaches get voxels up to four times
/// finer, never finer than an asteroid's own half metre, so asteroids stay as they are.
///
/// How it is stored: Voxelica's tree is an octree, so a voxel can simply have children. A fine cell's voxels, and those one voxel round it (the
/// "shell": the mesher and the interpolation look one voxel past a cell), are split. The value at a fine voxel's lower corner, where the hull draws
/// it, is the blend of the coarse values round it, so the surface does not move and nothing pops when a cell turns fine. A split voxel's first
/// child has the coarse voxel's own value and position, so a coarse cell next to a fine one reads the same as it did. The hull meshes a cell at the
/// width in ModularUniformVisualHull.CellDetail; ChunkSkirts hides the hairline between cells of different widths.
///
/// Rules for tools:
/// - never edit a fine voxel at the coarse depth: that wipes its children, and an additive edit then starts from a stale value. Ask DepthAt;
/// - Prepare queues the new voxels and returns false until they are in the tree. Dig only once it returns true: an edit queued before then is lost;
/// - a slice (AsteroidCutter.CutAway) never makes voxels fine, but keeps what is.
///
/// All of it is in the body's own grid, so a floating-origin shift or a moving, spinning body changes nothing.
/// </summary>
public static class LocalDetail
{
    /// <summary>Switches new fine cells off (what is fine already stays fine).</summary>
    public static bool Enabled = true;
    /// <summary>
    /// The most fine cells of 8 voxels a side one body may have, and as much surface of bigger cells (12 or 6 of 16 voxels): a cell can cost as much as
    /// a whole coarse chunk to mesh, and one of 16 voxels takes about 4 MB.
    /// </summary>
    public static int MaxCells = Application.platform == RuntimePlatform.WebGLPlayer ? 24 : 48;
    static int CellsAllowed(int cellWidth) => Mathf.Max(4, MaxCells * 64 / (cellWidth * cellWidth));

    /// <summary>What a chunk's fine cells are.</summary>
    sealed class Map
    {
        public ModularUniformVisualHull Hull;
        public int Depth, Width, Cells, CellWidth, Levels;
        /// <summary>A bit for every voxel (coarse, x + y * Width + z * Width²) that is split: the fine cells' and their shells'. Null: none.</summary>
        public ulong[] Mask;
        /// <summary>Fine voxels are queued but not in the tree yet.</summary>
        public bool Pending;

        public bool Fine(int x, int y, int z)
        {
            if (Mask == null || (uint)x >= (uint)Width || (uint)y >= (uint)Width || (uint)z >= (uint)Width) return false;
            int i = (z * Width + y) * Width + x;
            return (Mask[i >> 6] & (1UL << (i & 63))) != 0;
        }

        public void Set(int x, int y, int z)
        {
            Mask ??= new ulong[(Width * Width * Width + 63) >> 6];
            int i = (z * Width + y) * Width + x;
            Mask[i >> 6] |= 1UL << (i & 63);
        }
    }

    static readonly ConditionalWeakTable<VoxelGenerator, Map> maps = new ConditionalWeakTable<VoxelGenerator, Map>();

    // ------------------------------------------------------------------ readouts

    /// <summary>Milliseconds the last cells took to make on the main thread, how many they were, and the voxels queued for them.</summary>
    public static float LastMs { get; private set; }
    public static int LastCells { get; private set; }
    public static int LastVoxels { get; private set; }
    /// <summary>The Mass the body's count changed by when its last cells turned fine (see Refine).</summary>
    public static float LastMassChange { get; private set; }
    static readonly Unity.Profiling.ProfilerMarker RefineMarker = new Unity.Profiling.ProfilerMarker("Stardust.LocalDetail.Refine");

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

    /// <summary>Whether the chunk's coarse voxel (x, y, z) is split into fine ones.</summary>
    public static bool FineVoxel(VoxelGenerator g, int x, int y, int z) => g != null && maps.TryGetValue(g, out Map map) && map.Fine(x, y, z);

    /// <summary>How many times finer (as halvings) this hull cell of the chunk is meshed.</summary>
    public static int DetailOfCell(VoxelGenerator g, int cell) => g != null && maps.TryGetValue(g, out Map map) && map.Hull != null ? map.Hull.DetailOf(cell) : 0;

    /// <summary>The depth to edit at, at this point of the chunk's own space.</summary>
    public static int DepthAt(VoxelGenerator g, Vector3 local) => AsteroidCutter.EditDepth(g) + (FineAt(g, local) ? LevelsOf(g) : 0);

    /// <summary>The voxel spacing, in metres, a dig on this body gets (its fine one).</summary>
    public static float DigSpacing(AsteroidBody body)
    {
        float spacing = BodyRefill.SpacingOf(body);
        return Enabled ? spacing / (1 << LevelsFor(spacing)) : spacing;
    }

    /// <summary>Fine cells on the body now.</summary>
    public static int CountCells(AsteroidBody body)
    {
        int count = 0;
        if (body != null)
            foreach (VoxelGenerator g in body.Chunks)
                if (g != null && maps.TryGetValue(g, out Map map) && map.Hull != null && map.Hull.CellDetail != null)
                    foreach (byte b in map.Hull.CellDetail) if (b > 0) count++;
        return count;
    }

    // ------------------------------------------------------------------ making cells fine

    static readonly List<Vector3Int> wanted = new List<Vector3Int>();
    static readonly Dictionary<VoxelGenerator, List<Vector3Int>> work = new Dictionary<VoxelGenerator, List<Vector3Int>>();

    /// <summary>
    /// Makes the hull cells a sphere (world space) reaches fine. True when a tool may dig there now: they are fine and in the tree, or this body can't
    /// or needn't have finer ones (its voxels are small, or it has as many as it may). False: ask again next step, and don't dig yet.
    /// </summary>
    public static bool Prepare(AsteroidBody body, Vector3 world, float radius) => Prepare(body, world, radius, out _);

    /// <summary>Prepare, and whether any cell the sphere reaches is fine.</summary>
    public static bool Prepare(AsteroidBody body, Vector3 world, float radius, out bool fine)
    {
        fine = false;
        if (body == null || !BodyRefill.GridOf(body, out BodyGrid grid)) return true;
        float scale = Mathf.Abs(body.transform.lossyScale.x);
        int levels = LevelsFor(grid.Voxel * scale);
        if (levels == 0 || body.Generator.SubdivisionPower != 2) return true;

        Map first = MapOf(body.Generator, levels);
        if (first == null) return true;
        int cellsAcross = first.Cells * grid.PerAxis;
        float cell = first.CellWidth * grid.Voxel;
        Vector3 centre = body.transform.InverseTransformPoint(world) + Vector3.one * grid.Half; // from the grid's corner
        // A little past the dig: the wall of a hole ends inside a fine cell, not at a coarse one's edge.
        float r = radius / Mathf.Max(1e-6f, scale) + 0.5f * grid.Voxel;
        Vector3Int lo = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((centre - Vector3.one * r) / cell));
        Vector3Int hi = Vector3Int.Min(Vector3Int.one * (cellsAcross - 1), Vector3Int.FloorToInt((centre + Vector3.one * r) / cell));

        wanted.Clear();
        for (int z = lo.z; z <= hi.z; z++)
        for (int y = lo.y; y <= hi.y; y++)
        for (int x = lo.x; x <= hi.x; x++)
        {
            Vector3 near = Vector3.Max(new Vector3(x, y, z) * cell, Vector3.Min(centre, new Vector3(x + 1, y + 1, z + 1) * cell));
            if ((near - centre).sqrMagnitude > r * r) continue;
            VoxelGenerator g = body.ChunkAt(new Vector3Int(x / first.Cells, y / first.Cells, z / first.Cells));
            if (g == null) continue;
            Map map = MapOf(g, levels);
            if (map == null) return true;
            if (map.Pending)
            {
                if (g.VoxelTreeDirty || g.IsUpdatingVoxelTree) return false;
                map.Pending = false;
            }
            if (map.Hull.DetailOf(CellIndex(map, x, y, z)) > 0) { fine = true; continue; }
            if (!BodyRaycast.Readable(g)) return false;
            if (IsEmpty(g, map, x, y, z)) continue; // nothing to dig, now or later
            wanted.Add(new Vector3Int(x, y, z));
        }
        if (!Enabled || wanted.Count == 0) return true;

        // The new voxels are worked out from the ones there now, so nothing may be waiting to change them.
        foreach (VoxelGenerator g in body.Chunks)
            if (g != null && (!BodyRaycast.Readable(g) || g.VoxelTreeDirty || g.Locked || AsteroidBody.WorldPending(g))) return false;

        int allowed = CellsAllowed(first.CellWidth), room = allowed - CountCells(body);
        if (room < wanted.Count) room = allowed - DropSpent(body);
        if (room <= 0) return true;
        if (wanted.Count > room)
        {
            Vector3Int at = Vector3Int.FloorToInt(centre / cell); // the nearest ones first
            wanted.Sort((a, b) => (a - at).sqrMagnitude.CompareTo((b - at).sqrMagnitude));
            wanted.RemoveRange(room, wanted.Count - room);
        }
        Refine(body, grid, levels, first.Cells, first.CellWidth);
        return false;
    }

    static int CellIndex(Map map, int x, int y, int z) => (z % map.Cells * map.Cells + y % map.Cells) * map.Cells + x % map.Cells;

    static Map MapOf(VoxelGenerator g, int levels)
    {
        if (maps.TryGetValue(g, out Map map)) return map.Hull != null ? map : null;
        var hull = g.GetComponentInChildren<ModularUniformVisualHull>();
        if (hull == null) return null;
        int depth = AsteroidCutter.EditDepth(g), width = g.GetBlockWidth(depth);
        map = new Map { Hull = hull, Depth = depth, Width = width, Cells = hull.Cell_Subdivision, CellWidth = hull.width, Levels = levels };
        if (map.Cells * map.CellWidth != width) return null;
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

    static int Log2(int v) { int n = 0; while (v > 1) { v >>= 1; n++; } return n; }

    /// <summary>Whether a cell (body-wide cell coordinates) holds no rock at all, not even the faint kind under the surface level.</summary>
    static bool IsEmpty(VoxelGenerator g, Map map, int x, int y, int z)
    {
        int size = NativeVoxelTree.INNERWIDTH / map.Cells, half = size / 2;
        NativeVoxelNode node = NodeAt(g.Data[0], x % map.Cells * size + half, y % map.Cells * size + half, z % map.Cells * size + half, Log2(map.Cells));
        return !node.HasChildren() && node._voxelID == 0;
    }

    /// <summary>Lets fine cells with no rock left in them be coarse again. Returns how many fine cells the body still has.</summary>
    static int DropSpent(AsteroidBody body)
    {
        int left = 0;
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !maps.TryGetValue(g, out Map map) || map.Hull == null || map.Hull.CellDetail == null) continue;
            byte[] detail = map.Hull.CellDetail;
            for (int i = 0; i < detail.Length; i++)
            {
                if (detail[i] == 0) continue;
                // Its voxels stay marked as split (they may be a neighbour's shell): only the mesh goes back.
                if (IsEmpty(g, map, i % map.Cells, i / map.Cells % map.Cells, i / map.Cells / map.Cells)) detail[i] = 0;
                else left++;
            }
        }
        return left;
    }

    /// <summary>
    /// Splits the voxels of the cells in Wanted and one voxel round them, and marks the cells to be meshed finer. A voxel that is split already is left
    /// as it is (it may have been dug), and one whose surroundings are all alike stays one leaf of the tree.
    ///
    /// The drawn surface stays where it is. A coarse voxel counts as evenly solid across its whole width and the fine ones follow the surface drawn through
    /// it, so the body's count would change; the job steepens the density just under the surface until it doesn't, as far as it can. What change is left
    /// goes into the body's ledger at once, so it is never taken for rock a tool dug out.
    /// </summary>
    static void Refine(AsteroidBody body, in BodyGrid grid, int levels, int cells, int cellWidth)
    {
        using var marker = RefineMarker.Auto();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        work.Clear();
        int total = grid.Total, queued = 0;
        double change = 0;
        foreach (Vector3Int c in wanted)
        {
            var hash = new Vector3Int(c.x / cells, c.y / cells, c.z / cells);
            VoxelGenerator own = body.ChunkAt(hash);
            Map ownMap = MapOf(own, levels);
            ownMap.Hull.CellDetail ??= new byte[cells * cells * cells];
            ownMap.Hull.CellDetail[CellIndex(ownMap, c.x, c.y, c.z)] = (byte)levels;

            Vector3Int from = Vector3Int.Max(Vector3Int.zero, c * cellWidth - Vector3Int.one), to = Vector3Int.Min(Vector3Int.one * (total - 1), (c + Vector3Int.one) * cellWidth);
            for (int z = from.z; z <= to.z; z++)
            for (int y = from.y; y <= to.y; y++)
            for (int x = from.x; x <= to.x; x++)
            {
                var h = new Vector3Int(x / grid.Width, y / grid.Width, z / grid.Width);
                VoxelGenerator g = h == hash ? own : body.ChunkAt(h);
                if (g == null) continue;
                Map map = g == own ? ownMap : MapOf(g, levels);
                if (map == null) continue;
                var v = new Vector3Int(x - h.x * grid.Width, y - h.y * grid.Width, z - h.z * grid.Width);
                if (map.Fine(v.x, v.y, v.z)) continue;
                map.Set(v.x, v.y, v.z);
                if (!work.TryGetValue(g, out List<Vector3Int> list)) work[g] = list = new List<Vector3Int>();
                list.Add(v);
            }
        }

        // Every chunk is read before any is queued: they read each other's edges.
        var jobs = new List<(VoxelGenerator chunk, NativeArray<Vector3Int> voxels, NativeList<NativeVoxelModificationData_Inner> result, NativeReference<double> change)>();
        JobHandle all = default;
        foreach (var pair in work)
        {
            var voxels = new NativeArray<Vector3Int>(pair.Value.Count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < voxels.Length; i++) voxels[i] = pair.Value[i];
            var result = new NativeList<NativeVoxelModificationData_Inner>(1024, Allocator.TempJob);
            var delta = new NativeReference<double>(Allocator.TempJob);
            all = JobHandle.CombineDependencies(all, new SplitVoxelsJob
            {
                Tree = pair.Key.Data[0], Voxels = voxels, Result = result, Change = delta, Across = 1 << levels, FineDepth = (byte)(grid.Depth + levels),
                Step = NativeVoxelTree.INNERWIDTH / grid.Width,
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
            queued += result.Length;
            change += delta.Value;
            voxels.Dispose(); result.Dispose(); delta.Dispose();
        }

        // The cells and the ones beside them (their skirts depend on it) are meshed again, once each.
        foreach (Vector3Int c in wanted)
        {
            Vector3 min = (Vector3)(c * cellWidth) * grid.Voxel, size = Vector3.one * (cellWidth * grid.Voxel);
            Dirty(body, grid, min - Vector3.one * (0.5f * grid.Voxel), min + size + Vector3.one * (0.5f * grid.Voxel));
        }

        float metres = grid.Voxel * Mathf.Abs(body.transform.lossyScale.x);
        LastMassChange = (float)(change / AsteroidBody.VisibleRange * AsteroidOres.MassPerCubicMetre * metres * metres * metres);
        body.AdjustForDetail(LastMassChange);
        LastCells = wanted.Count;
        LastVoxels = queued;
        LastMs = (float)clock.Elapsed.TotalMilliseconds;
        HitchLog.Tag("local detail");
    }

    /// <summary>Marks the cells a box (from the body grid's corner, unscaled) reaches for one rebuild, in every chunk it touches.</summary>
    public static void Dirty(AsteroidBody body, in BodyGrid grid, Vector3 min, Vector3 max)
    {
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !g.IsInitialized) continue;
            Vector3 corner = (Vector3)g.ChunkHash * grid.Root;
            Vector3 lo = Vector3.Max(min - corner, Vector3.zero), hi = Vector3.Min(max - corner, Vector3.one * (grid.Root * 0.9999f));
            if (lo.x >= hi.x || lo.y >= hi.y || lo.z >= hi.z) continue;
            // Voxelica's second pass over every changed cell comes out the same (VOXELICA.md), and a fine cell is expensive to mesh twice.
            g.SupressPostProcess = true;
            g.SetRegionsDirty((lo + hi) * 0.5f, (hi - lo) * 0.5f, (hi - lo) * 0.5f, 0, true);
        }
    }

    [BurstCompile]
    struct SplitVoxelsJob : IJob
    {
        [NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<Vector3Int> Voxels;
        public NativeList<NativeVoxelModificationData_Inner> Result;
        /// <summary>By how much the visible density of the voxels changed, in whole coarse voxels' density units.</summary>
        public NativeReference<double> Change;
        public int Across, Step;
        public byte FineDepth;
        const float Surface = AsteroidBody.SurfaceLevel;
        const float LeastGain = 0.7f, MostGain = 4f;

        public void Execute()
        {
            int fine = Step / Across, half = fine / 2, per = Across * Across * Across;
            var where = new NativeList<Vector3Int>(Voxels.Length, Allocator.Temp);
            var blend = new NativeList<float>(Voxels.Length * per, Allocator.Temp);
            double wanted = 0;
            for (int i = 0; i < Voxels.Length; i++)
            {
                Vector3Int v = Voxels[i] * Step;
                float c000 = At(v.x, v.y, v.z), c100 = At(v.x + Step, v.y, v.z), c010 = At(v.x, v.y + Step, v.z), c110 = At(v.x + Step, v.y + Step, v.z);
                float c001 = At(v.x, v.y, v.z + Step), c101 = At(v.x + Step, v.y, v.z + Step), c011 = At(v.x, v.y + Step, v.z + Step), c111 = At(v.x + Step, v.y + Step, v.z + Step);
                if (c000 == c100 && c000 == c010 && c000 == c110 && c000 == c001 && c000 == c101 && c000 == c011 && c000 == c111) continue;
                where.Add(v);
                wanted += Mathf.Max(0f, c000 - Surface);
                for (int z = 0; z < Across; z++)
                for (int y = 0; y < Across; y++)
                for (int x = 0; x < Across; x++)
                {
                    float fx = x / (float)Across, fy = y / (float)Across, fz = z / (float)Across;
                    blend.Add(Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(c000, c100, fx), Mathf.Lerp(c010, c110, fx), fy),
                                         Mathf.Lerp(Mathf.Lerp(c001, c101, fx), Mathf.Lerp(c011, c111, fx), fy), fz));
                }
            }

            // The gain that keeps the Mass: more of it makes the rock under the surface denser. Where the density crosses the surface level doesn't move.
            float lo = LeastGain, hi = MostGain, gain;
            if (Sum(blend, lo, per) >= wanted) gain = lo;
            else if (Sum(blend, hi, per) <= wanted) gain = hi;
            else
            {
                for (int k = 0; k < 10; k++) { float mid = 0.5f * (lo + hi); if (Sum(blend, mid, per) < wanted) lo = mid; else hi = mid; }
                gain = 0.5f * (lo + hi);
            }

            for (int i = 0, n = 0; i < where.Length; i++)
                for (int z = 0; z < Across; z++)
                for (int y = 0; y < Across; y++)
                for (int x = 0; x < Across; x++, n++)
                    Result.Add(new NativeVoxelModificationData_Inner
                    {
                        X = where[i].x + x * fine + half, Y = where[i].y + y * fine + half, Z = where[i].z + z * fine + half, Depth = FineDepth, ID = Value(blend[n], gain, n % per),
                    });
            Change.Value = Sum(blend, gain, per) - wanted;
        }

        /// <summary>A fine voxel's density. The first of each coarse voxel is what coarse cells read, so it keeps the voxel's own value.</summary>
        static int Value(float blend, float gain, int child) => child == 0 ? Mathf.RoundToInt(blend) : Mathf.Clamp(Mathf.RoundToInt(Surface + (blend - Surface) * gain), 0, 255);

        /// <summary>The visible density with this gain, in whole coarse voxels' units.</summary>
        static double Sum(NativeList<float> blend, float gain, int per)
        {
            long sum = 0;
            for (int n = 0; n < blend.Length; n++) sum += Mathf.Max(0, Value(blend[n], gain, n % per) - AsteroidBody.SurfaceLevel);
            return sum / (double)per;
        }

        float At(int x, int y, int z) => Tree._PeekVoxelId_InnerCoordinate(x, y, z, 16);
    }

    // ------------------------------------------------------------------ copies and saves

    /// <summary>Gives a copy of a chunk (a split's other half) the same fine cells. Call before its voxels are filled in.</summary>
    public static void Copy(VoxelGenerator from, VoxelGenerator to)
    {
        if (from == null || to == null || !maps.TryGetValue(from, out Map map) || map.Mask == null) return;
        maps.Remove(to);
        Map copy = MapOf(to, map.Levels);
        if (copy == null) return;
        copy.Mask = (ulong[])map.Mask.Clone();
        copy.Hull.CellDetail = map.Hull.CellDetail != null ? (byte[])map.Hull.CellDetail.Clone() : null;
    }

    /// <summary>What a save keeps of a chunk's fine cells: how many halvings, each cell's detail, and the bit of every split voxel. False: it has none.</summary>
    public static bool TryGetState(VoxelGenerator g, out int levels, out byte[] cells, out ulong[] mask)
    {
        levels = 0; cells = null; mask = null;
        if (g == null || !maps.TryGetValue(g, out Map map) || map.Mask == null || map.Hull == null) return false;
        levels = map.Levels;
        cells = map.Hull.CellDetail ?? new byte[map.Cells * map.Cells * map.Cells];
        mask = map.Mask;
        return true;
    }

    /// <summary>Puts a save's fine cells back. False when they don't fit this chunk (nothing is changed then).</summary>
    public static bool SetState(VoxelGenerator g, int levels, byte[] cells, ulong[] mask)
    {
        maps.Remove(g);
        Map map = MapOf(g, levels);
        if (map == null || cells.Length != map.Cells * map.Cells * map.Cells || mask.Length != (map.Width * map.Width * map.Width + 63) >> 6) { maps.Remove(g); return false; }
        map.Mask = mask;
        map.Hull.CellDetail = cells;
        return true;
    }
}
