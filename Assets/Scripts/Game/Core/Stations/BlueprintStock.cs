using System;
using System.Collections.Generic;

/// <summary>
/// What blueprints a Quest station sells (Quest stations are the only sellers): rolled from its id like a Trade station's stock, so it is the same every
/// time. Every station has the first ones a new player needs; then 3 to 6 others, each a tier it doesn't sell already; then 3 locked slots of tier 3, 4
/// and 5, revealed by the Mass handed in there (TradeRules.UnlockMass). A blueprint is never used up, so nothing restocks. Pure rules; StationTrade
/// holds one station's state.
/// </summary>
public static class BlueprintStock
{
    /// <summary>The parts whose tier 1 blueprint every Quest station sells (the home station sells their tier 2 as well).</summary>
    public static readonly PartKind[] Basics = { PartKind.Fabricator, PartKind.Assembler, PartKind.Thruster, PartKind.Battery, PartKind.StorageBay };

    /// <summary>The share of Quest stations (not the home station) that sell the Warp Drive's tier 1 blueprint.</summary>
    public const double WarpDriveStationChance = 0.25;
    /// <summary>The highest tier an open line comes in.</summary>
    public const int MaxOpenTier = 4;
    /// <summary>The tier of the first locked slot; each one after it is a tier higher.</summary>
    public const int FirstLockedTier = 3;
    /// <summary>The chance of each tier above a line's lowest.</summary>
    const double HigherTierChance = 0.45;

    /// <summary>
    /// Whether a blueprint of this part is ever sold by the ordinary rolls: it can be made, and isn't a cockpit, a found part, an unlock of the Celestial
    /// Engine or the Warp Drive (which has its own roll).
    /// </summary>
    public static bool Rolled(PartKind kind)
    {
        PartDef def = PartDef.Of(kind);
        return PartRecipes.CanMake(kind) && kind != PartKind.Cockpit && kind != PartKind.WarpDrive && !def.Findable && !def.EngineUnlock;
    }

    /// <summary>The whole stock of a station: open lines first, then its 3 locked slots (Lock 0 to 2). The same every time for an id.</summary>
    public static List<StockOffer> Generate(long generatedId, string key)
    {
        var offers = new List<StockOffer>();
        long seed = TradeRules.Seed(generatedId, key) ^ 0x6B1D3E5A90C427FL;
        bool home = generatedId == 0;
        void Line(PartKind kind, int tier, int lockSlot = -1) =>
            offers.Add(new StockOffer { Key = TradeRules.BlueprintKey(kind, tier), Kind = StockKind.Blueprint, Part = kind, Tier = tier, Max = 1, Lock = lockSlot });

        var rng = new TradeRng(seed);
        int basicTiers = home ? 2 : 1;
        foreach (PartKind k in Basics) for (int tier = 1; tier <= basicTiers; tier++) Line(k, tier);

        int more = home ? 2 : rng.Range(3, 6);
        foreach (PartKind kind in Shuffled(seed, 1))
        {
            if (more == 0) break;
            int tier = kind == PartKind.Hull ? 4 : Array.IndexOf(Basics, kind) >= 0 ? basicTiers + 1 : 1; // the first tier that is news: a new game owns the Hull up to T3
            int top = Math.Min(MaxOpenTier, PartDef.Of(kind).MaxTier);
            if (tier > top) continue;
            var tiers = new TradeRng(SeedOf(seed, 2, kind));
            while (tier < top && tiers.Next01() < HigherTierChance) tier++;
            Line(kind, tier);
            more--;
        }
        if (!home && new TradeRng(seed ^ 0x3A9F5C17D2B84E61L).Next01() < WarpDriveStationChance) Line(PartKind.WarpDrive, 1);

        // The locked slots: each a different part, at a tier above anything the open lines have of it.
        int slot = 0;
        foreach (PartKind kind in Shuffled(seed, 3))
        {
            if (slot == TradeRules.LockedSlots) break;
            int tier = FirstLockedTier + slot;
            if (tier > PartDef.Of(kind).MaxTier || (kind == PartKind.Hull && tier <= 3) || offers.Exists(o => o.Part == kind && o.Tier >= tier)) continue;
            Line(kind, tier, slot++);
        }
        return offers;
    }

    static long SeedOf(long seed, int stream, PartKind kind) => unchecked(seed * 31 + stream * 1000003L + (int)kind * 7919L);

    /// <summary>
    /// The parts that can be rolled, in this station's own order: each part draws its place by itself, so a part added to the game later slips into the
    /// order without moving the others.
    /// </summary>
    static List<PartKind> Shuffled(long seed, int stream)
    {
        var order = new List<KeyValuePair<double, PartKind>>();
        foreach (PartKind k in Enum.GetValues(typeof(PartKind)))
            if (Rolled(k)) order.Add(new KeyValuePair<double, PartKind>(new TradeRng(SeedOf(seed, stream, k)).Next01(), k));
        order.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Value.CompareTo(b.Value));
        var kinds = new List<PartKind>(order.Count);
        foreach (KeyValuePair<double, PartKind> o in order) kinds.Add(o.Value);
        return kinds;
    }
}
