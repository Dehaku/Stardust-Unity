using System;
using Beautify.Universal;
using RadiantGI.Universal;
using Umbra;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Puts the picture effects (PictureEffects) into both renderers, with the cameras they skip and what of Beautify a build leaves out. Run it again after
/// changing any of that here: it reuses the features already there.
/// </summary>
public static class PictureEffectsSetup
{
    public static readonly string[] Renderers = { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" };
    const string StripPath = "Assets/Settings/BeautifyStrip.asset";

    /// <summary>Every camera but the map's and the part pictures' (they are on their own layers).</summary>
    public static int CameraLayers => ~((1 << MapRenderer.Layer) | (1 << PartPicture.Layer));

    [MenuItem("Stardust/Set Up Picture Effects")]
    public static void SetUp()
    {
        BeautifyStripSettings strip = Strip();
        foreach (string path in Renderers)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (data == null) { Debug.LogError("[Stardust] No renderer at " + path); continue; }

            ScriptableRendererFeature umbra = Feature(data, typeof(UmbraSoftShadows).Assembly.GetType("Umbra.UmbraRenderFeature", true), "Umbra Soft Shadows"); // not a public class
            var fields = new SerializedObject(umbra);
            fields.FindProperty("camerasLayerMask").intValue = CameraLayers;
            fields.ApplyModifiedPropertiesWithoutUndo();

            var radiant = (RadiantRenderFeature)Feature(data, typeof(RadiantRenderFeature), "Radiant Global Illumination");
            radiant.renderingPath = RadiantRenderFeature.RenderingPath.Forward;
            radiant.ignorePostProcessingOption = true;
            radiant.camerasLayerMask = CameraLayers;

            var beautify = (BeautifyRendererFeature)Feature(data, typeof(BeautifyRendererFeature), "Beautify");
            beautify.ignorePostProcessingOption = true;
            beautify.cameraLayerMask = CameraLayers;
            beautify.stripSettings = strip;

            foreach (ScriptableRendererFeature f in new ScriptableRendererFeature[] { umbra, radiant, beautify }) EditorUtility.SetDirty(f);
            EditorUtility.SetDirty(data);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Stardust] The picture effects are in both renderers.");
    }

    static ScriptableRendererFeature Feature(UniversalRendererData data, Type type, string name)
    {
        foreach (ScriptableRendererFeature f in data.rendererFeatures) if (f != null && f.GetType() == type) return f;
        var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
        feature.name = name;
        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long id);
        var so = new SerializedObject(data);
        SerializedProperty list = so.FindProperty("m_RendererFeatures"), map = so.FindProperty("m_RendererFeatureMap");
        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        return feature;
    }

    /// <summary>A build keeps only the parts of Beautify the game uses (bloom, sharpening, saturation and contrast): each one more multiplies its shader variants.</summary>
    static BeautifyStripSettings Strip()
    {
        var s = AssetDatabase.LoadAssetAtPath<BeautifyStripSettings>(StripPath);
        if (s == null)
        {
            s = ScriptableObject.CreateInstance<BeautifyStripSettings>();
            AssetDatabase.CreateAsset(s, StripPath);
        }
        s.stripBeautifyTonemappingACES = s.stripBeautifyTonemappingACESFitted = s.stripBeautifyTonemappingAGX = s.stripBeautifyTonemappingPBRNeutral = true;
        s.stripBeautifySharpen = s.stripBeautifyBloom = s.stripBeautifyColorTweaks = false;
        s.stripBeautifySharpenExclusionMask = s.stripBeautifyDithering = s.stripBeautifyEdgeAA = s.stripBeautifyLUT = s.stripBeautifyLUT3D = true;
        s.stripBeautifyLensDirt = s.stripBeautifyChromaticAberration = s.stripBeautifyDoF = s.stripBeautifyDoFTransparentSupport = true;
        s.stripBeautifyEyeAdaptation = s.stripBeautifyPurkinje = s.stripBeautifyVignetting = s.stripBeautifyVignettingMask = s.stripBeautifyOutline = true;
        s.stripBeautifyNightVision = s.stripBeautifyThermalVision = s.stripBeautifyFrame = s.stripBeautifyFilmGrain = true;
        EditorUtility.SetDirty(s);
        return s;
    }
}
