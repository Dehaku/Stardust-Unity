using System.Collections.Generic;
using Fraktalia.Utility.NativeNoise;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// A low-detail copy of a body, shown while its chunks are still being generated, so the body doesn't appear
/// chunk by chunk. The real hull pieces are kept hidden until every chunk is generated and meshed, then they
/// all appear at once and the stand-in goes.
///
/// For now (DetailedShape off) the stand-in is a plain light blue sphere of the body's base radius, so it's
/// obvious the body is still generating.
///
/// With DetailedShape on, it's a sphere mesh pushed out to the body's surface by the same noise the world
/// generation uses (Voxelica's planet pass on dimension 0, read from the body's first chunk), and coloured from
/// the same ore field (AsteroidOres), so it's the same shape and colours, just without the fine detail. It uses
/// the body's own material, so lighting and textures match too. Built once, in a Burst job, in a few milliseconds.
///
/// AsteroidBody adds it on Start. Bodies that don't generate from noise (split halves, bodies loaded from a
/// save, or ones without the planet pass) get none.
/// </summary>
public class BodyStandIn : MonoBehaviour
{
    static readonly HashSet<Transform> hiding = new HashSet<Transform>();
    static readonly Dictionary<int, (Vector3[] directions, int[] triangles)> spheres = new Dictionary<int, (Vector3[], int[])>();
    static readonly int[] SlotIds = { Shader.PropertyToID("_SlotMatter0"), Shader.PropertyToID("_SlotMatter1"), Shader.PropertyToID("_SlotMatter2") };

    /// <summary>
    /// Off for now: the stand-in is a plain light blue sphere of the body's size, which reads clearly as "still
    /// generating". On: a low-detail copy of the body's real shape and colours (see the class summary).
    /// </summary>
    public static bool DetailedShape = false;
    static Material placeholder;

    [Tooltip("Seconds after which the real body is shown anyway, even if a chunk never reports done.")]
    [SerializeField] float giveUpSeconds = 90f;

    /// <summary>
    /// Whether the stand-in is drawn at all. Off, the body's real pieces are still kept hidden until every chunk is generated and meshed,
    /// but nothing shows in their place (the asteroid streamer draws its own, far cheaper stand-in until then). Set right after adding.
    /// </summary>
    [System.NonSerialized] public bool ShowPlaceholder = true;

    AsteroidBody body;
    GameObject standIn;
    Mesh mesh;
    bool decided;
    int readyFrames;
    float startTime;

    /// <summary>True while this body's real pieces are kept hidden behind its stand-in.</summary>
    public static bool IsHiding(Transform body) => body != null && hiding.Contains(body);

