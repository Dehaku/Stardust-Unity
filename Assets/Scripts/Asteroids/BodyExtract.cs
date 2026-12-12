using System.Collections.Generic;
using UnityEngine;

/// <summary>What a Vein or Seam charge did to a body (see BodyRefill.ExtractVein and ExtractSeams).</summary>
public sealed class ExtractResult
{
    public RefillOutcome Outcome;
    /// <summary>The bodies cut free (each wholly one element).</summary>
    public readonly List<AsteroidBody> Bodies = new List<AsteroidBody>();
    /// <summary>Their Mass, all together.</summary>
    public float BodyMass;
    /// <summary>Voxels destroyed (blown to chips and dust), and the chips thrown.</summary>
    public int Destroyed, Chips;
    /// <summary>The element of the vein (a Vein charge), or the biggest cluster's (a Seam charge).</summary>
    public Matter Matter;
    /// <summary>The blast: its middle in the world this frame, and its radius.</summary>
    public Vector3 Centre;
    public float Radius;
    /// <summary>The commonest matter of what was destroyed (the dust's colour).</summary>
    public Matter Dust;
}

/// <summary>
/// The Vein and Seam charges' cuts. Both read the body's voxels into a block, sort its rock by element (VoxelVeins), cut it out of the body
/// voxel by voxel (Carve), make a body of each piece that is kept (ChunkFill.FromVoxels: the piece's own voxels, wholly its one element), and
/// throw one chip per destroyed voxel (up to ChargeRules.MaxBlastChips; the rest of the destroyed rock is simply gone).
///
/// Everything is worked out in the body's own frame and used the same frame; the only world positions are this frame's (CLAUDE.md, rules 2
/// and 6).
/// </summary>
public static partial class BodyRefill
{
    /// <summary>
    /// A Vein charge at WorldPoint: follows the vein of the element under it (no further than Reach metres), blasts out a sphere just round the
    /// vein, and throws the vein out (along WorldNormal, slowly) as a body of its own. A vein too small for a body goes as chips of its element.
    /// </summary>
    public static ExtractResult ExtractVein(AsteroidBody parent, Vector3 worldPoint, Vector3 worldNormal, float reach, float chipSpeed)
    {
        var result = new ExtractResult { Outcome = RefillOutcome.Unsupported };
        if (!CanCut(parent, result, out BodyGrid grid)) return result;

        Vector3 local = parent.transform.InverseTransformPoint(worldPoint);
        float half = 2f * reach + 2f * grid.Voxel;
        BodyRead read = Read(parent, grid, local - Vector3.one * half, local + Vector3.one * half, out bool busy);
        if (busy) { result.Outcome = RefillOutcome.Busy; return result; }
        if (read == null) { result.Outcome = RefillOutcome.Nothing; return result; }
        VoxelBlock block = read.Block;

        int start = VoxelVeins.NearestRock(block, local.ToVec3(), Mathf.Max(1f, 2.5f * grid.Voxel));
        if (start < 0) { result.Outcome = RefillOutcome.Nothing; return result; }
        int slot = VoxelVeins.DominantSlot(block, start);
        List<int> vein = VoxelVeins.FloodFill(block, start, local.ToVec3(), Mathf.Max(reach, grid.Voxel));
        VoxelVeins.Enclose(block, vein, out Vec3 centre, out float radius);
        List<int> destroyed = VoxelVeins.Sphere(block, centre, radius, new HashSet<int>(vein));

        ChunkFill fill = ChunkFill.FromVoxels(block, vein, slot);
        bool keep = fill.Mass >= ChargeRules.MinChunkMass;
        var cut = new List<int>(destroyed);
        cut.AddRange(vein);
        var chips = keep ? destroyed : cut;

        result.Matter = parent.SlotMatter(slot);
        result.Centre = parent.transform.TransformPoint(centre.ToVector3());
        result.Radius = radius * parent.transform.lossyScale.x;
        result.Destroyed = chips.Count;
        result.Dust = Commonest(parent, block, destroyed.Count > 0 ? destroyed : vein);
        Rigidbody parentBody = parent.GetComponent<Rigidbody>();
        Vector3 normal = worldNormal.sqrMagnitude > 1e-6f ? worldNormal.normalized : Vector3.up;

        Carve(parent, grid, read, cut);

        if (keep)
        {
            float mass = (float)fill.Mass;
            Vector3 comWorld = parent.transform.TransformPoint(fill.CentreOfMass.ToVector3());
            // The blast came from all round it: it drifts out gently, along the surface it was under.
            Vector3 velocity = (parentBody != null ? parentBody.GetPointVelocity(comWorld) : Vector3.zero) + normal * (0.5f * ChargeRules.EjectSpeed(mass));
            Vector3 spin = parentBody != null ? parentBody.angularVelocity * Mathf.Rad2Deg : Vector3.zero;
            ulong seed = SeedHash.Mix(unchecked((ulong)System.DateTime.UtcNow.Ticks) ^ 0xBE1A5EEDUL);
            AsteroidBody body = MakeChunkBody(parent, fill, mass, velocity, spin, seed, normal, worldPoint, null);
            result.Bodies.Add(body);
            result.BodyMass = mass;
        }
        result.Chips = SprayVoxels(parent, block, chips, result.Centre, parentBody, chipSpeed);
        result.Outcome = RefillOutcome.Done;
        return result;
    }

