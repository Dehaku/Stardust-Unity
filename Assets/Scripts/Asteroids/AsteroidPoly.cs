using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using UnityEngine;

/// <summary>
/// One place to set how the voxel bodies (asteroids, planets) are built. Every body uses the same
/// voxel spacing whatever its size: a body's volume is snapped to spacing x a power of two, and its
/// data depth and mesh resolution follow from that. Shape comes from here unless the body has a
/// BodyShape. Changes apply in edit mode and regenerate the bodies, which also undoes any damage.
/// In play mode the bodies generate from what was saved; nothing is regenerated on start.
/// </summary>
[ExecuteAlways]
public class AsteroidPoly : MonoBehaviour
{
    [Tooltip("Voxel generators to control. Leave empty to use every AsteroidBody in the scene.")]
    [SerializeField] List<VoxelGenerator> asteroids = new List<VoxelGenerator>();

    // Voxelica's hull only accepts powers of two for both values, so they're offered as dropdowns.
    public enum PowerOfTwo { _1 = 1, _2 = 2, _4 = 4, _8 = 8, _16 = 16, _32 = 32, _64 = 64 }

    [Header("Voxels")]
    [Tooltip("Distance between voxels in metres, the same on every body. Each body's volume is snapped to this x a power of two.")]
    [SerializeField] float voxelSpacing = 0.5f;
    [Tooltip("Voxels per hull cell along each axis, at least. Each non-empty cell is one mesh and one collider.")]
    [SerializeField] PowerOfTwo voxelsPerCell = PowerOfTwo._4;
    [Tooltip("Most hull cells per axis. Big bodies use bigger cells instead of more of them.")]
    [SerializeField] PowerOfTwo maxCellsPerAxis = PowerOfTwo._8;
    [Tooltip("Frames a hull rebuild may spread over (Voxelica's Frame Budget Per Cell). 0 finishes every rebuild inside one frame, which stalls the game when big cells change, e.g. grinding a planet. Higher is smoother but edits show a few frames later. In play, a Hull Budget Controller (if the scene has one) takes over and adjusts it to the frame rate.")]
    [SerializeField, Range(0, 100)] int hullFrameBudget = 20;
    [Tooltip("Deepest level the material shares are stored at. Big bodies store composition coarser than shape (depth 7 on a 128 m body = 1 m), which keeps generation time and memory down.")]
    [SerializeField, Range(3, 10)] int compositionDepthCap = 7;
    [Tooltip("Faceted low-poly shading instead of smooth.")]
    [SerializeField] bool flatShading = true;
    [Tooltip("How many voxels the surface fades over. Lower = sharper, more angular; higher = rounder.")]
    [SerializeField, Range(0.5f, 6f)] float surfaceSoftness = 1.5f;

    [Header("Default shape (fractions of the body's volume)")]
    [SerializeField, Range(0.05f, 0.45f)] float radius = 0.33f;
    [Tooltip("How far the noise pushes the surface in and out.")]
    [SerializeField, Range(0f, 0.2f)] float lumpiness = 0.08f;
    [Tooltip("How many lumps fit around the asteroid.")]
    [SerializeField, Range(0.1f, 10f)] float lumpFrequency = 2.5f;
    [Tooltip("Noise layers. Each adds smaller detail; extra layers are lost at low resolutions anyway.")]
    [SerializeField, Range(1, 6)] int detailLayers = 3;

    [Header("Readout")]
    [SerializeField] int bodies;
    [SerializeField] int triangles;
    [SerializeField] int colliders;

    bool pending;
    float regenerateEndsAt;
    static AsteroidPoly active;

    /// <summary>True while a regeneration is queued or running somewhere; bodies are briefly empty then.</summary>
    public static bool Regenerating =>
        active != null && active.isActiveAndEnabled && (active.pending || Time.realtimeSinceStartup < active.regenerateEndsAt);

