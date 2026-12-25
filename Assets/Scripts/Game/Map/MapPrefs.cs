using UnityEngine;

/// <summary>What the region map remembers between opens and sessions (Prefs, like the heat view): its zoom, scan range and toggles.</summary>
public static class MapPrefs
{
    const string Zoom = "Stardust.Map.Zoom", Range = "Stardust.Map.ScanRange", SystemRange = "Stardust.Map.SystemScanRange", Links = "Stardust.Map.Links", Cube = "Stardust.Map.CellCube";
    static string GridKey(int i) => "Stardust.Map.Grid" + i;

    public static double LoadZoom(double fallback) => Prefs.HasKey(Zoom) ? Prefs.GetFloat(Zoom) : fallback;
    /// <summary>The zoom before the player has chosen one: frames the default 100 km scan range.</summary>
    public const double FirstZoom = 220000.0;
    public static void SaveZoom(double metres) { Prefs.SetFloat(Zoom, (float)metres); Prefs.Save(); }

    /// <summary>The scan range, remembered apart for galaxies with solar systems and older ones (MapScanRules.FirstKm).</summary>
    public static float LoadRange(bool systems) => MapScanRules.FirstKm(systems, Prefs.GetFloat(SystemRange, -1f), Prefs.GetFloat(Range, -1f));
    public static void SaveRange(float km, bool systems) { Prefs.SetFloat(systems ? SystemRange : Range, km); Prefs.Save(); }

    /// <summary>Whether the Active waypoints drawer is slid out.</summary>
    public static bool LoadDrawer() => Prefs.GetInt("Stardust.Map.WaypointDrawer", 0) != 0;
    public static void SaveDrawer(bool on) { Prefs.SetInt("Stardust.Map.WaypointDrawer", on ? 1 : 0); Prefs.Save(); }

    public static bool LoadLinks(bool fallback) => Prefs.GetInt(Links, fallback ? 1 : 0) != 0;
    public static void SaveLinks(bool on) { Prefs.SetInt(Links, on ? 1 : 0); Prefs.Save(); }

    /// <summary>Whether the orbits and belts of the solar systems are drawn.</summary>
    public static bool LoadOrbits(bool fallback) => Prefs.GetInt("Stardust.Map.Orbits", fallback ? 1 : 0) != 0;
    public static void SaveOrbits(bool on) { Prefs.SetInt("Stardust.Map.Orbits", on ? 1 : 0); Prefs.Save(); }

    public static bool LoadGrid(int plane, bool fallback) => Prefs.GetInt(GridKey(plane), fallback ? 1 : 0) != 0;
    public static void SaveGrid(int plane, bool on) { Prefs.SetInt(GridKey(plane), on ? 1 : 0); Prefs.Save(); }

    const string MassLoKey = "Stardust.Map.MassLo", MassHiKey = "Stardust.Map.MassHi";

    /// <summary>Which kinds of body the map shows (stars, gas giants, planets, moons); all on until the player turns one off.</summary>
    public static bool LoadShow(string kind, bool fallback) => Prefs.GetInt("Stardust.Map.Show" + kind, fallback ? 1 : 0) != 0;
    public static void SaveShow(string kind, bool on) { Prefs.SetInt("Stardust.Map.Show" + kind, on ? 1 : 0); Prefs.Save(); }

    /// <summary>The mass filter's ends, as log10 of the Mass (the slider's scale).</summary>
    public static void LoadMassRange(float fallbackLo, float fallbackHi, out float lo, out float hi)
    {
        lo = Prefs.GetFloat(MassLoKey, fallbackLo);
        hi = Prefs.GetFloat(MassHiKey, fallbackHi);
    }
    public static void SaveMassRange(float lo, float hi) { Prefs.SetFloat(MassLoKey, lo); Prefs.SetFloat(MassHiKey, hi); Prefs.Save(); }

    public static bool LoadCube(bool fallback) => Prefs.GetInt(Cube, fallback ? 1 : 0) != 0;
    public static void SaveCube(bool on) { Prefs.SetInt(Cube, on ? 1 : 0); Prefs.Save(); }
}