    /// <summary>
    /// A Seam charge: the whole body is read, its cover rock (the natural matter: regolith, basalt, water ice, ammonia) is blown away, and every
    /// cluster of one element becomes a body of its own (the biggest MaxSeamBodies of those over ChargeRules.MinChunkMass; the rest go as
    /// chips), flying out from the body's middle. The body itself is left empty and removes itself. Unsupported on a planet.
    /// </summary>
    public static ExtractResult ExtractSeams(AsteroidBody parent, Vector3 worldPoint, Vector3 worldNormal, float chipSpeed)
    {
        var result = new ExtractResult { Outcome = RefillOutcome.Unsupported };
        if (!ChargeRules.SeamWorksOn(parent != null ? parent.VisibleMass : 0f)) return result;
        if (!CanCut(parent, result, out BodyGrid grid)) return result;

        Vector3 corner = Vector3.one * grid.Half;
        BodyRead read = Read(parent, grid, -corner, corner, out bool busy);
        if (busy) { result.Outcome = RefillOutcome.Busy; return result; }
        if (read == null) { result.Outcome = RefillOutcome.Nothing; return result; }
        VoxelBlock block = read.Block;

        var rest = new List<int>();
        var soft = new List<int>();
        List<VoxelVeins.Cluster> clusters = VoxelVeins.Clusters(block, s => !MatterInfo.IsNatural(parent.SlotMatter(s)), rest, soft);
        var kept = new List<VoxelVeins.Cluster>();
        var destroyed = new List<int>(rest);
        foreach (VoxelVeins.Cluster c in clusters)
        {
            if (kept.Count < ChargeRules.MaxSeamBodies && c.Mass >= ChargeRules.MinChunkMass) kept.Add(c);
            else destroyed.AddRange(c.Voxels);
        }
        if (destroyed.Count == 0 && kept.Count == 0) { result.Outcome = RefillOutcome.Nothing; return result; }

        // The middle of the rock: the blast's centre, which the pieces fly out from.
        double sx = 0, sy = 0, sz = 0, n = 0;
        foreach (int i in destroyed) { Vec3 p = VoxelVeins.CentreOf(block, i); sx += p.X; sy += p.Y; sz += p.Z; n++; }
        foreach (VoxelVeins.Cluster c in kept) foreach (int i in c.Voxels) { Vec3 p = VoxelVeins.CentreOf(block, i); sx += p.X; sy += p.Y; sz += p.Z; n++; }
        var middle = new Vec3((float)(sx / n), (float)(sy / n), (float)(sz / n));
        float far = 0f;
        foreach (int i in destroyed) far = Mathf.Max(far, (VoxelVeins.CentreOf(block, i) - middle).SqrMagnitude);
        foreach (VoxelVeins.Cluster c in kept) foreach (int i in c.Voxels) far = Mathf.Max(far, (VoxelVeins.CentreOf(block, i) - middle).SqrMagnitude);

        var fills = new List<ChunkFill>();
        foreach (VoxelVeins.Cluster c in kept) fills.Add(ChunkFill.FromVoxels(block, c.Voxels, c.Slot));

        var cut = new List<int>(destroyed);
        cut.AddRange(soft);
        foreach (VoxelVeins.Cluster c in kept) cut.AddRange(c.Voxels);

        result.Matter = kept.Count > 0 ? parent.SlotMatter(kept[0].Slot) : Matter.Regolith;
        result.Centre = parent.transform.TransformPoint(middle.ToVector3());
        result.Radius = (Mathf.Sqrt(far) + grid.Voxel) * parent.transform.lossyScale.x;
        result.Destroyed = destroyed.Count;
        result.Dust = Commonest(parent, block, destroyed);
        Rigidbody parentBody = parent.GetComponent<Rigidbody>();
        Vector3 normal = worldNormal.sqrMagnitude > 1e-6f ? worldNormal.normalized : Vector3.up;

        Carve(parent, grid, read, cut);

        Vector3 spin = parentBody != null ? parentBody.angularVelocity * Mathf.Rad2Deg : Vector3.zero;
        ulong seed = SeedHash.Mix(unchecked((ulong)System.DateTime.UtcNow.Ticks) ^ 0x5EA3C4A6EUL);
        var boxes = new List<(Vector3Int lo, Vector3Int hi)>();
        for (int k = 0; k < kept.Count; k++)
        {
            ChunkFill fill = fills[k];
            if (fill.Mass <= 0.0) continue;
            float mass = (float)fill.Mass;
            Vector3 comWorld = parent.transform.TransformPoint(fill.CentreOfMass.ToVector3());
            Vector3 away = comWorld - result.Centre;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.onUnitSphere;
            Vector3 velocity = (parentBody != null ? parentBody.GetPointVelocity(comWorld) : Vector3.zero) + away * (0.6f * ChargeRules.EjectSpeed(mass));
            AsteroidBody body = MakeChunkBody(parent, fill, mass, velocity, spin, SeedHash.Combine(seed, k), away, comWorld, null);
            result.Bodies.Add(body);
            result.BodyMass += mass;
            boxes.Add(BoxOf(block, kept[k].Voxels));
        }
        // Clusters that touched (two veins side by side) start overlapping a little: they ignore each other until they have drifted apart.
        for (int a = 0; a < result.Bodies.Count; a++)
        for (int b = a + 1; b < result.Bodies.Count; b++)
        {
            if (!Touch(boxes[a], boxes[b])) continue;
            Vector3 between = result.Bodies[b].transform.position - result.Bodies[a].transform.position;
            Vector3 mid = (result.Bodies[a].transform.position + result.Bodies[b].transform.position) * 0.5f;
            SplitCollisionGuard.Watch(result.Bodies[a], result.Bodies[b], 2f, mid, between.sqrMagnitude > 1e-6f ? between.normalized : Vector3.up, 2f * result.Radius);
        }
        result.Chips = SprayVoxels(parent, block, destroyed, result.Centre, parentBody, chipSpeed);
        result.Outcome = RefillOutcome.Done;
        return result;
    }