    public static float VoxelSpacing => active != null ? active.voxelSpacing : 0.5f;

    /// <summary>Size of the cells a body's composition (palette shares) is stored at: the voxel size, or coarser on big bodies.</summary>
    public static float CompositionVoxelSize(VoxelGenerator generator)
    {
        float spacing = VoxelSpacing;
        int depth = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(generator.RootSize, spacing * 2f) / spacing, 2f)), 1, 12);
        int cap = active != null ? active.compositionDepthCap : 7;
        return generator.RootSize / (1 << Mathf.Min(depth, cap));
    }

    void OnEnable()
    {
        active = this;
        if (Application.isPlaying) { pending = false; regenerateEndsAt = 0f; return; } // play mode generates from the saved setup
        Request();
#if UNITY_EDITOR
        // Edit-mode Update only runs when the editor redraws, which it may not do while it's in the background.
        UnityEditor.EditorApplication.update -= EditorTick;
        UnityEditor.EditorApplication.update += EditorTick;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
#endif
    }

    void EditorTick()
    {
        if (this == null) return;
        if (pending && !Application.isPlaying) Tick();
    }

    void OnValidate()
    {
        active = this;
        voxelSpacing = Mathf.Max(0.05f, voxelSpacing);
        Request();
    }

    [ContextMenu("Apply Now")]
    public void ApplyNow() => Request();

    void Request()
    {
        pending = true;
        WakeEditor();
    }

    void Update()
    {
        Tick();
        CountMesh();
    }

    void Tick()
    {
        if (!pending) return;
        pending = !TryApply();
        if (pending) WakeEditor();
        else regenerateEndsAt = Time.realtimeSinceStartup + 2f; // generation finishes over the next frames
    }

    // In edit mode Update only runs when the editor redraws; ask for another frame.
    static void WakeEditor()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    /// <summary>Returns false when a generator is busy; Update tries again next frame.</summary>
    bool TryApply()
    {
        foreach (VoxelGenerator generator in Targets())
        {
            if (generator == null) continue;
            if (generator.IsInitialized && (generator.HullGeneratorsWorking || generator.VoxelTreeDirty || generator.Locked)) return false;
        }

        foreach (VoxelGenerator generator in Targets())
        {
            if (generator == null) continue;
            int depth = SnapSize(generator);
            ConfigureHull(generator, depth);
            ConfigureLayers(generator, depth);
            Regenerate(generator);
        }
        return true;
    }

    IEnumerable<VoxelGenerator> Targets()
    {
        if (asteroids != null && asteroids.Count > 0)
        {
            foreach (VoxelGenerator generator in asteroids) yield return generator;
            yield break;
        }

        foreach (AsteroidBody body in FindObjectsByType<AsteroidBody>())
        {
            VoxelGenerator generator = body.GetComponentInChildren<VoxelGenerator>();
            if (generator != null) yield return generator;
        }
    }

    /// <summary>Snaps the volume to spacing x 2^depth, keeps it centred on its body, and returns the depth.</summary>
    int SnapSize(VoxelGenerator generator)
    {
        int depth = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(generator.RootSize, voxelSpacing * 2f) / voxelSpacing, 2f)), 1, 12);
        float size = voxelSpacing * (1 << depth);
        if (!Mathf.Approximately(generator.RootSize, size))
        {
            generator.RootSize = size;
            MarkDirty(generator);
        }
        // Bodies keep their generator centred on the body root (see the scene setup).
        if (generator.transform.parent != null) generator.transform.localPosition = -Vector3.one * (size * 0.5f);
        return depth;
    }

    void ConfigureHull(VoxelGenerator generator, int depth)
    {
        int resolution = 1 << depth;
        BodyShape shape = generator.GetComponentInParent<BodyShape>();
        bool isStatic = shape != null && shape.IsStatic;
        // A Body Shape can set its own cell size; otherwise big bodies use bigger cells instead of more of them.
        int cellWidth = shape != null && shape.CellVoxels > 0
            ? Mathf.Max(shape.CellVoxels, 2)
            : Mathf.Max((int)voxelsPerCell, resolution / (int)maxCellsPerAxis, 2); // the hull needs at least 2
        cellWidth = Mathf.Min(cellWidth, resolution);
        int cells = Mathf.Max(1, resolution / cellWidth);

        foreach (ModularUniformVisualHull hull in generator.GetComponentsInChildren<ModularUniformVisualHull>(true))
        {
            hull.width = cellWidth;
            hull.Cell_Subdivision = cells;
            hull.frameBudgetPerCell = hullFrameBudget;
            hull.NoCollision = false;
            hull.ConvexCollider = !isStatic; // a moving Rigidbody needs convex colliders; a static body can use the exact mesh

            SurfaceModifier_Normals normals = null;
            foreach (SurfaceModifierContainer module in hull.PostProcessModules)
            {
                if (module != null && module.Modifier is SurfaceModifier_Normals existing) normals = existing;
                // Every body reads palette slots 0-11 from dimensions 1-12 (missing dimensions are skipped).
                if (module != null && module.Modifier is SurfaceModifier_MultiTexture_V2 layers)
                {
                    layers.Layer1Dimension = 1; layers.Layer2Dimension = 2; layers.Layer3Dimension = 3; layers.Layer4Dimension = 4;
                    layers.Layer5Dimension = 5; layers.Layer6Dimension = 6; layers.Layer7Dimension = 7; layers.Layer8Dimension = 8;
                    layers.Layer9Dimension = 9; layers.Layer10Dimension = 10; layers.Layer11Dimension = 11; layers.Layer12Dimension = 12;
                }
            }

            if (normals == null)
            {
                var container = new SurfaceModifierContainer { Name = "Normals", ModifierType = SurfaceModifierType.Normals };
                container.ConvertToDerivate();
                hull.PostProcessModules.Add(container);
                normals = container.Modifier as SurfaceModifier_Normals;
            }

            if (normals != null)
            {
                normals.CreateFlatNormals = flatShading;
                normals.CalculateTangents = false;
            }
            MarkDirty(hull);
        }

        Rigidbody body = generator.GetComponentInParent<Rigidbody>();
        if (body != null && body.isKinematic != isStatic) { body.isKinematic = isStatic; MarkDirty(body); }
    }

    /// <summary>Shape on dimension 0, one material layer per palette slot on dimensions 1..N.</summary>
    void ConfigureLayers(VoxelGenerator generator, int depth)
    {
        WorldGenerator world = generator.GetComponent<WorldGenerator>();
        if (world == null) return;
        AsteroidPalette palette = generator.GetComponentInParent<AsteroidPalette>();
        int slots = palette != null ? palette.Count : 3;
        if (generator.DimensionCount != slots + 1) { generator.DimensionCount = slots + 1; MarkDirty(generator); }
        world.ClearUnusedDimensions = false;
        int compositionDepth = Mathf.Min(depth, compositionDepthCap);

        // One cluster per slot; remove extras, add missing ones.
        var existing = new Dictionary<int, WorldAlgorithmCluster>();
        foreach (WorldAlgorithmCluster cluster in world.GetComponentsInChildren<WorldAlgorithmCluster>(true))
        {
            if (cluster.TargetDimension == 0) continue;
            int slot = cluster.TargetDimension - 1;
            if (slot >= slots || existing.ContainsKey(slot)) { DestroyNow(cluster.gameObject); continue; }
            existing[slot] = cluster;
        }
        for (int slot = 0; slot < slots; slot++)
        {
            if (existing.ContainsKey(slot)) continue;
            var clusterGo = new GameObject("WorldAlgorithms_Slot" + slot);
            clusterGo.transform.SetParent(generator.transform, false);
            var cluster = clusterGo.AddComponent<WorldAlgorithmCluster>();
            cluster.TargetDimension = AsteroidOres.Dimension(slot);
            var algoGo = new GameObject("WorldAlgorithm_Slot" + slot);
            algoGo.transform.SetParent(clusterGo.transform, false);
            var algo = algoGo.AddComponent<WorldAlgorithm_AsteroidOre>();
            algo.slot = slot;
            algo.ApplyFunction = ApplyMode.Set;
            algo.worldGenerator = world;
            existing[slot] = cluster;
        }

        BodyShape shape = generator.GetComponentInParent<BodyShape>();
        foreach (WorldAlgorithmCluster cluster in world.GetComponentsInChildren<WorldAlgorithmCluster>(true))
        {
            cluster.TargetDepth = cluster.TargetDimension == 0 ? depth : compositionDepth;
            // Voxelica quietly skips a pass over 10 million voxels (depth 8 and up) unless told it's intended.
            cluster.IgnoreWarnings = generator.GetBlockCount(cluster.TargetDepth) >= 10000000;
            MarkDirty(cluster);
            if (cluster.TargetDimension != 0) continue;

            foreach (WorldAlgorithm_PerlinNoise_Planet planet in cluster.GetComponentsInChildren<WorldAlgorithm_PerlinNoise_Planet>(true))
            {
                planet.Radius = shape != null ? shape.Radius : radius;
                planet.Amplitude = shape != null ? shape.Lumpiness : lumpiness;
                planet.Frequency = shape != null ? shape.LumpFrequency : lumpFrequency;
                planet.Octaves = shape != null ? shape.DetailLayers : detailLayers;
                // Density drops by Falloff * 40 per volume width. Spread 255 over surfaceSoftness voxels of this depth.
                planet.Falloff = 255f * (1 << depth) / (40f * surfaceSoftness);
                MarkDirty(planet);
            }
        }
        MarkDirty(world);
    }

    /// <summary>The body's radius as a fraction of its volume (its BodyShape's, or the default).</summary>
    public static float RadiusFor(VoxelGenerator generator)
    {
        BodyShape shape = generator != null ? generator.GetComponentInParent<BodyShape>() : null;
        if (shape != null) return shape.Radius;
        if (active == null) active = FindAnyObjectByType<AsteroidPoly>();
        return active != null ? active.radius : 0.33f;
    }

    static void DestroyNow(Object o)
    {
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    static void MarkDirty(Object o)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(o);
#endif
    }

    static void Regenerate(VoxelGenerator generator)
    {
        WorldGenerator world = generator.GetComponent<WorldGenerator>();
        if (world == null) return;

        if (world.IsInitialized) world.InitAlgorithms();
        if (generator.IsInitialized && generator.Data.Length != generator.DimensionCount)
        {
            // The palette changed size. Voxelica's GenerateBlock resizes its job arrays before it cleans up
            // the old data, so clean up first, with the old count.
            int wanted = generator.DimensionCount;
            generator.DimensionCount = generator.Data.Length;
            generator.CleanUp();
            generator.DimensionCount = wanted;
        }
        if (generator.IsInitialized) generator.GenerateBlock(); // fresh, empty data so the old depth doesn't linger
        world.InitializeGeneratorAndApplyWorld();
        AsteroidBody body = generator.GetComponentInParent<AsteroidBody>();
        if (body != null) body.MarkForRecount();
    }

    void CountMesh()
    {
        int tris = 0, cols = 0, count = 0;
        foreach (VoxelGenerator generator in Targets())
        {
            if (generator == null) continue;
            count++;
            foreach (MeshFilter filter in generator.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0) continue;
                tris += mesh.vertexCount / 3;
                if (filter.TryGetComponent(out MeshCollider collider) && collider.enabled && collider.sharedMesh != null) cols++;
            }
        }
        bodies = count;
        triangles = tris;
        colliders = cols;
    }
}
