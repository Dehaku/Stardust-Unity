using UnityEngine;

/// <summary>
/// Drives the galaxy skybox from one place. The material uses Stardust/GalaxySkyboxControlled,
/// a copy of SineVFX's GalaxyMaterialSkybox graph. This script owns the layer rotation, so the
/// shader's own speed values are kept at 0 and the angles are advanced here instead. That lets
/// speeds change mid-play without the sky jumping, and 0 really means still.
/// </summary>
[ExecuteAlways]
public class SkyboxController : MonoBehaviour
{
    [Tooltip("Skybox material using the Stardust/GalaxySkyboxControlled shader. Set as the scene skybox.")]
    [SerializeField] Material skybox;

    [Tooltip("Optional: drop in any SineVFX galaxy skybox material to copy its textures and colours. Cleared after copying.")]
    [SerializeField] Material copyLookFrom;

    [Header("Motion (degrees per second)")]
    [Tooltip("Scales every layer's speed. 0 stops all motion.")]
    [SerializeField, Range(0f, 3f)] float motionMultiplier = 0.2f;
    [SerializeField] float starsSpeed = -1.1f;
    [SerializeField] float cloudsSpeed = -2.3f;
    [SerializeField] float darkCloudsSpeed = -3.4f;
    [Tooltip("All layers turn around this axis.")]
    [SerializeField] Vector3 rotationAxis = Vector3.up;

    [Header("Starting angles (degrees)")]
    [SerializeField] float starsAngle;
    [SerializeField] float cloudsAngle;
    [SerializeField] float darkCloudsAngle;

    [Header("Brightness")]
    [SerializeField, Min(0f)] float overallBrightness = 1f;
    [SerializeField, Min(0f)] float starsBrightness = 2.5f;
    [SerializeField, Min(0f)] float cloudsBrightness = 10f;
    [SerializeField, Min(0f)] float cloudsOpacity = 1f;
    [SerializeField] Color cloudsTint = new Color(1f, 0.338f, 0.338f, 1f);

    static readonly int FinalPower = Shader.PropertyToID("_FinalPower");
    static readonly int RotationAxis = Shader.PropertyToID("_RotationAxis");
    static readonly int RotationStars = Shader.PropertyToID("_RotationStars");
    static readonly int RotationClouds = Shader.PropertyToID("_RotationClouds");
    static readonly int RotationDarkClouds = Shader.PropertyToID("_RotationDarkClouds");
    static readonly int StarsRotationSpeed = Shader.PropertyToID("_StarsRotationSpeed");
    static readonly int CloudsRotationSpeed = Shader.PropertyToID("_CloudsRotationSpeed");
    static readonly int DarkCloudsRotationSpeed = Shader.PropertyToID("_DarkCloudsRotationSpeed");
    static readonly int StarsEmissionPower = Shader.PropertyToID("_StarsEmissionPower");
    static readonly int CloudsEmissionPower = Shader.PropertyToID("_CloudsEmissionPower");
    static readonly int CloudsOpacityPower = Shader.PropertyToID("_CloudsOpacityPower");
    static readonly int CloudsRampColorTint = Shader.PropertyToID("_CloudsRampColorTint");

    // Play mode turns a copy, so the material asset isn't rewritten every frame.
    Material runtimeSkybox;
    float starsTravel, cloudsTravel, darkCloudsTravel;

    Material Target => runtimeSkybox != null ? runtimeSkybox : skybox;

    void OnEnable()
    {
        if (skybox == null) return;

        if (Application.isPlaying)
        {
            runtimeSkybox = new Material(skybox) { name = skybox.name + " (runtime)" };
            RenderSettings.skybox = runtimeSkybox;
        }
        else
        {
            RenderSettings.skybox = skybox;
        }

        starsTravel = cloudsTravel = darkCloudsTravel = 0f;
        Apply();
    }

    void OnDisable()
    {
        if (runtimeSkybox == null) return;
        if (RenderSettings.skybox == runtimeSkybox) RenderSettings.skybox = skybox;
        Destroy(runtimeSkybox);
        runtimeSkybox = null;
    }

    void OnValidate()
    {
        if (skybox != null && copyLookFrom != null && copyLookFrom != skybox)
        {
            Shader keep = skybox.shader;
            skybox.CopyPropertiesFromMaterial(copyLookFrom);
            skybox.shader = keep;
            starsBrightness = skybox.GetFloat(StarsEmissionPower);
            cloudsBrightness = skybox.GetFloat(CloudsEmissionPower);
            cloudsOpacity = skybox.GetFloat(CloudsOpacityPower);
            cloudsTint = skybox.GetColor(CloudsRampColorTint);
            overallBrightness = skybox.GetFloat(FinalPower);
            copyLookFrom = null;
        }

        Apply();
    }

    void Update()
    {
        if (!Application.isPlaying) return;

        float step = motionMultiplier * Time.deltaTime;
        starsTravel += starsSpeed * step;
        cloudsTravel += cloudsSpeed * step;
        darkCloudsTravel += darkCloudsSpeed * step;
        Apply();
    }

    void Apply()
    {
        Material material = Target;
        if (material == null) return;

        // The shader adds time x speed itself; zero it so this script is the only thing turning the sky.
        material.SetFloat(StarsRotationSpeed, 0f);
        material.SetFloat(CloudsRotationSpeed, 0f);
        material.SetFloat(DarkCloudsRotationSpeed, 0f);

        Vector3 axis = rotationAxis.sqrMagnitude > 0.0001f ? rotationAxis.normalized : Vector3.up;
        material.SetVector(RotationAxis, axis);
        material.SetFloat(RotationStars, (starsAngle + starsTravel) * Mathf.Deg2Rad);
        material.SetFloat(RotationClouds, (cloudsAngle + cloudsTravel) * Mathf.Deg2Rad);
        material.SetFloat(RotationDarkClouds, (darkCloudsAngle + darkCloudsTravel) * Mathf.Deg2Rad);

        material.SetFloat(FinalPower, overallBrightness);
        material.SetFloat(StarsEmissionPower, starsBrightness);
        material.SetFloat(CloudsEmissionPower, cloudsBrightness);
        material.SetFloat(CloudsOpacityPower, cloudsOpacity);
        material.SetColor(CloudsRampColorTint, cloudsTint);
    }
}
