using System;
using System.Collections.Generic;

/// <summary>
/// The parts the player owns but hasn't built into the ship: a count per PartKind and tier (each tier is its own stock: a Thruster T1
/// can't be placed as a Thruster T2). Placing a part takes one of its tier, cancelling or removing one gives it back, buying adds one and
/// selling takes one. Plain C# so it is tested and saved with the rest of PlayerState. A count with no tier given is the tier 1 stock.
/// </summary>
public sealed class PartInventory : IPartSupply
{
    static readonly int KindCount = Enum.GetValues(typeof(PartKind)).Length;
    static readonly int TierCount = PartDef.TierCount;

    // [kind * TierCount + tier - 1]
    readonly int[] counts = new int[KindCount * TierCount];

    /// <summary>Raised whenever a count changes.</summary>
    public event Action Changed;

    static int Slot(PartKind kind, int tier) => (int)kind * TierCount + Math.Max(1, Math.Min(TierCount, tier)) - 1;

    public int Count(PartKind kind, int tier = 1) => counts[Slot(kind, tier)];

    /// <summary>Total number of parts held, of every tier.</summary>
    public int Total { get { int t = 0; for (int i = 0; i < counts.Length; i++) t += counts[i]; return t; } }

    public bool TryTake(PartKind kind, int count = 1, int tier = 1)
    {
        int slot = Slot(kind, tier);
        if (count < 0 || counts[slot] < count) return false;
        if (count == 0) return true;
        counts[slot] -= count;
        Changed?.Invoke();
        return true;
    }

    public void Give(PartKind kind, int count = 1, int tier = 1)
    {
        if (count <= 0) return;
        counts[Slot(kind, tier)] += count;
        Changed?.Invoke();
    }

    /// <summary>The tier 1 counts in PartKind order (a copy, for saving: the format from before tiers, which an old build still reads).</summary>
    public int[] ToArray()
    {
        var first = new int[KindCount];
        for (int k = 0; k < KindCount; k++) first[k] = counts[k * TierCount];
        return first;
    }

    /// <summary>The stock of tiers above the first, one entry per kind and tier held (for saving).</summary>
    public List<PartStockData> TierStock()
    {
        var list = new List<PartStockData>();
        for (int k = 0; k < KindCount; k++)
            for (int t = 2; t <= TierCount; t++)
                if (counts[k * TierCount + t - 1] > 0) list.Add(new PartStockData { kind = k, tier = t, count = counts[k * TierCount + t - 1] });
        return list;
    }

    /// <summary>Replaces the tier 1 counts from a saved array (extra entries are ignored, missing ones are 0, negatives are 0) and the other tiers' from a saved list (null: none, as in a save from before tiers).</summary>
    public void Load(int[] saved, List<PartStockData> tiers = null)
    {
        Array.Clear(counts, 0, counts.Length);
        for (int k = 0; k < KindCount; k++) counts[k * TierCount] = saved != null && k < saved.Length ? Math.Max(0, saved[k]) : 0;
        if (tiers != null)
            foreach (PartStockData e in tiers)
                if (e != null && e.kind >= 0 && e.kind < KindCount && e.tier >= 2 && e.tier <= TierCount) counts[e.kind * TierCount + e.tier - 1] += Math.Max(0, e.count);
        Changed?.Invoke();
    }
}

/// <summary>Saved stock of one kind of part at one tier above the first (JsonUtility reads and writes it).</summary>
[Serializable]
public sealed class PartStockData
{
    /// <summary>The PartKind's index.</summary>
    public int kind;
    public int tier;
    public int count;
}
