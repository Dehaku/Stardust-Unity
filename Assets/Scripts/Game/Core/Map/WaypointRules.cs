using System;
using System.Collections.Generic;

/// <summary>What a HUD marker points at, in the order the map's Active waypoints panel lists them.</summary>
public enum WaypointKind { FirstHour, Job, Player, Station, Ship, Derelict, Star, Giant, Planet, Moon, Field, Comet }

/// <summary>
/// What a waypoint is switched on and off by. A "nearest X" waypoint (Nearest) is its kind and slot (the 2nd nearest star), whatever thing it points at now;
/// any other is one thing: a station or derelict by its save key (Id), a fleet ship, a job or a waypoint the player made by its number (Slot).
/// </summary>
public readonly struct WaypointKey : IEquatable<WaypointKey>
{
    public readonly WaypointKind Kind;
    public readonly int Slot;
    public readonly string Id;

    public WaypointKey(WaypointKind kind, int slot = 0, string id = null) { Kind = kind; Slot = slot; Id = id; }

    /// <summary>It always points at the nearest thing of its kind.</summary>
    public bool Nearest => WaypointRules.IsNearest(Kind);
    /// <summary>It stays in the map's list while it is off: nothing else could switch it on again.</summary>
    public bool StaysListed => Nearest || Kind == WaypointKind.Player;
    /// <summary>What a "nearest X" switch is remembered by ("Star1").</summary>
    public string PrefName => Kind.ToString() + Slot;

    public bool Equals(WaypointKey o) => Kind == o.Kind && Slot == o.Slot && string.Equals(Id, o.Id, StringComparison.Ordinal);
    public override bool Equals(object o) => o is WaypointKey k && Equals(k);
    public override int GetHashCode() => ((int)Kind * 397 ^ Slot) * 397 ^ (Id != null ? Id.GetHashCode() : 0);
    public static bool operator ==(WaypointKey a, WaypointKey b) => a.Equals(b);
    public static bool operator !=(WaypointKey a, WaypointKey b) => !a.Equals(b);
}

/// <summary>The kinds of waypoint: which are "nearest X", how many of each the HUD shows, and what they are called.</summary>
public static class WaypointRules
{
    /// <summary>How many of the nearest stars, gas giants and asteroid fields the HUD marks.</summary>
    public const int StarSlots = 3, GiantSlots = 2, FieldSlots = 3;

    /// <summary>Every "nearest X" switch there is.</summary>
    public static readonly IReadOnlyList<WaypointKey> NearestKeys = MakeNearestKeys();

    public static bool IsNearest(WaypointKind kind) => kind >= WaypointKind.Star;

    static List<WaypointKey> MakeNearestKeys()
    {
        var keys = new List<WaypointKey>();
        void Add(WaypointKind kind, int slots) { for (int i = 0; i < slots; i++) keys.Add(new WaypointKey(kind, i)); }
        Add(WaypointKind.Star, StarSlots);
        Add(WaypointKind.Giant, GiantSlots);
        Add(WaypointKind.Planet, 1);
        Add(WaypointKind.Moon, 1);
        Add(WaypointKind.Field, FieldSlots);
        Add(WaypointKind.Comet, 1); // all the comets in sight are one switch
        return keys;
    }

    /// <summary>What sort of waypoint it is: "Station", "2nd nearest star".</summary>
    public static string TypeName(WaypointKey key)
    {
        switch (key.Kind)
        {
            case WaypointKind.FirstHour: return "First Hour goal";
            case WaypointKind.Job: return "Clearing job";
            case WaypointKind.Player: return "Your waypoint";
            case WaypointKind.Station: return "Station";
            case WaypointKind.Ship: return "Fleet ship";
            case WaypointKind.Derelict: return "Derelict ship";
            case WaypointKind.Star: return NearestText(key.Slot, "star");
            case WaypointKind.Giant: return NearestText(key.Slot, "gas giant");
            case WaypointKind.Planet: return "Nearest planet";
            case WaypointKind.Moon: return "Nearest moon";
            case WaypointKind.Field: return NearestText(key.Slot, "asteroid field");
            case WaypointKind.Comet: return "Nearby comets";
        }
        return "";
    }

