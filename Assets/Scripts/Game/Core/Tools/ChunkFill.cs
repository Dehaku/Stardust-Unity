using System;
using System.Collections.Generic;

/// <summary>
/// The voxels of the chunk a blast throws out, at a finer spacing than the body it came from. The chunk fills the blast's field: wherever the
/// field is inside, its density follows the parent's (read at the chunk's own, finer points, blended from the parent's voxels) and its palette
/// shares follow the parent's shares, with fine noise on the surface and the veins so it is not a blown-up copy of coarse voxels. The edge of
/// the field is moved in or out (Delta) until the chunk's Mass matches what the crater took out of the parent, so nothing is made from nothing.
///
/// The chunk is a cube of Across voxels a side (a power of two), voxel (x, y, z) at Origin + (x, y, z) * Spacing in the parent's frame, the
/// same lower-corner convention as the parent. A body made from it is centred on the cube.
/// </summary>
public sealed class ChunkFill
{
    /// <summary>The soft edge of the field, in voxels either side of the surface (the same sharpness the asteroid generator uses).</summary>
    public const float SoftVoxels = 0.75f;
    /// <summary>A parent whose voxels are more than this many times the chunk's has its density slope sharpened to the chunk's spacing.</summary>
    public const float CoarseRatio = 8f;

    public Vec3 Origin { get; private set; }
    public float Spacing { get; private set; }
    public int Across { get; private set; }
    /// <summary>Density, index (z * Across + y) * Across + x.</summary>
    public byte[] Density { get; private set; }
    /// <summary>Share of each palette slot, in the same order (slots the parent had nothing for are all zero).</summary>
    public byte[][] Shares { get; private set; }
    /// <summary>The Mass the chunk's voxels hold, counted the way a body counts itself.</summary>
    public double Mass { get; private set; }
    /// <summary>The Mass asked for.</summary>
    public double TargetMass { get; private set; }
    /// <summary>How far the field's edge was moved to match the Mass, in metres (positive: out).</summary>
    public float Delta { get; private set; }
    /// <summary>Where the chunk's Mass is centred, in the parent's frame.</summary>
    public Vec3 CentreOfMass { get; private set; }
    /// <summary>The cube's size, in metres.</summary>
    public float Size => Across * Spacing;
    /// <summary>The middle of the cube, in the parent's frame.</summary>
    public Vec3 Centre => Origin + new Vec3(0.5f, 0.5f, 0.5f) * Size;

