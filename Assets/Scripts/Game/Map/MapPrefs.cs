using UnityEngine;

/// <summary>What the region map remembers between opens and sessions (PlayerPrefs, like the heat view): its zoom, scan range and toggles.</summary>
public static class MapPrefs
{
    const string Zoom = "Stardust.Map.Zoom", Range = "Stardust.Map.ScanRange", SystemRange = "Stardust.Map.SystemScanRange", Links = "Stardust.Map.Links", Cube = "Stardust.Map.CellCube";
    static string GridKey(int i) => "Stardust.Map.Grid" + i;

    public static double LoadZoom(double fallback) => PlayerPrefs.HasKey(Zoom) ? PlayerPrefs.GetFloat(Zoom) : fallback;
    /// <summary>The zoom before the player has chosen one: frames the default 100 km scan range.</summary>
    public const double FirstZoom = 220000.0;
    public static void SaveZoom(double metres) { PlayerPrefs.SetFloat(Zoom, (float)metres); PlayerPrefs.Save(); }

    /// <summary>The scan range, remembered apart for galaxies with solar systems and older ones (MapScanRules.FirstKm).</summary>
    public static float LoadRange(bool systems) => MapScanRules.FirstKm(systems, PlayerPrefs.GetFloat(SystemRange, -1f), PlayerPrefs.GetFloat(Range, -1f));
    public static void SaveRange(float km, bool systems) { PlayerPrefs.SetFloat(systems ? SystemRange : Range, km); PlayerPrefs.Save(); }

    /// <summary>Whether the Active waypoints drawer is slid out.</summary>
    public static bool LoadDrawer() => PlayerPrefs.GetInt("Stardust.Map.WaypointDrawer", 0) != 0;
    public static void SaveDrawer(bool on) { PlayerPrefs.SetInt("Stardust.Map.WaypointDrawer", on ? 1 : 0); PlayerPrefs.Save(); }

    public static bool LoadLinks(bool fallback) => PlayerPrefs.GetInt(Links, fallback ? 1 : 0) != 0;
    public static void SaveLinks(bool on) { PlayerPrefs.SetInt(Links, on ? 1 : 0); PlayerPrefs.Save(); }

    /// <summary>Whether the orbits and belts of the solar systems are drawn.</summary>
    public static bool LoadOrbits(bool fallback) => PlayerPrefs.GetInt("Stardust.Map.Orbits", fallback ? 1 : 0) != 0;
    public static void SaveOrbits(bool on) { PlayerPrefs.SetInt("Stardust.Map.Orbits", on ? 1 : 0); PlayerPrefs.Save(); }

    public static bool LoadGrid(int plane, bool fallback) => PlayerPrefs.GetInt(GridKey(plane), fallback ? 1 : 0) != 0;
    public static void SaveGrid(int plane, bool on) { PlayerPrefs.SetInt(GridKey(plane), on ? 1 : 0); PlayerPrefs.Save(); }

    const string MassLoKey = "Stardust.Map.MassLo", MassHiKey = "Stardust.Map.MassHi";

    /// <summary>Which kinds of body the map shows (stars, gas giants, planets, moons); all on until the player turns one off.</summary>
    public static bool LoadShow(string kind, bool fallback) => PlayerPrefs.GetInt("Stardust.Map.Show" + kind, fallback ? 1 : 0) != 0;
    public static void SaveShow(string kind, bool on) { PlayerPrefs.SetInt("Stardust.Map.Show" + kind, on ? 1 : 0); PlayerPrefs.Save(); }

    /// <summary>The mass filter's ends, as log10 of the Mass (the slider's scale).</summary>
    public static void LoadMassRange(float fallbackLo, float fallbackHi, out float lo, out float hi)
    {
        lo = PlayerPrefs.GetFloat(MassLoKey, fallbackLo);
        hi = PlayerPrefs.GetFloat(MassHiKey, fallbackHi);
    }
    public static void SaveMassRange(float lo, float hi) { PlayerPrefs.SetFloat(MassLoKey, lo); PlayerPrefs.SetFloat(MassHiKey, hi); PlayerPrefs.Save(); }

    public static bool LoadCube(bool fallback) => PlayerPrefs.GetInt(Cube, fallback ? 1 : 0) != 0;
    public static void SaveCube(bool on) { PlayerPrefs.SetInt(Cube, on ? 1 : 0); PlayerPrefs.Save(); }
}
