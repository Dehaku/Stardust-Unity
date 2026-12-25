using Beautify.Universal;
using RadiantGI.Universal;
using Umbra;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// The picture effects a player can switch (Settings > Graphics): the glow and colour (Beautify), the finer sun shadows (Umbra) and the bounced light
/// (Radiant). All three sit in both renderers (PC_Renderer, Mobile_Renderer, put there by PictureEffectsSetup) and do nothing until this switches them on,
/// on objects made while the game runs, so nothing is written to the project's assets. The camera's own post-processing stays off: turning it on would
/// also apply the pipeline's volume profile and change the whole look. The map's and the part pictures' cameras are left out by their layer.
/// </summary>
public static class PictureEffects
{
    /// <summary>What a switch starts as. A web build starts with all three on, and GraphicsOptimizer switches them off again on a machine that is too slow for them.</summary>
    public static bool GlowDefault => true;
    public static bool FineShadowsDefault => true;
    public static bool BouncedLightDefault => GameSettings.Web;

    /// <summary>Beautify's bloom at 100 % of the slider, and how bright (1 is white) a thing must be to glow.</summary>
    const float Bloom = 0.6f, BloomFrom = 1.02f;

    // These start on their defaults: a KAMGAM setting takes its default from what its connection reads first.
    static bool glow = GlowDefault, fineShadows = FineShadowsDefault, bouncedLight = BouncedLightDefault;
    static float glowStrength = 1f;
    static Beautify.Universal.Beautify beautify;
    static RadiantGlobalIllumination radiant;
    static UmbraProfile shadowProfile;
    static MeshRenderer skyCap;

    public static bool Glow { get => glow; set { glow = value; Apply(); } }
    /// <summary>The glow's strength, 0 to 2 (1 is the game's own).</summary>
    public static float GlowStrength { get => glowStrength; set { glowStrength = value; Apply(); } }
    public static bool FineShadows { get => fineShadows; set { fineShadows = value; Apply(); LightSuns(); } }
    public static bool BouncedLight { get => bouncedLight; set { bouncedLight = value; Apply(); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        glow = GlowDefault; fineShadows = FineShadowsDefault; bouncedLight = BouncedLightDefault;
        glowStrength = 1f;
        beautify = null; radiant = null; shadowProfile = null; skyCap = null;
        SceneManager.sceneLoaded -= OnScene;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnScene;
        SceneManager.sceneLoaded += OnScene;
        Apply();
    }

    static void OnScene(Scene scene, LoadSceneMode mode) => LightSuns();

    /// <summary>Puts the switches' values on the effects, making the volume that holds them the first time.</summary>
    static void Apply()
    {
        if (beautify == null || radiant == null) MakeVolume();

        beautify.disabled.Override(!glow);
        beautify.bloomIntensity.Override(Bloom * Mathf.Max(0f, glowStrength));
        if (skyCap != null) skyCap.enabled = glow;
        radiant.indirectIntensity.Override(bouncedLight ? 0.8f : 0f);
    }

    static void MakeVolume()
    {
        var go = new GameObject("Picture effects") { hideFlags = HideFlags.HideInHierarchy };
        Object.DontDestroyOnLoad(go);
        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Picture effects";
        profile.hideFlags = HideFlags.DontSave;

        beautify = profile.Add<Beautify.Universal.Beautify>();
        beautify.bloomThreshold.Override(BloomFrom);
        beautify.bloomConservativeThreshold.Override(false); // its soft edge would let the white sky (SkyCap) back in
        beautify.bloomSpread.Override(0.5f);
        beautify.bloomMaxBrightness.Override(20f);          // a neutron star or a flash must not white out the screen
        beautify.bloomAntiflicker.Override(true);
        beautify.saturate.Override(0.15f);
        beautify.contrast.Override(1f);                     // any more crushes the shadows on ships to black
        if (GameSettings.Web) beautify.bloomQuickerBlur.Override(true);
        else beautify.sharpenIntensity.Override(1f);        // needs a depth image, which the web renderer otherwise never draws

        radiant = profile.Add<RadiantGlobalIllumination>();
        radiant.rayMaxLength.Override(12f);
        radiant.downsampling.Override(2f);
        radiant.raytracerAccuracy.Override(4);
        radiant.brightnessMax.Override(1.5f);                // the nebula is far brighter than white: it must not light the ships as a lamp
        radiant.showInEditMode.Override(false);

        volume.sharedProfile = profile;
        MakeSkyCap(go);
    }

    /// <summary>The triangle that keeps the sky out of the glow (SkyCap.shader). Its bounds hold everything, so it is never culled, wherever Unity's origin goes.</summary>
    static void MakeSkyCap(GameObject go)
    {
        Shader shader = Shader.Find("Stardust/SkyCap");
        if (shader == null) { Debug.LogWarning("[Stardust] No SkyCap shader: the sky will glow."); return; }
        var mesh = new Mesh { name = "Sky cap", hideFlags = HideFlags.DontSave, vertices = new[] { new Vector3(-1f, -1f), new Vector3(3f, -1f), new Vector3(-1f, 3f) }, triangles = new[] { 0, 1, 2 } };
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        skyCap = go.AddComponent<MeshRenderer>();
        skyCap.sharedMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
        skyCap.shadowCastingMode = ShadowCastingMode.Off;
        skyCap.receiveShadows = false;
    }

    /// <summary>Gives every sun (a directional light with shadows) Umbra's shadows, or switches them off. Called when a scene loads; a light made later calls it itself.</summary>
    public static void LightSuns()
    {
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (light.type != LightType.Directional || light.shadows == LightShadows.None) continue;
            var umbra = light.GetComponent<UmbraSoftShadows>();
            if (umbra == null)
            {
                if (!fineShadows) continue;
                umbra = light.gameObject.AddComponent<UmbraSoftShadows>();
                umbra.profile = ShadowProfile();
            }
            umbra.enabled = fineShadows;
        }
    }

    static UmbraProfile ShadowProfile()
    {
        if (shadowProfile != null) return shadowProfile;
        shadowProfile = ScriptableObject.CreateInstance<UmbraProfile>();
        shadowProfile.name = "Sun shadows";
        shadowProfile.hideFlags = HideFlags.DontSave;
        shadowProfile.sampleCount = 16;
        shadowProfile.lightSize = 3f;                       // space has no haze: the sun's shadows stay fairly crisp
        shadowProfile.enableContactHardening = true;        // not on the web: Umbra leaves it out there itself
        shadowProfile.blendCascades = true;
        shadowProfile.contactShadows = true;                // the beams, pipes and bolts the shadow map is too coarse for
        shadowProfile.contactShadowsSampleCount = 16;
        return shadowProfile;
    }
}
