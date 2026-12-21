using Fraktalia.Core.Collections;
using Fraktalia.VoxelGen.Visualisation;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Per-vertex cavity (0 = open surface .. 1 = deep crevice) written to a cell's UV channel 5 .x, for AsteroidOre.shader's dark-crevice
/// option (global _BodyCavity). UV5 .y is the freshly-cut value (0 crust .. 1 fresh), which Voxelica's multi-texture pass
/// (SurfaceModifier_MultiTexture_V2.FreshnessDimension) writes before this runs: this class only ever writes .x and keeps .y.
/// Order: the hull's post-process modules (freshness .y, zeroed .x) -> ChunkSkirts.Before -> this (.x) -> skirts copy both.
///
/// Method, from the cell's own mesh (no voxel reads): for each vertex, how far its mesh neighbours lie above its tangent plane,
/// per unit of edge length, averaged over the 1-ring: mean of dot(normal, neighbour - vertex) / |neighbour - vertex|. That is the
/// sine of the angle the surface bends away from the tangent plane: about 0 on flat rock, negative on bumps (neighbours fall
/// away), positive in dents, cracks, cut holes and the creases between lumps. It is smoothed twice over the 1-ring (so it spans
/// a few voxels and doesn't flicker per triangle), then mapped to 0..1.
///
/// Voxelica's meshes don't share vertices (each triangle has its own three), so vertices are first welded by position (a Temp
/// hash map) and the work runs on the welded points; every copy of a point gets the same value, so it blends smoothly.
///
/// Cost: a weld pass plus three passes over the triangle edges in a Burst job run on the calling thread, with Temp scratch inside
/// the job: well under 0.1 ms for a few thousand vertices, no managed allocation.
///
/// Called from ChunkSkirts.Before (ahead of the skirts, so skirt vertices copy their edge's value). Mesh-local data only.
/// </summary>
public static class ChunkCavity
{
    /// <summary>Follows the Graphics toggle (BodyLook.Cavity). Takes effect as cells rebuild.</summary>
    public static bool Enabled => BodyLook.Cavity;
    /// <summary>Concavity (sine of the bend) below which a vertex counts as open.</summary>
    public const float Threshold = 0.01f;
    /// <summary>Gain from concavity above the threshold to cavity 0..1.</summary>
    public const float Gain = 5f;

    static bool failed;
    static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("Stardust.Cavity");

    /// <summary>Fill data.uv6Array with the cavity of the cell's vertices (before skirts are added).</summary>
    public static void Apply(NativeMeshData data)
    {
        if (!data.uv6Array.IsCreated) return;
        int vertexCount = data.verticeArray.Length;
        int triangleCount = data.triangleArray_original.Length;
        // Freshness is there when the multi-texture pass sized the list to the vertices; it is kept (only .x changes).
        bool hasFresh = vertexCount > 0 && data.uv6Array.Length == vertexCount;
        if (!Enabled || failed || vertexCount == 0 || triangleCount < 3 || data.normalArray.Length != vertexCount)
        {
            if (hasFresh) ZeroCavity(data);
            else if (data.uv6Array.Length != 0) data.uv6Array.Clear();
            return;
        }
        using (Marker.Auto())
        {
            try
            {
                if (!hasFresh)
                {
                    data.uv6Array.Clear();
                    data.uv6Array.Resize(vertexCount, NativeArrayOptions.ClearMemory); // no freshness: crust everywhere
                }
                new CavityJob
                {
                    Vertices = data.verticeArray.AsArray(),
                    Normals = data.normalArray.AsArray(),
                    Triangles = data.triangleArray_original.AsArray(),
                    Result = data.uv6Array.AsArray(),
                    Threshold = Threshold,
                    Gain = Gain,
                }.Run();
            }
            catch (System.Exception e)
            {
                failed = true; // don't spam every cell if the data can't be viewed
                if (hasFresh) ZeroCavity(data); else data.uv6Array.Clear();
                Debug.LogWarning("ChunkCavity disabled: " + e.Message);
            }
        }
    }

    /// <summary>Sets every vertex's cavity (.x) to 0 and keeps its freshness (.y).</summary>
    static void ZeroCavity(NativeMeshData data)
    {
        try { new ZeroCavityJob { Result = data.uv6Array.AsArray() }.Run(); }
        catch (System.Exception) { data.uv6Array.Clear(); }
    }

