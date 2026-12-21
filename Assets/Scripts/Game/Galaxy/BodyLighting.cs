using UnityEngine;

/// <summary>
/// Feeds the voxel body shader (Stardust/AsteroidOre) its space lighting: a faint rim in the colour of the sky, so the dark side keeps its outline,
/// and a soft fill from the nearest gas giant in its band colour, stronger the bigger it looks. Only directions and colours are sent (never a
/// position), so an origin shift changes nothing. The shader reads them when the Graphics "space lighting" toggle is on; with this component
/// not running (the main menu) they read 0 and the shader adds nothing.
/// Created at run time by the streamer (BodyLighting.Ensure), so no scene needs changing.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(950)]
public sealed class BodyLighting : MonoBehaviour
{
    const float SkyRefreshSeconds = 0.5f;
    /// <summary>The fill at its strongest (a giant filling a big part of the sky).</summary>
    const float MaxFill = 0.45f;
    /// <summary>Angular radius (radians) of a giant that gives the full fill.</summary>
    const float FullFillAngle = 0.6f;
    const float MaxRim = 0.35f;

    static readonly int RimColourId = Shader.PropertyToID("_BodyRimColour");
    static readonly int FillDirId = Shader.PropertyToID("_BodyFillDir");
    static readonly int FillColourId = Shader.PropertyToID("_BodyFillColour");

    static readonly Vector3[] probeDirections =
    {
        Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
    };
    readonly Color[] probeColours = new Color[6];
    float skyStamp = float.NegativeInfinity;
    Vector4 rim;

    public static BodyLighting Ensure(GameObject host) => host.TryGetComponent(out BodyLighting own) ? own : host.AddComponent<BodyLighting>();

    void OnDisable() => Clear();
    void OnDestroy() => Clear();

    static void Clear()
    {
        Shader.SetGlobalVector(RimColourId, Vector4.zero);
        Shader.SetGlobalVector(FillDirId, Vector4.zero);
        Shader.SetGlobalVector(FillColourId, Vector4.zero);
    }

    void LateUpdate()
    {
        if (Time.unscaledTime - skyStamp >= SkyRefreshSeconds) { skyStamp = Time.unscaledTime; rim = SkyRim(); }
        Shader.SetGlobalVector(RimColourId, rim);
        UpdateFill();
    }

    /// <summary>The sky's average colour as the ambient probe sees it (the probe is built from the galaxy skybox), dim.</summary>
    Vector4 SkyRim()
    {
        UnityEngine.Rendering.SphericalHarmonicsL2 probe = RenderSettings.ambientProbe;
        probe.Evaluate(probeDirections, probeColours);
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < probeColours.Length; i++) sum += new Vector3(probeColours[i].r, probeColours[i].g, probeColours[i].b);
        sum /= probeColours.Length;
        float peak = Mathf.Max(sum.x, Mathf.Max(sum.y, sum.z));
        if (peak < 1e-4f) return Vector4.zero;
        float luminance = 0.2126f * sum.x + 0.7152f * sum.y + 0.0722f * sum.z;
        // Keep the hue, make it a little vivid; the strength follows how bright the sky is, capped so it stays a hint.
        Vector3 hue = sum / peak;
        return new Vector4(hue.x, hue.y, hue.z, Mathf.Clamp(luminance * 2.5f, 0f, MaxRim));
    }

    void UpdateFill()
    {
        Camera cam = Camera.main;
        System.Collections.Generic.List<GasGiant> giants = GasGiantView.Nearby;
        if (cam == null || giants.Count == 0)
        {
            Shader.SetGlobalVector(FillDirId, Vector4.zero);
            return;
        }
        GasGiant g = giants[0]; // nearest first
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(cam.transform.position);
        Double3 toGiant = g.Centre - eyeAt; // exact: both are galactic
        double distance = toGiant.Length;
        if (distance < 1e-3) { Shader.SetGlobalVector(FillDirId, Vector4.zero); return; }
        Vector3 direction = WorldOrigin.ToVector3(toGiant / distance);
        float angle = Mathf.Asin(Mathf.Clamp01((float)(g.Radius / distance))); // how big it looks (angular radius)
        float strength = Mathf.Clamp01(angle / FullFillAngle) * MaxFill;
        Color c = GasGiantView.MarkerColour(g);
        Shader.SetGlobalVector(FillDirId, new Vector4(direction.x, direction.y, direction.z, strength));
        Shader.SetGlobalVector(FillColourId, new Vector4(c.r, c.g, c.b, 1f));
    }
}
