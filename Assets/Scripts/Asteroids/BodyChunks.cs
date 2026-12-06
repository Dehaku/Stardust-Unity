using System.Collections.Generic;
using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// Helpers for bodies made of several chunks (Voxelica generators on a grid, see AsteroidBody).
///
/// Neighbouring chunks are linked with Voxelica's neighbour system (VoxelGenerator.SetNeighbor): a chunk's
/// hull then reads the voxels just past its edge from the neighbour, so the surface runs across the seam,
/// and an edit near an edge rebuilds the neighbour's side too. Voxelica drops a chunk's links (both ways)
/// whenever it cleans up or regenerates, so MaintainLinks checks them every frame and puts back what's missing.
/// </summary>
public static class BodyChunks
{
    static readonly Vector3Int[] offsets = BuildOffsets();

    static Vector3Int[] BuildOffsets()
    {
        var list = new List<Vector3Int>();
        for (int z = -1; z <= 1; z++)
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    if (x != 0 || y != 0 || z != 0) list.Add(new Vector3Int(x, y, z));
        return list.ToArray();
    }

    /// <summary>Voxelica's index into Neighbours for a grid offset of -1..1 on each axis (13 is the chunk itself).</summary>
    public static int NeighbourIndex(Vector3Int offset) => 13 + offset.x + offset.y * 3 + offset.z * 9;

    // What each chunk was last linked to, and which data each side had then. Voxelica saves Neighbours with the
    // scene but not the data pointers behind it, and a regeneration replaces a chunk's data, so a link only counts
    // as made if both sides still have the data they had when it was made.
    sealed class LinkState
    {
        public NativeVoxelTree[] ownData;
        public readonly VoxelGenerator[] to = new VoxelGenerator[27];
        public readonly NativeVoxelTree[][] toData = new NativeVoxelTree[27][];
    }
    static readonly Dictionary<VoxelGenerator, LinkState> links = new Dictionary<VoxelGenerator, LinkState>();
    static int lastPrune;

    /// <summary>
    /// Links every pair of neighbouring chunks that isn't linked yet (or whose data changed since), and drops links
    /// to chunks that are gone or belong to another body. A chunk whose links changed is rebuilt (its border
    /// surfaces change).
    /// </summary>
    static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("Stardust.ChunkLinks");

    public static void MaintainLinks(List<VoxelGenerator> chunks, Dictionary<Vector3Int, VoxelGenerator> byHash)
    {
        using var _ = Marker.Auto();
        if (chunks.Count == 0) return;
        if (chunks.Count == 1 && !links.ContainsKey(chunks[0]) && !HasAnyLink(chunks[0])) return; // a lone chunk, never linked
        Prune();
        foreach (VoxelGenerator chunk in chunks)
        {
            if (chunk == null || !chunk.IsInitialized || chunk.Data == null) continue;
            if (chunk.Neighbours == null || chunk.Neighbours.Length != 27) chunk.Neighbours = new VoxelGenerator[27];
            if (!links.TryGetValue(chunk, out LinkState state)) links[chunk] = state = new LinkState();
            bool fresh = state.ownData != chunk.Data; // new or regenerated: none of its pointers are set
            state.ownData = chunk.Data;
            bool changed = false;
            foreach (Vector3Int offset in offsets)
            {
                int id = NeighbourIndex(offset);
                byHash.TryGetValue(chunk.ChunkHash + offset, out VoxelGenerator wanted);
                if (wanted != null && (!wanted.IsInitialized || wanted.Data == null)) wanted = null;
                NativeVoxelTree[] wantedData = wanted != null ? wanted.Data : null;
                if (!fresh && state.to[id] == wanted && state.toData[id] == wantedData && chunk.Neighbours[id] == wanted) continue;

                if (wanted == null) chunk.RemoveNeighbor(id);
                else chunk.SetNeighbor(id, wanted);
                if (wanted != null || state.to[id] != null)
                {
                    changed = true;
                    if (!fresh) RebuildBorder(chunk, offset); // only the cells along that face, edge or corner read it
                }
                state.to[id] = wanted;
                state.toData[id] = wantedData;
            }
            // The border surfaces depend on the links. A fresh chunk may already have been meshed without them (it
            // usually hasn't, but a scene loaded in the editor has), so rebuild it all; if a build is pending anyway,
            // this just joins it.
            if (changed && fresh) RebuildAll(chunk);
        }
    }

#if UNITY_EDITOR
    // In edit mode a body's Update doesn't run, so the links are kept up from the editor's own update.
    static double nextEditorCheck;