    /// <summary>The density of one voxel of the body's grid (whole-body index), 0 where there is none; -1 when its chunk can't be read now.</summary>
    public static int PeekDensity(AsteroidBody body, in BodyGrid grid, Vector3Int cell)
    {
        int hx = cell.x / grid.Width, hy = cell.y / grid.Width, hz = cell.z / grid.Width;
        if (cell.x < 0 || cell.y < 0 || cell.z < 0) return 0;
        Fraktalia.VoxelGen.VoxelGenerator chunk = body.ChunkAt(new Vector3Int(hx, hy, hz));
        if (chunk == null) return 0;
        if (!BodyRaycast.Readable(chunk)) return -1;
        int lx = cell.x - hx * grid.Width, ly = cell.y - hy * grid.Width, lz = cell.z - hz * grid.Width;
        int X = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((lx + 0.5f) * grid.Voxel, grid.Root);
        int Y = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((ly + 0.5f) * grid.Voxel, grid.Root);
        int Z = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((lz + 0.5f) * grid.Voxel, grid.Root);
        return chunk.Data[0]._PeekVoxelId_InnerCoordinate(X, Y, Z, (byte)grid.Depth);
    }

    /// <summary>Cuts these voxels of the body's grid (whole-body indices) out of it, as Carve does. The caller has checked the body can be edited.</summary>
    public static void CarveCells(AsteroidBody body, in BodyGrid grid, List<Vector3Int> cells)
    {
        if (cells.Count == 0) return;
        Vector3Int lo = cells[0], hi = cells[0];
        foreach (Vector3Int c in cells) { lo = Vector3Int.Min(lo, c); hi = Vector3Int.Max(hi, c); }
        var block = new VoxelBlock(Vec3.Zero, grid.Voxel, hi.x - lo.x + 1, hi.y - lo.y + 1, hi.z - lo.z + 1, 0);
        var read = new BodyRead { Block = block, X0 = lo.x, Y0 = lo.y, Z0 = lo.z };
        var indices = new List<int>(cells.Count);
        foreach (Vector3Int c in cells) indices.Add(block.Index(c.x - lo.x, c.y - lo.y, c.z - lo.z));
        Carve(body, grid, read, indices);
    }

