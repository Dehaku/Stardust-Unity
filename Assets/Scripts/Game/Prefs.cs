using System;
using System.IO;
using UnityEngine;

/// <summary>
/// The settings and small choices the game remembers. Use this instead of PlayerPrefs, with the same calls.
/// In the editor and on desktop it is PlayerPrefs. A web build keeps them in settings.json in the save folder (PrefsFile): the browser ties PlayerPrefs to the
/// page's address, so each new upload would forget them. One not in the file yet is still read from PlayerPrefs, which carries over an older build's.
/// </summary>
public static class Prefs
{
    static PrefsFile file;
    static bool looked;

    /// <summary>The web build's file; null everywhere else.</summary>
    static PrefsFile Own
    {
        get
        {
            if (!looked)
            {
                looked = true;
                if (Application.platform == RuntimePlatform.WebGLPlayer) file = new PrefsFile(Path.Combine(SaveRoot.Path, PrefsFile.FileName), new UnityJson());
            }
            return file;
        }
    }

    public static bool HasKey(string key) => Own != null && Own.Has(key) || PlayerPrefs.HasKey(key);

    public static int GetInt(string key, int fallback = 0) => Own != null && Own.TryGet(key, out int v) ? v : PlayerPrefs.GetInt(key, fallback);
    public static float GetFloat(string key, float fallback = 0f) => Own != null && Own.TryGet(key, out float v) ? v : PlayerPrefs.GetFloat(key, fallback);
    public static string GetString(string key, string fallback = "") => Own != null && Own.TryGet(key, out string v) ? v : PlayerPrefs.GetString(key, fallback);

    public static void SetInt(string key, int value) { if (Own != null) Own.Set(key, value); else PlayerPrefs.SetInt(key, value); }
    public static void SetFloat(string key, float value) { if (Own != null) Own.Set(key, value); else PlayerPrefs.SetFloat(key, value); }
    public static void SetString(string key, string value) { if (Own != null) Own.Set(key, value); else PlayerPrefs.SetString(key, value); }

    public static void DeleteKey(string key)
    {
        Own?.Delete(key);
        PlayerPrefs.DeleteKey(key); // the older build's too, or it would come back
    }

    /// <summary>Writes what changed. Call it after setting: a closed browser tab doesn't.</summary>
    public static void Save()
    {
        if (Own == null) { PlayerPrefs.Save(); return; }
        if (!Own.Dirty) return;
        try { Own.Save(); SaveHealth.Fine("settings"); }
        catch (Exception e) { SaveHealth.Failed("settings", e); }
    }
}
