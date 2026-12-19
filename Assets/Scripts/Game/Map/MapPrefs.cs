using UnityEngine;

/// <summary>What the region map remembers between opens and sessions (PlayerPrefs, like the heat view): its zoom, scan range and toggles.</summary>
public static class MapPrefs
{
    const string Zoom = "Stardust.Map.Zoom", Range = "Stardust.Map.ScanRange", Links = "Stardust.Map.Links", Cube = "Stardust.Map.CellCube";
    static string GridKey(int i) => "Stardust.Map.Grid" + i;

    public static double LoadZoom() => PlayerPrefs.HasKey(Zoom) ? PlayerPrefs.GetFloat(Zoom) : FirstZoom;
    /// <summary>The zoom before the player has chosen one: frames the default 100 km scan range.</summary>
    public const double FirstZoom = 220000.0;
    public static void SaveZoom(double metres) { PlayerPrefs.SetFloat(Zoom, (float)metres); PlayerPrefs.Save(); }

    public static float LoadRange(float fallback) => PlayerPrefs.GetFloat(Range, fallback);
    public static void SaveRange(float km) { PlayerPrefs.SetFloat(Range, km); PlayerPrefs.Save(); }

    public static bool LoadLinks(bool fallback) => PlayerPrefs.GetInt(Links, fallback ? 1 : 0) != 0;
    public static void SaveLinks(bool on) { PlayerPrefs.SetInt(Links, on ? 1 : 0); PlayerPrefs.Save(); }

    public static bool LoadGrid(int plane, bool fallback) => PlayerPrefs.GetInt(GridKey(plane), fallback ? 1 : 0) != 0;
    public static void SaveGrid(int plane, bool on) { PlayerPrefs.SetInt(GridKey(plane), on ? 1 : 0); PlayerPrefs.Save(); }

    public static bool LoadCube(bool fallback) => PlayerPrefs.GetInt(Cube, fallback ? 1 : 0) != 0;
    public static void SaveCube(bool on) { PlayerPrefs.SetInt(Cube, on ? 1 : 0); PlayerPrefs.Save(); }
}