    [UnityEditor.InitializeOnLoadMethod]
    static void InstallEditorUpkeep()
    {
        UnityEditor.EditorApplication.update -= EditorUpkeep;
        UnityEditor.EditorApplication.update += EditorUpkeep;
    }

    static void EditorUpkeep()
    {
        if (Application.isPlaying || EditorPause.Paused || UnityEditor.EditorApplication.timeSinceStartup < nextEditorCheck) return;
        nextEditorCheck = UnityEditor.EditorApplication.timeSinceStartup + 0.25;
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || UnityEditor.EditorApplication.isCompiling) return;
        foreach (AsteroidBody body in Object.FindObjectsByType<AsteroidBody>())
        {
            RegenerateMissing(body);
            if (body.ChunksPerAxis > 1) body.MaintainChunkLinks();
        }
    }

    // Voxelica's edit-mode auto-load tries each generator once per load; a chunk cleaned up by a reload or by
    // Play mode before it finished can be left empty. Generate those again (one call each; Generate ignores a
    // generator that's already busy).
    static void RegenerateMissing(AsteroidBody body)
    {
        foreach (VoxelGenerator chunk in body.Chunks)
        {
            if (chunk == null || chunk.IsInitialized || chunk.Locked || !chunk.isActiveAndEnabled) continue;
            var world = chunk.GetComponent<Fraktalia.VoxelGen.World.WorldGenerator>();
            if (world == null || !world.enabled) continue;
            if (chunk.savesystem != null && chunk.savesystem.enabled && chunk.savesystem.AutoLoad && chunk.savesystem.SaveDataExists) continue; // it loads instead
            world.InitializeGeneratorAndApplyWorld();
        }
    }
