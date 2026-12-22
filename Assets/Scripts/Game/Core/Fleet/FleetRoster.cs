using System;
using System.Collections.Generic;

/// <summary>
/// The player's fleet as data: every ship the player owns, and which one they fly. Ids belong to ships, are stable and never reused. The ship the
/// player flies (Piloted) is a record like any other, kept apart from Vessels (the ships flown by their orders); piloting another ship swaps the
/// two records, so a ship keeps its id and its name wherever it goes. FleetRoster.Me (0) is not a ship: it is the target of a follow order or an
/// unload that means "whichever ship the player flies now", and what a fleet save from before piloting calls the player's ship.
/// Follow rules: a vessel can't follow itself, and a follow loop (A follows B follows A) is refused when the order is given and broken when a
/// roster is loaded (Repair): the vessel holds where it was. The piloted ship's own order is dormant (it is flown by the player) unless its Autopilot
/// is on, so a follow chain ends at the piloted ship (Autopilot off), at a ship with another order, or nowhere (the target is gone). The piloted
/// ship may be given orders too, and those are checked for loops as if its Autopilot were on. Plain C#.
/// </summary>
public sealed class FleetRoster
{
    /// <summary>The target "whichever ship the player flies". Never the id of a ship.</summary>
    public const int Me = 0;
    public const string DefaultPlayerName = "Nomad";
    public const int MaxNameLength = 24;

    readonly List<VesselRecord> vessels = new List<VesselRecord>();
    VesselRecord piloted;
    string legacyName = DefaultPlayerName;
    int nextId = 1;

    /// <summary>The ships the player isn't flying, in the order they were added (a piloted ship takes the place of the one swapped for it).</summary>
    public IReadOnlyList<VesselRecord> Vessels => vessels;
    /// <summary>The ship the player flies, or null before there is one (a roster of tests, a fleet save from before piloting).</summary>
    public VesselRecord Piloted => piloted;
    /// <summary>The id of the ship the player flies; Me while there is no record for it yet.</summary>
    public int PilotedId => piloted != null ? piloted.Id : Me;
    /// <summary>The name of the ship the player flies.</summary>
    public string PlayerName => piloted != null ? piloted.Name : legacyName;
    public int NextId => nextId;
    /// <summary>Goes up when a ship is added or swapped or a name changes (the menu rebuilds its rows).</summary>
    public int Revision { get; private set; }
    /// <summary>The groups the player made (the Fleet menu's Groups tab), saved with the ships.</summary>
    public FleetGroups Groups { get; } = new FleetGroups();

    /// <summary>Every ship, the piloted one first.</summary>
    public List<VesselRecord> AllShips()
    {
        var list = new List<VesselRecord>(vessels.Count + 1);
        if (piloted != null) list.Add(piloted);
        list.AddRange(vessels);
        return list;
    }

    VesselRecord InList(int id)
    {
        foreach (VesselRecord v in vessels) if (v.Id == id) return v;
        return null;
    }

    /// <summary>A ship by id (the piloted one too), or null. Me is not a ship: use Resolve first.</summary>
    public VesselRecord Find(int id) => InList(id) ?? (piloted != null && piloted.Id == id ? piloted : null);

    /// <summary>Me (whichever ship the player flies) or an owned ship.</summary>
    public bool Exists(int id) => id == Me || Find(id) != null;

    /// <summary>Me becomes the id of the ship the player flies now; any other id stays.</summary>
    public int Resolve(int id) => id == Me ? PilotedId : id;

    public string NameOf(int id) => id == Me ? PlayerName : (Find(id)?.Name ?? "(gone)");

    /// <summary>What a follow or unload target is called in the menu: "Me" for Me, else the ship's name.</summary>
    public string Label(int id) => id == Me ? "Me" : NameOf(id);

    // ------------------------------------------------------------------ adding and names