    /// <summary>Seconds the last stand-in took to build (main thread, including the job).</summary>
    public static float LastBuildMs { get; private set; }

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        hiding.Clear();
        ModularUniformVisualHull.AfterCellApplied -= HideNewPiece;
        ModularUniformVisualHull.AfterCellApplied += HideNewPiece;
    }

    /// <summary>A hull cell of a body still behind its stand-in got its mesh: keep it hidden for now.</summary>
    static void HideNewPiece(ModularUniformVisualHull hull, int cellIndex, NativeMeshData data)
    {
        if (hiding.Count == 0 || hull == null || hull.engine == null) return;
        Transform owner = hull.engine.transform.parent;
        if (owner == null || !hiding.Contains(owner)) return;
        if (cellIndex < 0 || cellIndex >= hull.VoxelMeshes.Count) return;
        VoxelPiece piece = hull.VoxelMeshes[cellIndex];
        if (piece != null && piece.meshrenderer != null) piece.meshrenderer.forceRenderingOff = true;
    }

    void Awake()
    {
        body = GetComponent<AsteroidBody>();
        startTime = Time.time;
    }

    // Decided on the first LateUpdate rather than in Start: by then every Start has run, so the world
    // generators have queued their work and "not generated yet" can be told from "nothing to generate".
    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.StandIn.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (body == null) { Destroy(this); return; }
        if (!decided)
        {
            decided = true;
            if (AllReady() || !Build()) { Destroy(this); return; }
            hiding.Add(transform);
            SetPiecesHidden(true);
            return;
        }

        if (AllReady()) readyFrames++;
        else readyFrames = 0;
        // A few frames in a row: between a world pass and its hull rebuild every flag can briefly read "done".
        if (readyFrames >= 3 || Time.time - startTime > giveUpSeconds) Destroy(this);
    }

    void OnDestroy()
    {
        if (hiding.Remove(transform)) SetPiecesHidden(false);
        if (standIn != null) Destroy(standIn);
        if (mesh != null) Destroy(mesh);
    }

    void SetPiecesHidden(bool hidden)
    {
        foreach (VoxelGenerator chunk in body.Chunks)
        {
            if (chunk == null) continue;
            foreach (MeshRenderer r in chunk.GetComponentsInChildren<MeshRenderer>(true)) r.forceRenderingOff = hidden;
        }
    }

    bool AllReady()
    {
        foreach (VoxelGenerator chunk in body.Chunks)
            if (!ChunkReady(chunk)) return false;
        return true;
    }

    /// <summary>Generated and meshed: no world generation queued, no tree or hull work left.</summary>
    static bool ChunkReady(VoxelGenerator g)
    {
        if (g == null || !g.isActiveAndEnabled) return true;
        if (AsteroidBody.WorldPending(g)) return false;
        return g.IsIdle && !g.HullsDirty && !g.Locked;
    }

    bool Build()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        IReadOnlyList<VoxelGenerator> chunks = body.Chunks;
        if (chunks.Count == 0 || chunks[0] == null) return false;
        VoxelGenerator chunk = chunks[0];
        foreach (VoxelGenerator g in chunks)
            if (g != null && g.savesystem != null && g.savesystem.enabled && g.savesystem.LoadOnStart) return false; // loaded, not generated
        WorldGenerator world = chunk.GetComponent<WorldGenerator>();
        if (world == null) return false;
        WorldAlgorithm_PerlinNoise_Planet shape = null;
        foreach (WorldAlgorithmCluster cluster in world.GetComponentsInChildren<WorldAlgorithmCluster>(true))
            if (cluster.TargetDimension == 0) { shape = cluster.GetComponentInChildren<WorldAlgorithm_PerlinNoise_Planet>(true); if (shape != null) break; }
        if (shape == null || shape.Disabled) return false;
        ModularUniformVisualHull hull = chunk.GetComponentInChildren<ModularUniformVisualHull>(true);
        if (hull == null || hull.VoxelMaterial == null) return false;
        if (!ShowPlaceholder) return true; // the pieces stay hidden until the body is meshed, but something else is drawn meanwhile

        // The planet pass works in the chunk's local units, centred on the body (see AsteroidPoly.ConfigureLayers):
        // radius, amplitude and frequency are scaled by the chunk's Root Size, and density falls off past the surface.
        float scale = chunk.RootSize;
        float falloff = Mathf.Max(1e-4f, shape.Falloff * 40f / scale);
        float voxel = AsteroidPoly.SpacingFor(chunk) / Mathf.Max(1e-4f, chunk.transform.lossyScale.x); // one voxel, in the chunk's units
        float surfaceOffset = Mathf.Max(0f, shape.StartValue - AsteroidBody.SurfaceLevel) / falloff;
        float halfSize = BodyChunks.BodySize(chunk) * 0.5f - 2f * voxel;

        mesh = DetailedShape
            ? ShapedMesh(world, shape, chunk, scale, falloff, voxel, surfaceOffset, halfSize)
            : PlainSphere(Mathf.Min(shape.Radius * scale + surfaceOffset, halfSize));

        standIn = new GameObject("Stand-in (generating)");
        standIn.hideFlags = HideFlags.DontSave;
        standIn.layer = chunk.gameObject.layer;
        standIn.transform.SetParent(transform, false);
        // Mesh space is the chunk's space with the origin moved to the body's centre.
        Transform c = chunk.transform;
        standIn.transform.SetPositionAndRotation(c.TransformPoint(-BodyChunks.ChunkOrigin(chunk)), c.rotation);
        standIn.transform.localScale = c.localScale;
        standIn.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = standIn.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = DetailedShape ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        if (!DetailedShape)
        {
            renderer.sharedMaterial = PlaceholderMaterial();
            LastBuildMs = (float)clock.Elapsed.TotalMilliseconds;
            return true;
        }
        renderer.sharedMaterial = hull.VoxelMaterial;
        Matter[] palette = AsteroidPalette.For(chunk);
        var block = new MaterialPropertyBlock();
        for (int v = 0; v < 3; v++)
        {
            Vector4 slots = default;
            for (int k = 0; k < 4; k++) { int s = v * 4 + k; slots[k] = s < palette.Length && s < AsteroidOres.MaxSlots ? (float)(int)palette[s] : -1f; }
            block.SetVector(SlotIds[v], slots);
        }
        renderer.SetPropertyBlock(block);
        LastBuildMs = (float)clock.Elapsed.TotalMilliseconds;
        return true;
    }

    /// <summary>A plain sphere of the body's base radius, in the chunk's units.</summary>
    static Mesh PlainSphere(float radius)
    {
        (Vector3[] directions, int[] triangles) sphere = Sphere(3);
        var positions = new Vector3[sphere.directions.Length];
        for (int i = 0; i < positions.Length; i++) positions[i] = sphere.directions[i] * radius;
        var plain = new Mesh { name = "Body stand-in (sphere)" };
        plain.SetVertices(positions);
        plain.SetNormals(sphere.directions);
        plain.SetTriangles(sphere.triangles, 0);
        plain.RecalculateBounds();
        return plain;
    }

    /// <summary>Light blue, slightly glowing so it reads on the dark side too: "this is still generating".</summary>
    static Material PlaceholderMaterial()
    {
        if (placeholder != null) return placeholder;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        placeholder = new Material(shader) { name = "Stand-in (generating)", hideFlags = HideFlags.DontSave };
        var colour = new Color(0.55f, 0.8f, 1f);
        placeholder.SetColor("_BaseColor", colour);
        placeholder.SetFloat("_Smoothness", 0.2f);
        placeholder.SetColor("_EmissionColor", colour * 0.25f);
        placeholder.EnableKeyword("_EMISSION");
        return placeholder;
    }

    /// <summary>The body's own shape and ore colours, from the world generation's noise (see the class summary).</summary>
    Mesh ShapedMesh(WorldGenerator world, WorldAlgorithm_PerlinNoise_Planet shape, VoxelGenerator chunk,
                           float scale, float falloff, float voxel, float surfaceOffset, float halfSize)
    {
        int level = body.ChunksPerAxis > 1 ? 5 : 4;
        (Vector3[] directions, int[] triangles) sphere = Sphere(level);
        int count = sphere.directions.Length;

        // The world generator's own table may not exist yet; one made with the same seed is the same table.
        var permutation = new PermutationTable_Native(1024, 255, world.WorldSeed.GetHashCode());
        var directions = new NativeArray<Vector3>(sphere.directions, Allocator.TempJob);
        var positions = new NativeArray<Vector3>(count, Allocator.TempJob);
        var sharesA = new NativeArray<Vector4>(count, Allocator.TempJob);
        var sharesB = new NativeArray<Vector4>(count, Allocator.TempJob);
        var sharesC = new NativeArray<Vector4>(count, Allocator.TempJob);
        try
        {
            OreField field = AsteroidOres.GetField(chunk, ref permutation);
            new SurfaceJob
            {
                Directions = directions, Positions = positions, SharesA = sharesA, SharesB = sharesB, SharesC = sharesC,
                Permutation = permutation, Field = field,
                Radius = shape.Radius * scale, Amplitude = shape.Amplitude * scale, Frequency = shape.Frequency / scale,
                Lacunarity = shape.Lacunarity, Gain = shape.Gain, Octaves = shape.Octaves, Normalized = shape.Normalized ? 1 : 0,
                SurfaceOffset = surfaceOffset,
                HalfSize = halfSize,
                Inset = voxel,
            }.Schedule(count, 64).Complete();

            var shaped = new Mesh { name = "Body stand-in", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            shaped.SetVertices(positions);
            shaped.SetUVs(2, sharesA);
            shaped.SetUVs(3, sharesB);
            shaped.SetUVs(4, sharesC);
            shaped.SetTriangles(sphere.triangles, 0);
            shaped.RecalculateNormals();
            shaped.RecalculateBounds();
            return shaped;
        }
        finally
        {
            permutation.CleanUp();
            directions.Dispose(); positions.Dispose(); sharesA.Dispose(); sharesB.Dispose(); sharesC.Dispose();
        }
    }

    /// <summary>A unit icosphere, subdivided Level times (level 4: 2,562 vertices; level 5: 10,242). Cached.</summary>
    static (Vector3[], int[]) Sphere(int level)
    {
        if (spheres.TryGetValue(level, out var cached)) return cached;
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var vertices = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < vertices.Count; i++) vertices[i] = vertices[i].normalized;
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var middles = new Dictionary<long, int>();
        int Middle(int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (middles.TryGetValue(key, out int index)) return index;
            index = vertices.Count;
            vertices.Add((vertices[a] + vertices[b]).normalized);
            middles[key] = index;
            return index;
        }
        for (int l = 0; l < level; l++)
        {
            var next = new List<int>(faces.Count * 4);
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = next;
        }
        // (Wound so the faces point outward in Unity's left-handed space.)
        var result = (vertices.ToArray(), faces.ToArray());
        spheres[level] = result;
        return result;
    }

    /// <summary>Per direction: where the planet pass puts the surface, and the ore shares just under it.</summary>
    [BurstCompile]
    struct SurfaceJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Vector3> Directions;
        [WriteOnly] public NativeArray<Vector3> Positions;
        [WriteOnly] public NativeArray<Vector4> SharesA, SharesB, SharesC;
        [ReadOnly] public PermutationTable_Native Permutation;
        public OreField Field;
        public float Radius, Amplitude, Frequency, Lacunarity, Gain, SurfaceOffset, HalfSize, Inset;
        public int Octaves, Normalized;

        float Height(Vector3 p)
        {
            float height = Radius, frequency = Frequency, amplitude = Amplitude;
            for (int i = 0; i < Octaves; i++)
            {
                height += PerlinNoise_Native.Sample3D(p.x, p.y, p.z, frequency, amplitude, ref Permutation);
                frequency *= Lacunarity;
                amplitude *= Gain;
            }
            return height;
        }

        public void Execute(int i)
        {
            Vector3 d = Directions[i];
            // The voxel grid ends at the body's box; the surface can't go past it.
            float limit = HalfSize / Mathf.Max(Mathf.Abs(d.x), Mathf.Max(Mathf.Abs(d.y), Mathf.Abs(d.z)));
            float r;
            if (Normalized == 1) r = Height(d * Radius) + SurfaceOffset; // noise sampled on the sphere: depends on direction only
            else
            {
                // Noise sampled at the point itself: the surface is where distance = height there. A few fixed-point steps.
                r = Radius + SurfaceOffset;
                for (int k = 0; k < 6; k++) r = Mathf.Min(Height(d * Mathf.Clamp(r, 0f, limit)) + SurfaceOffset, limit);
            }
            r = Mathf.Clamp(r, 0f, limit);
            Positions[i] = d * r;

            Vector3 inside = d * Mathf.Max(0f, r - Inset);
            Vector4 a = default, b = default, c = default;
            for (int s = 0; s < Field.SlotCount && s < 12; s++)
            {
                float share = Field.Sample(inside, s, ref Permutation) * 255f;
                if (s < 4) a[s] = share; else if (s < 8) b[s - 4] = share; else c[s - 8] = share;
            }
            SharesA[i] = a; SharesB[i] = b; SharesC[i] = c;
        }
    }
}
