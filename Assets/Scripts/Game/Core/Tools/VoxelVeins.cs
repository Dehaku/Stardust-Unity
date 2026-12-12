using System;
using System.Collections.Generic;

/// <summary>
/// Veins and element clusters in a block of a body's voxels (VoxelBlock), for the Ooze beam, the Vein charge and the Seam charge. A voxel's
/// element is its dominant palette slot (the slot with the biggest share; slot 0 when it has no shares). A voxel has rock when its density is
/// over the surface level. Voxels are neighbours across a face (6 each), so a vein is the voxels of one element joined face to face.
/// Plain C#, so it can be tested.
/// </summary>
public static class VoxelVeins
{
    /// <summary>True when the voxel holds rock (its density is over the surface level).</summary>
    public static bool IsRock(VoxelBlock block, int i) => block.Density[i] > VoxelBlock.SurfaceLevel;

    /// <summary>The voxel's element: its palette slot with the biggest share (the lowest slot wins a tie; slot 0 when it has none).</summary>
    public static int DominantSlot(VoxelBlock block, int i)
    {
        int best = 0, most = -1;
        for (int s = 0; s < block.SlotCount; s++)
        {
            byte[] shares = block.Shares[s];
            if (shares == null) continue;
            int v = shares[i];
            if (v > most) { most = v; best = s; }
        }
        return most <= 0 ? 0 : best;
    }

    /// <summary>The share (0 to 1) of the voxel's Mass that a slot holds.</summary>
    public static float ShareOf(VoxelBlock block, int i, int slot)
    {
        float total = 0f, own = 0f;
        for (int s = 0; s < block.SlotCount; s++)
        {
            byte[] shares = block.Shares[s];
            if (shares == null) continue;
            total += shares[i];
            if (s == slot) own = shares[i];
        }
        if (total <= 0f) return slot == 0 ? 1f : 0f;
        return own / total;
    }

    /// <summary>The Mass a voxel holds (its visible rock).</summary>
    public static double MassOf(VoxelBlock block, int i) => VoxelBlock.Visible(block.Density[i]) * VoxelBlock.FullVoxelMass(block.Spacing);

    /// <summary>Where a voxel's value sits, in the body's frame (VoxelBlock.Position).</summary>
    public static Vec3 CentreOf(VoxelBlock block, int i)
    {
        int x = i % block.Nx, y = i / block.Nx % block.Ny, z = i / (block.Nx * block.Ny);
        return block.Position(x, y, z);
    }

