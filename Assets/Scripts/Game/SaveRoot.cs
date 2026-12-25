using System.IO;
using TMPro;
using UnityEngine;

/// <summary>
/// The folder every save lives under: the profiles (each game's player, ships, world and dug bodies) and the global files (hud_layout.json,
/// ship_catalog.json). Normally Application.persistentDataPath; in a web build a folder of our own, as Unity's changes with the page's address (WebSaveHome).
///
/// Dev saves (editor only, menu Stardust/Dev Saves): when on, the whole save folder is DevSaves/Live in the project folder instead, so tests
/// and experiments never touch the real saves. DevSaves/Seed is a stored starting state that Reset copies into Live (Editor/DevSaves.cs).
/// While it is on, a "DEV SAVES" badge shows in the corner of every scene and a console line says so at the start of Play. Player builds
/// always use the real folder. Settings and other Prefs are not moved; the chosen profile is remembered under its own key.
/// </summary>
public static class SaveRoot
{
    public const string DevPrefKey = "Stardust.DevSaves";

    /// <summary>True when the editor's Dev Saves switch is on (never in a player build).</summary>
    public static bool Dev =>
#if UNITY_EDITOR
        UnityEditor.EditorPrefs.GetBool(DevPrefKey, false);
#else
        false;
#endif

    /// <summary>DevSaves in the project folder (beside Assets): Seed and Live under it.</summary>
    public static string DevFolder => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "DevSaves"));
    public static string DevLive => System.IO.Path.Combine(DevFolder, "Live");
    public static string DevSeed => System.IO.Path.Combine(DevFolder, "Seed");

    /// <summary>Where the saves are: DevSaves/Live with Dev Saves on, else the real save folder.</summary>
    public static string Path => Dev ? DevLive : Application.platform == RuntimePlatform.WebGLPlayer ? web ?? (web = OpenWeb()) : Application.persistentDataPath;

    static string web;

    static string OpenWeb()
    {
        LoadingStage.Say("Opening your saves");
        try
        {
            string home = WebSaveHome.Open(WebSaveHome.Mount, WebSaveHome.FolderName, out string note);
            Debug.Log($"[Stardust] Saves are in {home}" + (note != null ? $" ({note})." : "."));
            return home;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[Stardust] The web save folder couldn't be made, so this visit uses the one of this address: {e}");
            return Application.persistentDataPath;
        }
    }

    /// <summary>A Prefs key that differs with Dev Saves on, for choices that belong to one save folder (the last profile played).</summary>
    public static string Key(string key) => Dev ? key + ".Dev" : key;

#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ShowBadge()
    {
        if (!Dev) return;
        Debug.LogWarning($"[Stardust] DEV SAVES are on: this Play uses {DevLive}, not the real saves. Turn it off in Stardust/Dev Saves.");
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => MakeBadge();
        MakeBadge();
    }

    static void MakeBadge()
    {
        if (GameObject.Find("Dev Saves Badge") != null) return;
        var go = new GameObject("Dev Saves Badge", typeof(RectTransform), typeof(Canvas));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        TMP_Text label = Ui.Label((RectTransform)go.transform, "DEV SAVES", 16f, new Color(1f, 0.55f, 0.2f, 0.9f), UiWeight.Bold, TextAlignmentOptions.TopRight);
        label.raycastTarget = false;
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f); // top right: the HUD bar is at the bottom by default
        rt.anchoredPosition = new Vector2(-14f, -6f);
        rt.sizeDelta = new Vector2(200f, 24f);
    }
#endif
}