#endif

    static void Prune()
    {
        if (Time.frameCount - lastPrune < 300) return;
        lastPrune = Time.frameCount;
        var dead = new List<VoxelGenerator>();
        foreach (VoxelGenerator key in links.Keys) if (key == null) dead.Add(key);
        foreach (VoxelGenerator key in dead) links.Remove(key);
    }

    static bool HasAnyLink(VoxelGenerator chunk)
    {
        if (chunk == null || chunk.Neighbours == null) return false;
        foreach (VoxelGenerator n in chunk.Neighbours) if (n != null) return true;
        return false;
    }

    /// <summary>
    /// Drops a chunk's links to every neighbour that isn't in Moving Together, both ways, and rebuilds the cells on
    /// both sides of each dropped seam. Links between chunks that move together stay as they are, so a block of
    /// chunks moved to another body (a split) only rebuilds along its edge, not every chunk in it.
    /// </summary>
    public static void DetachFrom(VoxelGenerator chunk, HashSet<VoxelGenerator> movingTogether)
    {
        if (chunk == null || chunk.Neighbours == null) return;
        links.TryGetValue(chunk, out LinkState state);
        for (int id = 0; id < chunk.Neighbours.Length; id++)
        {
            VoxelGenerator n = chunk.Neighbours[id];
            if (id == 13 || n == null || (movingTogether != null && movingTogether.Contains(n))) continue;
            Vector3Int offset = new Vector3Int(id % 3 - 1, id / 3 % 3 - 1, id / 9 - 1);
            chunk.RemoveNeighbor(id);
            n.RemoveNeighbor(26 - id);
            if (state != null) { state.to[id] = null; state.toData[id] = null; }
            if (links.TryGetValue(n, out LinkState other)) { other.to[26 - id] = null; other.toData[26 - id] = null; }
            RebuildBorder(chunk, offset);
            RebuildBorder(n, -offset);
        }
    }

    /// <summary>
    /// Unlinks a chunk that's about to be removed (both ways) without rebuilding anything: for an empty chunk, whose
    /// neighbours' border surfaces come out the same without it (a missing neighbour reads as empty).
    /// </summary>
    public static void Forget(VoxelGenerator chunk)
    {
        if (chunk == null) return;
        if (chunk.Neighbours != null)
            for (int id = 0; id < chunk.Neighbours.Length; id++)
            {
                VoxelGenerator n = chunk.Neighbours[id];
                if (id == 13 || n == null) continue;
                chunk.RemoveNeighbor(id);
                n.RemoveNeighbor(26 - id);
                if (links.TryGetValue(n, out LinkState other)) { other.to[26 - id] = null; other.toData[26 - id] = null; }
            }
        links.Remove(chunk);
    }

    /// <summary>Marks the chunk's cells along the face, edge or corner toward a neighbour (grid offset -1..1) for a rebuild.</summary>
    public static void RebuildBorder(VoxelGenerator chunk, Vector3Int offset)
    {
        if (chunk == null || !chunk.IsInitialized) return;
        float s = chunk.RootSize;
        var hull = chunk.GetComponentInChildren<Fraktalia.VoxelGen.Visualisation.ModularUniformVisualHull>();
        float cell = hull != null ? s / Mathf.Max(1, hull.Cell_Subdivision) : s;
        // A slab half a cell thick on each axis that points at the neighbour (Voxelica pads regions by a fifth,
        // which stays inside the border cells).
        Vector3 min = Vector3.zero, max = Vector3.one * s;
        for (int axis = 0; axis < 3; axis++)
        {
            if (offset[axis] > 0) min[axis] = s - cell * 0.5f;
            else if (offset[axis] < 0) max[axis] = cell * 0.5f;
        }
        chunk.SetRegionsDirty(min, max, -1, true);
    }

    /// <summary>Marks the whole chunk for a hull rebuild.</summary>
    public static void RebuildAll(VoxelGenerator chunk)
    {
        if (chunk == null || !chunk.IsInitialized) return;
        Vector3 half = Vector3.one * (chunk.RootSize * 0.5f);
        chunk.SetRegionsDirty(half, half, half, -1, true);
    }

    /// <summary>The body this chunk belongs to, or null.</summary>
    public static AsteroidBody BodyOf(VoxelGenerator chunk) => chunk != null ? chunk.GetComponentInParent<AsteroidBody>() : null;

    /// <summary>Chunks per axis of the grid the chunk belongs to (1 for a lone generator).</summary>
    public static int ChunksPerAxis(VoxelGenerator chunk)
    {
        AsteroidBody body = BodyOf(chunk);
        return body != null ? body.ChunksPerAxis : 1;
    }

    /// <summary>Width of the whole body's grid (all chunks), in the generator's units.</summary>
    public static float BodySize(VoxelGenerator chunk) => chunk.RootSize * ChunksPerAxis(chunk);

    /// <summary>Where the chunk's corner (local 0,0,0) sits relative to the body's centre, from its grid position.</summary>
    public static Vector3 ChunkOrigin(VoxelGenerator chunk)
    {
        Vector3Int hash = chunk.ChunkHash;
        return new Vector3(hash.x, hash.y, hash.z) * chunk.RootSize - Vector3.one * (BodySize(chunk) * 0.5f);
    }

    /// <summary>The chunk's box in world space (its eight corners).</summary>
    public static void WorldCorners(VoxelGenerator chunk, Vector3[] corners)
    {
        Transform t = chunk.transform;
        float s = chunk.RootSize;
        for (int i = 0; i < 8; i++)
            corners[i] = t.TransformPoint(new Vector3((i & 1) * s, ((i >> 1) & 1) * s, ((i >> 2) & 1) * s));
    }

    /// <summary>True when a sphere (world space) touches the chunk's box.</summary>
    public static bool Touches(VoxelGenerator chunk, Vector3 worldCentre, float worldRadius)
    {
        Transform t = chunk.transform;
        Vector3 local = t.InverseTransformPoint(worldCentre);
        float r = worldRadius / Mathf.Max(1e-6f, t.lossyScale.x);
        float s = chunk.RootSize;
        Vector3 closest = new Vector3(Mathf.Clamp(local.x, 0, s), Mathf.Clamp(local.y, 0, s), Mathf.Clamp(local.z, 0, s));
        return (closest - local).sqrMagnitude <= r * r;
    }
}
