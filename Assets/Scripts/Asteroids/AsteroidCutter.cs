using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Modify;
using Fraktalia.VoxelGen.Visualisation;
using Unity.Collections;
using UnityEngine;

/// <summary>Adds or removes voxel material on whichever voxel body a collider belongs to.</summary>
public static class AsteroidCutter
{
    /// <summary>The Voxelica generator that owns this collider (hull pieces sit under the generator), or null.</summary>
    public static VoxelGenerator FindGenerator(Collider collider)
    {
        return collider != null ? collider.GetComponentInParent<VoxelGenerator>() : null;
    }

    /// <summary>Removes a sphere of rock. Returns false if the collider isn't part of a voxel body.</summary>
    public static bool Cut(Collider collider, Vector3 worldPoint, float radius)
        => Modify(collider, worldPoint, radius, VoxelModifyMode.Subtractive);

    /// <summary>Adds a sphere of rock. Returns false if the collider isn't part of a voxel body.</summary>
    public static bool Add(Collider collider, Vector3 worldPoint, float radius)
        => Modify(collider, worldPoint, radius, VoxelModifyMode.Additive);

    /// <summary>Removes a sphere of rock from the body this chunk belongs to (e.g. a BodyRaycast hit's chunk).</summary>
    public static bool Cut(VoxelGenerator chunk, Vector3 worldPoint, float radius)
        => Modify(chunk, worldPoint, radius, VoxelModifyMode.Subtractive);

    /// <summary>Adds a sphere of rock to the body this chunk belongs to.</summary>
    public static bool Add(VoxelGenerator chunk, Vector3 worldPoint, float radius)
        => Modify(chunk, worldPoint, radius, VoxelModifyMode.Additive);

    static bool Modify(Collider collider, Vector3 worldPoint, float radius, VoxelModifyMode mode)
        => Modify(FindGenerator(collider), worldPoint, radius, mode);

    static bool Modify(VoxelGenerator hit, Vector3 worldPoint, float radius, VoxelModifyMode mode)
    {
        if (hit == null) return false;
        AsteroidBody body = hit.GetComponentInParent<AsteroidBody>();
        bool any = false;

        // Every chunk the sphere touches gets the edit; Voxelica drops the voxels that fall outside each one.
        foreach (VoxelGenerator generator in body != null ? body.Chunks : (System.Collections.Generic.IReadOnlyList<VoxelGenerator>)new[] { hit })
        {
            if (generator == null || !generator.IsInitialized || !BodyChunks.Touches(generator, worldPoint, radius)) continue;
            if (mode == VoxelModifyMode.Subtractive && LocalDetail.Any(generator)) { FineCut.Sphere(generator, worldPoint, radius); any = true; continue; }
            // Edit at the same depth the hull meshes at; finer edits wouldn't show, coarser ones would be blocky.
            int depth = LocalDetail.DepthAt(generator, generator.transform.InverseTransformPoint(worldPoint));
            // Voxelica converts the world point into the generator's local space, so moving and spinning bodies are fine.
            VoxelUtility.ModifyVoxelsSphere(generator, worldPoint, Quaternion.identity, radius, depth, 255, mode);
            // The same edit marks the cut and a thin shell round it fresh (set, never additive). Added rock counts as fresh too.
            BodyFresh.MarkSphere(generator, worldPoint, radius, depth);
            any = true;
        }
        if (any) MarkForRecount(hit);
        return any;
    }

    /// <summary>CutAway on every chunk of a body that the plane reaches (see the generator version).</summary>
    public static int CutAway(AsteroidBody body, Vector3 worldPoint, Vector3 worldNormal, bool allLayers = false)
    {
        int edits = 0;
        var corners = new Vector3[8];
        foreach (VoxelGenerator generator in body.Chunks)
        {
            if (generator == null) continue;
            BodyChunks.WorldCorners(generator, corners);
            bool reaches = false;
            foreach (Vector3 c in corners) if (Vector3.Dot(c - worldPoint, worldNormal) > 0f) { reaches = true; break; }
            if (reaches) edits += CutAway(generator, worldPoint, worldNormal, allLayers);
        }
        return edits;
    }

    /// <summary>Tells the body that owns this generator its voxels changed in a way only a full count can follow.</summary>
    public static void MarkForRecount(VoxelGenerator generator)
    {
        AsteroidBody body = generator != null ? generator.GetComponentInParent<AsteroidBody>() : null;
        if (body == null) return;
        body.NoteEdited();
        body.MarkForRecount();
    }