    /// <summary>Adds a vessel (new id, a name no other ship has) holding the point it is at, facing the way it faces.</summary>
    public VesselRecord Add(string name, ShipDesign design, GalacticPosition at, Quat4 rotation)
    {
        var record = new VesselRecord(nextId++, UniqueName(Clean(name, "Vessel"), -1), design) { Position = at, Rotation = rotation };
        record.Order.SetMaintain(at, rotation);
        vessels.Add(record);
        Revision++;
        return record;
    }

    /// <summary>Adds a vessel as it was saved (the id and name are kept, so the saved follow targets still point at the right ones).</summary>
    public void AddLoaded(VesselRecord record)
    {
        if (record == null || Find(record.Id) != null || record.Id == Me) return;
        vessels.Add(record);
        nextId = Math.Max(nextId, record.Id + 1);
        Revision++;
    }

    /// <summary>Makes the record of the ship the player flies (the first time: a new game, or a save from before piloting). It has been given no order.</summary>
    public VesselRecord EnsurePiloted(ShipDesign design, GalacticPosition at, Quat4 rotation)
    {
        if (piloted != null) return piloted;
        piloted = new VesselRecord(nextId++, UniqueName(Clean(legacyName, DefaultPlayerName), Me), design) { Position = at, Rotation = rotation };
        Revision++;
        return piloted;
    }

    /// <summary>Loading: the saved record of the ship the player flies.</summary>
    public void AdoptPiloted(VesselRecord record)
    {
        if (record == null || record.Id == Me || InList(record.Id) != null) return;
        piloted = record;
        nextId = Math.Max(nextId, record.Id + 1);
        Revision++;
    }

    /// <summary>Loading: the player's ship name from a save before piloting, and the next id (never lower than the ones in use).</summary>
    public void Restore(string playerName, int next)
    {
        legacyName = Clean(playerName, DefaultPlayerName);
        nextId = Math.Max(Math.Max(1, next), nextId);
        Revision++;
    }

    /// <summary>
    /// The player moves to another ship: the vessel takes the piloted slot, and the ship that was flown takes its place in the list. Returns the ship
    /// the player left (now a vessel), or null when there is no such vessel or no piloted ship. The caller moves the data (design, cargo, pose) and
    /// then calls PilotRules.Leave on the ship that was left.
    /// </summary>
    public VesselRecord Pilot(int id)
    {
        VesselRecord next = InList(id);
        if (next == null || piloted == null) return null;
        VesselRecord left = piloted;
        vessels[vessels.IndexOf(next)] = left;
        piloted = next;
        Revision++;
        return left;
    }

    /// <summary>
    /// Moves a vessel to a place in the list (0 is first, just under the flown ship; past the end is last), for the Fleet menu's drag to
    /// reorder. The order is saved. False when there is no such vessel or it is already there.
    /// </summary>
    public bool MoveVessel(int id, int toIndex)
    {
        VesselRecord v = InList(id);
        if (v == null) return false;
        int from = vessels.IndexOf(v);
        toIndex = Math.Max(0, Math.Min(toIndex, vessels.Count));
        if (toIndex > from) toIndex--; // the gap it leaves closes up first
        if (toIndex == from) return false;
        vessels.RemoveAt(from);
        vessels.Insert(toIndex, v);
        Revision++;
        return true;
    }

    /// <summary>
    /// A vessel is gone (scuttled): it leaves the list and the groups, and every order that pointed at it (a follow, a dock, a fetch, an unload) is let go:
    /// a follow, dock or fetch holds where the ship is, an unload becomes none. The piloted ship can't be removed. False when there is no such vessel.
    /// </summary>
    public bool RemoveVessel(int id)
    {
        VesselRecord v = InList(id);
        if (v == null) return false;
        vessels.Remove(v);
        Groups.Prune(Exists);
        Repair();
        if (piloted != null)
        {
            VesselOrder o = piloted.Order;
            if ((o.Kind == OrderKind.Follow || o.Kind == OrderKind.DockWith || o.Kind == OrderKind.FetchForGrinder) && !Exists(o.FollowTargetId)) o.SetMaintain(piloted.Position, piloted.Rotation);
            UnloadTarget u = o.Unload;
            if (u.Kind == UnloadKind.Vessel && u.VesselId != Me && !Exists(u.VesselId)) o.SetUnload(UnloadTarget.None);
        }
        Revision++;
        return true;
    }

