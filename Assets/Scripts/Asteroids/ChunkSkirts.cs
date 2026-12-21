using System.Collections.Generic;
using Fraktalia.Core.Collections;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// Skirts along the borders between chunks, to hide cracks where two chunks mesh at different LODs.
///
/// A chunk at a coarser LOD meshes its surface from fewer voxels, so where it meets a finer neighbour the two
/// surface edges don't quite line up and a thin crack opens. Voxelica's own fix (its Transvoxel module) is
/// marked by its author as unfinished, so instead each cell on a linked chunk border gets a skirt: every mesh
/// edge lying on that border is copied and extended a little way into the rock, in the border plane. Where the
/// neighbour's surface is lower, the skirt fills the gap; where it isn't, the skirt is hidden inside the rock.
///
/// The skirt's vertices copy their edge's normal (the surface's, facing out) and material layers, so it shades
/// like the rock around it; AsteroidOre.shader lights a face by its normal, not by which way it's wound.
///
/// Hooked in at Voxelica's mesh apply (ModularUniformVisualHull.BeforeCellApplied/AfterCellApplied, a Stardust
/// edit): the skirt is added just before a cell's mesh is written and taken out of the hull's data right after.
/// </summary>
public static class ChunkSkirts
{
    /// <summary>Turn skirts off (for comparison). Takes effect as cells rebuild.</summary>
    public static bool Enabled = true;
    /// <summary>Skirt depth in voxels of the coarser of the two chunks' LODs.</summary>
    public static float DepthInVoxels = 1.5f;

