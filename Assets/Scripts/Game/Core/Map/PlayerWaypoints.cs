using System;
using System.Collections.Generic;

/// <summary>A waypoint the player made: a named place in the galaxy, usually on a thing (an asteroid field, a star, a station).</summary>
public sealed class PlayerWaypoint
{
    /// <summary>Its number in this game, never used again (its WaypointKey's Slot).</summary>
    public readonly int Id;
    public readonly GalacticPosition At;
    /// <summary>What sort of thing it was put on: Field, Star, Station (the Celestial Engine too), or Job for a rock.</summary>
    public readonly WaypointKind Thing;
    /// <summary>The thing's radius in metres: distances are to its surface (a field's: to its edge).</summary>
    public readonly double Radius;
    /// <summary>0xRRGGBB, one of PlayerWaypoints.Palette.</summary>
    public readonly int Colour;
    public string Name { get; internal set; }
    /// <summary>Switched on: it is drawn on the HUD and the map.</summary>
    public bool Shown { get; internal set; } = true;

    public PlayerWaypoint(int id, string name, GalacticPosition at, WaypointKind thing, double radius, int colour)
    {
        Id = id; Name = name; At = at; Thing = thing; Radius = radius; Colour = colour;
    }

    public WaypointKey Key => new WaypointKey(WaypointKind.Player, Id);
}

/// <summary>
/// The waypoints the player made in a game: named, renamed, switched off and removed by the player, and saved with the player's state. A waypoint stays
/// where it was put, so things that travel (ships, comets) can't be given one. Plain C#.
/// </summary>
public sealed class PlayerWaypoints
{
    public const int Max = 50, MaxNameLength = 32;
    /// <summary>How near a waypoint must be to a thing's place to be the waypoint of that thing: a station or a wreck can sit a few metres off its data, rocks lie close together.</summary>
    public const double SameSpot = 60.0, SameRock = 5.0;
    /// <summary>The colours given in turn, clear of the automatic markers' cyan, green and amber.</summary>
    public static readonly int[] Palette = { 0xFF6FB5, 0xFFE14D, 0xB48CFF, 0xFF8A5C, 0x7DF0D0, 0xF2F4FF };

    readonly List<PlayerWaypoint> all = new List<PlayerWaypoint>();
    int nextId = 1;

    public int Count => all.Count;
    public PlayerWaypoint this[int i] => all[i];
    public bool Full => all.Count >= Max;
    /// <summary>Goes up whenever a waypoint is added, removed, renamed or switched.</summary>
    public int Version { get; private set; }

    /// <summary>A name as it is kept: one line, single blanks, no text tags, at most MaxNameLength; the fallback when nothing is left.</summary>
    public static string Clean(string name, string fallback)
    {
        string s = name == null ? "" : string.Join(" ", name.Replace("<", "").Replace(">", "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).TrimEnd();
        return s.Length > 0 ? s : fallback;
    }

    /// <summary>Things that travel can't be given a waypoint: it would stay behind.</summary>
    public static bool CanMark(WaypointKind thing) => thing != WaypointKind.Comet && thing != WaypointKind.Ship && thing != WaypointKind.Player;

    static WaypointKind Canonical(WaypointKind thing) => thing == WaypointKind.FirstHour ? WaypointKind.Job : thing; // both are rocks

    /// <summary>Makes a waypoint on a thing (a blank name takes the fallback, the thing's own). Null when there are Max already or the thing travels.</summary>
    public PlayerWaypoint Add(string name, string fallback, GalacticPosition at, WaypointKind thing, double radius)
    {
        if (Full || !CanMark(thing)) return null;
        int id = nextId++;
        var w = new PlayerWaypoint(id, Clean(name, Clean(fallback, "Waypoint")), at, Canonical(thing), Sane(radius), Palette[(id - 1) % Palette.Length]);
        all.Add(w);
        Version++;
        return w;
    }

    public PlayerWaypoint Find(int id)
    {
        for (int i = 0; i < all.Count; i++) if (all[i].Id == id) return all[i];
        return null;
    }

    /// <summary>The waypoint on a thing of this sort at this place, or null. ShownOnly leaves out the ones that are switched off.</summary>
    public PlayerWaypoint On(WaypointKind thing, GalacticPosition at, bool shownOnly = false)
    {
        thing = Canonical(thing);
        double reach = thing == WaypointKind.Job ? SameRock : SameSpot;
        for (int i = 0; i < all.Count; i++)
        {
            PlayerWaypoint w = all[i];
            if (w.Thing == thing && (w.Shown || !shownOnly) && GalacticPosition.Distance(w.At, at) <= reach) return w;
        }
        return null;
    }

    /// <summary>Renames a waypoint; a blank name changes nothing. True when it has a new name.</summary>
    public bool Rename(int id, string name)
    {
        PlayerWaypoint w = Find(id);
        if (w == null) return false;
        string clean = Clean(name, w.Name);
        if (clean == w.Name) return false;
        w.Name = clean;
        Version++;
        return true;
    }

    public bool SetShown(int id, bool on)
    {
        PlayerWaypoint w = Find(id);
        if (w == null || w.Shown == on) return false;
        w.Shown = on;
        Version++;
        return true;
    }

    public bool Remove(int id)
    {
        PlayerWaypoint w = Find(id);
        if (w == null) return false;
        all.Remove(w);
        Version++;
        return true;
    }

    public void Clear() { all.Clear(); nextId = 1; Version++; }

    static double Sane(double radius) => radius > 0.0 && radius < 1e9 ? radius : 0.0;

    // ------------------------------------------------------------------ saving

    public PlayerWaypointsData ToData()
    {
        var list = new PlayerWaypointData[all.Count];
        for (int i = 0; i < list.Length; i++)
        {
            PlayerWaypoint w = all[i];
            list[i] = new PlayerWaypointData { id = w.Id, name = w.Name, at = w.At.ToData(), thing = w.Thing.ToString(), radius = w.Radius, colour = w.Colour, off = !w.Shown };
        }
        return new PlayerWaypointsData { nextId = nextId, list = list };
    }

    /// <summary>Restores saved waypoints. Null, or nothing in it (a save from before them), is none; an entry that makes no sense is left out.</summary>
    public void Apply(PlayerWaypointsData data)
    {
        Clear();
        if (data == null || data.list == null) return;
        foreach (PlayerWaypointData d in data.list)
        {
            if (d == null || d.id <= 0 || Full || Find(d.id) != null) continue;
            if (!Enum.TryParse(d.thing, out WaypointKind thing) || !Enum.IsDefined(typeof(WaypointKind), thing) || !CanMark(thing)) continue;
            all.Add(new PlayerWaypoint(d.id, Clean(d.name, "Waypoint"), d.at.ToPosition(), Canonical(thing), Sane(d.radius), d.colour & 0xFFFFFF) { Shown = !d.off });
            nextId = Math.Max(nextId, d.id + 1);
        }
        nextId = Math.Max(nextId, data.nextId);
    }
}

/// <summary>The player's waypoints in player.json.</summary>
[Serializable]
public sealed class PlayerWaypointsData
{
    public int nextId;
    public PlayerWaypointData[] list;
}

[Serializable]
public sealed class PlayerWaypointData
{
    public int id;
    public string name;
    public GalacticPositionData at;
    /// <summary>The WaypointKind of the thing it is on, by name.</summary>
    public string thing;
    public double radius;
    public int colour;
    public bool off;
}