    /// <summary>Where a vessel is in the list, or -1.</summary>
    public int IndexOfVessel(int id)
    {
        for (int i = 0; i < vessels.Count; i++) if (vessels[i].Id == id) return i;
        return -1;
    }

    /// <summary>Trims, collapses blank runs and cuts to MaxNameLength; the fallback when nothing is left.</summary>
    public static string Clean(string name, string fallback)
    {
        string s = string.IsNullOrWhiteSpace(name) ? "" : string.Join(" ", name.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).TrimEnd();
        return s.Length > 0 ? s : fallback;
    }

    bool NameTaken(string name, int exceptId)
    {
        if (piloted != null && piloted.Id != exceptId && string.Equals(piloted.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        if (piloted == null && exceptId != Me && string.Equals(legacyName, name, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (VesselRecord v in vessels)
            if (v.Id != exceptId && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The name, or the name with " 2", " 3"... so no two ships share one. ExceptId's own name doesn't count.</summary>
    public string UniqueName(string name, int exceptId)
    {
        if (!NameTaken(name, exceptId)) return name;
        for (int n = 2; ; n++)
        {
            string suffix = " " + n;
            string candidate = (name.Length + suffix.Length > MaxNameLength ? name.Substring(0, MaxNameLength - suffix.Length).TrimEnd() : name) + suffix;
            if (!NameTaken(candidate, exceptId)) return candidate;
        }
    }

    /// <summary>
    /// Renames a ship (Me is the one the player flies). A blank name changes nothing. Returns the name now in use (made unique if another ship
    /// has it).
    /// </summary>
    public string Rename(int id, string wanted)
    {
        id = Resolve(id);
        string current = NameOf(id);
        if (string.IsNullOrWhiteSpace(wanted)) return current;
        VesselRecord r = Find(id);
        if (r == null)
        {
            if (id != Me) return current;
            legacyName = UniqueName(Clean(wanted, current), Me);
            Revision++;
            return legacyName;
        }
        string name = UniqueName(Clean(wanted, current), id);
        r.Name = name;
        Revision++;
        return name;
    }

    // ------------------------------------------------------------------ follow

    /// <summary>The target a ship follows (Me, or a ship's id), or -1 when it isn't following, is no ship, or is the piloted ship with its Autopilot off (its order is dormant).</summary>
    public int FollowTarget(int id)
    {
        VesselRecord v = Find(id);
        if (v == null || (v == piloted && !v.Autopilot)) return -1;
        return v.Order.Kind == OrderKind.Follow ? v.Order.FollowTargetId : -1;
    }

    /// <summary>
    /// Whether the vessel may be ordered to follow the target (Me or a ship): the target exists, isn't the vessel itself, and doesn't (through its
    /// own follow chain) follow the vessel. Following Me is a follow of the piloted ship, which ends a chain while its Autopilot is off. The
    /// piloted ship itself may be ordered to follow (it acts on it once its Autopilot is on). Why not goes in Why.
    /// </summary>
    public bool CanFollow(int vesselId, int targetId, out string why)
    {
        why = null;
        if (Find(vesselId) == null) { why = "No such vessel"; return false; }
        if (!Exists(targetId)) { why = "That vessel is gone"; return false; }
        int at = Resolve(targetId);
        if (at == vesselId) { why = "A vessel can't follow itself"; return false; }
        for (int steps = 0; steps <= vessels.Count + 1; steps++)
        {
            int next = Resolve(FollowTarget(at));
            if (next < 0) return true;
            if (next == vesselId) { why = $"{NameOf(targetId)} already follows {NameOf(vesselId)}"; return false; }
            at = next;
        }
        return true; // a loop that doesn't include this vessel: not its doing
    }

    /// <summary>Orders a follow (default distances unless given) if it is allowed.</summary>
    public bool SetFollow(int vesselId, int targetId, out string why, float min = VesselOrder.DefaultMin, float max = VesselOrder.DefaultMax)
    {
        if (!CanFollow(vesselId, targetId, out why)) return false;
        Find(vesselId).Order.SetFollow(targetId, min, max);
        return true;
    }

    /// <summary>Everything a vessel could follow, in menu order: Me first, then every ship (the one being flown first), leaving out itself and any that would make a loop.</summary>
    public List<int> FollowChoices(int vesselId)
    {
        var list = new List<int>();
        if (CanFollow(vesselId, Me, out _)) list.Add(Me);
        foreach (VesselRecord v in AllShips()) if (v.Id != vesselId && CanFollow(vesselId, v.Id, out _)) list.Add(v.Id);
        return list;
    }

    /// <summary>Every unload target but this vessel: Me first, then every ship (the one being flown first).</summary>
    public List<int> OtherVessels(int vesselId)
    {
        var list = new List<int> { Me };
        foreach (VesselRecord v in AllShips()) if (v.Id != vesselId) list.Add(v.Id);
        return list;
    }

    /// <summary>
    /// Why the piloted ship's Autopilot can't be switched on (null when it can): its order is a Follow that would now make a loop (a ship that follows it,
    /// directly or through others, is what it follows).
    /// </summary>
    public string AutopilotRefusal()
    {
        if (piloted == null) return "No ship";
        VesselOrder o = piloted.Order;
        if (o.Kind == OrderKind.Follow && !CanFollow(piloted.Id, o.FollowTargetId, out string why)) return why;
        return null;
    }

    /// <summary>True when the vessel follows (directly, or through a chain of follow orders, by Me or by name) the ship the player flies.</summary>
    public bool FollowsPlayer(int id)
    {
        int at = id;
        for (int steps = 0; steps <= vessels.Count + 1; steps++)
        {
            int next = Resolve(FollowTarget(at));
            if (next < 0) return false;
            if (next == PilotedId) return true;
            at = next;
        }
        return false; // a loop
    }

    /// <summary>True when the vessel's follow chain comes back to itself.</summary>
    public bool InLoop(int id)
    {
        int at = id;
        for (int steps = 0; steps <= vessels.Count + 1; steps++)
        {
            at = Resolve(FollowTarget(at));
            if (at < 0 || at == PilotedId) return false;
            if (at == id) return true;
        }
        return false;
    }

    /// <summary>
    /// Makes a loaded roster safe: a follow whose target is gone, is itself or sits in a loop becomes Maintain Position where the vessel is; an
    /// unload target that is gone becomes none. Returns how many orders it changed.
    /// </summary>
    public int Repair()
    {
        int changed = 0;
        foreach (VesselRecord v in vessels)
        {
            VesselOrder o = v.Order;
            if ((o.Kind == OrderKind.Follow || o.Kind == OrderKind.DockWith || o.Kind == OrderKind.FetchForGrinder) && (!Exists(o.FollowTargetId) || Resolve(o.FollowTargetId) == v.Id || InLoop(v.Id)))
            {
                o.SetMaintain(v.Position, v.Rotation);
                changed++;
            }
            UnloadTarget u = o.Unload;
            if (u.Kind == UnloadKind.Vessel && u.VesselId != Me && (u.VesselId == v.Id || !Exists(u.VesselId))) { o.SetUnload(UnloadTarget.None); changed++; }
            if (!o.HasHold && o.Kind != OrderKind.Follow) { o.SetMaintain(v.Position, v.Rotation); changed++; }
        }
        return changed;
    }
}
