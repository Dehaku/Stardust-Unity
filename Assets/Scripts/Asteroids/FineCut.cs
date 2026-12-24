using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Modify;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// A sphere cut out of a chunk that has fine voxels (LocalDetail). Voxelica's own sphere edit works at one depth and empties whole voxels, which leaves
/// steps; here each fine voxel gets the density that puts the drawn surface on the sphere itself, a little uneven so it looks like broken rock. Coarse
/// voxels the sphere reaches (a body with as many fine cells as it may have) are emptied when their middle is inside it, as before.
/// </summary>
public static class FineCut
{
    /// <summary>How far the crater's wall wanders from a true sphere, as a share of its radius.</summary>
    public const float Roughness = 0.12f;

    /// <summary>Cuts the sphere (world space) out of the chunk and marks its wall freshly cut. The caller marks the body for a recount.</summary>
    public static void Sphere(VoxelGenerator g, Vector3 worldPoint, float worldRadius)
    {
        int depth = AsteroidCutter.EditDepth(g), levels = LocalDetail.LevelsOf(g), width = 1 << depth;
        float voxel = g.RootSize / width, scale = Mathf.Max(1e-6f, Mathf.Abs(g.transform.lossyScale.x)), radius = worldRadius / scale;
        Vector3 centre = g.transform.InverseTransformPoint(worldPoint);
        float reach = radius * (1f + Roughness) + voxel;
        Vector3Int lo = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((centre - Vector3.one * reach) / voxel));
        Vector3Int hi = Vector3Int.Min(Vector3Int.one * (width - 1), Vector3Int.FloorToInt((centre + Vector3.one * reach) / voxel));
        if (lo.x > hi.x || lo.y > hi.y || lo.z > hi.z) return;

        var coarse = new NativeList<Vector3Int>(64, Allocator.TempJob);
        var fine = new NativeList<Vector3Int>(64, Allocator.TempJob);
        for (int z = lo.z; z <= hi.z; z++)
        for (int y = lo.y; y <= hi.y; y++)
        for (int x = lo.x; x <= hi.x; x++)
            (LocalDetail.FineVoxel(g, x, y, z) ? ref fine : ref coarse).Add(new Vector3Int(x, y, z));
        var cut = new NativeList<NativeVoxelModificationData_Inner>(256, Allocator.TempJob);
        var fresh = new NativeList<NativeVoxelModificationData_Inner>(256, Allocator.TempJob);
        new SphereJob
        {
            Tree = g.Data[0], Coarse = coarse, Fine = fine, Cut = cut, Fresh = fresh, Centre = centre, Radius = radius, Voxel = voxel,
            Across = 1 << levels, Step = NativeVoxelTree.INNERWIDTH / width, Depth = (byte)depth, FineDepth = (byte)(depth + levels),
        }.Run();
        if (cut.Length > 0)
        {
            g._SetVoxels_Inner(cut.AsArray(), 0);
            int layer = BodyFresh.Dimension(g);
            if (layer >= 0 && fresh.Length > 0) g._SetVoxels_Inner(fresh.AsArray(), layer);
            Vector3 half = Vector3.one * (radius * (1f + Roughness) + voxel / (1 << levels));
            g.SupressPostProcess = true; // one rebuild is enough (VOXELICA.md)
            g.SetRegionsDirty(centre, half, half, 0);
        }
        coarse.Dispose(); fine.Dispose(); cut.Dispose(); fresh.Dispose();
    }

    [BurstCompile]
    struct SphereJob : IJob
    {
        [NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeList<Vector3Int> Coarse, Fine;
        public NativeList<NativeVoxelModificationData_Inner> Cut, Fresh;
        public Vector3 Centre;
        public float Radius, Voxel;
        public int Across, Step;
        public byte Depth, FineDepth;

        public void Execute()
        {
            for (int i = 0; i < Coarse.Length; i++)
            {
                Vector3Int v = Coarse[i];
                if ((((Vector3)v + Vector3.one * 0.5f) * Voxel - Centre).magnitude > Radius) continue;
                Put(ref Cut, v * Step, Step / 2, Depth, 0);
            }
            int part = Step / Across;
            float size = Voxel / Across;
            for (int i = 0; i < Fine.Length; i++)
            {
                Vector3Int v = Fine[i] * Step;
                // Only the part of the voxel the sphere reaches: a planet's wide voxel is 64 fine ones across.
                Vector3 from = (Centre - (Vector3)Fine[i] * Voxel) / size;
                float far = Radius * (1f + Roughness) / size + 3f;
                Vector3Int lo = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt(from - Vector3.one * far)), hi = Vector3Int.Min(Vector3Int.one * (Across - 1), Vector3Int.CeilToInt(from + Vector3.one * far));
                for (int z = lo.z; z <= hi.z; z++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    // Where the hull draws this voxel's value: its lower corner.
                    Vector3 p = (Vector3)Fine[i] * Voxel + new Vector3(x, y, z) * size - Centre;
                    float d = p.magnitude;
                    if (d > Radius * (1f + Roughness) + 2f * size) continue;
                    // Waves across the wall, by direction only, in the body's own space.
                    Vector3 u = d > 1e-4f ? p / d : Vector3.up;
                    float wave = Mathf.Sin(u.x * 7.1f + u.y * 3.7f + Centre.x) * Mathf.Sin(u.y * 6.3f - u.z * 4.9f + Centre.y) + 0.5f * Mathf.Sin(u.z * 13.7f + u.x * 9.1f + Centre.z);
                    float outside = d - Radius * (1f + Roughness * 0.66f * wave);
                    Vector3Int at = v + new Vector3Int(x, y, z) * part;
                    if (outside < 1.5f * size) Put(ref Fresh, at, part / 2, FineDepth, BodyFresh.Fresh);
                    int most = Mathf.Clamp(Mathf.RoundToInt(AsteroidBody.SurfaceLevel + outside / size * 64f), 0, 255);
                    if (most < Tree._PeekVoxelId_InnerCoordinate(at.x, at.y, at.z, 16)) Put(ref Cut, at, part / 2, FineDepth, most);
                }
            }
        }

        static void Put(ref NativeList<NativeVoxelModificationData_Inner> list, Vector3Int at, int half, byte depth, int id) =>
            list.Add(new NativeVoxelModificationData_Inner { X = at.x + half, Y = at.y + half, Z = at.z + half, Depth = depth, ID = id });
    }
}

