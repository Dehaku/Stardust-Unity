using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// Level of detail for voxel bodies, per chunk. A chunk within Full Detail Distance of a viewer (the camera,
/// and every Grinder, so whatever the grinder is touching stays exact) meshes at full detail; each doubling
/// of the distance beyond that halves the detail (LOD 1 meshes every 2nd voxel, LOD 2 every 4th, ...), up to
/// Max LOD. Fewer triangles to draw, and a far chunk rebuilds faster. The voxel data itself is untouched:
/// edits, counting and splitting always see full detail.
///
/// A chunk that changes LOD rebuilds; so do the border cells of its neighbours, whose skirts (ChunkSkirts)
/// depend on the coarser of the two LODs. Colliders follow the mesh, so far chunks collide coarsely.
/// </summary>
public class VoxelLod : MonoBehaviour
{
    [SerializeField] bool lodEnabled = true;
    [Tooltip("Viewer. Empty = the main camera. Grinders always count as viewers too.")]
    [SerializeField] Transform viewer;
    [Tooltip("Chunks closer than this (to their nearest point) mesh at full detail. Each doubling of the distance after that halves the detail.")]
    [SerializeField, Range(10f, 2000f)] float fullDetailDistance = 150f;
    [Tooltip("Coarsest LOD. Each level halves the detail; a hull can't go below 2 voxels per cell, so small cells stop earlier.")]
    [SerializeField, Range(0, 6)] int maxLod = 3;
    [Tooltip("A chunk must move this fraction past a switching distance before its LOD changes, so it doesn't flip back and forth at the edge.")]
    [SerializeField, Range(0f, 0.5f)] float hysteresis = 0.15f;
    [Tooltip("Seconds between LOD checks.")]
    [SerializeField, Range(0.05f, 2f)] float interval = 0.25f;
    [Tooltip("Hide cracks between chunks at different LODs with skirts (see ChunkSkirts).")]
    [SerializeField] bool skirts = true;

    [Header("Readout")]
    [SerializeField] int chunks;
    [SerializeField] int[] chunksPerLod = new int[7];
    [SerializeField] int changesLastCheck;

    readonly List<Vector3> viewers = new List<Vector3>();
    readonly Vector3[] corners = new Vector3[8];
    float timer;

    void OnValidate() => ChunkSkirts.Enabled = skirts;

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Lod.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        ChunkSkirts.Enabled = skirts;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = interval;

        viewers.Clear();
        Transform main = viewer != null ? viewer : (Camera.main != null ? Camera.main.transform : null);
        if (main != null) viewers.Add(main.position);
        foreach (Grinder grinder in Grinder.All) if (grinder != null) viewers.Add(grinder.transform.position);
        if (viewers.Count == 0) return;
        int shared = viewers.Count;

        System.Array.Clear(chunksPerLod, 0, chunksPerLod.Length);
        chunks = 0;
        changesLastCheck = 0;
        foreach (AsteroidBody body in FindObjectsByType<AsteroidBody>())
        {
            // A harvesting drill counts as a viewer of the rock it is digging, and only of that rock: colliders follow the mesh, so the
            // tunnel round a drill far from the camera must be exact, or the switch to full detail when the camera arrives would put the
            // walls through the ship.
            if (viewers.Count > shared) viewers.RemoveRange(shared, viewers.Count - shared);
            foreach (HarvestRunner h in HarvestRunner.All)
                if (h != null && h.TryGetDetail(out AsteroidBody rock, out Vector3 near) && rock == body) viewers.Add(near);
            foreach (VoxelGenerator chunk in body.Chunks)
            {
                if (chunk == null || !chunk.IsInitialized) continue;
                chunks++;
                int current = Mathf.Max(0, chunk.LODDistance);
                int wanted = lodEnabled ? Wanted(chunk, current) : 0;
                wanted = Mathf.Min(wanted, MaxLodFor(chunk));
                chunksPerLod[Mathf.Clamp(wanted, 0, chunksPerLod.Length - 1)]++;
                if (wanted == current) continue;
                HitchLog.Tag("lod change");
                PerfTrace.Note($"lod {body.name} chunk {chunk.ChunkHash} {current} -> {wanted}");
                chunk.SetLOD(wanted); // Voxelica rebuilds the chunk at its next hull update
                RebuildNeighbourBorders(chunk);
                changesLastCheck++;
            }
        }
    }

    /// <summary>How near a chunk with fine voxels (LocalDetail) keeps full detail, in metres: a hole a few metres wide is a speck from further off.</summary>
    const float FineDistance = 300f;

    int Wanted(VoxelGenerator chunk, int current)
    {
        float distance = Distance(chunk);
        if (distance < FineDistance && LocalDetail.Any(chunk)) return 0; // fine voxels are drawn at full detail only
        int raw = LodAt(distance);
        if (raw > current) return Mathf.Max(current, LodAt(distance * (1f - hysteresis)));
        if (raw < current) return Mathf.Min(current, LodAt(distance * (1f + hysteresis)));
        return current;
    }

    int LodAt(float distance)
    {
        if (distance <= fullDetailDistance) return 0;
        return Mathf.Min(maxLod, Mathf.FloorToInt(Mathf.Log(distance / fullDetailDistance, 2f)) + 1);
    }

    static int MaxLodFor(VoxelGenerator chunk)
    {
        var hull = chunk.GetComponentInChildren<ModularUniformVisualHull>();
        return hull != null && hull.LODSize != null && hull.LODSize.Count > 0 ? hull.LODSize.Count - 1 : 0;
    }

    /// <summary>Distance from the nearest viewer to the nearest point of the chunk's box.</summary>
    float Distance(VoxelGenerator chunk)
    {
        Transform t = chunk.transform;
        float scale = t.lossyScale.x;
        float s = chunk.RootSize;
        float best = float.MaxValue;
        foreach (Vector3 v in viewers)
        {
            Vector3 local = t.InverseTransformPoint(v);
            Vector3 closest = new Vector3(Mathf.Clamp(local.x, 0, s), Mathf.Clamp(local.y, 0, s), Mathf.Clamp(local.z, 0, s));
            best = Mathf.Min(best, (closest - local).magnitude * scale);
        }
        return best;
    }

    /// <summary>The cells of each face neighbour that touch this chunk get rebuilt, so their skirts match the new LOD.</summary>
    static void RebuildNeighbourBorders(VoxelGenerator chunk)
    {
        if (chunk.Neighbours == null) return;
        float s = chunk.RootSize;
        for (int axis = 0; axis < 3; axis++)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3Int offset = Vector3Int.zero;
                offset[axis] = side;
                VoxelGenerator n = chunk.Neighbours[BodyChunks.NeighbourIndex(offset)];
                if (n == null || !n.IsInitialized) continue;
                var hull = n.GetComponentInChildren<ModularUniformVisualHull>();
                float cell = hull != null ? n.RootSize / Mathf.Max(1, hull.Cell_Subdivision) : n.RootSize;
                // The slab of the neighbour along the shared face, one cell thick.
                Vector3 min = Vector3.zero, max = Vector3.one * n.RootSize;
                if (side > 0) max[axis] = cell * 0.5f; else min[axis] = n.RootSize - cell * 0.5f;
                n.SetRegionsDirty(min, max, -1, true);
            }
    }
}