    static string NearestText(int slot, string thing) => slot == 0 ? "Nearest " + thing : (slot == 1 ? "2nd" : slot == 2 ? "3rd" : (slot + 1) + "th") + " nearest " + thing;
}

/// <summary>
/// Which waypoints are switched off here. Fleet ships and jobs have a switch of their own (VesselRecord.ShowMarker, ActiveJob.Shown), so for them this only
/// remembers that they were hidden from a waypoint, for "Show hidden".
/// </summary>
public sealed class WaypointBook
{
    readonly HashSet<WaypointKey> off = new HashSet<WaypointKey>();
    readonly List<WaypointKey> scratch = new List<WaypointKey>();

    public bool IsOff(WaypointKey key) => off.Count > 0 && off.Contains(key);

    /// <summary>Switches a waypoint on or off; true when that changed anything.</summary>
    public bool Set(WaypointKey key, bool on) => on ? off.Remove(key) : off.Add(key);

    /// <summary>Adds the single things that are off (not the "nearest X" switches) to a list.</summary>
    public void Hidden(List<WaypointKey> into)
    {
        foreach (WaypointKey key in off) if (!key.Nearest) into.Add(key);
    }

    /// <summary>Forgets the single things that are off (another game is being played, or they are all shown again); the "nearest X" switches stay.</summary>
    public void ForgetHidden()
    {
        scratch.Clear();
        Hidden(scratch);
        foreach (WaypointKey key in scratch) off.Remove(key);
    }

    public void Clear() => off.Clear();
}

/// <summary>One line of the Active waypoints panel.</summary>
public struct WaypointRow
{
    public WaypointKey Key;
    public string Name;
    /// <summary>Metres away, or -1 when there is nothing for it to point at now.</summary>
    public double Distance;
    public bool On;
}

/// <summary>Works out the lines of the Active waypoints panel.</summary>
public static class WaypointList
{
    static readonly Comparison<WaypointRow> Order = Compare;

    /// <summary>
    /// Fills Into from every waypoint there is now. Several markers of one switch (a job's bodies, comets) are one line, the nearest. A single thing that is off
    /// is left out; the player's own stay, and a "nearest X" that is off stays, even with nothing near, so it can be switched on again.
    /// </summary>
    public static void Build(List<WaypointRow> live, WaypointBook book, List<WaypointRow> into)
    {
        into.Clear();
        for (int i = 0; i < live.Count; i++)
        {
            WaypointRow row = live[i];
            if (!row.On && !row.Key.StaysListed) continue;
            int at = IndexOf(into, row.Key);
            if (at < 0) into.Add(row);
            else if (row.Distance < into[at].Distance) into[at] = row;
        }
        IReadOnlyList<WaypointKey> nearest = WaypointRules.NearestKeys;
        for (int i = 0; i < nearest.Count; i++)
            if (book.IsOff(nearest[i]) && IndexOf(into, nearest[i]) < 0)
                into.Add(new WaypointRow { Key = nearest[i], Name = WaypointRules.TypeName(nearest[i]), Distance = -1.0, On = false });
        into.Sort(Order);
    }

    static int IndexOf(List<WaypointRow> rows, WaypointKey key)
    {
        for (int i = 0; i < rows.Count; i++) if (rows[i].Key == key) return i;
        return -1;
    }

    /// <summary>By kind, then slot for the "nearest X", then name. Never by distance: a line must not move from under the pointer as the ship flies.</summary>
    static int Compare(WaypointRow a, WaypointRow b)
    {
        if (a.Key.Kind != b.Key.Kind) return ((int)a.Key.Kind).CompareTo((int)b.Key.Kind);
        if (a.Key.Nearest) return a.Key.Slot.CompareTo(b.Key.Slot);
        int name = string.CompareOrdinal(a.Name, b.Name);
        if (name != 0) return name;
        return a.Key.Slot != b.Key.Slot ? a.Key.Slot.CompareTo(b.Key.Slot) : string.CompareOrdinal(a.Key.Id, b.Key.Id);
    }
}