    struct Saved { public int vertices, triangles; }
    static readonly Dictionary<NativeMeshData, Saved> saved = new Dictionary<NativeMeshData, Saved>();
    static readonly List<(int a, int b, int axis, float sign, float depth)> edges = new List<(int, int, int, float, float)>();

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        ModularUniformVisualHull.BeforeCellApplied -= Before;
        ModularUniformVisualHull.BeforeCellApplied += Before;
        ModularUniformVisualHull.AfterCellApplied -= After;
        ModularUniformVisualHull.AfterCellApplied += After;
    }

    static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("Stardust.Skirts");

    static void Before(ModularUniformVisualHull hull, int cellIndex, NativeMeshData data)
    {
        ChunkCavity.Apply(data); // cavity first, so skirt vertices copy their edge's value (UV5)
        if (!Enabled) return;
        using (Marker.Auto()) Build(hull, data);
    }

    static void Build(ModularUniformVisualHull hull, NativeMeshData data)
    {
        VoxelGenerator engine = hull.engine;
        if (engine == null || engine.Neighbours == null) return;
        int vertexCount = data.verticeArray.Length;
        int triangleCount = data.triangleArray_original.Length;
        if (vertexCount == 0 || triangleCount == 0 || data.normalArray.Length != vertexCount) return;

        // Which of the cell's faces lie on a chunk border with a linked neighbour, and how deep their skirts go.
        float cellSize = engine.RootSize / Mathf.Max(1, hull.Cell_Subdivision);
        float voxel = cellSize / Mathf.Max(1, hull.width);
        Vector3 start = data.positionOffset[0];
        int ownLod = Mathf.Max(0, hull.CurrentLOD);
        float eps = voxel * 1e-3f;
        Span6 faces = default;
        bool any = false;
        for (int axis = 0; axis < 3; axis++)
        {
            for (int side = 0; side < 2; side++)
            {
                float plane = side == 0 ? 0f : engine.RootSize;
                bool onBorder = side == 0 ? start[axis] < eps : start[axis] + cellSize > engine.RootSize - eps;
                if (!onBorder) continue;
                Vector3Int offset = Vector3Int.zero;
                offset[axis] = side == 0 ? -1 : 1;
                VoxelGenerator neighbour = engine.Neighbours[BodyChunks.NeighbourIndex(offset)];
                if (neighbour == null) continue;
                int lod = Mathf.Max(ownLod, Mathf.Max(0, neighbour.CurrentLOD));
                faces.Set(axis * 2 + side, plane, DepthInVoxels * voxel * (1 << lod));
                any = true;
            }
        }
        if (!any) return;

        // Every triangle edge with both ends on one of those faces.
        edges.Clear();
        for (int t = 0; t + 2 < triangleCount; t += 3)
        {
            for (int e = 0; e < 3; e++)
            {
                int a = data.triangleArray_original[t + e];
                int b = data.triangleArray_original[t + (e + 1) % 3];
                Vector3 pa = data.verticeArray[a], pb = data.verticeArray[b];
                for (int f = 0; f < 6; f++)
                {
                    if (!faces.Has(f)) continue;
                    int axis = f / 2;
                    float plane = faces.Plane(f);
                    if (Mathf.Abs(pa[axis] - plane) > eps || Mathf.Abs(pb[axis] - plane) > eps) continue;
                    edges.Add((a, b, axis, f % 2 == 0 ? 1f : -1f, faces.Depth(f)));
                }
            }
        }
        if (edges.Count == 0) return;

        saved[data] = new Saved { vertices = vertexCount, triangles = triangleCount };
        float nudge = voxel * 0.02f; // a hair into its own chunk, so two skirts on one border don't flicker against each other
        foreach (var (a, b, axis, sign, depth) in edges)
        {
            // Into the rock, within the border plane: against the surface normal, with the across-border part removed.
            Vector3 normal = (data.normalArray[a] + data.normalArray[b]).normalized;
            Vector3 down = -normal;
            down[axis] = 0f;
            if (down.sqrMagnitude < 0.01f) continue; // surface lying along the border plane
            down = down.normalized * depth;
            Vector3 inward = Vector3.zero;
            inward[axis] = sign * nudge;

            int v = data.verticeArray.Length;
            AddVertex(data, a, vertexCount, data.verticeArray[a] + inward);
            AddVertex(data, b, vertexCount, data.verticeArray[b] + inward);
            AddVertex(data, b, vertexCount, data.verticeArray[b] + inward + down);
            AddVertex(data, a, vertexCount, data.verticeArray[a] + inward + down);
            data.triangleArray_original.Add(v); data.triangleArray_original.Add(v + 1); data.triangleArray_original.Add(v + 2);
            data.triangleArray_original.Add(v); data.triangleArray_original.Add(v + 2); data.triangleArray_original.Add(v + 3);
        }
    }

    /// <summary>A copy of vertex <paramref name="from"/> (all its attributes) at a new position.</summary>
    static void AddVertex(NativeMeshData data, int from, int originalCount, Vector3 position)
    {
        int count = data.verticeArray.Length;
        data.verticeArray.Add(position);
        data.normalArray.Add(data.normalArray[from]);
        Copy(ref data.uvArray, from, count);
        Copy(ref data.uv2Array, from, count);
        Copy(ref data.uv3Array, from, count);
        Copy(ref data.uv4Array, from, count);
        Copy(ref data.uv5Array, from, count);
        Copy(ref data.uv6Array, from, count);
        Copy(ref data.uv7Array, from, count);
        Copy(ref data.uv8Array, from, count);
        Copy(ref data.tangentsArray, from, count);
        Copy(ref data.colorArray, from, count);
    }

    // Per-vertex arrays only: one that isn't as long as the vertex list (empty, or unused) is left alone, as the hull does.
    static void Copy<T>(ref FNativeList<T> list, int from, int vertexCount) where T : unmanaged
    {
        if (!list.IsCreated || list.Length != vertexCount) return;
        list.Add(list[from]);
    }

    static void After(ModularUniformVisualHull hull, int cellIndex, NativeMeshData data)
    {
        if (!saved.TryGetValue(data, out Saved s)) return;
        saved.Remove(data);
        int v = s.vertices;
        data.verticeArray.ResizeUninitialized(v);
        data.normalArray.ResizeUninitialized(v);
        data.triangleArray_original.ResizeUninitialized(s.triangles);
        Trim(ref data.uvArray, v); Trim(ref data.uv2Array, v); Trim(ref data.uv3Array, v); Trim(ref data.uv4Array, v);
        Trim(ref data.uv5Array, v); Trim(ref data.uv6Array, v); Trim(ref data.uv7Array, v); Trim(ref data.uv8Array, v);
        Trim(ref data.tangentsArray, v); Trim(ref data.colorArray, v);
    }

    static void Trim<T>(ref FNativeList<T> list, int length) where T : unmanaged
    {
        if (list.IsCreated && list.Length > length) list.ResizeUninitialized(length);
    }

    /// <summary>Six optional faces (axis * 2 + side): plane position and skirt depth.</summary>
    struct Span6
    {
        Vector3 planesLow, planesHigh, depthsLow, depthsHigh;
        int mask;
        public void Set(int f, float plane, float depth)
        {
            mask |= 1 << f;
            if (f % 2 == 0) { planesLow[f / 2] = plane; depthsLow[f / 2] = depth; }
            else { planesHigh[f / 2] = plane; depthsHigh[f / 2] = depth; }
        }
        public bool Has(int f) => (mask & (1 << f)) != 0;
        public float Plane(int f) => f % 2 == 0 ? planesLow[f / 2] : planesHigh[f / 2];
        public float Depth(int f) => f % 2 == 0 ? depthsLow[f / 2] : depthsHigh[f / 2];
    }
}