    /// <summary>The body can be cut now: false (and the outcome set) when it can't be read, is scaled, or is being edited.</summary>
    static bool CanCut(AsteroidBody parent, ExtractResult result, out BodyGrid grid)
    {
        grid = default;
        if (parent == null || AsteroidPoly.Active == null) return false;
        if (Mathf.Abs(parent.transform.lossyScale.x - 1f) > 0.01f || !GridOf(parent, out grid)) return false;
        if (!Ready(parent)) { result.Outcome = RefillOutcome.Busy; return false; }
        return true;
    }

    /// <summary>
    /// One chip per voxel (a random pick of them past ChargeRules.MaxBlastChips), each of its voxel's element, flying out from Centre (the world,
    /// this frame) at about Speed. Returns how many it threw.
    /// </summary>
    static int SprayVoxels(AsteroidBody parent, VoxelBlock block, List<int> voxels, Vector3 centre, Rigidbody parentBody, float speed)
    {
        int count = ChargeRules.BlastChips(voxels.Count, VoxelBlock.FullVoxelMass(block.Spacing * parent.transform.lossyScale.x), out float chipMass);
        if (count == 0) return 0;
        var random = new System.Random(Random.Range(int.MinValue, int.MaxValue)); // for picks and shares, never from a position (CLAUDE.md rule 4)
        var pick = new List<int>(voxels);
        for (int k = 0; k < count; k++)
        {
            int j = k + random.Next(pick.Count - k);
            (pick[k], pick[j]) = (pick[j], pick[k]);
            int i = pick[k];
            Vector3 at = parent.transform.TransformPoint(VoxelVeins.CentreOf(block, i).ToVector3());
            Vector3 away = at - centre;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.onUnitSphere;
            away = (away + Random.insideUnitSphere * 0.35f).normalized;
            Vector3 velocity = (parentBody != null ? parentBody.GetPointVelocity(at) : Vector3.zero) + away * (speed * Random.Range(0.6f, 1.5f));
            Matter matter = parent.SlotMatter(VoxelVeins.DominantSlot(block, i));
            var makeup = CannonMakeup.FromAmounts(new[] { matter }, new[] { 1f });
            ChipBody.Spawn(ChipSpray.Template, at, velocity, chipMass, makeup, matter, random);
        }
        return count;
    }

    /// <summary>The element most of the voxels are.</summary>
    static Matter Commonest(AsteroidBody parent, VoxelBlock block, List<int> voxels)
    {
        var counts = new Dictionary<int, int>();
        foreach (int i in voxels)
        {
            int s = VoxelVeins.DominantSlot(block, i);
            counts.TryGetValue(s, out int c);
            counts[s] = c + 1;
        }
        int best = 0, most = -1;
        foreach (var pair in counts) if (pair.Value > most) { most = pair.Value; best = pair.Key; }
        return parent.SlotMatter(best);
    }

    static (Vector3Int lo, Vector3Int hi) BoxOf(VoxelBlock block, List<int> voxels)
    {
        var lo = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
        var hi = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
        foreach (int i in voxels)
        {
            var v = new Vector3Int(i % block.Nx, i / block.Nx % block.Ny, i / (block.Nx * block.Ny));
            lo = Vector3Int.Min(lo, v);
            hi = Vector3Int.Max(hi, v);
        }
        return (lo, hi);
    }

    static bool Touch((Vector3Int lo, Vector3Int hi) a, (Vector3Int lo, Vector3Int hi) b) =>
        a.lo.x <= b.hi.x + 1 && b.lo.x <= a.hi.x + 1 && a.lo.y <= b.hi.y + 1 && b.lo.y <= a.hi.y + 1 && a.lo.z <= b.hi.z + 1 && b.lo.z <= a.hi.z + 1;
}
