using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// Puts the voxels of a chunk the Charge launcher threw out (a ChunkFill) into the new body's chunks, on the body's first frame: each chunk
/// gets its slice of the density and of every palette layer, packed the way Body Saves loads them (the whole tree set to the commonest value,
/// then the blocks that differ, a solid or empty region being one entry). Then the body is counted as usual, which gives it its real Mass and
/// centre of mass, and chunks of the grid with nothing in them are removed. Removes itself when it is done.
/// </summary>
[DisallowMultipleComponent]
public class ChunkFiller : MonoBehaviour
{
    ChunkFill fill;
    AsteroidBody body;
    readonly HashSet<VoxelGenerator> done = new HashSet<VoxelGenerator>();
    float started;

    /// <summary>Seconds it waits for a chunk's generator to be ready before it gives up.</summary>
    const float GiveUpSeconds = 20f;

    public void Set(ChunkFill chunkFill) => fill = chunkFill;

    void Update()
    {
        if (fill == null) { Destroy(this); return; }
        if (body == null) { body = GetComponent<AsteroidBody>(); started = Time.time; }
        body.RefreshChunks();
        if (body.Chunks.Count == 0) return;

        bool all = true;
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || done.Contains(g)) continue;
            if (TryFill(g)) done.Add(g); else all = false;
        }
        if (!all)
        {
            if (Time.time - started > GiveUpSeconds)
            {
                Debug.LogError($"[Charge] {name}: a chunk's voxels never became ready; the body is left empty.", this);
                Destroy(body.gameObject);
            }
            return;
        }

        body.NoteEdited();
        if (body.ChunksPerAxis > 1) body.RemoveEmptyChunksAfterCount(); else body.MarkForRecount();
        fill = null;
        Destroy(this);
    }

    static byte[] freshValues;
    static byte[] Fresh(int width)
    {
        int count = width * width * width;
        if (freshValues == null || freshValues.Length != count)
        {
            freshValues = new byte[count];
            for (int i = 0; i < count; i++) freshValues[i] = BodyFresh.Fresh;
        }
        return freshValues;
    }

    bool TryFill(VoxelGenerator g)
    {
        int perAxis = body.ChunksPerAxis;
        int width = fill.Across / perAxis;
        int depth = AsteroidCutter.EditDepth(g);
        if (g.GetBlockWidth(depth) != width || fill.Across % perAxis != 0)
        {
            Debug.LogError($"[Charge] {name}: a chunk is {g.GetBlockWidth(depth)} voxels wide, but the thrown rock was made for {width}. It is left empty.", this);
            return true;
        }
        if (!g.IsInitialized)
        {
            if (!g.HullGeneratorsWorking) g.GenerateBlock();
            if (!g.IsInitialized) return false;
        }

        Vector3Int hash = g.ChunkHash;
        bool octree = g.SubdivisionPower == 2;
        int half = NativeVoxelTree.INNERWIDTH / 2;
        var empty = new byte[width * width * width];
        int freshDimension = BodyFresh.Dimension(g);
        for (int layer = 0; layer < g.DimensionCount; layer++)
        {
            byte[] values;
            if (layer == 0) values = fill.Slice(fill.Density, hash.x, hash.y, hash.z, width);
            else if (layer == freshDimension) values = Fresh(width); // the thrown rock came from inside the body: its surface is freshly cut (one baseline entry, no voxels)
            else values = layer - 1 < fill.Shares.Length ? fill.Slice(fill.Shares[layer - 1], hash.x, hash.y, hash.z, width) : empty;

            byte baseline = VoxelOctree.Baseline(values);
            var entries = new List<(int x, int y, int z, byte depth, byte id)>();
            if (octree)
            {
                foreach (OctreeEntry e in VoxelOctree.Collapse(values, width, baseline)) entries.Add((e.X, e.Y, e.Z, e.Depth, e.Id));
            }
            else
            {
                for (int z = 0; z < width; z++)
                for (int y = 0; y < width; y++)
                for (int x = 0; x < width; x++)
                {
                    byte v = values[(z * width + y) * width + x];
                    if (v != baseline) entries.Add((x, y, z, (byte)depth, v));
                }
            }

            // The whole tree to the baseline first (one root entry), then every block that differs from it (see BodySaves).
            var native = new NativeArray<NativeVoxelModificationData_Inner>(entries.Count + 1, Allocator.TempJob);
            native[0] = new NativeVoxelModificationData_Inner { X = half, Y = half, Z = half, Depth = 0, ID = baseline };
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                float block = g.RootSize / (octree ? 1 << e.depth : width);
                native[i + 1] = new NativeVoxelModificationData_Inner
                {
                    X = NativeVoxelTree.ConvertLocalToInner((e.x + 0.5f) * block, g.RootSize),
                    Y = NativeVoxelTree.ConvertLocalToInner((e.y + 0.5f) * block, g.RootSize),
                    Z = NativeVoxelTree.ConvertLocalToInner((e.z + 0.5f) * block, g.RootSize),
                    Depth = e.depth, ID = e.id,
                };
            }
            g._SetVoxels_Inner(native, layer);
            native.Dispose();
        }
        g.SetAllRegionsDirty();
        return true;
    }
}
