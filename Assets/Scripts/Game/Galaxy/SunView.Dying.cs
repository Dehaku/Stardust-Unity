using UnityEngine;
using UnityEngine.Rendering;

/// <summary>SunView's part for the dying home star (SunRunner) and for neutron stars: flicker, flares, the collapse's flash and shell, and the turning beams.</summary>
public sealed partial class SunView
{
    static readonly int StrengthId = Shader.PropertyToID("_Strength");
    Material beamMaterial, shellMaterial;

    /// <summary>A slow, uneven flicker, 0 to 1: how much of the light is missing now.</summary>
    static float Flicker()
    {
        float amount = SunRunner.Look.Flicker;
        if (amount <= 0f) return 0f;
        float slow = Mathf.PerlinNoise(Time.time * 0.6f, 3.7f), quick = Mathf.PerlinNoise(Time.time * 5f, 9.1f);
        return amount * Mathf.Clamp01((slow - 0.35f) * 1.6f) * (0.55f + 0.45f * quick);
    }

    /// <summary>How bright the home star's own disc is drawn, against its kind's usual.</summary>
    static float HomeGlow()
    {
        float warning = SunRunner.Clock != null && SunRunner.Clock.Warning ? 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.time * 4f)) : 0f;
        return (1f - 0.45f * Flicker()) * (1f + 1.6f * SunRunner.FlareSight + 0.5f * SunRunner.Eruption + warning) + 8f * SunRunner.Look.Flash;
    }

    /// <summary>The scene's light from the home star: it dims less than the panels' share says, so the game stays playable in its last hours.</summary>
    static float HomeLight(double distance)
    {
        SunLook look = SunRunner.Look;
        float flare = Mathf.Max(SunRunner.FlareLevel, FlareRules.Reach(distance) * (0.35f * SunRunner.FlareSight + 0.7f * FrontSwell())); // the swell as its front passes
        return Mathf.Pow(Mathf.Max(0.01f, (float)look.Light), 0.6f) * (1f - 0.3f * Flicker()) * (1f + 0.9f * flare) + 4f * look.Flash;
    }

    /// <summary>A neutron star's two beams: long quads out of its poles, turned about their length to face the camera, swinging round as it spins.</summary>
    void DrawBeams(Star star, Vector3 at, float size, Camera cam)
    {
        Transform eye = cam.transform;
        if (beamMaterial == null) beamMaterial = LoadMaterial("Sun/SunBeam", "Stardust/SunBeam");
        if (beamMaterial == null || quad == null) return;
        // Its spin axis comes from its id; the beams lean away from it, which makes them sweep.
        var tilt = Quaternion.Euler((star.Id * 37) % 180, (star.Id * 91) % 360, 0f);
        Vector3 along = tilt * Quaternion.Euler(0f, (float)(Time.timeAsDouble * 70.0 % 360.0), 0f) * new Vector3(0.62f, 0.78f, 0f);
        float width = size * 7f, room = cam.farClipPlane * 0.97f - Vector3.Dot(at - eye.position, eye.forward);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 axis = along * side;
            // Close to the star the beam that points away would run into the far plane and end in a hard cut: it is shortened to fade out before it.
            float away = Vector3.Dot(axis, eye.forward), length = size * 55f;
            if (away > 0.01f) length = Mathf.Clamp(room / away, size * 6f, length);
            Vector3 middle = at + axis * (length * 0.5f);
            Vector3 toEye = (eye.position - middle).normalized, across = Vector3.Cross(axis, toEye);
            if (across.sqrMagnitude < 1e-4f) continue;
            block.Clear();
            block.SetColor(ColorId, new Color(star.Def.R, star.Def.G, star.Def.B, 1f));
            var parameters = new RenderParams(beamMaterial) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.TRS(middle, Quaternion.LookRotation(Vector3.Cross(across, axis), axis), new Vector3(width, length, 1f)));
        }
    }

    /// <summary>The shell of the collapse: it grows out of the star and thins away with the flash.</summary>
    void DrawShockwave(Vector3 at, float size)
    {
        if (shellMaterial == null) shellMaterial = LoadMaterial("Sun/ShieldBubble", "Stardust/ShieldBubble");
        SunClock clock = SunRunner.Clock;
        if (shellMaterial == null || clock == null) return;
        float since = (float)(clock.Age - DyingSun.CollapseAge - DyingSun.ImplodeEnd);
        float metresToDrawn = size / (float)DyingSun.NeutronRadius;
        float radius = (float)DyingSun.NeutronRadius + 2200f * since;
        block.Clear();
        block.SetColor(ColorId, new Color(1f, 0.8f, 0.6f, 1f));
        block.SetFloat(StrengthId, 3f * SunRunner.Look.Flash);
        var parameters = new RenderParams(shellMaterial) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, sphere, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * (radius * metresToDrawn)));
    }
}
