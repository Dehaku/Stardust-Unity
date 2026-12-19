using System.Collections.Generic;
using Kamgam.SettingsGenerator;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SettingsProvider = Kamgam.SettingsGenerator.SettingsProvider;

/// <summary>
/// Editor side of the settings menu (GameSettings): a menu item that makes the SettingsProvider asset the game loads (Resources/Settings/StardustSettings), and a guard that puts
/// the render scale back when play mode ends (a change to a URP asset in the editor is otherwise kept in the project file; KAMGAM restores its own other connections, not this one).
/// </summary>
[InitializeOnLoad]
public static class SettingsEditorTools
{
    const string Folder = "Assets/Resources/Settings";
    const string ProviderPath = Folder + "/StardustSettings.asset";
    const string SaverPath = Folder + "/StardustSettingsSaver.asset";
    const string ControlsPath = "Assets/Settings/Input/StardustControls.inputactions";

    static readonly Dictionary<UniversalRenderPipelineAsset, float> renderScales = new Dictionary<UniversalRenderPipelineAsset, float>();

    static SettingsEditorTools()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            renderScales.Clear();
            for (int i = 0; i < QualitySettings.names.Length; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset urp && !renderScales.ContainsKey(urp)) renderScales[urp] = urp.renderScale;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, float> kv in renderScales) if (kv.Key != null) kv.Key.renderScale = kv.Value;
            renderScales.Clear();
        }
    }

    [MenuItem("Stardust/Create Settings Provider")]
    static void CreateProvider()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Settings");
        var saver = AssetDatabase.LoadAssetAtPath<SettingsSaverPlayerPrefs>(SaverPath);
        if (saver == null)
        {
            saver = ScriptableObject.CreateInstance<SettingsSaverPlayerPrefs>();
            AssetDatabase.CreateAsset(saver, SaverPath);
        }
        var provider = AssetDatabase.LoadAssetAtPath<SettingsProvider>(ProviderPath);
        if (provider == null)
        {
            provider = ScriptableObject.CreateInstance<SettingsProvider>();
            AssetDatabase.CreateAsset(provider, ProviderPath);
        }
        var so = new SerializedObject(provider);
        so.FindProperty("playerPrefsKey").stringValue = "Stardust.Settings";
        so.FindProperty("SettingsSaver").objectReferenceValue = saver;
        so.FindProperty("InputActionAsset").objectReferenceValue = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
        so.FindProperty("AutoSave").boolValue = true;
        so.FindProperty("DisableAutoInitialization").boolValue = true;
        so.FindProperty("ApplyOnSceneLoad").boolValue = false;
        so.FindProperty("DontApplyBindingOverridesToAllInstances").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(provider);
        AssetDatabase.SaveAssets();
        Selection.activeObject = provider;
        Debug.Log("[Stardust] Settings provider ready at " + ProviderPath + " (key Stardust.Settings, PlayerPrefs, StardustControls).");
    }
}
