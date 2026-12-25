using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the stars of the galaxy (StarLayout): each nearby one as a boiling sphere (the Stardust/Sun shader) with a corona behind its edge,
/// a lens flare on the nearest, and the scene's directional light steered so it shines from the nearest star onto the ship, tinted by the
/// star's kind. Stars are not bodies: nothing here is physical, and everything is drawn every frame from galactic positions (never from
/// a kept Unity position), so an origin shift moves nothing (CLAUDE.md, floating origin).
///
/// A star beyond the camera's far plane is drawn pulled in along the line of sight and shrunk by the same ratio, so it keeps its angular
/// size, with the same distance squeeze as the far planets (AsteroidStreamer.Bodies.cs, BigBodyLayout.StandInDistance): the squeeze never
/// reorders things, so a nearer planet's stand-in or a ship is still in front. The sphere writes depth (opaque, drawn before the sky) so
/// the sky never paints over it and nearer things hide it; the corona is additive and depth tested, at the star's centre depth.
///
/// Created at run time by the streamer (SunView.Ensure), so no scene needs changing. Materials come from Resources/Sun (made by
/// Stardust > Sun Assets, so a player build keeps the shaders) with a Shader.Find fallback.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(900)]
public sealed partial class SunView : MonoBehaviour
{
    /// <summary>Stars further than this from the camera's galactic position are not drawn or marked (the star cells reach about this far anyway).</summary>
    public const double ViewRange = EnvelopeRules.StarlightRange;
    /// <summary>The same in a galaxy with solar systems: from between two of them the stars of both, and the next few, are seen.</summary>
    const double SystemViewRange = 700000.0;
    /// <summary>The same fractions of the camera's far plane the far planets use: true size up to the first, squeezed into the second.</summary>
    const double TrueDrawFraction = 0.5, MostDrawFraction = 0.8;
    /// <summary>Seconds between looks for the stars around (they never move, only which ones are near).</summary>
    const float RefreshSeconds = 0.25f;
    /// <summary>The corona quad's half width, in star radii.</summary>
    const float CoronaRadii = 4f;

    public static SunView Active { get; private set; }

    /// <summary>The stars around the camera, nearest first, refreshed a few times a second (for the HUD). Never null, may be empty.</summary>
    public static readonly List<Star> Nearby = new List<Star>();

    public static SunView Ensure(GameObject host) => host.TryGetComponent(out SunView own) ? own : host.AddComponent<SunView>();

    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    static readonly int RadiiId = Shader.PropertyToID("_Radii");
    static readonly int SpotsId = Shader.PropertyToID("_SpotAmount");
    static readonly int FalloffId = Shader.PropertyToID("_Falloff");
    /// <summary>A neutron star's corona, in its own small radii.</summary>
    const float NeutronCoronaRadii = 14f;

    Mesh sphere, quad;
    Material surface, corona;
    MaterialPropertyBlock block; // made on first use (not allowed in a field initializer)
    readonly List<Star> around = new List<Star>();
    StarLayout layout;
    float refreshStamp = float.NegativeInfinity;

    void OnEnable() { Active = this; }

    void OnDisable()
    {
        if (Active == this) Active = null;
        Nearby.Clear();
        RestoreLight();
    }

    void OnDestroy()
    {
        if (sphere != null) Destroy(sphere);
        if (quad != null) Destroy(quad);
        if (softGlow != null) Destroy(softGlow);
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        StarLayout stars = Envelopes.Stars;
        if (cam == null || stars == null)
        {
            if (stars == null) { layout = null; Nearby.Clear(); }
            RestoreLight();
            return;
        }
        Transform eye = cam.transform;
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(eye.position);
        if (stars != layout || Time.unscaledTime - refreshStamp >= RefreshSeconds)
        {
            layout = stars;
            refreshStamp = Time.unscaledTime;
            stars.Around(eyeAt, around);
            Nearby.Clear();
            foreach (Star s in around)
                if (GalacticPosition.Distance(eyeAt, s.Centre) - s.Radius <= (stars.HasSystems ? SystemViewRange : ViewRange)) Nearby.Add(s);
        }
        EnsureResources();
        block ??= new MaterialPropertyBlock();
        if (surface == null || corona == null || sphere == null) return;

        double far = cam.farClipPlane;
        double near = far * TrueDrawFraction, most = far * MostDrawFraction;
        Star lightedStar = null;
        Vector3 flareAt = default;
        float flareSize = 0f;
        for (int i = 0; i < Nearby.Count; i++)
        {
            Star star = stars.InCell(Nearby[i].Cell) ?? Nearby[i]; // the home star as it is this very frame (SunRunner)
            Double3 toStar = star.Centre - eyeAt; // exact: both are galactic
            double distance = toStar.Length;
            if (distance < 1e-3) continue;
            Vector3 direction = WorldOrigin.ToVector3(toStar / distance);
            double ratio = BigBodyLayout.StandInDistance(distance, near, most) / distance;
            Vector3 at = eye.position + WorldOrigin.ToVector3(toStar * ratio);
            float size = (float)(star.Radius * ratio);
            if (i == 0)
            {
                // The nearest by centre lights the scene and gets the lens flare, just in front of its sphere so its own depth does not hide it.
                SteerLight(star, -direction, distance - star.Radius);
                lightedStar = star; flareAt = at; flareSize = size;
            }
            if (SunRunner.IsHome(star)) DrawFlareFront(cam, star, direction, distance, eyeAt); // seen whichever way the camera looks
            // Well behind the camera and small in the sky: nothing to draw.
            if (distance > star.Radius * 6.0 && Vector3.Dot(direction, eye.forward) < -0.2f) continue;
            DrawStar(star, at, size, direction, eye);
        }
        if (Nearby.Count == 0) RestoreLight();
        else if (lightedStar != null) DrawFlare(cam, lightedStar, flareAt, flareSize);
    }

