using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// SunView's solar flare from the home star, made to be noticed even when it is a harmless one (FlareRules.Sight): plumes that grow out of the star's edge from the
/// first moment of the warning and burst as the flare arrives, a warm glow at the side of the screen the sun is on when it is out of view, and one soft
/// sweep of light across the view as the front passes. A handful of additive quads for a minute and a half; only looks, and nothing is kept between frames.
/// </summary>
public sealed partial class SunView
{
    struct Plume
    {
        /// <summary>Round the star's edge from the middle one, in degrees; length and width against the middle one's.</summary>
        public float Angle, Length, Width;
        public Plume(float angle, float length, float width) { Angle = angle; Length = length; Width = width; }
    }

    static readonly Plume[] Plumes = { new Plume(0f, 1f, 1f), new Plume(-15f, 0.72f, 0.8f), new Plume(18f, 0.82f, 0.7f), new Plume(-36f, 0.45f, 0.7f), new Plume(41f, 0.5f, 0.6f) };
    /// <summary>The middle plume's length at a strength of 1, in star radii.</summary>
    const float PlumeRadii = 3f;
    static readonly Color WarmFront = new Color(1f, 0.7f, 0.4f, 1f);

    Texture2D softGlow;

    /// <summary>The swell of light as the flare's front passes, 0 to 1 and back within FlareRules.FrontSeconds.</summary>
    static float FrontSwell()
    {
        SunClock clock = SunRunner.Known ? SunRunner.Clock : null;
        if (clock == null || !clock.Striking) return 0f;
        float front = FlareRules.Front(clock.FlareIn);
        return front < 0f ? 0f : Mathf.Sin(front * Mathf.PI) * Mathf.Min(1.2f, FlareRules.Sight(clock.FlareStrength));
    }

    /// <summary>The plumes, in the plane across the line of sight through the star's centre, so its sphere hides their roots.</summary>
    void DrawEruption(Vector3 at, float size, Vector3 direction)
    {
        SunClock clock = SunRunner.Clock;
        float grown = Mathf.Min(1.3f, SunRunner.Eruption);
        if (clock == null || grown < 0.01f || clock.Stage >= DyingSun.CollapseStage) return; // the collapse has its own show
        if (beamMaterial == null) beamMaterial = LoadMaterial("Sun/SunBeam", "Stardust/SunBeam");
        if (beamMaterial == null || quad == null) return;
        // A fixed direction in space, so it doesn't turn with the camera; which side it is on differs from flare to flare.
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, direction);
        if (up.sqrMagnitude < 0.01f) up = Vector3.ProjectOnPlane(Vector3.right, direction);
        up.Normalize();
        float side = Mathf.Repeat(clock.FlareStrength * 9973f, 360f);
        for (int i = 0; i < Plumes.Length; i++)
        {
            Plume p = Plumes[i];
            float sway = Mathf.Sin(Time.time * (0.5f + 0.13f * i) + i * 2.1f);
            Vector3 along = Quaternion.AngleAxis(side + p.Angle + 2f * sway, direction) * up;
            float length = size * PlumeRadii * p.Length * grown * (1f + 0.05f * sway), width = size * 1.1f * p.Width * (0.5f + 0.5f * Mathf.Min(1f, grown));
            block.Clear();
            block.SetColor(ColorId, new Color(1f, 0.58f, 0.28f, 1f));
            block.SetFloat(StrengthId, 1.2f + 1.6f * grown);
            var parameters = new RenderParams(beamMaterial) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.TRS(at + along * (size * 0.94f + length * 0.5f), Quaternion.LookRotation(direction, along), new Vector3(width, length, 1f)));
        }
    }

    /// <summary>What a flare does to the view itself while it blows: the glow at the screen's edge toward a sun that is out of view, and the front's sweep. Behind a planet there is neither.</summary>
    void DrawFlareFront(Camera cam, Star star, Vector3 direction, double distance, GalacticPosition eyeAt)
    {
        SunClock clock = SunRunner.Clock;
        if (clock == null || !clock.Striking) return;
        float reach = FlareRules.Reach(distance), glow = Mathf.Min(1.2f, clock.FlareSight) * reach, swell = FrontSwell() * reach;
        if (glow < 0.02f && swell < 0.02f) return;
        float open = 1f - SunShadow.Hidden(eyeAt, star);
        if (open < 0.02f) return;
        if (!flareLoaded) LoadFlare();
        if (flareMaterial == null || quad == null) return;
        if (softGlow == null) softGlow = MakeSoftGlow();

        // Where the sun is on screen: x and y from -1 to 1 at the edges.
        Vector3 local = cam.transform.InverseTransformDirection(direction);
        float tall = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), wide = tall * cam.aspect;
        bool ahead = local.z > 0.01f;
        Vector2 sun = ahead ? new Vector2(local.x / (local.z * wide), local.y / (local.z * tall)) : new Vector2(local.x / wide, local.y / tall);
        if (sun.sqrMagnitude < 1e-6f) sun = Vector2.up; // straight behind
        float furthest = Mathf.Max(Mathf.Abs(sun.x), Mathf.Abs(sun.y));
        Vector2 edge = sun / furthest;
        float outside = ahead ? Mathf.Clamp01((furthest - 0.9f) / 0.4f) : 1f;

        float edgeGlow = 0.4f * glow * open * outside * (0.88f + 0.12f * Mathf.Sin(Time.time * 2.3f));
        if (edgeGlow > 0.005f) DrawGlow(cam, edge * 1.1f, 1.5f, edgeGlow);
        if (swell <= 0.02f) return;
        float front = Mathf.Max(0f, FlareRules.Front(clock.FlareIn));
        // From out of view it crosses to the other side; from a sun in view it opens out of the sun.
        Vector2 from = Vector2.Lerp(sun, edge * 1.5f, outside), to = Vector2.Lerp(sun, -edge * 1.5f, outside);
        DrawGlow(cam, Vector2.Lerp(from, to, front), Mathf.Lerp(Mathf.Lerp(0.8f, 3.5f, front), 2.4f, outside), 0.35f * swell * open);
    }

    /// <summary>A soft warm glow over the view, centred at `at` (-1 to 1 across the screen) and `size` screen heights wide. Strength is how much light it adds in its middle.</summary>
    void DrawGlow(Camera cam, Vector2 at, float size, float strength)
    {
        float depth = cam.nearClipPlane * 20f, height = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad); // the shader doesn't depth test, so any depth does
        block.Clear();
        block.SetTexture(MainTexId, softGlow);
        block.SetColor(ColorId, new Color(1f, 0.62f, 0.32f, strength * 0.25f)); // the shader multiplies by 4
        var parameters = new RenderParams(flareMaterial) { camera = cam, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Vector3 position = cam.ViewportToWorldPoint(new Vector3(0.5f + 0.5f * at.x, 0.5f + 0.5f * at.y, depth));
        Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.TRS(position, cam.transform.rotation, new Vector3(height * size, height * size, 1f)));
    }

    /// <summary>A round white spot that fades smoothly to nothing at its edge.</summary>
    static Texture2D MakeSoftGlow()
    {
        const int size = 64;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f, v = Mathf.Clamp01(1f - dx * dx - dy * dy);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * v * v + 0.5f));
            }
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "Flare glow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        t.SetPixels32(pixels);
        t.Apply(false, true);
        return t;
    }
}
