using UnityEngine;

/// <summary>SunView's light: the scene's directional light turned to shine from the nearest star, and put back when there is none.</summary>
public sealed partial class SunView
{
    /// <summary>Light strength at the home star's usual distance is the scene's own; this is the altitude (metres) where that holds.</summary>
    const float ReferenceAltitude = 30000f;
    const float MinLightScale = 0.45f, MaxLightScale = 1.5f;
    /// <summary>How fast the light follows its target (per second).</summary>
    const float LightFollow = 4f;

    Light sunLight;
    bool lightTaken;
    Quaternion originalRotation;
    Color originalColor;
    float originalIntensity;
    float nextLightSearch;
    float lightScale = 1f;

    Light FindLight()
    {
        if (sunLight != null) return sunLight;
        if (Time.unscaledTime < nextLightSearch) return null;
        nextLightSearch = Time.unscaledTime + 2f;
        Light sun = RenderSettings.sun;
        if (sun == null || !sun.isActiveAndEnabled)
        {
            sun = null;
            foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        }
        sunLight = sun;
        return sunLight;
    }

    /// <summary>Shines the light from a star onto the camera: `fromStar` is the unit direction from the star to the viewer.</summary>
    void SteerLight(Star star, Vector3 fromStar, double altitude)
    {
        Light light = FindLight();
        if (light == null) return;
        if (!lightTaken)
        {
            lightTaken = true;
            originalRotation = light.transform.rotation;
            originalColor = light.color;
            originalIntensity = light.intensity;
            lightScale = 1f;
        }
        if (fromStar.sqrMagnitude < 0.5f) return;
        // A bit stronger close in, weaker far away, never dark.
        float target = Mathf.Clamp(Mathf.Pow(ReferenceAltitude / Mathf.Max((float)altitude, 1000f), 0.35f), MinLightScale, MaxLightScale);
        bool home = SunRunner.IsHome(star);
        if (home) target *= HomeLight(altitude + star.Radius);
        float follow = 1f - Mathf.Exp(-LightFollow * Time.unscaledDeltaTime);
        lightScale = Mathf.Lerp(lightScale, target, follow);
        Quaternion aim = Quaternion.LookRotation(fromStar);
        light.transform.rotation = Quaternion.Slerp(light.transform.rotation, aim, follow);
        StarKindDef def = star.Def;
        var tint = Color.Lerp(Color.white, new Color(def.R, def.G, def.B), 0.6f);
        if (home) tint = Color.Lerp(tint, WarmFront, 0.6f * FrontSwell() * FlareRules.Reach(altitude + star.Radius));
        light.color = Color.Lerp(light.color, originalColor * tint, follow);
        light.intensity = originalIntensity * lightScale;
    }

    void RestoreLight()
    {
        if (!lightTaken) return;
        lightTaken = false;
        if (sunLight == null) return;
        sunLight.transform.rotation = originalRotation;
        sunLight.color = originalColor;
        sunLight.intensity = originalIntensity;
    }
}