    void DrawStar(Star star, Vector3 at, float size, Vector3 direction, Transform eye)
    {
        StarKindDef def = star.Def;
        var colour = new Color(def.R, def.G, def.B, 1f);
        float seed = (star.Id & 0xFFFF) * 0.0137f;

        block.Clear();
        block.SetColor(ColorId, colour);
        block.SetFloat(SeedId, seed);
        bool home = SunRunner.IsHome(star);
        float burst = home ? SunRunner.FlareSight : 0f;
        float lively = home ? HomeGlow() : 1f; // its flicker, its flares and the flash of its end
        block.SetFloat(IntensityId, SurfaceIntensity(star.Kind) * lively);
        block.SetFloat(SpotsId, home ? SunRunner.Look.Spots : star.Kind == StarKind.NeutronStar ? 0f : 0.5f);
        var parameters = new RenderParams(surface) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, sphere, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * size));

        block.Clear();
        block.SetColor(ColorId, colour);
        block.SetFloat(SeedId, seed);
        block.SetFloat(IntensityId, SurfaceIntensity(star.Kind) * 0.45f * lively);
        // A flare throws the corona far out, and a dead star's is wide for its size or it would be a speck.
        float radii = star.Kind == StarKind.NeutronStar ? NeutronCoronaRadii * (1f + (home ? 5f * SunRunner.Look.Flash : 0f)) : CoronaRadii * (1f + (home ? 0.8f * Mathf.Min(1.5f, burst) : 0f));
        block.SetFloat(RadiiId, radii);
        block.SetFloat(FalloffId, star.Kind == StarKind.NeutronStar ? 0.7f : 3.2f / (1f + 1.5f * burst));
        var coronaParameters = new RenderParams(corona) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Quaternion facing = Quaternion.LookRotation(-direction, eye.up);
        Graphics.RenderMesh(coronaParameters, quad, 0, Matrix4x4.TRS(at, facing, Vector3.one * (size * radii * 2f)));
        if (star.Kind == StarKind.NeutronStar) DrawBeams(star, at, size, eye.GetComponent<Camera>());
        if (home) DrawEruption(at, size, direction);
        if (home && SunRunner.Look.Flash > 0f) DrawShockwave(at, size);
    }

    /// <summary>HDR brightness of a kind's surface (bloom lights it).</summary>
    static float SurfaceIntensity(StarKind kind) => kind == StarKind.RedDwarf ? 1.2f : kind == StarKind.Yellow ? 1.5f : kind == StarKind.NeutronStar ? 5f : 2.0f;

    // ------------------------------------------------------------------ resources

    void EnsureResources()
    {
        if (sphere == null) sphere = MakeSphere(48, 24);
        if (quad == null) quad = MakeQuad();
        if (surface == null) surface = LoadMaterial("Sun/SunSurface", "Stardust/Sun");
        if (corona == null) corona = LoadMaterial("Sun/SunCorona", "Stardust/SunCorona");
    }

    internal static Material LoadMaterial(string resource, string shaderName)
    {
        Material material = Resources.Load<Material>(resource);
        if (material != null) return material;
        Shader shader = Shader.Find(shaderName);
        if (shader == null) return null;
        return new Material(shader) { name = shaderName, hideFlags = HideFlags.DontSave };
    }

    /// <summary>A unit sphere (so a vertex's position is its direction, which the shader uses), longitude by latitude.</summary>
    internal static Mesh MakeSphere(int segments, int rings)
    {
        var vertices = new Vector3[(segments + 1) * (rings + 1)];
        var triangles = new int[segments * rings * 6];
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * r / rings;
            for (int s = 0; s <= segments; s++)
            {
                float theta = 2f * Mathf.PI * s / segments;
                vertices[r * (segments + 1) + s] = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            }
        }
        int t = 0;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * (segments + 1) + s, b = a + segments + 1;
                // Wound so the outside faces out (Cull Back).
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b;
                triangles[t++] = a + 1; triangles[t++] = b + 1; triangles[t++] = b;
            }
        var mesh = new Mesh { name = "Sun sphere", hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.normals = vertices;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
        return mesh;
    }

    /// <summary>A unit quad in the XY plane, centred, uv 0 to 1.</summary>
    static Mesh MakeQuad()
    {
        var mesh = new Mesh { name = "Sun corona quad", hideFlags = HideFlags.DontSave };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.1f));
        return mesh;
    }
}
