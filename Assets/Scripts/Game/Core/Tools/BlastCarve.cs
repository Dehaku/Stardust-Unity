using System;
using System.Collections.Generic;

/// <summary>What a blast takes out of a body's voxels (see BlastCarve.Removed).</summary>
public sealed class CarveResult
{
    /// <summary>The block's voxels the blast removes (every voxel with any rock in it whose value sits inside the blast), by block index.</summary>
    public readonly List<int> Indices = new List<int>();
    /// <summary>The Mass that leaves the body: the visible rock of those voxels, the same count the body's own ledger makes.</summary>
    public double Mass;
    /// <summary>Where that Mass is centred, in the body's frame (the block's origin when nothing is removed).</summary>
    public Vec3 CentreOfMass;
}

/// <summary>The crater: which of a body's voxels a blast removes, and how much Mass that is.</summary>
public static class BlastCarve
{
    /// <summary>
    /// The voxels of the block whose value sits inside the blast field (the field is sampled at the block's own spacing, so only the lumps its
    /// voxels can show count), and the Mass they hold. Setting those voxels to zero removes exactly that Mass from the body.
    /// </summary>
    public static CarveResult Removed(VoxelBlock block, BlastField field)
    {
        var result = new CarveResult { CentreOfMass = block.Origin };
        field.Bounds(out Vec3 lo, out Vec3 hi);
        float s = block.Spacing;
        int x0 = Math.Max(0, (int)Math.Floor((lo.X - block.Origin.X) / s)), x1 = Math.Min(block.Nx - 1, (int)Math.Ceiling((hi.X - block.Origin.X) / s));
        int y0 = Math.Max(0, (int)Math.Floor((lo.Y - block.Origin.Y) / s)), y1 = Math.Min(block.Ny - 1, (int)Math.Ceiling((hi.Y - block.Origin.Y) / s));
        int z0 = Math.Max(0, (int)Math.Floor((lo.Z - block.Origin.Z) / s)), z1 = Math.Min(block.Nz - 1, (int)Math.Ceiling((hi.Z - block.Origin.Z) / s));

        double unit = VoxelBlock.FullVoxelMass(s);
        double cx = 0, cy = 0, cz = 0;
        for (int z = z0; z <= z1; z++)
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int i = block.Index(x, y, z);
            int d = block.Density[i];
            if (d == 0) continue;
            Vec3 p = block.Position(x, y, z);
            if (field.Field(p, s) >= 0f) continue;
            result.Indices.Add(i);
            double m = VoxelBlock.Visible(d) * unit;
            if (m <= 0.0) continue;
            result.Mass += m;
            cx += m * p.X; cy += m * p.Y; cz += m * p.Z;
        }
        if (result.Mass > 0.0) result.CentreOfMass = new Vec3((float)(cx / result.Mass), (float)(cy / result.Mass), (float)(cz / result.Mass));
        return result;
    }
}
