using System.Collections.Generic;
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
///
/// A slot's share depends on every slot before it (they claim rock in order, slot 0 gets the rest), so working each slot out on its
/// own repeats the earlier slots' noise. Instead the first slot's pass on a chunk works out every slot's share in one go and keeps them;
/// the other slots' passes (Voxelica runs one cluster after another) copy theirs, and the last one frees them.
/// </summary>
public class WorldAlgorithm_AsteroidOre : WorldAlgorithm
{
    [Tooltip("Palette slot this algorithm writes. 0 = the natural material, 1-5 = elements.")]
    [Range(0, AsteroidOres.MaxSlots - 1)] public int slot;

    /// <summary>Every slot's share for one chunk's generation pass, until every slot's pass has taken its own.</summary>
    sealed class Shares
    {
        public NativeArray<byte> Ids; // slot-major: Ids[slot * Count + voxel]
        public int Count, Width, Slots, Seed;
        public Vector3 ChunkOrigin;
        public float BodyRadius;
        public int Wanted, Taken; // bit masks of slots
        public JobHandle Last;
    }

    static readonly Dictionary<VoxelGenerator, Shares> shares = new Dictionary<VoxelGenerator, Shares>();
    static readonly List<VoxelGenerator> gone = new List<VoxelGenerator>();

