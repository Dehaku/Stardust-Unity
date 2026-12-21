using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Modify;
using UnityEngine;

/// <summary>
/// Freshly cut rock. A body's rock is generated as weathered crust; wherever a tool cuts into it, the exposed surface is fresh, and that never fades.
///
/// Layout of a body chunk's Voxelica dimensions: 0 = shape (density), 1..N = one palette slot each (AsteroidOres.Dimension), N + 1 = freshness
/// (0 = crust, 255 = fresh), where N is the palette's slot count. Freshness is not a palette slot: no texture, no matter, not generated (it stays 0),
/// and it doesn't count toward the 12 slots. A generator that has only N + 1 dimensions (an older one) has no freshness: every call here then does nothing.
///
/// The mesh reads it through SurfaceModifier_MultiTexture_V2.FreshnessDimension into UV channel 5 .y (0..1); AsteroidOre.shader blends crust to fresh by it
/// (global _BodyFreshCuts). Tools mark it in the same edit that removes (or adds) rock, in the "set" mode, in a thin shell round the cut: all of it is in
/// the chunk's own space, so a floating-origin shift or a moving, spinning body changes nothing.
/// </summary>
public static class BodyFresh
{
    /// <summary>The freshness of a freshly cut voxel (crust is 0).</summary>
    public const byte Fresh = 255;

    /// <summary>How far past a cut the fresh shell reaches, in voxels.</summary>
    public const float ShellVoxels = 1.5f;

    /// <summary>The Voxelica dimension that holds freshness for a palette of this many slots.</summary>
    public static int DimensionFor(int slots) => slots + 1;

    /// <summary>The palette slots this chunk stores (its dimensions after the shape, less the freshness one).</summary>
    public static int SlotCount(VoxelGenerator g)
    {
        if (g == null || g.Data == null) return 0;
        int dimensions = g.Data.Length;
        int slots = Mathf.Min(AsteroidPalette.For(g).Length, AsteroidOres.MaxSlots);
        return Mathf.Clamp(Mathf.Min(slots, dimensions - 1), 0, AsteroidOres.MaxSlots);
    }

    /// <summary>The chunk's freshness dimension, or -1 when it has none.</summary>
    public static int Dimension(VoxelGenerator g)
    {
        if (g == null || g.Data == null) return -1;
        int d = DimensionFor(Mathf.Min(AsteroidPalette.For(g).Length, AsteroidOres.MaxSlots));
        return d < g.Data.Length ? d : -1;
    }

    /// <summary>Marks the sphere (world centre and radius) and a shell round it fresh, on every chunk the caller passes. Call with the same edit that cuts or fills it.</summary>
    public static void MarkSphere(VoxelGenerator g, Vector3 worldPoint, float worldRadius, int depth)
    {
        int d = Dimension(g);
        if (d < 0) return;
        float voxelWorld = g.RootSize * Mathf.Abs(g.transform.lossyScale.x) / (1 << depth);
        VoxelUtility.ModifyVoxelsSphere(g, worldPoint, Quaternion.identity, worldRadius + ShellVoxels * voxelWorld, depth, Fresh, VoxelModifyMode.Set, d);
    }

    /// <summary>Marks one voxel (chunk-local centre) and its six neighbours fresh. Cheap when the voxel already is.</summary>
    public static void MarkVoxel(VoxelGenerator g, Vector3 centre, int depth, float voxelSize)
    {
        int d = Dimension(g);
        if (d < 0) return;
        float root = g.RootSize;
        Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, root);
        if (g.Data[d]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth) >= Fresh) return;
        g._SetVoxel(centre, (byte)depth, Fresh, d);
        for (int axis = 0; axis < 3; axis++)
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 p = centre;
            p[axis] += sign * voxelSize;
            if (p[axis] < 0f || p[axis] >= root) continue;
            g._SetVoxel(p, (byte)depth, Fresh, d);
        }
    }

    /// <summary>Marks a voxel fresh by its index (and a voxel of the chunk beside it, when the index runs past the edge of the chunk: ignored).</summary>
    public static void MarkIndex(VoxelGenerator g, int x, int y, int z, int width, int depth, float voxelSize)
    {
        if (x < 0 || y < 0 || z < 0 || x >= width || y >= width || z >= width) return;
        int d = Dimension(g);
        if (d < 0) return;
        g._SetVoxel(new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize), (byte)depth, Fresh, d);
    }
}
