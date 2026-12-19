using System;
using System.Collections.Generic;

/// <summary>
/// The derelicts' part of StationBook: which ones the player has seen (they show on the map), and what is left in the ones looted. A derelict that
/// is not here is untouched: its contents come from its seed (DerelictRules.LootFor). One looted bare stays looted (an empty list).
/// </summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, List<DerelictItem>> derelictLeft = new Dictionary<string, List<DerelictItem>>();
    readonly HashSet<string> derelictSeen = new HashSet<string>();

    /// <summary>Counts every change to what is known of derelicts, so a list built from it knows when it is out of date.</summary>
    public int DerelictVersion { get; private set; }

    /// <summary>Every derelict key the player has seen or scanned.</summary>
    public IEnumerable<string> SeenDerelicts => derelictSeen;

    /// <summary>Whether the derelict is on the map (seen close up, or revealed by a scan).</summary>
    public bool DerelictSeen(string key) => derelictSeen.Contains(key);

    /// <summary>Puts the derelict on the map for good. Returns true when it was new.</summary>
    public bool MarkDerelictSeen(string key)
    {
        bool added = derelictSeen.Add(key);
        if (added) DerelictVersion++;
        return added;
    }

    /// <summary>Whether the derelict has been emptied.</summary>
    public bool DerelictLooted(string key) => derelictLeft.TryGetValue(key, out List<DerelictItem> left) && left.Count == 0;

    /// <summary>What is in the derelict now: what is left after looting, else a fresh set from its seed. A copy: change it and give it back with SetDerelictContents.</summary>
    public List<DerelictItem> DerelictContents(string key, DerelictKind kind, ulong seed)
    {
        var copy = new List<DerelictItem>();
        List<DerelictItem> source = derelictLeft.TryGetValue(key, out List<DerelictItem> left) ? left : DerelictRules.LootFor(kind, seed);
        foreach (DerelictItem item in source) copy.Add(item.Copy());
        return copy;
    }

    /// <summary>Remembers what is left in a derelict (an empty list: it is looted).</summary>
    public void SetDerelictContents(string key, List<DerelictItem> left)
    {
        var copy = new List<DerelictItem>();
        foreach (DerelictItem item in left) if (!item.Empty) copy.Add(item.Copy());
        derelictLeft[key] = copy;
        DerelictVersion++;
    }

    partial void SaveDerelicts(StationBookData data)
    {
        data.derelictSeen = new string[derelictSeen.Count];
        derelictSeen.CopyTo(data.derelictSeen);
        data.derelicts = new DerelictSave[derelictLeft.Count];
        int i = 0;
        foreach (KeyValuePair<string, List<DerelictItem>> pair in derelictLeft)
        {
            var items = new DerelictItemSave[pair.Value.Count];
            for (int n = 0; n < items.Length; n++)
            {
                DerelictItem item = pair.Value[n];
                items[n] = new DerelictItemSave { slot = item.PartSlot, count = item.Count, matter = item.Matter.ToString(), amount = item.Amount };
            }
            data.derelicts[i++] = new DerelictSave { key = pair.Key, items = items };
        }
    }

    partial void LoadDerelicts(StationBookData data)
    {
        if (data.derelictSeen != null) foreach (string key in data.derelictSeen) if (!string.IsNullOrEmpty(key)) derelictSeen.Add(key);
        if (data.derelicts == null) return;
        foreach (DerelictSave s in data.derelicts)
        {
            if (s == null || string.IsNullOrEmpty(s.key)) continue;
            var items = new List<DerelictItem>();
            if (s.items != null)
                foreach (DerelictItemSave n in s.items)
                {
                    if (n == null) continue;
                    var item = new DerelictItem { PartSlot = n.slot, Count = n.count, Amount = n.amount };
                    if (n.slot < 0 && !Enum.TryParse(n.matter, out item.Matter)) continue;
                    if (!item.Empty) items.Add(item);
                }
            derelictLeft[s.key] = items;
        }
        DerelictVersion++;
    }

    partial void ClearDerelicts()
    {
        derelictLeft.Clear();
        derelictSeen.Clear();
        DerelictVersion++;
    }
}

/// <summary>One looted derelict's saved contents.</summary>
[Serializable]
public sealed class DerelictSave
{
    public string key;
    public DerelictItemSave[] items;
}

/// <summary>One stack in a looted derelict: a part (slot 0 or more) or a matter.</summary>
[Serializable]
public sealed class DerelictItemSave
{
    public int slot = -1;
    public int count;
    public string matter;
    public float amount;
}

public sealed partial class StationBookData
{
    /// <summary>Derelicts the player has looted, and what is left in each.</summary>
    public DerelictSave[] derelicts;
    /// <summary>Keys of the derelicts the player has seen or scanned.</summary>
    public string[] derelictSeen;
}
