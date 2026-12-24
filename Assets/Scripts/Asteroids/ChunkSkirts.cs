using System.Collections.Generic;
using Fraktalia.Core.Collections;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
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
/// Where a patch of fine voxels (LocalDetail) meets wide ones, both get the same. Their surfaces agree at the wide voxels' corners and differ a little
/// between them, so those skirts are shorter. Between two patches there is no crack.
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
    /// <summary>The same between fine and wide voxels at the same LOD, in wide ones.</summary>
    public static float FineDepthInVoxels = 0.4f;

    struct Saved { public int vertices, triangles; }
    static readonly Dictionary<NativeMeshData, Saved> saved = new Dictionary<NativeMeshData, Saved>();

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
        using (Marker.Auto()) Build(hull, cellIndex, data);
    }

    static void Build(ModularUniformVisualHull hull, int cellIndex, NativeMeshData data)
    {
        VoxelGenerator engine = hull.engine;
        if (engine == null || (engine.Neighbours == null && hull.Covered == null)) return;
        int vertexCount = data.verticeArray.Length;
        int triangleCount = data.triangleArray_original.Length;
        if (vertexCount == 0 || triangleCount == 0 || data.normalArray.Length != vertexCount) return;

        // Which of the cell's faces lie on a chunk border with a linked neighbour, and how deep their skirts go.
        bool patch = hull.IsPatch(cellIndex);
        float cellSize = hull.CellSizeOf(cellIndex);
        float voxel = engine.RootSize / Mathf.Max(1, hull.Cell_Subdivision * hull.width);
        Vector3 start = data.positionOffset[0];
        int ownLod = Mathf.Max(0, hull.CurrentLOD);
        float eps = patch ? cellSize / ModularUniformVisualHull.PatchWidth * 0.01f : voxel * 1e-3f;
        Span6 faces = default;
        bool any = false;
        for (int axis = 0; axis < 3; axis++)
        {
            for (int side = 0; side < 2; side++)
            {
                float plane = side == 0 ? 0f : engine.RootSize;
                bool onBorder = side == 0 ? start[axis] < eps : start[axis] + cellSize > engine.RootSize - eps;
                bool beyondFine = false;
                if (patch)
                {
                    // The voxel past the middle of this face: when it is split too, another patch goes on from there.
                    Vector3 past = start + Vector3.one * (cellSize * 0.5f);
                    past[axis] = start[axis] + (side == 0 ? -0.01f : 1.01f) * cellSize;
                    beyondFine = ModularUniformVisualHull.CoveredAt != null && ModularUniformVisualHull.CoveredAt(engine, Mathf.FloorToInt(past.x / voxel), Mathf.FloorToInt(past.y / voxel), Mathf.FloorToInt(past.z / voxel));
                }
                if (!onBorder)
                {
                    if (!patch || beyondFine) continue;
                    faces.Set(axis * 2 + side, start[axis] + side * cellSize, FineDepthInVoxels * voxel);
                    any = true;
                    continue;
                }
                if (engine.Neighbours == null) continue;
                Vector3Int offset = Vector3Int.zero;
                offset[axis] = side == 0 ? -1 : 1;
                VoxelGenerator neighbour = engine.Neighbours[BodyChunks.NeighbourIndex(offset)];
                if (neighbour == null) continue;
                int lod = Mathf.Max(ownLod, Mathf.Max(0, neighbour.CurrentLOD));
                if (beyondFine && neighbour.CurrentLOD <= 0) continue; // two patches: a skirt would only show in a hole across the border
                faces.Set(axis * 2 + side, plane, (patch && lod == 0 ? FineDepthInVoxels : DepthInVoxels) * voxel * (1 << lod));
                any = true;
            }
        }
        bool holes = !patch && hull.SkipAt != null && hull.Covered != null && ownLod == 0;
        if (!any && !holes) return;

        // Every triangle edge with both ends on one of those faces.
        using var edges = new NativeList<Vector3Int>(256, Allocator.TempJob);
        new FindEdgesJob { Vertices = data.verticeArray.AsArray(), Triangles = data.triangleArray_original.AsArray(), Faces = faces, Eps = eps, Edges = edges }.Run();
        if (edges.Length == 0 && !holes) return;

        saved[data] = new Saved { vertices = vertexCount, triangles = triangleCount };
        float nudge = Mathf.Min(voxel * 0.02f, 0.05f); // a hair into its own chunk, so two skirts on one border don't flicker against each other
        for (int i = 0; i < edges.Length; i++)
        {
            int face = edges[i].z;
            Skirt(data, edges[i].x, edges[i].y, face / 2, face % 2 == 0 ? 1f : -1f, faces.Depth(face), nudge, vertexCount, patch ? engine : null);
        }
        if (!holes) return;

        // Where this cell's surface ends at a split voxel, its edges lie on a plane between two voxels, one of them left out.
        for (int t = 0; t < triangleCount; t++)
        {
            int a = data.triangleArray_original[t], b = data.triangleArray_original[t % 3 == 2 ? t - 2 : t + 1];
            Vector3 pa = data.verticeArray[a], pb = data.verticeArray[b], middle = (pa + pb) * (0.5f / voxel);
            for (int axis = 0; axis < 3; axis++)
            {
                int k = Mathf.RoundToInt(pa[axis] / voxel);
                if (Mathf.Abs(pa[axis] - k * voxel) > eps || Mathf.Abs(pb[axis] - k * voxel) > eps) continue;
                var high = new Vector3Int(Mathf.FloorToInt(middle.x), Mathf.FloorToInt(middle.y), Mathf.FloorToInt(middle.z));
                high[axis] = k;
                Vector3Int low = high;
                low[axis] = k - 1;
                bool fineHigh = ModularUniformVisualHull.CoveredAt(engine, high.x, high.y, high.z), fineLow = ModularUniformVisualHull.CoveredAt(engine, low.x, low.y, low.z);
                if (fineHigh != fineLow) Skirt(data, a, b, axis, fineLow ? 1f : -1f, FineDepthInVoxels * voxel, nudge, vertexCount, engine);
            }
        }
    }

    static bool Rock(VoxelGenerator g, Vector3 local)
    {
        if (!BodyRaycast.Readable(g)) return false;
        Vector3 at = Vector3.Max(Vector3.zero, Vector3.Min(local, Vector3.one * (g.RootSize * 0.9999f)));
        Vector3Int inner = VoxelGenerator.ConvertLocalToInner(at, g.RootSize);
        return g.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, 16) > AsteroidBody.SurfaceLevel;
    }

    /// <summary>
    /// One edge's skirt: a strip from it into the rock, within the plane across Axis; Sign is which way its own side lies. With Within, no deeper than that
    /// chunk has rock: at the rim of a cut or a hole a full one would come out on the other side.
    /// </summary>
    static void Skirt(NativeMeshData data, int a, int b, int axis, float sign, float depth, float nudge, int vertexCount, VoxelGenerator within)
    {
        // Against the surface normal, with the across-border part removed.
        Vector3 down = -(data.normalArray[a] + data.normalArray[b]).normalized;
        down[axis] = 0f;
        if (down.sqrMagnitude < 0.01f) return; // surface lying along the border plane
        down.Normalize();
        Vector3 inward = Vector3.zero;
        inward[axis] = sign * nudge;
        if (within != null)
        {
            Vector3 from = (data.verticeArray[a] + data.verticeArray[b]) * 0.5f + inward;
            for (int halved = 0; halved < 4 && !(Rock(within, from + down * depth) && Rock(within, from + down * (depth * 0.5f))); halved++) depth *= 0.5f;
        }
        down *= depth;

        int v = data.verticeArray.Length;
        AddVertex(data, a, vertexCount, data.verticeArray[a] + inward);
        AddVertex(data, b, vertexCount, data.verticeArray[b] + inward);
        AddVertex(data, b, vertexCount, data.verticeArray[b] + inward + down);
        AddVertex(data, a, vertexCount, data.verticeArray[a] + inward + down);
        data.triangleArray_original.Add(v); data.triangleArray_original.Add(v + 1); data.triangleArray_original.Add(v + 2);
        data.triangleArray_original.Add(v); data.triangleArray_original.Add(v + 2); data.triangleArray_original.Add(v + 3);
    }

    /// <summary>The edges on the faces, as (vertex, vertex, face). A job because a fine cell has tens of thousands of them to look through.</summary>
    [BurstCompile]
    struct FindEdgesJob : IJob
    {
        [ReadOnly] public NativeArray<Vector3> Vertices;
        [ReadOnly] public NativeArray<int> Triangles;
        public Span6 Faces;
        public float Eps;
        public NativeList<Vector3Int> Edges;

        public void Execute()
        {
            for (int f = 0; f < 6; f++)
            {
                if (!Faces.Has(f)) continue;
                int axis = f / 2;
                float plane = Faces.Plane(f);
                for (int t = 0; t + 2 < Triangles.Length; t += 3)
                {
                    int a = Triangles[t], b = Triangles[t + 1], c = Triangles[t + 2];
                    bool ia = Mathf.Abs(Vertices[a][axis] - plane) <= Eps, ib = Mathf.Abs(Vertices[b][axis] - plane) <= Eps, ic = Mathf.Abs(Vertices[c][axis] - plane) <= Eps;
                    if (ia && ib) Edges.Add(new Vector3Int(a, b, f));
                    if (ib && ic) Edges.Add(new Vector3Int(b, c, f));
                    if (ic && ia) Edges.Add(new Vector3Int(c, a, f));
                }
            }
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
