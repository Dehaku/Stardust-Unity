using System;
using System.Collections.Generic;

/// <summary>A group of ships the player made (the Fleet menu's Groups tab): a name and its members, the first being the lead.</summary>
public sealed class FleetGroup
{
    public int Id;
    public string Name;
    /// <summary>Ship ids (never FleetRoster.Me), the lead first.</summary>
    public readonly List<int> Members = new List<int>();

    /// <summary>The ship the others follow (0 when the group is empty).</summary>
    public int LeadId => Members.Count > 0 ? Members[0] : 0;
}

/// <summary>A made group in ships.json (JsonUtility friendly).</summary>
[Serializable]
public sealed class FleetGroupData
{
    public int id;
    public string name;
    public List<int> members = new List<int>();
}

/// <summary>
/// The groups the player made. A ship is in one made group at most: adding it to one takes it out of any other. Ships that are gone drop
/// out (Prune), and a group left with nobody in it goes. Saved with the ships (ShipsSaveData.groups). Plain C#, tested in EditMode.
/// </summary>
public sealed class FleetGroups
{
    public const int MaxNameLength = FleetRoster.MaxNameLength;

    readonly List<FleetGroup> groups = new List<FleetGroup>();
    int nextId = 1;

    public IReadOnlyList<FleetGroup> All => groups;
    /// <summary>Goes up with every change (the menu rebuilds what it shows).</summary>
    public int Revision { get; private set; }

    public FleetGroup Find(int id)
    {
        foreach (FleetGroup g in groups) if (g.Id == id) return g;
        return null;
    }

    /// <summary>The made group a ship is in, or null.</summary>
    public FleetGroup Of(int shipId)
    {
        foreach (FleetGroup g in groups) if (g.Members.Contains(shipId)) return g;
        return null;
    }

    /// <summary>A new group named "Group N" (the first free N) unless a name is given, with these ships (each taken out of any other group).</summary>
    public FleetGroup Create(string name = null, IEnumerable<int> members = null)
    {
        var g = new FleetGroup { Id = nextId++ };
        g.Name = Clean(name) ?? FreeName();
        groups.Add(g);
        if (members != null) foreach (int id in members) Add(g, id);
        Revision++;
        return g;
    }

    /// <summary>Puts a ship in a group (last, or first as its lead), taking it out of any other. Groups left empty by that go.</summary>
    public void Add(FleetGroup g, int shipId, bool asLead = false)
    {
        if (g == null || shipId == FleetRoster.Me) return;
        for (int i = groups.Count - 1; i >= 0; i--)
            if (groups[i] != g && groups[i].Members.Remove(shipId) && groups[i].Members.Count == 0) groups.RemoveAt(i);
        g.Members.Remove(shipId);
        if (asLead) g.Members.Insert(0, shipId); else g.Members.Add(shipId);
        Revision++;
    }

    /// <summary>Takes a ship out of a group. The group stays even when empty (the menu shows it with nobody yet), until Prune.</summary>
    public void Remove(FleetGroup g, int shipId)
    {
        if (g != null && g.Members.Remove(shipId)) Revision++;
    }

    /// <summary>Makes a member the lead (first).</summary>
    public void MakeLead(FleetGroup g, int shipId)
    {
        if (g == null || !g.Members.Contains(shipId) || g.LeadId == shipId) return;
        g.Members.Remove(shipId);
        g.Members.Insert(0, shipId);
        Revision++;
    }

    /// <summary>Breaks the group up: its ships are in no group.</summary>
    public void Delete(FleetGroup g)
    {
        if (g != null && groups.Remove(g)) Revision++;
    }

    /// <summary>Renames a group; an empty name keeps the old one. Returns the name it has now.</summary>
    public string Rename(FleetGroup g, string wanted)
    {
        if (g == null) return null;
        string clean = Clean(wanted);
        if (clean != null && clean != g.Name) { g.Name = clean; Revision++; }
        return g.Name;
    }

    /// <summary>Drops ships that are gone (Exists false) and groups with nobody left. Returns how many ships were dropped.</summary>
    public int Prune(Func<int, bool> exists, bool dropEmpty = true)
    {
        int dropped = 0;
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            dropped += groups[i].Members.RemoveAll(id => !exists(id));
            if (dropEmpty && groups[i].Members.Count == 0) groups.RemoveAt(i);
        }
        if (dropped > 0) Revision++;
        return dropped;
    }

    public List<FleetGroupData> ToData()
    {
        var list = new List<FleetGroupData>();
        foreach (FleetGroup g in groups) list.Add(new FleetGroupData { id = g.Id, name = g.Name, members = new List<int>(g.Members) });
        return list;
    }

    /// <summary>The saved groups (a save from before groups has none). A ship saved in two groups stays in the first.</summary>
    public void Load(List<FleetGroupData> data)
    {
        groups.Clear();
        nextId = 1;
        if (data != null)
            foreach (FleetGroupData d in data)
            {
                if (d == null) continue;
                var g = new FleetGroup { Id = d.id > 0 ? d.id : nextId, Name = Clean(d.name) ?? "Group" };
                if (d.members != null)
                    foreach (int id in d.members)
                        if (id != FleetRoster.Me && Of(id) == null && !g.Members.Contains(id)) g.Members.Add(id);
                if (g.Members.Count == 0 || Find(g.Id) != null) continue;
                groups.Add(g);
                nextId = Math.Max(nextId, g.Id + 1);
            }
        Revision++;
    }

    string FreeName()
    {
        for (int n = 1; ; n++)
        {
            string name = "Group " + n;
            bool used = false;
            foreach (FleetGroup g in groups) if (g.Name == name) used = true;
            if (!used) return name;
        }
    }

    static string Clean(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        name = name.Trim();
        return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name;
    }
}
