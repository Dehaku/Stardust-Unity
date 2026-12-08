using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// Measures a body's cross-section on a plane from its voxels (LaserSection): the plane is laid out as a grid of square cells, and each cell is
/// rock when the voxel nearest its centre is above the surface level. Only the chunks the plane crosses are read, and only the cells inside
/// each chunk's box, so the cost is a few thousand voxel reads, a millisecond or two, whatever the body's size.
///
/// Everything here is in the body's own space (CLAUDE.md, Floating origin): the plane is a point and a normal in it, the grid's axes come from
/// the normal alone (Basis), and the section is in the body's units. Multiply an area by AreaScale for square metres.
/// A chunk whose voxels can't be read this frame (a Voxelica job is writing them) makes the result incomplete: measure again soon.
/// </summary>
public static class LaserSampler
{
    static readonly Vector3[] cornerScratch = new Vector3[8];

    /// <summary>The grid's two axes in the plane, from the plane's normal alone (so a cut always draws the same way): U, V and the normal form a right-handed set.</summary>
    public static void Basis(Vector3 normal, out Vector3 u, out Vector3 v)
    {
        Vector3 n = normal.normalized;
        Vector3 reference = Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right;
        u = Vector3.Cross(reference, n).normalized;
        v = Vector3.Cross(n, u);
    }

    /// <summary>Square metres per square body unit (the body's scale squared; 1 for the usual unscaled body).</summary>
    public static float AreaScale(AsteroidBody body)
    {
        if (body == null) return 1f;
        float s = body.transform.lossyScale.x;
        return s * s;
    }