    /// <summary>
    /// Makes the chunk for a blast. Parent holds the rock round the blast, Field is the blast, TargetMass the Mass the chunk should hold
    /// (what the crater removed, less what goes off as chips), Spacing the chunk's voxel spacing in metres, Seed the noise's.
    /// </summary>
    public static ChunkFill Build(VoxelBlock parent, BlastField field, double targetMass, float spacing, ulong seed)
    {
        var fill = new ChunkFill { Spacing = spacing, TargetMass = targetMass };
        float fs = spacing, p = parent.Spacing;
        float soft = SoftVoxels * fs;
        field.Bounds(out Vec3 lo, out Vec3 hi);
        // The edge may move by a parent voxel, but on a coarse parent (a planet's 50 m voxels) no more than a quarter of the blast's box.
        float boxSize = Math.Max(hi.X - lo.X, Math.Max(hi.Y - lo.Y, hi.Z - lo.Z));
        float deltaMax = Math.Min(Math.Max(p, 3f * fs), Math.Max(3f * fs, 0.25f * boxSize));

        // The cube: the blast's box, plus room for the edge to move out by Delta and the soft edge, up to a power of two.
        float margin = deltaMax + soft + 2f * fs;
        lo = new Vec3(lo.X - margin, lo.Y - margin, lo.Z - margin);
        hi = new Vec3(hi.X + margin, hi.Y + margin, hi.Z + margin);
        float size = Math.Max(hi.X - lo.X, Math.Max(hi.Y - lo.Y, hi.Z - lo.Z));
        int across = BodyResolution.MinVoxelsAcross;
        while (across * fs < size && across < (1 << 12)) across *= 2;
        var centre = new Vec3((lo.X + hi.X) * 0.5f, (lo.Y + hi.Y) * 0.5f, (lo.Z + hi.Z) * 0.5f);
        fill.Across = across;
        fill.Origin = centre - new Vec3(0.5f, 0.5f, 0.5f) * (across * fs);
        fill.Density = new byte[across * across * across];
        fill.Shares = new byte[parent.SlotCount][];
        for (int s = 0; s < fill.Shares.Length; s++) fill.Shares[s] = new byte[fill.Density.Length];

        // Everything the shape can touch: the parent's density there (with detail on the surface), and the field.
        float detail = 127f * 0.3f * Math.Max(0f, 1f - fs / p);
        uint detailSeed = BlastNoise.Fold(seed ^ 0xD37A11u);
        int x0 = Clamp((int)Math.Floor((lo.X - fill.Origin.X) / fs), across), x1 = Clamp((int)Math.Ceiling((hi.X - fill.Origin.X) / fs), across);
        int y0 = Clamp((int)Math.Floor((lo.Y - fill.Origin.Y) / fs), across), y1 = Clamp((int)Math.Ceiling((hi.Y - fill.Origin.Y) / fs), across);
        int z0 = Clamp((int)Math.Floor((lo.Z - fill.Origin.Z) / fs), across), z1 = Clamp((int)Math.Ceiling((hi.Z - fill.Origin.Z) / fs), across);
        float sharpen = p > CoarseRatio * fs ? p / fs : 1f;
        var index = new List<int>();
        var parentDensity = new List<float>();
        var distance = new List<float>();
        for (int z = z0; z <= z1; z++)
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            Vec3 q = fill.Position(x, y, z);
            float pd = parent.SampleDensity(q);
            if (pd <= 0f) continue;
            // A very coarse parent (a planet's 50 m voxels) spreads its surface over a whole voxel: a few metres below it the density is
            // barely over the surface level. At the chunk's fine spacing the same slope is steeper (127 per voxel), so rock is solid rock.
            if (sharpen > 1f) pd = Math.Min(255f, Math.Max(0f, VoxelBlock.SurfaceLevel + (pd - VoxelBlock.SurfaceLevel) * sharpen));
            float sd = field.Field(q, fs);
            if (sd > deltaMax + soft) continue;
            if (detail > 0f)
            {
                float weight = Math.Max(0f, 1f - Math.Abs(pd - VoxelBlock.SurfaceLevel) / VoxelBlock.VisibleRange);
                if (weight > 0f) pd = Math.Min(255f, Math.Max(0f, pd + detail * weight * DetailNoise(detailSeed, q, p, fs)));
            }
            index.Add((z * across + y) * across + x);
            parentDensity.Add(pd);
            distance.Add(sd);
        }

        // Move the edge until the Mass matches.
        double unit = VoxelBlock.FullVoxelMass(fs);
        double MassAt(float delta)
        {
            long units = 0;
            for (int i = 0; i < index.Count; i++)
            {
                int d = DensityOf(parentDensity[i], distance[i] - delta, soft);
                if (d > VoxelBlock.SurfaceLevel) units += d - VoxelBlock.SurfaceLevel;
            }
            return units / (double)VoxelBlock.VisibleRange * unit;
        }
        float low = -deltaMax, high = deltaMax;
        float best;
        if (MassAt(high) <= targetMass) best = high;
        else if (MassAt(low) >= targetMass) best = low;
        else
        {
            for (int it = 0; it < 30; it++)
            {
                float mid = (low + high) * 0.5f;
                if (MassAt(mid) < targetMass) low = mid; else high = mid;
            }
            best = Math.Abs(MassAt(low) - targetMass) <= Math.Abs(MassAt(high) - targetMass) ? low : high;
        }
        fill.Delta = best;

