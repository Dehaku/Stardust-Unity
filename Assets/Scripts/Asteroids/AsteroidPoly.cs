using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using UnityEngine;

/// <summary>
/// One place to set how the voxel bodies (asteroids, planets) are built. Every body works the same way
/// whatever its size: the same physics (a moving Rigidbody with convex colliders) and the same tools. Voxel
/// spacing is Voxel Spacing here, unless the body's Body Shape sets its own (wider spacing on big bodies keeps
/// their voxel, chunk and triangle counts down). A body's volume is snapped to its spacing x a power of two, and
/// its data depth and mesh resolution follow from that.
///
/// A body bigger than Max Chunk Voxels across is split into a grid of chunks, each its own Voxelica
/// generator (copies of the body's first one, made here and saved with the scene). An edit, a hull rebuild,
/// a collider bake or a split then only pays for the chunks it touches. The body's size is its first
/// chunk's Root Size times its chunks per axis; to resize a body, change its first chunk's Root Size
/// (with one chunk that's the whole body).
///
/// Shape comes from here unless the body has a BodyShape. Changes apply in edit mode and regenerate the
/// bodies, which also undoes any damage. In play mode the bodies generate from what was saved.
/// </summary>
[ExecuteAlways]
public class AsteroidPoly : MonoBehaviour
{
    [Tooltip("Voxel generators to control. Leave empty to use every AsteroidBody in the scene.")]
    [SerializeField] List<VoxelGenerator> asteroids = new List<VoxelGenerator>();

    // Voxelica's hull only accepts powers of two for both values, so they're offered as dropdowns.
    public enum PowerOfTwo { _1 = 1, _2 = 2, _4 = 4, _8 = 8, _16 = 16, _32 = 32, _64 = 64, _128 = 128, _256 = 256 }

    [Header("Voxels")]
    [Tooltip("Distance between voxels in metres, on every body without its own (Body Shape's Voxel Spacing). Each body's volume is snapped to its spacing x a power of two.")]
    [SerializeField] float voxelSpacing = 0.5f;
    [Tooltip("Voxels per hull cell along each axis, at least. Each non-empty cell is one mesh and one collider.")]
    [SerializeField] PowerOfTwo voxelsPerCell = PowerOfTwo._4;
    [Tooltip("Most hull cells per axis. Big bodies use bigger cells instead of more of them.")]
    [SerializeField] PowerOfTwo maxCellsPerAxis = PowerOfTwo._8;
    [Tooltip("Most voxels along each axis of one chunk. A bigger body is split into a grid of chunks this size.")]
    [SerializeField] PowerOfTwo maxChunkVoxels = PowerOfTwo._64;
    [Tooltip("Width of the convex pieces a body's colliders are cut into, in voxels. A moving body needs convex colliders, and one convex piece fills in any hollow inside it, so pieces should be smaller than the holes tools dig (the grinder's face). Smaller is more exact but makes more colliders.")]
    [SerializeField] PowerOfTwo colliderCellVoxels = PowerOfTwo._4;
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

    /// <summary>The default voxel spacing (bodies with a Body Shape may set their own; see SpacingFor and VoxelSize).</summary>
    public static float VoxelSpacing => active != null ? active.voxelSpacing : 0.5f;
    /// <summary>
    /// Width of the convex collider pieces, in metres (Collider Cell Voxels at the default spacing). The same on every
    /// body whatever its spacing, since it has to stay smaller than the grinder's face.
    /// </summary>
    public static float ColliderCellSize => (active != null ? (int)active.colliderCellVoxels : 4) * VoxelSpacing;

    /// <summary>The spacing a body is laid out at: its Body Shape's Voxel Spacing, or the default.</summary>
    public static float SpacingFor(Component bodyPart)
    {
        BodyShape shape = bodyPart != null ? bodyPart.GetComponentInParent<BodyShape>(true) : null;
        return shape != null && shape.VoxelSpacing > 0f ? Mathf.Max(0.05f, shape.VoxelSpacing) : VoxelSpacing;
    }

