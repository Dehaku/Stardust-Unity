using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// The Ship catalog on disk: ship_catalog.json beside the saves, read the first time it is needed and written on every change. It is the player's,
/// not one game's (a new game keeps it). The rules are ShipCatalog's (Core); this only reads, writes and turns entries into text with JsonUtility.
/// </summary>
public static class ShipCatalogStore
{
    const string FileName = "ship_catalog.json";
    static ShipCatalogData data;

    /// <summary>Goes up on every change, so the menu knows to list again.</summary>
    public static int Revision { get; private set; }

    public static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { data = null; Revision = 0; }

    /// <summary>Every ship in the catalog, oldest first.</summary>
    public static IReadOnlyList<CatalogShipData> Ships { get { Load(); return data.ships; } }

    static void Load()
    {
        if (data != null) return;
        try
        {
            if (File.Exists(SavePath)) data = JsonUtility.FromJson<ShipCatalogData>(File.ReadAllText(SavePath));
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't read the Ship catalog: {e.Message}"); }
        if (data == null) data = new ShipCatalogData();
        if (data.ships == null) data.ships = new List<CatalogShipData>();
        data.ships.RemoveAll(s => s == null || s.ship == null || s.ship.design == null);
    }

    static void Write()
    {
        Revision++;
        try
        {
            string temp = SavePath + ".tmp";
            HitchLog.Tag("save catalog");
            File.WriteAllText(temp, JsonUtility.ToJson(data, false));
            if (File.Exists(SavePath)) File.Delete(SavePath);
            File.Move(temp, SavePath);
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the Ship catalog: {e.Message}"); }
    }

    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm");

    /// <summary>Puts a ship in the catalog as a blueprint (ShipCatalog.FromShip), under a name no other catalog ship has.</summary>
    public static CatalogShipData Add(ShipSaveData ship, string name)
    {
        Load();
        CatalogShipData entry = ShipCatalog.FromShip(ship, UniqueName(name, null), Now());
        data.ships.Add(entry);
        Write();
        return entry;
    }

    /// <summary>A shared ship's text into the catalog: null, with the reason, when it is no good.</summary>
    public static CatalogShipData Import(string text, out string why)
    {
        string json = ShipCatalog.Decode(text, out why);
        if (json == null) return null;
        CatalogShipData entry;
        try { entry = JsonUtility.FromJson<CatalogShipData>(json); }
        catch (Exception) { why = "The ship's text is cut short or changed"; return null; }
        entry = ShipCatalog.Check(entry, out why);
        if (entry == null) return null;
        Load();
        entry.name = UniqueName(entry.name, null);
        entry.savedAt = Now();
        data.ships.Add(entry);
        Write();
        return entry;
    }

    /// <summary>A catalog ship as one line of text to paste into another game.</summary>
    public static string Export(CatalogShipData entry) => ShipCatalog.Encode(JsonUtility.ToJson(entry));

    /// <summary>Renames a catalog ship (cleaned, unique in the catalog); returns the name it got.</summary>
    public static string Rename(CatalogShipData entry, string name)
    {
        Load();
        string clean = UniqueName(FleetRoster.Clean(name, entry.name), entry);
        if (clean == entry.name) return clean;
        entry.name = clean;
        Write();
        return clean;
    }

    public static void Delete(CatalogShipData entry)
    {
        Load();
        if (data.ships.Remove(entry)) Write();
    }

    /// <summary>The name, or the name with " 2", " 3"… when another catalog ship has it.</summary>
    static string UniqueName(string name, CatalogShipData except)
    {
        string baseName = FleetRoster.Clean(name, "Ship");
        string candidate = baseName;
        for (int n = 2; Taken(candidate, except); n++)
        {
            string suffix = " " + n;
            candidate = (baseName.Length + suffix.Length > ShipCatalog.MaxNameLength ? baseName.Substring(0, ShipCatalog.MaxNameLength - suffix.Length).TrimEnd() : baseName) + suffix;
        }
        return candidate;
    }

    static bool Taken(string name, CatalogShipData except)
    {
        foreach (CatalogShipData s in data.ships) if (s != except && string.Equals(s.name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