    /// <summary>The body's chunks' box in the body's space: a box round every chunk, cut down to what the body can reach when it is a generated asteroid (a streamed body's bounding radius).</summary>
    public static bool BodyBox(AsteroidBody body, out Bounds box)
    {
        box = default;
        bool any = false;
        Vector3[] corners = cornerScratch;
        Transform t = body.transform;
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null) continue;
            BodyChunks.WorldCorners(g, corners);
            foreach (Vector3 c in corners)
            {
                Vector3 local = t.InverseTransformPoint(c);
                if (!any) { box = new Bounds(local, Vector3.zero); any = true; }
                else box.Encapsulate(local);
            }
        }
        if (!any) return false;
        if (body.TryGetComponent(out StreamedBody streamed) && streamed.Spec != null)
        {
            // Nothing of the body is past this cube round its root, however big the chunk grid is (a piece split off is a part of the same body).
            float reach = (float)streamed.Spec.BoundingRadius + 2f;
            var reachBox = new Bounds(Vector3.zero, Vector3.one * (2f * reach));
            Vector3 min = Vector3.Max(box.min, reachBox.min), max = Vector3.Min(box.max, reachBox.max);
            if (max.x > min.x && max.y > min.y && max.z > min.z) box.SetMinMax(min, max);
        }
        return true;
    }

    /// <summary>
    /// The body's cross-section on the plane through Point with Normal (body space). MaxCells caps the grid along its longer side (coarser
    /// cells on a big body). Complete is false when some chunk couldn't be read this frame.
    /// </summary>
    public static LaserSection Sample(AsteroidBody body, Vector3 point, Vector3 normal, int maxCells, out bool complete)
    {
        complete = true;
        if (body == null || !BodyBox(body, out Bounds box)) return LaserSection.Empty;
        normal.Normalize();
        Basis(normal, out Vector3 u, out Vector3 v);
        Transform bodyT = body.transform;

        // The grid covers the box's shadow on the plane.
        float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue, minN = float.MaxValue, maxN = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)) - point;
            float cu = Vector3.Dot(c, u), cv = Vector3.Dot(c, v), cn = Vector3.Dot(c, normal);
            minU = Mathf.Min(minU, cu); maxU = Mathf.Max(maxU, cu);
            minV = Mathf.Min(minV, cv); maxV = Mathf.Max(maxV, cv);
            minN = Mathf.Min(minN, cn); maxN = Mathf.Max(maxN, cn);
        }
        if (minN > 0f || maxN < 0f) return LaserSection.Empty; // the plane misses the box

        // The cell is the finest voxel of the chunks the plane crosses, or coarser when that would make too big a grid.
        var chunks = new System.Collections.Generic.List<ChunkRead>();
        float fine = float.MaxValue;
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !g.isActiveAndEnabled) continue;
            Matrix4x4 chunkToBody = bodyT.worldToLocalMatrix * g.transform.localToWorldMatrix;
            if (!Crosses(g, chunkToBody, point, normal, u, v)) continue;
            if (!BodyRaycast.Readable(g)) { complete = false; continue; }
            var read = new ChunkRead(g, chunkToBody);
            chunks.Add(read);
            fine = Mathf.Min(fine, read.VoxelInBody);
        }
        if (chunks.Count == 0) return LaserSection.Empty;
        float extent = Mathf.Max(maxU - minU, maxV - minV);
        float cell = Mathf.Max(fine, extent / Mathf.Max(8, maxCells));
        int width = Mathf.Max(1, Mathf.CeilToInt((maxU - minU) / cell)), height = Mathf.Max(1, Mathf.CeilToInt((maxV - minV) / cell));
        var rock = new bool[width * height];

        foreach (ChunkRead chunk in chunks) chunk.Fill(rock, width, height, point, u, v, minU, minV, cell);
        return new LaserSection(rock, width, height, cell, minU, minV);
    }

    /// <summary>Whether the plane passes through the chunk's box.</summary>
    static bool Crosses(VoxelGenerator g, Matrix4x4 chunkToBody, Vector3 point, Vector3 normal, Vector3 u, Vector3 v)
    {
        float s = g.RootSize, lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = chunkToBody.MultiplyPoint3x4(new Vector3((i & 1) * s, ((i >> 1) & 1) * s, ((i >> 2) & 1) * s)) - point;
            float d = Vector3.Dot(c, normal);
            lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d);
        }
        return lo <= 0f && hi >= 0f;
    }

    /// <summary>One chunk being read: its voxel grid and the way from the body's space into it.</summary>
    sealed class ChunkRead
    {
        readonly VoxelGenerator g;
        readonly Matrix4x4 chunkToBody, bodyToChunk;
        readonly int depth, width;
        readonly float voxel, root;
        /// <summary>A voxel's size in the body's space.</summary>
        public readonly float VoxelInBody;

        public ChunkRead(VoxelGenerator generator, Matrix4x4 toBody)
        {
            g = generator;
            chunkToBody = toBody;
            bodyToChunk = toBody.inverse;
            depth = AsteroidCutter.EditDepth(g);
            width = g.GetBlockWidth(depth);
            voxel = g.GetVoxelSize(depth);
            root = g.RootSize;
            VoxelInBody = voxel * toBody.MultiplyVector(Vector3.right).magnitude;
        }

        /// <summary>Marks the cells (of the grid whose lower corner is at MinU, MinV in the plane) that are rock in this chunk.</summary>
        public void Fill(bool[] rock, int gridWidth, int gridHeight, Vector3 point, Vector3 u, Vector3 v, float minU, float minV, float cell)
        {
            // The cells whose centres can lie in the chunk's box: the box's corners' shadow on the plane.
            float loU = float.MaxValue, hiU = float.MinValue, loV = float.MaxValue, hiV = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = chunkToBody.MultiplyPoint3x4(new Vector3((i & 1) * root, ((i >> 1) & 1) * root, ((i >> 2) & 1) * root)) - point;
                float cu = Vector3.Dot(c, u), cv = Vector3.Dot(c, v);
                loU = Mathf.Min(loU, cu); hiU = Mathf.Max(hiU, cu);
                loV = Mathf.Min(loV, cv); hiV = Mathf.Max(hiV, cv);
            }
            int i0 = Mathf.Max(0, Mathf.FloorToInt((loU - minU) / cell)), i1 = Mathf.Min(gridWidth - 1, Mathf.CeilToInt((hiU - minU) / cell));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((loV - minV) / cell)), j1 = Mathf.Min(gridHeight - 1, Mathf.CeilToInt((hiV - minV) / cell));
            NativeVoxelTree density = g.Data[0];
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    Vector3 p = point + u * (minU + (i + 0.5f) * cell) + v * (minV + (j + 0.5f) * cell);
                    Vector3 q = bodyToChunk.MultiplyPoint3x4(p);
                    if (q.x < 0f || q.y < 0f || q.z < 0f || q.x >= root || q.y >= root || q.z >= root) continue;
                    // A voxel's value sits at its lower corner, so the nearest value is at the rounded index.
                    int x = Mathf.Clamp(Mathf.RoundToInt(q.x / voxel), 0, width - 1);
                    int y = Mathf.Clamp(Mathf.RoundToInt(q.y / voxel), 0, width - 1);
                    int z = Mathf.Clamp(Mathf.RoundToInt(q.z / voxel), 0, width - 1);
                    int ix = NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * voxel, root);
                    int iy = NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * voxel, root);
                    int iz = NativeVoxelTree.ConvertLocalToInner((z + 0.5f) * voxel, root);
                    if (density._PeekVoxelId_InnerCoordinate(ix, iy, iz, (byte)depth) > AsteroidBody.SurfaceLevel) rock[j * gridWidth + i] = true;
                }
        }
    }
}