    /// <summary>The rock voxel nearest a point (body frame) within MaxDistance metres, or -1.</summary>
    public static int NearestRock(VoxelBlock block, Vec3 point, float maxDistance)
    {
        float s = block.Spacing;
        int cx = (int)Math.Round((point.X - block.Origin.X) / s), cy = (int)Math.Round((point.Y - block.Origin.Y) / s), cz = (int)Math.Round((point.Z - block.Origin.Z) / s);
        int r = Math.Max(1, (int)Math.Ceiling(maxDistance / s));
        int best = -1;
        float bestD = maxDistance * maxDistance;
        for (int z = Math.Max(0, cz - r); z <= Math.Min(block.Nz - 1, cz + r); z++)
        for (int y = Math.Max(0, cy - r); y <= Math.Min(block.Ny - 1, cy + r); y++)
        for (int x = Math.Max(0, cx - r); x <= Math.Min(block.Nx - 1, cx + r); x++)
        {
            int i = block.Index(x, y, z);
            if (!IsRock(block, i)) continue;
            float d = (block.Position(x, y, z) - point).SqrMagnitude;
            if (d <= bestD) { bestD = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// The vein Start is in: every rock voxel of Start's element joined to it face to face, no further than Reach metres from Centre, at most
    /// MaxVoxels of them (the nearest to Start first). Empty when Start is not rock.
    /// </summary>
    public static List<int> FloodFill(VoxelBlock block, int start, Vec3 centre, float reach, int maxVoxels = int.MaxValue)
    {
        var found = new List<int>();
        if (start < 0 || start >= block.Count || !IsRock(block, start)) return found;
        int slot = DominantSlot(block, start);
        float reach2 = reach * reach;
        var seen = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0 && found.Count < maxVoxels)
        {
            int i = queue.Dequeue();
            found.Add(i);
            int x = i % block.Nx, y = i / block.Nx % block.Ny, z = i / (block.Nx * block.Ny);
            for (int k = 0; k < 6; k++)
            {
                int nx = x + Dx[k], ny = y + Dy[k], nz = z + Dz[k];
                if (nx < 0 || ny < 0 || nz < 0 || nx >= block.Nx || ny >= block.Ny || nz >= block.Nz) continue;
                int n = block.Index(nx, ny, nz);
                if (seen.Contains(n)) continue;
                seen.Add(n);
                if (!IsRock(block, n) || DominantSlot(block, n) != slot) continue;
                if ((block.Position(nx, ny, nz) - centre).SqrMagnitude > reach2) continue;
                queue.Enqueue(n);
            }
        }
        return found;
    }

    /// <summary>One cluster of joined voxels of one element.</summary>
    public sealed class Cluster
    {
        public int Slot;
        public readonly List<int> Voxels = new List<int>();
        /// <summary>The Mass its voxels hold.</summary>
        public double Mass;
    }

    /// <summary>
    /// Every cluster of the block's rock: voxels of one element joined face to face, for the slots Keep says yes to. The rock of the other slots
    /// goes into Rest (with the rock-free voxels that still hold some density, which a cut has to clear too, in Soft). Clusters come biggest first.
    /// </summary>
    public static List<Cluster> Clusters(VoxelBlock block, Func<int, bool> keep, List<int> rest, List<int> soft)
    {
        var clusters = new List<Cluster>();
        var label = new bool[block.Count];
        var queue = new Queue<int>();
        double unit = VoxelBlock.FullVoxelMass(block.Spacing);
        for (int start = 0; start < block.Count; start++)
        {
            int d = block.Density[start];
            if (d == 0 || label[start]) continue;
            if (d <= VoxelBlock.SurfaceLevel) { label[start] = true; soft?.Add(start); continue; }
            int slot = DominantSlot(block, start);
            if (!keep(slot)) { label[start] = true; rest?.Add(start); continue; }
            var cluster = new Cluster { Slot = slot };
            label[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                cluster.Voxels.Add(i);
                cluster.Mass += VoxelBlock.Visible(block.Density[i]) * unit;
                int x = i % block.Nx, y = i / block.Nx % block.Ny, z = i / (block.Nx * block.Ny);
                for (int k = 0; k < 6; k++)
                {
                    int nx = x + Dx[k], ny = y + Dy[k], nz = z + Dz[k];
                    if (nx < 0 || ny < 0 || nz < 0 || nx >= block.Nx || ny >= block.Ny || nz >= block.Nz) continue;
                    int n = block.Index(nx, ny, nz);
                    if (label[n] || !IsRock(block, n) || DominantSlot(block, n) != slot) continue;
                    label[n] = true;
                    queue.Enqueue(n);
                }
            }
            clusters.Add(cluster);
        }
        clusters.Sort((a, b) => b.Mass.CompareTo(a.Mass));
        return clusters;
    }

    /// <summary>The smallest sphere round the voxels' box that holds every one of their cells (centre in the body's frame, radius in metres).</summary>
    public static void Enclose(VoxelBlock block, IReadOnlyList<int> voxels, out Vec3 centre, out float radius)
    {
        centre = block.Origin;
        radius = 0f;
        if (voxels == null || voxels.Count == 0) return;
        float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue, hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
        foreach (int i in voxels)
        {
            Vec3 p = CentreOf(block, i);
            lx = Math.Min(lx, p.X); ly = Math.Min(ly, p.Y); lz = Math.Min(lz, p.Z);
            hx = Math.Max(hx, p.X); hy = Math.Max(hy, p.Y); hz = Math.Max(hz, p.Z);
        }
        centre = new Vec3((lx + hx) * 0.5f, (ly + hy) * 0.5f, (lz + hz) * 0.5f);
        float far = 0f;
        foreach (int i in voxels) far = Math.Max(far, (CentreOf(block, i) - centre).SqrMagnitude);
        radius = (float)Math.Sqrt(far) + block.Spacing; // a voxel past the furthest, so its surface is inside too
    }

    /// <summary>Every voxel with any density inside the sphere (body frame), leaving out those Except holds.</summary>
    public static List<int> Sphere(VoxelBlock block, Vec3 centre, float radius, HashSet<int> except)
    {
        var found = new List<int>();
        float s = block.Spacing, r2 = radius * radius;
        int x0 = Math.Max(0, (int)Math.Floor((centre.X - radius - block.Origin.X) / s)), x1 = Math.Min(block.Nx - 1, (int)Math.Ceiling((centre.X + radius - block.Origin.X) / s));
        int y0 = Math.Max(0, (int)Math.Floor((centre.Y - radius - block.Origin.Y) / s)), y1 = Math.Min(block.Ny - 1, (int)Math.Ceiling((centre.Y + radius - block.Origin.Y) / s));
        int z0 = Math.Max(0, (int)Math.Floor((centre.Z - radius - block.Origin.Z) / s)), z1 = Math.Min(block.Nz - 1, (int)Math.Ceiling((centre.Z + radius - block.Origin.Z) / s));
        for (int z = z0; z <= z1; z++)
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int i = block.Index(x, y, z);
            if (block.Density[i] == 0 || (except != null && except.Contains(i))) continue;
            if ((block.Position(x, y, z) - centre).SqrMagnitude > r2) continue;
            found.Add(i);
        }
        return found;
    }

    static readonly int[] Dx = { 1, -1, 0, 0, 0, 0 };
    static readonly int[] Dy = { 0, 0, 1, -1, 0, 0 };
    static readonly int[] Dz = { 0, 0, 0, 0, 1, -1 };
}
