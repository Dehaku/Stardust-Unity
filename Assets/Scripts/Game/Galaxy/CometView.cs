using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the comets (CometSpawner.All): a glowing coma, a straight blue ion tail and a wider, slightly curved white-yellow dust tail. Like
/// SunView everything is drawn every frame from the comet's galactic position relative to the camera (never from a kept Unity position),
/// so an origin shift moves nothing. The tails point away from the comet's nearest star, not behind its motion, and are longer the nearer
/// the star (CometRules.TailLength). They show within CometRules.SeenRange of the camera and fade in when a comet is made and out after
/// it is touched (CometRules.Visibility).
///
/// The meshes are two small shared ones (a quad and a ribbon) and each draw sets its numbers through a MaterialPropertyBlock, so a frame
/// allocates nothing. The shaders (Stardust/CometComa, Stardust/CometTail) do the billboarding and the bending. They live in
/// Resources/Shaders (so a player build has them) with a Shader.Find fallback. Created by CometSpawner.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(900)]
public sealed class CometView : MonoBehaviour
{
    const int RibbonSegments = 20;
    /// <summary>The tails are not drawn past this fraction of the camera's far plane (they never are within 12 km on the usual far plane).</summary>
    const float FarFraction = 0.95f;

    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int RadiusId = Shader.PropertyToID("_Radius");
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    static readonly int FadeId = Shader.PropertyToID("_Fade");
    static readonly int AxisId = Shader.PropertyToID("_Axis");
    static readonly int CurveId = Shader.PropertyToID("_Curve");
    static readonly int LengthId = Shader.PropertyToID("_Length");
    static readonly int WidthId = Shader.PropertyToID("_Width");
    static readonly int TipWidthId = Shader.PropertyToID("_TipWidth");
    static readonly int StreakId = Shader.PropertyToID("_Streak");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    static readonly int FalloffId = Shader.PropertyToID("_Falloff");

    static readonly Color ComaColour = new Color(0.78f, 0.93f, 1.0f, 1f);
    static readonly Color IonColour = new Color(0.30f, 0.62f, 1.0f, 1f);
    static readonly Color DustColour = new Color(1.0f, 0.93f, 0.72f, 1f);

    Mesh quad, ribbon;
    Material coma, tail;
    MaterialPropertyBlock block;

    void OnDestroy()
    {
        if (quad != null) Destroy(quad);
        if (ribbon != null) Destroy(ribbon);
        if (coma != null) Destroy(coma);
        if (tail != null) Destroy(tail);
    }

    void LateUpdate()
    {
        var comets = CometSpawner.All;
        if (comets.Count == 0) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        EnsureResources();
        if (coma == null || tail == null) return;
        block ??= new MaterialPropertyBlock();

        Transform eye = cam.transform;
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(eye.position);
        float far = cam.farClipPlane * FarFraction;
        for (int i = 0; i < comets.Count; i++)
        {
            CometSpawner.Comet c = comets[i];
            Double3 toComet = c.Position - eyeAt; // exact: both galactic
            double distance = toComet.Length;
            if (!CometRules.Seen(distance) || distance > far) continue;
            float visibility = (float)c.Visibility;
            if (visibility <= 0.001f) continue;
            Vector3 at = eye.position + WorldOrigin.ToVector3(toComet);
            Draw(c, at, (float)distance, visibility);
        }
    }