        // The voxels, then their shares and their Mass.
        double units2 = 0, cx = 0, cy = 0, cz = 0;
        var kept = new List<int>();
        for (int i = 0; i < index.Count; i++)
        {
            int d = DensityOf(parentDensity[i], distance[i] - best, soft);
            if (d <= 0) continue;
            fill.Density[index[i]] = (byte)d;
            kept.Add(index[i]);
            if (d <= VoxelBlock.SurfaceLevel) continue;
            int vx = index[i] % across, vy = index[i] / across % across, vz = index[i] / (across * across);
            Vec3 q = fill.Position(vx, vy, vz);
            double u = d - VoxelBlock.SurfaceLevel;
            units2 += u;
            cx += u * q.X; cy += u * q.Y; cz += u * q.Z;
        }
        fill.Mass = units2 / VoxelBlock.VisibleRange * unit;
        fill.CentreOfMass = units2 > 0 ? new Vec3((float)(cx / units2), (float)(cy / units2), (float)(cz / units2)) : fill.Centre;
        fill.FillShares(parent, kept, seed);
        return fill;
    }

    /// <summary>
    /// A chunk of exactly these voxels of the parent, at the parent's spacing, made wholly of one palette slot (the Vein and Seam charges'
    /// bodies: one element, isolated). Each voxel keeps its density; every other voxel of the cube is empty, so the surface runs round them.
    /// Empty (Mass 0) when no voxel holds rock.
    /// </summary>
    public static ChunkFill FromVoxels(VoxelBlock parent, IReadOnlyList<int> voxels, int slot)
    {
        float s = parent.Spacing;
        var fill = new ChunkFill { Spacing = s };
        int lx = int.MaxValue, ly = int.MaxValue, lz = int.MaxValue, hx = int.MinValue, hy = int.MinValue, hz = int.MinValue;
        foreach (int i in voxels)
        {
            int x = i % parent.Nx, y = i / parent.Nx % parent.Ny, z = i / (parent.Nx * parent.Ny);
            lx = Math.Min(lx, x); ly = Math.Min(ly, y); lz = Math.Min(lz, z);
            hx = Math.Max(hx, x); hy = Math.Max(hy, y); hz = Math.Max(hz, z);
        }
        if (voxels.Count == 0) { fill.Across = BodyResolution.MinVoxelsAcross; fill.Density = new byte[0]; fill.Shares = new byte[0][]; return fill; }
        // Two empty voxels on every side, so the surface closes round the edge voxels.
        int extent = Math.Max(hx - lx, Math.Max(hy - ly, hz - lz)) + 1 + 4;
        int across = BodyResolution.MinVoxelsAcross;
        while (across < extent && across < (1 << 12)) across *= 2;
        int ox = lx - (across - (hx - lx + 1)) / 2, oy = ly - (across - (hy - ly + 1)) / 2, oz = lz - (across - (hz - lz + 1)) / 2;
        fill.Across = across;
        fill.Origin = parent.Position(ox, oy, oz);
        fill.Density = new byte[across * across * across];
        int slots = Math.Max(parent.SlotCount, slot + 1);
        fill.Shares = new byte[slots][];
        for (int k = 0; k < slots; k++) fill.Shares[k] = new byte[fill.Density.Length];

        double unit = VoxelBlock.FullVoxelMass(s), units = 0, cx = 0, cy = 0, cz = 0;
        foreach (int i in voxels)
        {
            int x = i % parent.Nx, y = i / parent.Nx % parent.Ny, z = i / (parent.Nx * parent.Ny);
            int j = ((z - oz) * across + (y - oy)) * across + (x - ox);
            byte d = parent.Density[i];
            fill.Density[j] = d;
            fill.Shares[slot][j] = 255;
            if (d <= VoxelBlock.SurfaceLevel) continue;
            double u = d - VoxelBlock.SurfaceLevel;
            Vec3 q = parent.Position(x, y, z);
            units += u;
            cx += u * q.X; cy += u * q.Y; cz += u * q.Z;
        }
        fill.Mass = fill.TargetMass = units / VoxelBlock.VisibleRange * unit;
        fill.CentreOfMass = units > 0 ? new Vec3((float)(cx / units), (float)(cy / units), (float)(cz / units)) : fill.Centre;
        return fill;
    }

    /// <summary>Where voxel (x, y, z) sits, in the parent's frame.</summary>
    public Vec3 Position(int x, int y, int z) => Origin + new Vec3(x, y, z) * Spacing;

    /// <summary>A width-cubed piece of one layer (the density, or a slot's shares), the chunk of the grid at (hx, hy, hz).</summary>
    public byte[] Slice(byte[] layer, int hx, int hy, int hz, int width)
    {
        var piece = new byte[width * width * width];
        for (int z = 0; z < width; z++)
        for (int y = 0; y < width; y++)
        {
            int from = ((hz * width + z) * Across + hy * width + y) * Across + hx * width;
            Array.Copy(layer, from, piece, (z * width + y) * width, width);
        }
        return piece;
    }

    static int Clamp(int v, int across) => Math.Max(0, Math.Min(across - 1, v));

    /// <summary>One voxel's density: the parent's, cut off by the blast's soft edge (distance is the field's, less the edge's move).</summary>
    static int DensityOf(float parentDensity, float distance, float soft)
    {
        if (distance > soft) return 0;
        float shape = VoxelBlock.SurfaceLevel + VoxelBlock.VisibleRange * Math.Max(-1f, Math.Min(1f, -distance / soft));
        return (int)Math.Round(Math.Min(parentDensity, shape));
    }

    /// <summary>Surface noise for coarse parents: a few octaves, none finer than 3 of the chunk's voxels, the biggest a little under the parent's spacing.</summary>
    static float DetailNoise(uint seed, Vec3 q, float parentSpacing, float spacing)
    {
        float wavelength = 0.9f * parentSpacing, amplitude = 1f, sum = 0f, total = 0f;
        for (int k = 0; k < 3 && wavelength >= 3f * spacing; k++)
        {
            float inv = 1f / wavelength;
            sum += amplitude * BlastNoise.Value(seed + (uint)k * 131u, q.X * inv, q.Y * inv, q.Z * inv);
            total += amplitude;
            wavelength *= 0.5f;
            amplitude *= 0.5f;
        }
        return total > 0f ? sum / total : 0f;
    }

    /// <summary>The palette shares of the voxels that have rock: the parent's, blended, with a little noise on the veins when the parent was coarser.</summary>
    void FillShares(VoxelBlock parent, List<int> voxels, ulong seed)
    {
        int slots = Shares.Length;
        if (slots == 0) return;
        float jitter = 0.35f * Math.Max(0f, 1f - Spacing / parent.Spacing);
        uint shareSeed = BlastNoise.Fold(seed ^ 0x5A4E5u);
        float inv = 1f / Math.Max(Spacing * 3f, parent.Spacing * 0.7f);
        var raw = new float[slots];
        foreach (int i in voxels)
        {
            int vx = i % Across, vy = i / Across % Across, vz = i / (Across * Across);
            Vec3 q = Position(vx, vy, vz);
            float total = 0f, scaled = 0f;
            for (int s = 0; s < slots; s++)
            {
                float v = parent.SampleShare(s, q);
                total += v;
                if (jitter > 0f && s > 0) v *= 1f + jitter * BlastNoise.Value(shareSeed + (uint)s * 977u, q.X * inv, q.Y * inv, q.Z * inv);
                raw[s] = Math.Max(0f, v);
                scaled += raw[s];
            }
            if (total <= 0f || scaled <= 0f) continue;
            float k = total / scaled; // the slots still add up to what the parent's did
            for (int s = 0; s < slots; s++) Shares[s][i] = (byte)Math.Min(255f, Math.Round(raw[s] * k));
        }
    }
}