    /// <summary>
    /// Clears every voxel on one side of a plane through the body, for a cross-section view.
    /// The side the normal points to is removed. Works down the octree: a cell entirely on the
    /// removed side is cleared in one go at its own (coarse) depth, and only cells the plane
    /// crosses are split further, so even a planet cuts in a moment. Returns the number of edits.
    /// With All Layers, the material layers are cleared too, not just density (a split uses this
    /// so the removed half's data is freed, not just hidden).
    /// </summary>
    public static int CutAway(VoxelGenerator generator, Vector3 worldPoint, Vector3 worldNormal, bool allLayers = false)
    {
        if (generator == null || !generator.IsInitialized || generator.Data == null) return 0;
        int depth = EditDepth(generator);
        Transform t = generator.transform;

        // The plane in the generator's local space: dot(local, n) > d is removed.
        Vector3 n = t.InverseTransformDirection(worldNormal).normalized;
        float d = Vector3.Dot(t.InverseTransformPoint(worldPoint), n);
        int layers = allLayers ? generator.DimensionCount : 1;
        // The hull draws each voxel's value at the voxel's lower corner, not its centre, so the plane is tested
        // against those points: half a finest voxel below each cell's centre.
        float shift = generator.RootSize / (1 << depth) * 0.5f;
        int fresh = BodyFresh.Dimension(generator);
        cleared.Clear();
        freshened.Clear();
        // A slice makes no voxel finer (LocalDetail), but where some already are, it cuts them one by one.
        int fine = LocalDetail.Any(generator) ? depth + LocalDetail.LevelsOf(generator) : depth;
        Split(generator, n, d + Vector3.Dot(Vector3.one * shift, n), 0, Vector3.zero, generator.RootSize, depth, fresh, fine, d);
        int edits = cleared.Count;

        if (edits > 0)
        {
            // The same voxels in every layer, a layer at a time (one voxel and layer at a time took 13 times the calls).
            var batch = new NativeArray<NativeVoxelModificationData>(edits, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < edits; i++) batch[i] = cleared[i];
            for (int layer = 0; layer < layers; layer++) generator._SetVoxels(batch, layer);
            batch.Dispose();
            if (fresh >= 0 && freshened.Count > 0)
            {
                var wall = new NativeArray<NativeVoxelModificationData>(freshened.Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < wall.Length; i++) wall[i] = freshened[i];
                generator._SetVoxels(wall, fresh);
                wall.Dispose();
            }
            Vector3 half = Vector3.one * (generator.RootSize * 0.5f);
            generator.SetRegionsDirty(half, half, half, 0);
            MarkForRecount(generator);
        }
        return edits;
    }

    // The voxels (or whole cells of them) the cut being made clears.
    static readonly System.Collections.Generic.List<NativeVoxelModificationData> cleared = new System.Collections.Generic.List<NativeVoxelModificationData>();
    // The voxels of the cut's face, marked fresh in one batch too (among fine voxels there are thousands).
    static readonly System.Collections.Generic.List<NativeVoxelModificationData> freshened = new System.Collections.Generic.List<NativeVoxelModificationData>();
    static void Clear(Vector3 centre, int level) => cleared.Add(new NativeVoxelModificationData { X = centre.x, Y = centre.y, Z = centre.z, Depth = (byte)level, ID = 0 });

    // Finest is the depth of a coarse voxel, FineDepth that of a split one's (the same when the chunk has none), and Plane the plane without the half-voxel shift.
    static void Split(VoxelGenerator generator, Vector3 n, float d, int level, Vector3 corner, float size, int finest, int fresh, int fineDepth, float plane)
    {
        if (level == finest && fineDepth > finest && LocalDetail.FineAt(generator, corner + Vector3.one * (size * 0.5f)))
        {
            finest = fineDepth;
            d = plane + 0.5f * size / (1 << (fineDepth - level)) * (n.x + n.y + n.z);
        }
        // Signed distance of the cell's centre, and how far its corners reach along the normal.
        Vector3 centre = corner + Vector3.one * (size * 0.5f);
        float distance = Vector3.Dot(centre, n) - d;
        float reach = 0.5f * size * (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z));

        if (distance + reach <= 0f) return; // all kept
        if (level == finest)
        {
            if (distance <= 0f)
            {
                // Voxel centre on the kept side, within a voxel of the plane: the cut face is fresh.
                if (fresh >= 0) freshened.Add(new NativeVoxelModificationData { X = centre.x, Y = centre.y, Z = centre.z, Depth = (byte)level, ID = BodyFresh.Fresh });
                return;
            }
            Clear(centre, level);
            return;
        }
        if (distance - reach > 0f && level > 0)
        {
            Clear(centre, level); // whole cell removed: clears everything under it
            return;
        }

        float h = size * 0.5f;
        for (int i = 0; i < 8; i++)
            Split(generator, n, d, level + 1, corner + new Vector3((i & 1) * h, ((i >> 1) & 1) * h, ((i >> 2) & 1) * h), h, finest, fresh, fineDepth, plane);
    }

    /// <summary>The voxel depth the body's hull meshes at, which is the depth edits should use.</summary>
    public static int EditDepth(VoxelGenerator generator)
    {
        var hull = generator.GetComponentInChildren<ModularUniformVisualHull>();
        int resolution = hull != null ? hull.width * hull.Cell_Subdivision : 64;
        return Mathf.Clamp(Mathf.CeilToInt(Mathf.Log(resolution, 2f) - 0.0001f), 2, 12);
    }
}