    void Draw(CometSpawner.Comet c, Vector3 at, float distance, float visibility)
    {
        // Tail direction and length: away from the nearest star; longer the nearer it is.
        Double3 away;
        double surface;
        if (c.Star != null)
        {
            away = c.Position - c.Star.Centre;
            surface = away.Length - c.Star.Radius;
        }
        else { away = Double3.Zero; surface = double.NaN; }
        Double3 axis = CometRules.TailDirection(away, c.Seed);
        double ionLength = CometRules.TailLength(surface);
        double dustLength = ionLength * CometRules.DustLengthFactor;
        float strength = Mathf.Lerp(0.75f, 1.25f, (float)((ionLength - CometRules.TailLengthMin) / (CometRules.TailLengthMax - CometRules.TailLengthMin)));
        Vector3 axisV = WorldOrigin.ToVector3(axis);
        Vector3 bend = WorldOrigin.ToVector3(CometRules.DustTip(axis, c.Velocity, dustLength) - axis * dustLength);

        // A far comet is a speck: keep the head at least a little size on screen (about half a degree).
        float comaRadius = Mathf.Min(150f, Mathf.Max((float)CometRules.ComaRadius(c.Radius), distance * 0.006f));
        float seed = (c.Seed & 0xFFFF) * 0.0137f;

        // The tails ahead of the coma (additive, so the order does not matter).
        DrawTail(at, axisV, Vector3.zero, (float)ionLength, Mathf.Max(comaRadius * 0.55f, distance * 0.0015f), 0.35f, IonColour, 1.7f * strength, 1.8f, 0.6f, seed, visibility);
        DrawTail(at, axisV, bend, (float)dustLength, Mathf.Max(comaRadius * 0.8f, distance * 0.0025f), 2.4f, DustColour, 1.0f * strength, 1.3f, 0.35f, seed + 3.7f, visibility);

        block.Clear();
        block.SetColor(ColorId, ComaColour);
        block.SetFloat(RadiusId, comaRadius);
        block.SetFloat(IntensityId, 1.6f);
        block.SetFloat(FadeId, visibility);
        var parameters = new RenderParams(coma) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.Translate(at));
    }

    void DrawTail(Vector3 at, Vector3 axis, Vector3 curve, float length, float width, float tipWidth, Color colour, float intensity, float falloff, float streak, float seed, float fade)
    {
        block.Clear();
        block.SetColor(ColorId, colour);
        block.SetVector(AxisId, axis);
        block.SetVector(CurveId, curve);
        block.SetFloat(LengthId, length);
        block.SetFloat(WidthId, width);
        block.SetFloat(TipWidthId, tipWidth);
        block.SetFloat(IntensityId, intensity);
        block.SetFloat(FalloffId, falloff);
        block.SetFloat(StreakId, streak);
        block.SetFloat(SeedId, seed);
        block.SetFloat(FadeId, fade);
        var parameters = new RenderParams(tail) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, ribbon, 0, Matrix4x4.Translate(at));
    }

    // ------------------------------------------------------------------ resources

    void EnsureResources()
    {
        if (quad == null) quad = MakeQuad();
        if (ribbon == null) ribbon = MakeRibbon();
        if (coma == null) coma = MakeMaterial("Shaders/CometComa", "Stardust/CometComa");
        if (tail == null) tail = MakeMaterial("Shaders/CometTail", "Stardust/CometTail");
    }

    static Material MakeMaterial(string resource, string shaderName)
    {
        Shader shader = Resources.Load<Shader>(resource);
        if (shader == null) shader = Shader.Find(shaderName);
        if (shader == null) return null;
        return new Material(shader) { name = shaderName, hideFlags = HideFlags.DontSave };
    }

    /// <summary>A unit quad in the XY plane, centred, uv 0 to 1. Its bounds are generous: the shader moves the corners.</summary>
    static Mesh MakeQuad()
    {
        var mesh = new Mesh { name = "Comet coma quad", hideFlags = HideFlags.DontSave };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 600f);
        return mesh;
    }

    /// <summary>A strip along z from 0 to 1, x -0.5 to 0.5, in RibbonSegments steps: the tail shader bends and widens it.</summary>
    static Mesh MakeRibbon()
    {
        var vertices = new Vector3[(RibbonSegments + 1) * 2];
        var triangles = new int[RibbonSegments * 6];
        for (int i = 0; i <= RibbonSegments; i++)
        {
            float t = i / (float)RibbonSegments;
            vertices[i * 2] = new Vector3(-0.5f, 0f, t);
            vertices[i * 2 + 1] = new Vector3(0.5f, 0f, t);
        }
        for (int i = 0; i < RibbonSegments; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            int t = i * 6;
            triangles[t] = a; triangles[t + 1] = c; triangles[t + 2] = b;
            triangles[t + 3] = b; triangles[t + 4] = c; triangles[t + 5] = d;
        }
        var mesh = new Mesh { name = "Comet tail ribbon", hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        // The shader puts the tail anywhere around the comet, up to about 3 km out: cover that so it is never culled by mistake.
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 8000f);
        return mesh;
    }
}
