using System.Collections.Generic;

/// <summary>One block of a chunk's octree that holds a single value: its place at its depth (x, y, z count blocks of that size) and the value.</summary>
public readonly struct OctreeEntry
{
    public readonly int X, Y, Z;
    public readonly byte Depth, Id;
    public OctreeEntry(int x, int y, int z, byte depth, byte id) { X = x; Y = y; Z = z; Depth = depth; Id = id; }
}

/// <summary>
/// Packs a chunk's voxel values (one layer) the way Voxelica takes them: the whole tree set to a baseline value first, then every block whose
/// voxels all hold one value, at the depth that covers it, if that value isn't the baseline. A solid or empty region is then a few entries
/// instead of one per voxel. The same packing Body Saves uses. Works for a chunk whose width is a power of two.
/// </summary>
public static class VoxelOctree
{
    /// <summary>The value most voxels hold (the lowest of any tie).</summary>
    public static byte Baseline(byte[] values)
    {
        var histogram = new int[256];
        foreach (byte v in values) histogram[v]++;
        int best = 0;
        for (int v = 1; v < 256; v++) if (histogram[v] > histogram[best]) best = v;
        return (byte)best;
    }

    /// <summary>The entries for a chunk of width x width x width voxels, index (z * width + y) * width + x, that differ from the baseline.</summary>
    public static List<OctreeEntry> Collapse(byte[] values, int width, byte baseline)
    {
        var entries = new List<OctreeEntry>();
        Collapse(values, width, 0, 0, 0, width, 0, baseline, entries);
        return entries;
    }

    static void Collapse(byte[] values, int width, int x0, int y0, int z0, int size, int depth, byte baseline, List<OctreeEntry> entries)
    {
        byte first = values[(z0 * width + y0) * width + x0];
        bool uniform = true;
        for (int z = z0; z < z0 + size && uniform; z++)
        for (int y = y0; y < y0 + size && uniform; y++)
        {
            int row = (z * width + y) * width;
            for (int x = x0; x < x0 + size; x++)
                if (values[row + x] != first) { uniform = false; break; }
        }
        if (uniform)
        {
            if (first != baseline) entries.Add(new OctreeEntry(x0 / size, y0 / size, z0 / size, (byte)depth, first));
            return;
        }
        int h = size / 2;
        for (int c = 0; c < 8; c++)
            Collapse(values, width, x0 + ((c & 1) != 0 ? h : 0), y0 + ((c & 2) != 0 ? h : 0), z0 + ((c & 4) != 0 ? h : 0), h, depth + 1, baseline, entries);
    }

    /// <summary>Writes the entries back out into a width-cubed array, for checking: the baseline everywhere, then each entry's block.</summary>
    public static byte[] Expand(IReadOnlyList<OctreeEntry> entries, int width, byte baseline)
    {
        var values = new byte[width * width * width];
        if (baseline != 0) for (int i = 0; i < values.Length; i++) values[i] = baseline;
        foreach (OctreeEntry e in entries)
        {
            int size = width >> e.Depth;
            for (int z = e.Z * size; z < (e.Z + 1) * size; z++)
            for (int y = e.Y * size; y < (e.Y + 1) * size; y++)
            for (int x = e.X * size; x < (e.X + 1) * size; x++)
                values[(z * width + y) * width + x] = e.Id;
        }
        return values;
    }
}
