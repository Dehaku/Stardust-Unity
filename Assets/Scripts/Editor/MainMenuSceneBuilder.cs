using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Stardust/Build Main Menu Scene: makes Assets/Scenes/MainMenu.unity (a camera, the game's sky and ambient light, a directional light, an event
/// system with the Input System UI module, and a "Main Menu" object with the MainMenu component; the menu builds everything else at run time) and
/// puts it first and Stardust.unity second in the build settings. The sky and ambient values are read from the text of Stardust.unity, which is
/// never opened or saved. Safe to run again: it rebuilds MainMenu.unity in place.
/// </summary>
public static class MainMenuSceneBuilder
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string GameScenePath = "Assets/Scenes/Stardust.unity";

    [MenuItem("Stardust/Build Main Menu Scene")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Stardust] Build the main menu scene outside Play mode."); return; }
        try { BuildInner(); }
        catch (Exception e) { Debug.LogError($"[Stardust] Build Main Menu Scene failed: {e}"); }
    }

    /// <summary>For the eval script: builds the scene and says what happened.</summary>
    public static string BuildForEval()
    {
        BuildInner();
        return "Built " + ScenePath + "; build settings: " + string.Join(", ", Array.ConvertAll(EditorBuildSettings.scenes, s => s.path + (s.enabled ? "" : " (off)")));
    }

    static void BuildInner()
    {
        // Never prompt (a prompt could save GrinderPrototype): an open scene with unsaved changes stops the build.
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException($"Scene \"{SceneManager.GetSceneAt(i).name}\" has unsaved changes: save or revert it, then build again.");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // The sky and ambient light the game uses.
        string text = File.Exists(GameScenePath) ? File.ReadAllText(GameScenePath) : "";
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ReadColor(text, "m_AmbientSkyColor", new Color(0.212f, 0.227f, 0.259f));
        RenderSettings.ambientEquatorColor = ReadColor(text, "m_AmbientEquatorColor", new Color(0.114f, 0.125f, 0.133f));
        RenderSettings.ambientGroundColor = ReadColor(text, "m_AmbientGroundColor", new Color(0.047f, 0.043f, 0.035f));
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.fog = false;
        Match sky = Regex.Match(text, @"m_SkyboxMaterial:\s*\{fileID:\s*\d+,\s*guid:\s*([0-9a-f]{32})");
        if (sky.Success)
        {
            string path = AssetDatabase.GUIDToAssetPath(sky.Groups[1].Value);
            RenderSettings.skybox = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Material>(path);
        }
        if (RenderSettings.skybox == null) Debug.LogWarning("[Stardust] The sky of Stardust.unity wasn't found; the menu scene has none.");

        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UniversalAdditionalCameraData)) { tag = "MainCamera" };
        cam.transform.SetPositionAndRotation(new Vector3(0f, 0f, -30f), Quaternion.identity);
        var camera = cam.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 10000f;
        camera.fieldOfView = 60f;

        var lightGo = new GameObject("Directional Light");
        lightGo.transform.rotation = new Quaternion(0.28257102f, -0.3261904f, 0.102847435f, 0.89620084f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.95686275f, 0.8392157f);
        light.intensity = 1.5f;
        light.shadows = LightShadows.Soft;
        RenderSettings.sun = light;

        var es = new GameObject("EventSystem", typeof(EventSystem));
        es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

        new GameObject("Main Menu").AddComponent<MainMenu>();
        // The scenes behind the menu, in the scene so their prefab references (filled by its Reset in the editor) are saved for builds.
        new GameObject("Menu Vignettes").AddComponent<MenuVignettes>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        SetBuildOrder();
        AssetDatabase.SaveAssets();
        Debug.Log($"[Stardust] Main menu scene built: {ScenePath}");
    }

    static Color ReadColor(string text, string key, Color fallback)
    {
        Match m = Regex.Match(text, key + @":\s*\{r:\s*([-\d.eE]+),\s*g:\s*([-\d.eE]+),\s*b:\s*([-\d.eE]+)");
        if (!m.Success) return fallback;
        float F(int i) => float.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
        return new Color(F(1), F(2), F(3));
    }

    /// <summary>MainMenu first, Stardust second; every other scene stays after them as it was.</summary>
    static void SetBuildOrder()
    {
        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(ScenePath, true),
            new EditorBuildSettingsScene(GameScenePath, true),
        };
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            if (s.path != ScenePath && s.path != GameScenePath) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();
    }
}