    [BurstCompile]
    struct ZeroCavityJob : IJob
    {
        public NativeArray<Vector4> Result;

        public void Execute()
        {
            for (int i = 0; i < Result.Length; i++) Result[i] = new Vector4(0f, Result[i].y, 0f, 0f);
        }
    }

    [BurstCompile]
    struct CavityJob : IJob
    {
        [ReadOnly] public NativeArray<Vector3> Vertices;
        [ReadOnly] public NativeArray<Vector3> Normals;
        [ReadOnly] public NativeArray<int> Triangles;
        public NativeArray<Vector4> Result; // reads .y (freshness) and writes .x
        public float Threshold, Gain;

        public void Execute()
        {
            int n = Vertices.Length;
            int tris = Triangles.Length - Triangles.Length % 3;

            // Voxelica's meshes don't share vertices: every triangle has its own three, so a "1-ring" would only be the
            // triangle itself and the value would change per triangle (flat dark patches). Weld by position first: each
            // vertex gets a group (the point it sits on), and the work runs on groups.
            var group = new NativeArray<int>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var lookup = new NativeHashMap<long, int>(n, Allocator.Temp);
            int groups = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = Vertices[i];
                long key = (((long)Mathf.RoundToInt(v.x * 1024f) & 0x1FFFFF) << 42)
                         | (((long)Mathf.RoundToInt(v.y * 1024f) & 0x1FFFFF) << 21)
                         | ((long)Mathf.RoundToInt(v.z * 1024f) & 0x1FFFFF);
                if (!lookup.TryGetValue(key, out int g)) { g = groups++; lookup.Add(key, g); }
                group[i] = g;
            }

            var position = new NativeArray<Vector3>(groups, Allocator.Temp, NativeArrayOptions.ClearMemory);
            var normal = new NativeArray<Vector3>(groups, Allocator.Temp, NativeArrayOptions.ClearMemory);
            for (int i = 0; i < n; i++) { position[group[i]] = Vertices[i]; normal[group[i]] += Normals[i]; }
            for (int g = 0; g < groups; g++) normal[g] = normal[g].normalized;

            var value = new NativeArray<float>(groups, Allocator.Temp, NativeArrayOptions.ClearMemory);
            var count = new NativeArray<float>(groups, Allocator.Temp, NativeArrayOptions.ClearMemory);
            var next = new NativeArray<float>(groups, Allocator.Temp, NativeArrayOptions.ClearMemory);

            // Concavity per point: mean over its edges of dot(normal, edge) / |edge|. (An edge shared by two triangles is
            // visited twice; every edge is, so the mean is unchanged.)
            for (int t = 0; t < tris; t += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    int ia = Triangles[t + e], ib = Triangles[t + (e + 1) % 3];
                    if ((uint)ia >= (uint)n || (uint)ib >= (uint)n) continue;
                    int a = group[ia], b = group[ib];
                    if (a == b) continue;
                    Vector3 d = position[b] - position[a];
                    float len = d.magnitude;
                    if (len < 1e-6f) continue;
                    value[a] += Vector3.Dot(normal[a], d) / len;
                    value[b] -= Vector3.Dot(normal[b], d) / len;
                    count[a] += 1f;
                    count[b] += 1f;
                }
            }
            for (int g = 0; g < groups; g++) value[g] = count[g] > 0f ? value[g] / count[g] : 0f;

            // Two 1-ring smoothing passes: half own value, half the neighbours' mean.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int g = 0; g < groups; g++) next[g] = 0f;
                for (int t = 0; t < tris; t += 3)
                {
                    for (int e = 0; e < 3; e++)
                    {
                        int ia = Triangles[t + e], ib = Triangles[t + (e + 1) % 3];
                        if ((uint)ia >= (uint)n || (uint)ib >= (uint)n) continue;
                        int a = group[ia], b = group[ib];
                        if (a == b) continue;
                        next[a] += value[b];
                        next[b] += value[a];
                    }
                }
                for (int g = 0; g < groups; g++)
                    value[g] = count[g] > 0f ? 0.5f * value[g] + 0.5f * (next[g] / count[g]) : value[g];
            }

            for (int i = 0; i < n; i++)
            {
                float c = (value[group[i]] - Threshold) * Gain;
                Result[i] = new Vector4(c < 0f ? 0f : (c > 1f ? 1f : c), Result[i].y, 0f, 0f);
            }
        }
    }
}