    /// <summary>The size of one voxel of this generator at the depth its hull meshes (and edits) at, in metres.</summary>
    public static float VoxelSize(VoxelGenerator generator)
    {
        if (generator == null) return VoxelSpacing;
        return generator.RootSize * generator.transform.lossyScale.x / (1 << AsteroidCutter.EditDepth(generator));
    }

    /// <summary>Size of the cells a body's composition (palette shares) is stored at: the voxel size, or coarser on big bodies.</summary>
    public static float CompositionVoxelSize(VoxelGenerator generator)
    {
        float spacing = SpacingFor(generator);
        float bodySize = BodyChunks.BodySize(generator);
        int depth = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(bodySize, spacing * 2f) / spacing, 2f)), 1, 14);
        int cap = active != null ? active.compositionDepthCap : 7;
        return bodySize / (1 << Mathf.Min(depth, cap));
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
        ApplyNow();
    }

    [ContextMenu("Apply Now")]
    public void ApplyNow() { onlyBodies.Clear(); applyAll = true; Request(); }

    /// <summary>Lays out and regenerates just this body (e.g. one spawned in Play), leaving the others as they are.</summary>
    public void ApplyTo(AsteroidBody body)
    {
        if (body == null) return;
        if (!(pending && applyAll)) // a full apply already queued covers it
        {
            applyAll = false;
            if (!onlyBodies.Contains(body)) onlyBodies.Add(body);
        }
        Request();
    }

    /// <summary>The Asteroid Poly in the scene, or null.</summary>
    public static AsteroidPoly Active => active;

    /// <summary>
    /// Lays out and configures a body made at runtime from a prototype, without generating it (the asteroid streamer's): its chunk grid
    /// from its first chunk's Root Size, then each chunk's hull and material layers. Call it while the body is still inactive, after its
    /// Body Shape, palette, World Seed and first chunk's Root Size are set; the chunks generate themselves when the body wakes up.
    /// </summary>
    public void Prepare(AsteroidBody body)
    {
        if (body == null) return;
        List<VoxelGenerator> chunks = LayOutChunks(body, out int bodyDepth, out int chunkDepth);
        foreach (VoxelGenerator generator in chunks)
        {
            ConfigureHull(generator, chunkDepth, bodyDepth);
            ConfigureLayers(generator, chunkDepth, bodyDepth, body.ChunksPerAxis);
        }
        ConfigureBody(body);
    }

    readonly List<AsteroidBody> onlyBodies = new List<AsteroidBody>();
    bool applyAll = true;

    void Request()
    {
#if UNITY_EDITOR
        if (EditorPause.Paused) return;
#endif
        pending = true;
        WakeEditor();
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Poly.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        Tick();
        // The readout walks every hull piece of every body: once a second in Play (it cost ~19 ms a frame with a big planet).
        if (!Application.isPlaying || Time.unscaledTime >= nextCount) { nextCount = Time.unscaledTime + 1f; CountMesh(); }
    }

    void Tick()
    {
        if (!pending) return;
#if UNITY_EDITOR
        if (EditorPause.Paused) { pending = false; return; } // paused after it was requested
#endif
        pending = !TryApply();
        if (!pending) { onlyBodies.Clear(); applyAll = true; }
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
        var bodies = applyAll || onlyBodies.Count == 0 ? new List<AsteroidBody>(Bodies()) : new List<AsteroidBody>(onlyBodies);
        bodies.RemoveAll(b => b == null);
        foreach (AsteroidBody body in bodies)
            foreach (VoxelGenerator generator in body.Chunks)
                if (generator != null && generator.IsInitialized && (generator.HullGeneratorsWorking || generator.VoxelTreeDirty || generator.Locked)) return false;

        foreach (AsteroidBody body in bodies)
        {
            List<VoxelGenerator> chunks = LayOutChunks(body, out int bodyDepth, out int chunkDepth);
            foreach (VoxelGenerator generator in chunks)
            {
                ConfigureHull(generator, chunkDepth, bodyDepth);
                ConfigureLayers(generator, chunkDepth, bodyDepth, body.ChunksPerAxis);
                Regenerate(generator);
            }
            ConfigureBody(body);
        }
        return true;
    }

    IEnumerable<AsteroidBody> Bodies()
    {
        if (asteroids != null && asteroids.Count > 0)
        {
            var seen = new HashSet<AsteroidBody>();
            foreach (VoxelGenerator generator in asteroids)
            {
                AsteroidBody body = generator != null ? generator.GetComponentInParent<AsteroidBody>() : null;
                if (body != null && seen.Add(body)) yield return body;
            }
            yield break;
        }
        foreach (AsteroidBody body in FindObjectsByType<AsteroidBody>()) yield return body;
    }

    IEnumerable<VoxelGenerator> Targets()
    {
        foreach (AsteroidBody body in Bodies())
            foreach (VoxelGenerator generator in body.Chunks)
                if (generator != null) yield return generator;
    }

    /// <summary>
    /// Snaps the body's volume to spacing x 2^depth and splits it into a grid of chunks no wider than Max Chunk
    /// Voxels: the first chunk is kept, missing ones are copied from it, extra ones are removed. Each chunk gets
    /// its grid position (Chunk Hash), size and place, with the grid centred on the body.
    /// </summary>
    List<VoxelGenerator> LayOutChunks(AsteroidBody body, out int bodyDepth, out int chunkDepth)
    {
        body.RefreshChunks();
        var existing = new List<VoxelGenerator>(body.Chunks);
        VoxelGenerator template = existing.Find(g => g.ChunkHash == Vector3Int.zero) ?? existing[0];

        float bodySize = template.RootSize * body.ChunksPerAxis;
        float voxelSpacing = SpacingFor(body);
        bodyDepth = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(bodySize, voxelSpacing * 2f) / voxelSpacing, 2f)), 1, 14);
        int bodyVoxels = 1 << bodyDepth;
        int chunkVoxels = Mathf.Min(bodyVoxels, (int)maxChunkVoxels);
        chunkDepth = Mathf.RoundToInt(Mathf.Log(chunkVoxels, 2f));
        int perAxis = bodyVoxels / chunkVoxels;
        float chunkSize = voxelSpacing * chunkVoxels;
        float size = voxelSpacing * bodyVoxels;
        if (body.ChunksPerAxis != perAxis) { body.ChunksPerAxis = perAxis; MarkDirty(body); }

        var byHash = new Dictionary<Vector3Int, VoxelGenerator>();
        foreach (VoxelGenerator g in existing)
        {
            Vector3Int h = g.ChunkHash;
            bool inGrid = h.x >= 0 && h.y >= 0 && h.z >= 0 && h.x < perAxis && h.y < perAxis && h.z < perAxis;
            if (g != template && (!inGrid || byHash.ContainsKey(h))) { if (g.IsInitialized) g.CleanUp(); DestroyNow(g.gameObject); continue; }
            if (g == template) h = template.ChunkHash = Vector3Int.zero;
            byHash[h] = g;
        }

        var chunks = new List<VoxelGenerator>();
        for (int z = 0; z < perAxis; z++)
            for (int y = 0; y < perAxis; y++)
                for (int x = 0; x < perAxis; x++)
                {
                    var hash = new Vector3Int(x, y, z);
                    if (!byHash.TryGetValue(hash, out VoxelGenerator chunk)) chunk = CopyChunk(template, body.transform, hash);
                    if (!Mathf.Approximately(chunk.RootSize, chunkSize)) chunk.RootSize = chunkSize;
                    chunk.ChunkHash = hash;
                    chunk.transform.localPosition = new Vector3(x, y, z) * chunkSize - Vector3.one * (size * 0.5f);
                    chunk.transform.localRotation = Quaternion.identity;
                    chunk.gameObject.name = perAxis == 1 ? template.gameObject.name.Split(' ')[0] : $"Chunk {x},{y},{z}";
                    MarkDirty(chunk);
                    MarkDirty(chunk.transform);
                    chunks.Add(chunk);
                }
        body.RefreshChunks();
        return chunks;
    }

    /// <summary>A new chunk: a copy of the template generator, without its hull pieces (they belong to the template).</summary>
    static VoxelGenerator CopyChunk(VoxelGenerator template, Transform parent, Vector3Int hash)
    {
        GameObject copy = Instantiate(template.gameObject, parent);
        foreach (VoxelPiece piece in copy.GetComponentsInChildren<VoxelPiece>(true))
        {
            if (piece.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            if (piece.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = null;
            piece.voxelMesh = null;
            DestroyImmediate(piece.gameObject);
        }
        VoxelGenerator chunk = copy.GetComponent<VoxelGenerator>();
        chunk.ChunkHash = hash;
#if UNITY_EDITOR
        // Voxelica treats a generator whose saved id isn't its own as an editor duplicate and copies the
        // original's data into it; this copy generates its own.
        chunk.instanceID = copy.GetEntityId();
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(copy, "Add chunk");
#endif
        return chunk;
    }

    /// <summary>Every body moves: a non-kinematic Rigidbody (its mass, centre of mass and inertia come from the voxels; see AsteroidBody).</summary>
    static void ConfigureBody(AsteroidBody body)
    {
        Rigidbody rb = body.GetComponent<Rigidbody>();
        if (rb != null && rb.isKinematic) { rb.isKinematic = false; MarkDirty(rb); }
        if (rb != null && rb.useGravity) { rb.useGravity = false; MarkDirty(rb); }
        if (rb != null && rb.collisionDetectionMode != CollisionDetectionMode.ContinuousSpeculative) { rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; MarkDirty(rb); } // see AsteroidBody.Start
    }

    void ConfigureHull(VoxelGenerator generator, int chunkDepth, int bodyDepth)
    {
        int resolution = 1 << chunkDepth;
        AsteroidPalette hullPalette = generator.GetComponentInParent<AsteroidPalette>(true);
        int paletteSlots = hullPalette != null ? hullPalette.Count : 3;
        int freshDimension = BodyFresh.DimensionFor(paletteSlots);
        int Layer(int k) => k <= paletteSlots ? k : -1; // dimensions past the palette's are not shares (the next one is freshness)
        BodyShape shape = generator.GetComponentInParent<BodyShape>(true);
        // A Body Shape can set its own cell size; otherwise big bodies use bigger cells instead of more of them.
        int cellWidth = shape != null && shape.CellVoxels > 0
            ? Mathf.Max(shape.CellVoxels, 2)
            : Mathf.Max((int)voxelsPerCell, (1 << bodyDepth) / (int)maxCellsPerAxis, 2); // the hull needs at least 2
        cellWidth = Mathf.Min(cellWidth, resolution);
        int cells = Mathf.Max(1, resolution / cellWidth);

        foreach (ModularUniformVisualHull hull in generator.GetComponentsInChildren<ModularUniformVisualHull>(true))
        {
            hull.width = cellWidth;
            hull.Cell_Subdivision = cells;
            hull.frameBudgetPerCell = hullFrameBudget;
            hull.NoCollision = false;
            hull.NoDistanceCollision = false; // EnableCollision must run after every mesh change (ColliderBaker hooks it)
            hull.ConvexCollider = true; // every body is a moving Rigidbody, which needs convex colliders (ColliderBaker cuts them into small pieces)

            SurfaceModifier_Normals normals = null;
            foreach (SurfaceModifierContainer module in hull.PostProcessModules)
            {
                if (module != null && module.Modifier is SurfaceModifier_Normals existing) normals = existing;
                // Every body reads palette slots 0-11 from dimensions 1-12 (missing dimensions are skipped).
                if (module != null && module.Modifier is SurfaceModifier_MultiTexture_V2 layers)
                {
                    layers.Layer1Dimension = Layer(1); layers.Layer2Dimension = Layer(2); layers.Layer3Dimension = Layer(3); layers.Layer4Dimension = Layer(4);
                    layers.Layer5Dimension = Layer(5); layers.Layer6Dimension = Layer(6); layers.Layer7Dimension = Layer(7); layers.Layer8Dimension = Layer(8);
                    layers.Layer9Dimension = Layer(9); layers.Layer10Dimension = Layer(10); layers.Layer11Dimension = Layer(11); layers.Layer12Dimension = Layer(12);
                    layers.FreshnessDimension = freshDimension; // after the palette's dimensions; written to UV5 .y (see BodyFresh)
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

    }

    /// <summary>Shape on dimension 0, one material layer per palette slot on dimensions 1..N, freshness on N + 1.</summary>
    void ConfigureLayers(VoxelGenerator generator, int depth, int bodyDepth, int perAxis)
    {
        WorldGenerator world = generator.GetComponent<WorldGenerator>();
        if (world == null) return;
        AsteroidPalette palette = generator.GetComponentInParent<AsteroidPalette>(true);
        int slots = palette != null ? palette.Count : 3;
        // One more dimension after the palette's: freshness (BodyFresh), 0 = crust, 255 = freshly cut. No cluster ever writes it.
        if (generator.DimensionCount != slots + 2) { generator.DimensionCount = slots + 2; MarkDirty(generator); }
        world.ClearUnusedDimensions = false;
        // The composition cap is for the whole body (depth 7 on a 128 m body = 1 m cells); a chunk is bodyDepth - depth levels smaller.
        int compositionDepth = Mathf.Clamp(Mathf.Min(bodyDepth, compositionDepthCap) - (bodyDepth - depth), 1, depth);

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

        BodyShape shape = generator.GetComponentInParent<BodyShape>(true);
        foreach (WorldAlgorithmCluster cluster in world.GetComponentsInChildren<WorldAlgorithmCluster>(true))
        {
            cluster.TargetDepth = cluster.TargetDimension == 0 ? depth : compositionDepth;
            // Voxelica quietly skips a pass over 10 million voxels (depth 8 and up) unless told it's intended.
            cluster.IgnoreWarnings = generator.GetBlockCount(cluster.TargetDepth) >= 10000000;
            MarkDirty(cluster);
            if (cluster.TargetDimension != 0) continue;

            foreach (WorldAlgorithm_PerlinNoise_Planet planet in cluster.GetComponentsInChildren<WorldAlgorithm_PerlinNoise_Planet>(true))
            {
                // Voxelica sizes this pass in units of the chunk (its Root Size) and places it by Chunk Hash, so for a
                // grid of perAxis chunks the body's values are scaled up by perAxis and the centre is the grid's middle.
                // Every chunk then samples the same body-wide shape.
                planet.Radius = (shape != null ? shape.Radius : radius) * perAxis;
                planet.Amplitude = (shape != null ? shape.Lumpiness : lumpiness) * perAxis;
                planet.Frequency = (shape != null ? shape.LumpFrequency : lumpFrequency) / perAxis;
                planet.Octaves = shape != null ? shape.DetailLayers : detailLayers;
                planet.Center = -Vector3.one * (perAxis * 0.5f);
                // Density drops by Falloff * 40 per chunk width. Spread 255 over surfaceSoftness voxels.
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
        if (!Application.isPlaying && !EditorPause.Paused) UnityEditor.EditorUtility.SetDirty(o);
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

    float nextCount;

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
