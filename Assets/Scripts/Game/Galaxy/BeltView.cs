using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the asteroid belts of the solar system the camera is in, from afar: a band of specks and faint dust along each belt's clumps (AsteroidBelt), so
/// the ring is seen from anywhere in the system. Within a few km it fades and the streamer's real asteroids are there instead; a speck stands for no
/// particular one. One mesh, built once a system in metres from the star; the shader (Stardust/Belt) places it from the star's galactic position, so an
/// origin shift moves nothing. Created at run time by the streamer (Ensure).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(905)]
public sealed class BeltView : MonoBehaviour
{
    /// <summary>The specks of a whole system's belts, at most, and one cloud of dust for this many clumps.</summary>
    const int MostSpecks = 18000, ClumpsPerCloud = 2;
    const float LeastSpeck = 35f, MostSpeck = 110f;
    const double TrueDrawFraction = 0.5, MostDrawFraction = 0.8;

    static readonly int StarColorId = Shader.PropertyToID("_StarColor"), StarAtId = Shader.PropertyToID("_StarAt"), SqueezeId = Shader.PropertyToID("_Squeeze");

    Material material;
    MaterialPropertyBlock block;
    Mesh mesh;
    SolarSystem shown;

    public static BeltView Ensure(GameObject host) => host.TryGetComponent(out BeltView own) ? own : host.AddComponent<BeltView>();

    void OnDestroy() { if (mesh != null) Destroy(mesh); }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        StarLayout stars = Envelopes.Stars;
        if (cam == null || stars == null || !stars.HasSystems) return;
        Vector3 eye = cam.transform.position;
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(eye);
        SolarSystem system = SolarSystems.At(stars.Seed, eyeAt);
        if (system != shown) { shown = system; Build(system); }
        if (system.Star == null || mesh == null || mesh.vertexCount == 0) return;
        if (material == null) material = SunView.LoadMaterial("Sun/Belt", "Stardust/Belt");
        if (material == null) return;

        block ??= new MaterialPropertyBlock();
        StarKindDef def = (stars.InCell(system.Star.Cell) ?? system.Star).Def; // the home star as it is now
        float light = Mathf.Pow(Mathf.Max(0.05f, SunRunner.LightShare(system.Star)), 0.6f);
        block.SetColor(StarColorId, Color.Lerp(Color.white, new Color(def.R, def.G, def.B), 0.5f) * light);
        Double3 toStar = system.Centre - eyeAt; // exact: both are galactic
        block.SetVector(StarAtId, WorldOrigin.ToVector3(toStar));
        block.SetVector(SqueezeId, new Vector4((float)(cam.farClipPlane * TrueDrawFraction), (float)(cam.farClipPlane * MostDrawFraction), 0f, 0f));
        var parameters = new RenderParams(material)
        {
            matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0,
            worldBounds = new Bounds(eye, Vector3.one * cam.farClipPlane * 2f),
        };
        Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.identity);
    }

    struct Vertex { public Vector3 Position; public Vector2 Corner; public Vector3 Kind; }

    void Build(SolarSystem system)
    {
        if (mesh == null) mesh = new Mesh { name = "Asteroid belts", hideFlags = HideFlags.DontSave };
        mesh.Clear();
        int clumps = 0;
        double volume = 0.0;
        foreach (SystemLane lane in system.Lanes)
            if (lane.Belt != null)
                foreach (FieldLobe lobe in lane.Belt.Lobes) { clumps++; volume += lobe.Radius * lobe.Radius * lobe.Radius; }
        if (clumps == 0) return;

        var rng = new Rng(SeedHash.Hash(system.Seed, 0x42454C54, system.Cell.X, system.Cell.Y, system.Cell.Z));
        var vertices = new System.Collections.Generic.List<Vertex>((MostSpecks + clumps) * 4);
        int clump = 0;
        foreach (SystemLane lane in system.Lanes)
        {
            if (lane.Belt == null) continue;
            foreach (FieldLobe lobe in lane.Belt.Lobes)
            {
                Vector3 middle = WorldOrigin.ToVector3(lobe.Offset);
                if (clump++ % ClumpsPerCloud == 0) Add(vertices, middle, (float)lobe.Radius * 1.9f, 1f, 0.7f + 0.6f * (float)rng.NextDouble());
                double share = MostSpecks * lobe.Radius * lobe.Radius * lobe.Radius / volume;
                int count = (int)share + (rng.Chance(share - System.Math.Floor(share)) ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    float size = (float)rng.NextDouble(), shade = 0.6f + 0.8f * (float)rng.NextDouble();
                    Vector3 at = middle + WorldOrigin.ToVector3(rng.Direction() * (lobe.Radius * System.Math.Pow(rng.NextDouble(), 0.45)));
                    Add(vertices, at, LeastSpeck + (MostSpeck - LeastSpeck) * size * size * size, 0f, shade);
                }
            }
        }

        int n = vertices.Count;
        var indices = new int[n / 4 * 6];
        for (int q = 0, t = 0; q < n; q += 4)
        {
            indices[t++] = q; indices[t++] = q + 2; indices[t++] = q + 1;
            indices[t++] = q + 1; indices[t++] = q + 2; indices[t++] = q + 3;
        }
        mesh.SetVertexBufferParams(n, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                                      new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
                                      new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3));
        mesh.SetVertexBufferData(vertices, 0, 0, n);
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        mesh.UploadMeshData(false);
    }

    static void Add(System.Collections.Generic.List<Vertex> into, Vector3 at, float radius, float cloud, float shade)
    {
        for (int i = 0; i < 4; i++)
            into.Add(new Vertex { Position = at, Corner = new Vector2((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f), Kind = new Vector3(radius, cloud, shade) });
    }
}