    public override JobHandle Apply(Vector3 hash, VoxelGenerator targetGenerator, ref JobHandle handle)
    {
        int width = targetGenerator.GetBlockWidth(Depth);
        OreField field = AsteroidOres.GetField(targetGenerator, ref worldGenerator.Permutation);
        var voxelData = worldGenerator.modificationReservoir.GetDataArray(Depth, targetGenerator.SubdivisionPower);
        float voxelSize = targetGenerator.GetVoxelSize(Depth);
        Vector3 chunkOrigin = BodyChunks.ChunkOrigin(targetGenerator);
        int slots = Mathf.Min(field.SlotCount, AsteroidOres.MaxSlots);

        if (slot >= slots)
        {
            // Not in this body's palette: nothing of it anywhere.
            return new AsteroidOreJob
            {
                Field = field, Permutation = worldGenerator.Permutation, Slot = slot, Depth = (byte)Depth, Width = width, VoxelSize = voxelSize,
                RootSize = targetGenerator.RootSize, ChunkOrigin = chunkOrigin, VoxelData = voxelData,
            }.Schedule(width * width * width, 64, handle);
        }

        Forget(null);
        int bit = 1 << slot;
        shares.TryGetValue(targetGenerator, out Shares s);
        if (s != null && ((s.Taken & bit) != 0 || s.Width != width || s.Slots != slots || s.Seed != worldGenerator.Permutation.Seed ||
                          s.ChunkOrigin != chunkOrigin || s.BodyRadius != field.BodyRadius))
        {
            Forget(targetGenerator); // a new pass (or the chunk changed): work them out again
            s = null;
        }
        if (s == null)
        {
            int count = width * width * width;
            s = new Shares
            {
                Ids = new NativeArray<byte>(count * slots, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                Count = count, Width = width, Slots = slots, Seed = worldGenerator.Permutation.Seed, ChunkOrigin = chunkOrigin,
                BodyRadius = field.BodyRadius, Wanted = WantedSlots(slots) | bit,
            };
            handle = new AsteroidSharesJob
            {
                Field = field, Permutation = worldGenerator.Permutation, Width = width, VoxelSize = voxelSize, ChunkOrigin = chunkOrigin,
                Slots = slots, Ids = s.Ids,
            }.Schedule(count, 64, handle);
            shares[targetGenerator] = s;
        }

        s.Last = new AsteroidOreCopyJob
        {
            Ids = s.Ids, Offset = slot * s.Count, Depth = (byte)Depth, Width = width, VoxelSize = voxelSize, RootSize = targetGenerator.RootSize,
            VoxelData = voxelData,
        }.Schedule(s.Count, 64, handle);
        s.Taken |= bit;
        JobHandle result = s.Last;
        if ((s.Taken & s.Wanted) == s.Wanted) Forget(targetGenerator);
        return result;
    }

    /// <summary>The slots below slots that an enabled ore pass of this world generator writes.</summary>
    int WantedSlots(int slots)
    {
        int mask = 0;
        if (worldGenerator.AlgorithmCluster == null) return mask;
        foreach (WorldAlgorithmCluster cluster in worldGenerator.AlgorithmCluster)
        {
            if (cluster == null) continue;
            foreach (WorldAlgorithm algorithm in cluster.Algorithms)
                if (algorithm is WorldAlgorithm_AsteroidOre ore && !ore.Disabled && ore.slot < slots) mask |= 1 << ore.slot;
        }
        return mask;
    }

    /// <summary>Frees one chunk's kept shares (once the jobs reading them finish), or with null those of chunks that are gone.</summary>
    static void Forget(VoxelGenerator generator)
    {
        if (generator != null)
        {
            if (shares.TryGetValue(generator, out Shares s)) { s.Ids.Dispose(s.Last); shares.Remove(generator); }
            return;
        }
        if (shares.Count == 0) return;
        gone.Clear();
        foreach (var kv in shares) if (kv.Key == null) gone.Add(kv.Key);
        foreach (VoxelGenerator g in gone) { shares[g].Last.Complete(); shares[g].Ids.Dispose(); shares.Remove(g); }
    }
}

/// <summary>Every palette slot's share of each voxel of a chunk, as voxel IDs (0-255), slot-major.</summary>
[BurstCompile]
public struct AsteroidSharesJob : IJobParallelFor
{
    public OreField Field;
    [ReadOnly] public PermutationTable_Native Permutation;
    public int Width, Slots;
    public float VoxelSize;
    /// <summary>Where this chunk's corner sits relative to the body's centre.</summary>
    public Vector3 ChunkOrigin;
    [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<byte> Ids;

    public void Execute(int index)
    {
        int x = index % Width;
        int y = index / Width % Width;
        int z = index / (Width * Width);
        Vector3 local = new Vector3((x + 0.5f) * VoxelSize, (y + 0.5f) * VoxelSize, (z + 0.5f) * VoxelSize);
        Field.SampleAll(local + ChunkOrigin, ref Permutation, out Vector4 a, out Vector4 b, out Vector4 c);
        int count = Width * Width * Width;
        for (int s = 0; s < Slots; s++)
            Ids[s * count + index] = (byte)Mathf.Clamp(Mathf.RoundToInt(OreField.Slot(s, a, b, c) * 255f), 0, 255);
    }
}

/// <summary>Writes one slot's kept shares into Voxelica's edit entries for its dimension.</summary>
[BurstCompile]
public struct AsteroidOreCopyJob : IJobParallelFor
{
    [ReadOnly] public NativeArray<byte> Ids;
    public int Offset;
    public byte Depth;
    public int Width;
    public float VoxelSize;
    public float RootSize;
    public NativeArray<NativeVoxelModificationData_Inner> VoxelData;

    public void Execute(int index)
    {
        int x = index % Width;
        int y = index / Width % Width;
        int z = index / (Width * Width);
        NativeVoxelModificationData_Inner info;
        info.X = VoxelGenerator.ConvertLocalToInner((x + 0.5f) * VoxelSize, RootSize);
        info.Y = VoxelGenerator.ConvertLocalToInner((y + 0.5f) * VoxelSize, RootSize);
        info.Z = VoxelGenerator.ConvertLocalToInner((z + 0.5f) * VoxelSize, RootSize);
        info.Depth = Depth;
        info.ID = Ids[Offset + index];
        VoxelData[index] = info;
    }
}

/// <summary>One slot's share of each voxel, worked out on its own (used for a slot the body's palette doesn't have: all 0).</summary>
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
