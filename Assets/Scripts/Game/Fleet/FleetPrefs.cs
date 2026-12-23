using UnityEngine;

/// <summary>What the Fleet menu remembers between opens and sessions (PlayerPrefs, like MapPrefs): the open tab and the ship picked in the table.
/// Both belong to one game, so the keys carry its profile id. The roster has no sort choice: its order is the player's own (dragged rows).</summary>
public static class FleetPrefs
{
    const string TabKey = "Stardust.Fleet.Tab", ShipKey = "Stardust.Fleet.Ship";

    static string Key(string key) => SaveRoot.Key(key + "." + Profiles.CurrentId);

    /// <summary>The tab index last open (the fallback before any is saved).</summary>
    public static int LoadTab(int fallback) => PlayerPrefs.GetInt(Key(TabKey), fallback);
    public static void SaveTab(int tab) { PlayerPrefs.SetInt(Key(TabKey), tab); PlayerPrefs.Save(); }

    /// <summary>The ship id picked in the table last time, or -1 if none was saved.</summary>
    public static int LoadShip() => PlayerPrefs.GetInt(Key(ShipKey), -1);
    public static void SaveShip(int id) { PlayerPrefs.SetInt(Key(ShipKey), id); PlayerPrefs.Save(); }
}