/// <summary>
/// A crater that has to wait a few frames for its fine voxels (LocalDetail.Prepare). The place is kept in the chunk's own space, so the body may move, spin
/// and shift with the floating origin meanwhile. After a second it is cut with whatever voxels there are.
/// </summary>
public sealed class PendingCrater : MonoBehaviour
{
    const float GiveUpSeconds = 1f;
    VoxelGenerator chunk;
    Vector3 local;
    float radius, started;
    System.Action<AsteroidBody, float> onCut;

    /// <summary>
    /// Cuts a sphere (world space, this frame) out of the body the chunk belongs to: now when it can, else within a second. OnCut then gets the body and the
    /// Mass it counted just before.
    /// </summary>
    public static void Cut(VoxelGenerator chunk, Vector3 worldPoint, float radius, System.Action<AsteroidBody, float> onCut)
    {
        if (chunk == null) return;
        if (TryCut(chunk, worldPoint, radius, false, onCut)) return;
        var wait = chunk.gameObject.AddComponent<PendingCrater>();
        wait.chunk = chunk;
        wait.local = chunk.transform.InverseTransformPoint(worldPoint);
        wait.radius = radius;
        wait.onCut = onCut;
        wait.started = Time.time;
    }

    static bool TryCut(VoxelGenerator chunk, Vector3 world, float radius, bool force, System.Action<AsteroidBody, float> onCut)
    {
        AsteroidBody body = chunk.GetComponentInParent<AsteroidBody>();
        bool ready = LocalDetail.Prepare(body, world, radius);
        // Reading and cutting a chunk that is being written, or has edits waiting, would undo them.
        if (LocalDetail.Any(chunk) && (chunk.VoxelTreeDirty || !BodyRaycast.Readable(chunk))) return false;
        if (!ready && !force) return false;
        float before = body != null ? body.VisibleMass : 0f;
        if (AsteroidCutter.Cut(chunk, world, radius)) onCut?.Invoke(body, before);
        return true;
    }

    void Update()
    {
        bool late = Time.time - started > GiveUpSeconds;
        if (chunk == null || TryCut(chunk, chunk.transform.TransformPoint(local), radius, late, onCut) || Time.time - started > 5f * GiveUpSeconds) Destroy(this);
    }
}
