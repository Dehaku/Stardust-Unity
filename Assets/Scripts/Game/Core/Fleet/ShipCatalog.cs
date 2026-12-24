using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

/// <summary>One ship kept in the Ship catalog: its name, when it was saved, and the ship itself (design, part settings, crafting setup, order).</summary>
[Serializable]
public sealed class CatalogShipData
{
    public int version = ShipCatalog.Version;
    public string name;
    /// <summary>When it was saved, as "yyyy-MM-dd HH:mm" (local time; for the list only).</summary>
    public string savedAt;
    public ShipSaveData ship;
}

/// <summary>ship_catalog.json: every ship in the catalog, in the order they were saved. It belongs to the player, not to one game.</summary>
[Serializable]
public sealed class ShipCatalogData
{
    public int version = ShipCatalog.Version;
    public List<CatalogShipData> ships = new List<CatalogShipData>();
}

/// <summary>
/// The Ship catalog's rules (plain C#, tested in EditMode). A ship goes in as a blueprint: its design with every part built, each part's
/// settings (on or off, crossfeed, doors, dampeners, crafting machines' setups, Factory recipes) and the ship's own settings (autopilot,
/// marker, crafting, order with its follow band and Transport threshold), but nothing it carries: no matter, no parts in storage, no
/// charge, no work in progress, no welded rocks, no place in space. An order that names a ship of this game (Follow, Dock with, unloading
/// at a vessel) can't mean anything in another game, so it becomes Hold position (an unload at a vessel is dropped). As text, a ship is
/// TextPrefix and the base64 of its gzipped JSON (one line, to paste into another game); the JSON itself is made by the game (JsonUtility).
/// </summary>
public static class ShipCatalog
{
    public const int Version = 1;
    public const string TextPrefix = "STARDUST-SHIP-1:";
    public const int MaxNameLength = FleetRoster.MaxNameLength;

    /// <summary>A ship as a catalog entry (a copy: the record is not changed). ToData is the save's own conversion (ShipsSave.ShipToData).</summary>
    public static CatalogShipData FromShip(ShipSaveData saved, string name, string savedAt)
    {
        ShipSaveData d = Blueprint(saved);
        return new CatalogShipData { name = FleetRoster.Clean(name, "Ship"), savedAt = savedAt ?? "", ship = d };
    }

    /// <summary>A copy of a ship's save data with only what a blueprint keeps (see the class summary).</summary>
    public static ShipSaveData Blueprint(ShipSaveData s)
    {
        var d = new ShipSaveData
        {
            id = 0, name = s.name, design = new ShipDesignData { version = s.design != null ? s.design.version : 3 },
            position = new GalacticPositionData(), rotation = new[] { 0f, 0f, 0f, 1f }, velocity = new[] { 0f, 0f, 0f },
            order = s.order, followTarget = 0, minFollow = s.minFollow, maxFollow = s.maxFollow,
            hasHold = false, hold = new GalacticPositionData(), holdRotation = new[] { 0f, 0f, 0f, 1f },
            unloadKind = s.unloadKind, unloadVessel = -1, unloadStation = s.unloadStation,
            orderGiven = s.orderGiven, hideMarker = s.hideMarker, autopilot = s.autopilot, transportAbove = s.transportAbove,
            crafting = s.crafting, reserves = s.reserves,
        };
        if (s.design != null)
            foreach (ShipPartData p in s.design.parts)
                if (p != null) d.design.parts.Add(new ShipPartData { kind = p.kind, x = p.x, y = p.y, z = p.z, rot = p.rot, tier = p.tier, scaffold = false });

        // An order that names a ship of this game: Hold position.
        OrderKind kind = OrderInfo.Parse(s.order);
        if (kind == OrderKind.Follow || kind == OrderKind.DockWith || kind == OrderKind.FetchForGrinder) d.order = OrderKind.MaintainPosition.ToString();
        if (d.unloadKind == UnloadKind.Vessel.ToString()) { d.unloadKind = UnloadKind.None.ToString(); d.unloadStation = ""; }

        if (s.parts != null)
        {
            d.parts = new PartStateData[s.parts.Length];
            for (int i = 0; i < s.parts.Length; i++)
            {
                PartStateData p = s.parts[i];
                if (p == null) continue;
                d.parts[i] = new PartStateData
                {
                    x = p.x, y = p.y, z = p.z, kind = p.kind, on = p.on, crossfeed = p.crossfeed, doorOpen = p.doorOpen, dampenerOn = p.dampenerOn,
                    chargeKJ = -1f, maxPower = p.maxPower, overrideOn = p.overrideOn, matter = null, parts = null,
                    hasMachine = p.hasMachine, manual = p.manual, recipe = p.recipe, min = p.min, max = p.max,
                    recipePart = p.recipePart, recipeTier = p.recipeTier, jobPart = null, jobTier = 0, jobDone = 0f,
                };
            }
        }
        return d;
    }

