using System;

/// <summary>
/// A box of a body's voxels copied out into plain arrays (the density, and the share of each palette slot), in the body's frame in metres. The
/// Charge launcher reads the rock round a blast into one of these, so what it removes and what it throws out are worked out without touching the
/// voxel trees. Voxel (x, y, z) holds the value the hull draws at Position(x, y, z), its lower corner, and the density between them is the blend
/// of the eight around it, the way the hull and BodyRaycast read it. Outside the box there is no rock.
/// </summary>
public sealed class VoxelBlock
{
    /// <summary>The density where the surface is drawn: at or below it there is no rock; a voxel at 255 holds its full Mass.</summary>
    public const int SurfaceLevel = 128;
    /// <summary>The density span above the surface level.</summary>
    public const float VisibleRange = 255 - SurfaceLevel;

    /// <summary>Where voxel (0, 0, 0) sits, in the body's frame.</summary>
    public readonly Vec3 Origin;
    /// <summary>Metres between voxels.</summary>
    public readonly float Spacing;
    public readonly int Nx, Ny, Nz;
    /// <summary>Density, 0 to 255, at index (z * Ny + y) * Nx + x.</summary>
    public readonly byte[] Density;
    /// <summary>Share of each palette slot, 0 to 255, in the same order. A slot may be left empty (null).</summary>
    public readonly byte[][] Shares;

    public VoxelBlock(Vec3 origin, float spacing, int nx, int ny, int nz, int slots)
    {
        Origin = origin;
        Spacing = spacing;
        Nx = nx; Ny = ny; Nz = nz;
        Density = new byte[nx * ny * nz];
        Shares = new byte[Math.Max(0, slots)][];
        for (int s = 0; s < Shares.Length; s++) Shares[s] = new byte[Density.Length];
    }

    public int Count => Density.Length;
    public int SlotCount => Shares.Length;
    public int Index(int x, int y, int z) => (z * Ny + y) * Nx + x;
    public Vec3 Position(int x, int y, int z) => Origin + new Vec3(x, y, z) * Spacing;

    /// <summary>The Mass a voxel of this spacing holds when it is full (10 Mass per cubic metre).</summary>
    public static double FullVoxelMass(double spacing) => BodyResolution.MassPerCubicMetre * spacing * spacing * spacing;

    /// <summary>The fraction of a full voxel's Mass a voxel of this density holds: the part above the surface level.</summary>
    public static float Visible(int density) => density <= SurfaceLevel ? 0f : (density - SurfaceLevel) / VisibleRange;

    public float DensityAt(int x, int y, int z) =>
        x < 0 || y < 0 || z < 0 || x >= Nx || y >= Ny || z >= Nz ? 0f : Density[Index(x, y, z)];

    /// <summary>The density at a point, blended from the eight voxels round it.</summary>
    public float SampleDensity(Vec3 p) => Sample(Density, p);

    /// <summary>The share of a palette slot at a point, blended the same way (0 for an empty slot).</summary>
    public float SampleShare(int slot, Vec3 p) => slot >= 0 && slot < Shares.Length && Shares[slot] != null ? Sample(Shares[slot], p) : 0f;

    float Sample(byte[] data, Vec3 p)
    {
        float gx = (p.X - Origin.X) / Spacing, gy = (p.Y - Origin.Y) / Spacing, gz = (p.Z - Origin.Z) / Spacing;
        int x = (int)Math.Floor(gx), y = (int)Math.Floor(gy), z = (int)Math.Floor(gz);
        float u = gx - x, v = gy - y, w = gz - z;
        float c00 = Lerp(At(data, x, y, z), At(data, x + 1, y, z), u);
        float c10 = Lerp(At(data, x, y + 1, z), At(data, x + 1, y + 1, z), u);
        float c01 = Lerp(At(data, x, y, z + 1), At(data, x + 1, y, z + 1), u);
        float c11 = Lerp(At(data, x, y + 1, z + 1), At(data, x + 1, y + 1, z + 1), u);
        return Lerp(Lerp(c00, c10, v), Lerp(c01, c11, v), w);
    }

    float At(byte[] data, int x, int y, int z) =>
        x < 0 || y < 0 || z < 0 || x >= Nx || y >= Ny || z >= Nz ? 0f : data[(z * Ny + y) * Nx + x];

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
