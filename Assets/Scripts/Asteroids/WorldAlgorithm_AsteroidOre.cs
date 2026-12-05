using Fraktalia.Utility.NativeNoise;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Voxelica world algorithm that writes one palette slot's share (0-255) into a voxel dimension.
/// Put one under each World Algorithm Cluster for dimensions 1-6 (slot = dimension - 1).
/// Which matter a slot holds comes from the body's AsteroidPalette; how it's spread comes from
/// the Asteroid Ores object and the World Generator's seed.
/// </summary>
public class WorldAlgorithm_AsteroidOre : WorldAlgorithm
{
    [Tooltip("Palette slot this algorithm writes. 0 = the natural material, 1-5 = elements.")]
    [Range(0, AsteroidOres.MaxSlots - 1)] public int slot;

    public override JobHandle Apply(Vector3 hash, VoxelGenerator targetGenerator, ref JobHandle handle)
    {
        int width = targetGenerator.GetBlockWidth(Depth);
        var job = new AsteroidOreJob
        {
            Field = AsteroidOres.GetField(targetGenerator, ref worldGenerator.Permutation),
            Permutation = worldGenerator.Permutation,
            Slot = slot,
            Depth = (byte)Depth,
            Width = width,
            VoxelSize = targetGenerator.GetVoxelSize(Depth),
            RootSize = targetGenerator.RootSize,
            ChunkOrigin = BodyChunks.ChunkOrigin(targetGenerator),
            VoxelData = worldGenerator.modificationReservoir.GetDataArray(Depth, targetGenerator.SubdivisionPower),
        };
        return job.Schedule(width * width * width, 64, handle);
    }
}

[BurstCompile]
public struct AsteroidOreJob : IJobParallelFor
{
    public OreField Field;
    [ReadOnly] public PermutationTable_Native Permutation;
    public int Slot;
    public byte Depth;
    public int Width;
    public float VoxelSize;
    public float RootSize;
    /// <summary>Where this chunk's corner sits relative to the body's centre.</summary>
    public Vector3 ChunkOrigin;
    public NativeArray<NativeVoxelModificationData_Inner> VoxelData;

    public void Execute(int index)
    {
        int x = index % Width;
        int y = index / Width % Width;
        int z = index / (Width * Width);

        // Voxel centre in the chunk's local space, then relative to the body's centre (the body is centred on its chunk grid).
        Vector3 local = new Vector3((x + 0.5f) * VoxelSize, (y + 0.5f) * VoxelSize, (z + 0.5f) * VoxelSize);
        Vector3 fromCentre = local + ChunkOrigin;
        float share = Field.Sample(fromCentre, Slot, ref Permutation);

        NativeVoxelModificationData_Inner info;
        info.X = VoxelGenerator.ConvertLocalToInner(local.x, RootSize);
        info.Y = VoxelGenerator.ConvertLocalToInner(local.y, RootSize);
        info.Z = VoxelGenerator.ConvertLocalToInner(local.z, RootSize);
        info.Depth = Depth;
        info.ID = Mathf.Clamp(Mathf.RoundToInt(share * 255f), 0, 255);
        VoxelData[index] = info;
    }
}