    /// <summary>
    /// A ship of the catalog as a new record, every part built, with this id, place and turn; its order is the blueprint's, to be given again
    /// where it is (the caller does that: Hold position and Harvest take their point from where the ship is). Null, with the reason, when
    /// the design is no good.
    /// </summary>
    public static VesselRecord ToRecord(CatalogShipData entry, int id, string name, GalacticPosition at, Quat4 rotation, out string why)
    {
        why = null;
        if (entry == null || entry.ship == null) { why = "No ship in it"; return null; }
        ShipSaveData d = Blueprint(entry.ship);
        d.id = id;
        d.name = name;
        VesselRecord v = ShipsSave.ShipFromData(d, out why);
        if (v == null) return null;
        foreach (ShipPart p in v.Design.Parts) p.Built = true;
        v.Position = at;
        v.Rotation = rotation;
        v.Velocity = Vec3.Zero;
        return v;
    }

    /// <summary>What a catalog ship is made of: each part kind and tier and how many (most first).</summary>
    public static List<(PartKind kind, int tier, int count)> Bill(CatalogShipData entry)
    {
        var counts = new Dictionary<(PartKind, int), int>();
        if (entry?.ship?.design != null)
            foreach (ShipPartData p in entry.ship.design.parts)
            {
                if (p == null || !PartKindNames.TryParse(p.kind, out PartKind kind)) continue;
                int tier = Math.Max(1, p.tier);
                counts.TryGetValue((kind, tier), out int n);
                counts[(kind, tier)] = n + 1;
            }
        var list = new List<(PartKind, int, int)>();
        foreach (KeyValuePair<(PartKind, int), int> c in counts) list.Add((c.Key.Item1, c.Key.Item2, c.Value));
        list.Sort((a, b) => b.Item3 != a.Item3 ? b.Item3.CompareTo(a.Item3) : a.Item1.CompareTo(b.Item1));
        return list;
    }

    /// <summary>How many parts a catalog ship has.</summary>
    public static int PartCount(CatalogShipData entry) => entry?.ship?.design?.parts != null ? entry.ship.design.parts.Count : 0;

    // ------------------------------------------------------------------ text

    /// <summary>A catalog entry's JSON as one line of text to share: TextPrefix, then the base64 of the gzipped JSON.</summary>
    public static string Encode(string json)
    {
        byte[] raw = Encoding.UTF8.GetBytes(json ?? "");
        using (var output = new MemoryStream())
        {
            using (var zip = new GZipStream(output, CompressionLevel.Optimal, true)) zip.Write(raw, 0, raw.Length);
            return TextPrefix + Convert.ToBase64String(output.ToArray());
        }
    }

    /// <summary>
    /// The JSON in a shared text, or null with the reason. Spaces and line breaks anywhere are ignored (a pasted text may be wrapped), and so is
    /// anything before the prefix.
    /// </summary>
    public static string Decode(string text, out string why)
    {
        why = null;
        if (string.IsNullOrWhiteSpace(text)) { why = "Paste a ship's text first"; return null; }
        var clean = new StringBuilder(text.Length);
        foreach (char c in text) if (!char.IsWhiteSpace(c)) clean.Append(c);
        string s = clean.ToString();
        int at = s.IndexOf(TextPrefix, StringComparison.Ordinal);
        if (at < 0)
        {
            if (s.StartsWith("STARDUST-SHIP-", StringComparison.Ordinal)) { why = "That ship's text is from a newer version of the game"; return null; }
            why = "That isn't a ship's text (it starts with " + TextPrefix + ")";
            return null;
        }
        try
        {
            byte[] packed = Convert.FromBase64String(s.Substring(at + TextPrefix.Length));
            using (var input = new MemoryStream(packed))
            using (var zip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                zip.CopyTo(output);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }
        catch (Exception e) when (e is FormatException || e is InvalidDataException || e is IOException) { why = "The ship's text is cut short or changed"; return null; }
    }

    /// <summary>A checked entry read from JSON (the caller parses it): null, with the reason, when it holds no usable ship.</summary>
    public static CatalogShipData Check(CatalogShipData entry, out string why)
    {
        why = null;
        if (entry == null || entry.ship == null || entry.ship.design == null || entry.ship.design.parts == null || entry.ship.design.parts.Count == 0)
        {
            why = "There is no ship in that text";
            return null;
        }
        if (entry.version > Version) { why = "That ship is from a newer version of the game"; return null; }
        if (ShipDesign.FromData(entry.ship.design, out string bad) == null) { why = "Its design is broken: " + bad; return null; }
        entry.name = FleetRoster.Clean(entry.name, "Imported ship");
        entry.ship = Blueprint(entry.ship); // whatever was pasted, only a blueprint goes in
        return entry;
    }
}
