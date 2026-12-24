using System;
using System.Collections.Generic;

/// <summary>What a station's stock line is: a finished part, a part blueprint (Quest stations only), or Propellant, an element or a rare material.</summary>
public enum StockKind { Part, Blueprint, Matter }

/// <summary>
/// One line of what a Trade or Quest station sells: a part or blueprint of a tier, or a kind of matter, with the most it holds. A line with a Lock
/// is one of the station's 3 locked slots: it is for sale only once the player has traded enough Mass with the station (TradeRules.UnlockMass).
/// </summary>
public sealed class StockOffer
{
    /// <summary>Unique among the station's lines (see TradeRules.PartKey, BlueprintKey, MatterKey).</summary>
    public string Key;
    public StockKind Kind;
    public PartKind Part;
    public int Tier = 1;
    public Matter Matter;
    /// <summary>The most the station holds of it: a count of parts, Mass of matter. A blueprint has 1 (it is never used up).</summary>
    public int Max;
    /// <summary>-1 for an open line, else the locked slot (0 to 2) that reveals it.</summary>
    public int Lock = -1;
    /// <summary>A rare find: a high tier that nearer stations don't sell.</summary>
    public bool Rare;
}

/// <summary>A small deterministic random source (SplitMix64), so a station's stock is the same on every machine for its id.</summary>
public sealed class TradeRng
{
    ulong state;
    public TradeRng(long seed) { state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL + 0x1234567UL); }

    ulong NextU()
    {
        unchecked
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A number from 0 up to but not including 1.</summary>
    public double Next01() => (NextU() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>A whole number from 0 up to but not including n (0 when n is 1 or less).</summary>
    public int Next(int n) => n <= 1 ? 0 : (int)(Next01() * n);

    /// <summary>A whole number from Min to Max, both included.</summary>
    public int Range(int min, int max) => min + Next(max - min + 1);
}

/// <summary>
/// The Trade station's economy (POIS.md "Station stock"): how many credits it can pay out and how fast that recovers, what it stocks (chosen
/// from its id) and how fast stock comes back, and the Mass to trade to reveal each of its 3 locked slots. Every number here is a placeholder.
/// Pure rules; StationTrade holds one station's state.
/// </summary>
public static class TradeRules
{
    /// <summary>The home station's credit pool when full.</summary>
    public const int HomeCreditMax = 20000;
    /// <summary>A generated station's pool is rolled from its id between these two.</summary>
    public const int MinCreditMax = 10000;
    public const int MaxCreditMax = 40000;
    /// <summary>Real seconds for an empty pool to fill: the pool gains Max / this every second.</summary>
    public const double CreditRefillSeconds = 3600.0;
    /// <summary>Purchases can lift the pool above its maximum, up to this many times it. It doesn't refill while over.</summary>
    public const double CreditOverfill = 2.0;
    /// <summary>Real seconds for an emptied stock line to fill back to its maximum.</summary>
    public const double RestockSeconds = 1800.0;
    /// <summary>The most Mass of a kind of matter the station keeps from what the player sells it (or the line's own maximum, if larger).</summary>
    public const float SoldMatterCap = 2000f;
    /// <summary>Mass traded (bought plus sold) with a station to reveal its locked slots, in order.</summary>
    public static readonly float[] UnlockMass = { 5000f, 25000f, 100000f };
    /// <summary>Slots of better stock a station keeps locked.</summary>
    public const int LockedSlots = 3;
    /// <summary>The cheapest an automatic sale (a drone or a harvester) is worth making while the pool is nearly empty, in credits.</summary>
    public const int MinFleetSale = 50;

    /// <summary>What a station is called for the stock rolls: its layout id, or a hash of its key for a home station (id 0).</summary>
    public static long Seed(long generatedId, string key)
    {
        if (generatedId != 0) return generatedId;
        unchecked
        {
            long h = 1469598103934665603L;
            if (key != null) foreach (char c in key) h = (h ^ c) * 1099511628211L;
            return h;
        }
    }

    /// <summary>The credits a station can hold: the home station's 20,000, a generated one's 10,000 to 40,000 from its id (in steps of 500).</summary>
    public static int CreditMax(long generatedId, string key)
    {
        if (generatedId == 0) return HomeCreditMax;
        var rng = new TradeRng(Seed(generatedId, key) ^ 0x51ED270B);
        int steps = (MaxCreditMax - MinCreditMax) / 500;
        return MinCreditMax + rng.Range(0, steps) * 500;
    }

    public static string PartKey(PartKind kind, int tier) => "p" + (int)kind + ":" + tier;
    public static string BlueprintKey(PartKind kind, int tier) => "b" + (int)kind + ":" + tier;
    public static string MatterKey(Matter matter) => "m" + (int)matter;

    /// <summary>The rare materials a locked slot may hold.</summary>
    public static readonly Matter[] RareMatter = { Matter.Moovium, Matter.Gravitite, Matter.Helium3, Matter.Cryonite };

    /// <summary>Whether a station can stock the matter at all: Propellant and the elements it already sells (MatterShop.IsForSale) and the rare materials.</summary>
    public static bool Stockable(Matter matter) => MatterInfo.Tradeable(matter) && (MatterShop.IsForSale(matter) || MatterInfo.IsRare(matter));

    /// <summary>Whether this tier of a part is something a station may offer in an open line (a Cockpit is the ship itself and isn't sold in bulk; found or won parts, PartDef.Findable, are never sold).</summary>
    static bool Sellable(PartKind kind) => kind != PartKind.Cockpit && (int)kind < RolledKindCount && !PartDef.Of(kind).Findable;

    /// <summary>
    /// What a roll of this kind puts on sale. The Moovium omni-thruster became an unlock of the Celestial Engine, so a station that rolled it
    /// sells the Photon omni-thruster in its place, and no other line of any station changes.
    /// </summary>
    static PartKind SoldAs(PartKind kind) => kind == PartKind.MooviumOmniThruster ? PartKind.PhotonOmniThruster : kind;

    /// <summary>The share of trade stations (not the home station) that sell the Tractor beam.</summary>
    public const double TractorStationChance = 0.25;
    /// <summary>The share of trade stations (not the home station) that sell the Warp Drive.</summary>
    public const double WarpDriveStationChance = 0.25;

    /// <summary>The share of trade stations (not the home station) that sell each of the Fusion and Fission converters.</summary>
    public const double ConverterStationChance = 0.25;

    /// <summary>The share of trade stations (the home one always does) that sell the Shield generator, and of the others that sell Voidglass or Neutronium.</summary>
    public const double ShieldStationChance = 0.5, RareLineChance = 0.25;
    /// <summary>What was added to the stock last, in its own stream (tests that check the older lines leave it out).</summary>
    public static bool IsSunLine(StockOffer o) => o.Kind == StockKind.Part ? o.Part == PartKind.ShieldGenerator : o.Kind == StockKind.Matter && (o.Matter == Matter.Voidglass || o.Matter == Matter.Neutronium);

    /// <summary>
    /// The part kinds that existed before the Warp Drive. The random rolls pick among them only, so adding the Warp Drive (rolled apart, in
    /// its own stream) and the kinds after it leaves every existing station's stock as it was.
    /// </summary>
    static readonly int RolledKindCount = (int)PartKind.WarpDrive;

    /// <summary>The parts a home station always has for a new player, and how many of each at tier 1.</summary>
    static readonly (PartKind kind, int count)[] HomeParts =
    {
        (PartKind.Hull, 10), (PartKind.Thruster, 4), (PartKind.Gyroscope, 4), (PartKind.StorageBay, 4), (PartKind.Battery, 4),
        (PartKind.SolarGenerator, 4), (PartKind.Grinder, 2), (PartKind.Fabricator, 4), (PartKind.Assembler, 4), (PartKind.Refinery, 2),
        (PartKind.Electrolysis, 2), (PartKind.TowingTether, 2), (PartKind.Radiator, 2), (PartKind.Factory, 2), // the First Hour asks for a part made in one
    };

    /// <summary>
    /// The whole stock of a Trade station: open lines first, then its 3 locked slots (each with Lock 0 to 2). The same every time for an id. Trade
    /// stations sold blueprints until 2026-12-23 (Quest stations do now, BlueprintStock): those rolls are still made, and thrown away, so every
    /// other line of every station stays as it was.
    /// </summary>
    public static List<StockOffer> Generate(long generatedId, string key)
    {
        var offers = new List<StockOffer>();
        var oldBlueprints = new HashSet<string>();
        var seen = new HashSet<string>();
        var rng = new TradeRng(Seed(generatedId, key));
        bool home = generatedId == 0;

        bool Add(StockOffer o)
        {
            if (!seen.Add(o.Key)) return false;
            offers.Add(o);
            return true;
        }
        void Part(PartKind rolled, int tier, int max, int lockSlot = -1)
        {
            PartKind kind = SoldAs(rolled);
            Add(new StockOffer { Key = PartKey(kind, tier), Kind = StockKind.Part, Part = kind, Tier = tier, Max = Math.Max(1, max), Lock = lockSlot });
        }
        void OldBlueprint(PartKind rolled, int tier) => oldBlueprints.Add(BlueprintKey(SoldAs(rolled), tier));
        void MatterLine(Matter matter, int max, int lockSlot = -1) =>
            Add(new StockOffer { Key = MatterKey(matter), Kind = StockKind.Matter, Matter = matter, Max = Math.Max(1, max), Lock = lockSlot });

        // Matter: every station has Propellant; the home station has every basic element; the rest roll for them.
        MatterLine(Matter.Propellant, home ? 5000 : rng.Range(1000, 3000));
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            if (MatterInfo.Group(m) != MatterGroup.Element || !MatterShop.IsForSale(m)) continue;
            float price = Economy.BasePrice(m);
            if (home) { if (price <= 3f) MatterLine(m, price <= 1f ? 1500 : 600); continue; }
            double chance = price <= 1f ? 0.5 : price <= 3f ? 0.35 : 0.12;
            if (rng.Next01() < chance) MatterLine(m, price <= 1f ? rng.Range(400, 1200) : price <= 3f ? rng.Range(150, 500) : rng.Range(40, 150));
        }

        // Parts: the home station always has the first ones a new player needs; every station rolls a set of more, higher tiers less often.
        if (home)
            foreach ((PartKind kind, int count) in HomeParts)
            {
                Part(kind, 1, count);
                if (kind == PartKind.Hull) { Part(kind, 2, 6); Part(kind, 3, 3); }
            }
        var kinds = new List<PartKind>();
        foreach (PartKind k in Enum.GetValues(typeof(PartKind))) if (Sellable(k)) kinds.Add(k);
        int partKinds = rng.Range(6, 12);
        for (int n = 0; n < partKinds && kinds.Count > 0; n++)
        {
            PartKind kind = kinds[rng.Next(kinds.Count)];
            kinds.Remove(kind);
            int top = PartDef.Of(kind).MaxTier;
            Part(kind, 1, 1 + rng.Next(6));
            for (int tier = 2; tier <= Math.Min(top, 6); tier++)
            {
                if (rng.Next01() >= Math.Pow(0.4, tier - 1)) break; // each higher tier is rarer than the one below
                Part(kind, tier, 1 + rng.Next(Math.Max(1, 6 - 2 * (tier - 1))));
            }
        }

        // The old blueprint lines: rolled for the random stream's sake only.
        var makeable = new List<PartKind>();
        foreach (PartKind k in Enum.GetValues(typeof(PartKind))) if (Sellable(k) && PartRecipes.CanMake(k)) makeable.Add(k);
        if (home)
            foreach (PartKind k in new[] { PartKind.Fabricator, PartKind.Assembler, PartKind.Thruster, PartKind.Battery, PartKind.StorageBay })
                if (PartRecipes.CanMake(k)) { OldBlueprint(k, 1); OldBlueprint(k, 2); }
        int blueprints = rng.Range(2, 5);
        for (int n = 0; n < blueprints && makeable.Count > 0; n++)
        {
            PartKind kind = makeable[rng.Next(makeable.Count)];
            makeable.Remove(kind);
            int tier = 1;
            while (tier < PartDef.Of(kind).MaxTier && tier < 4 && rng.Next01() < 0.45) tier++;
            OldBlueprint(kind, tier);
        }

        // The 3 locked slots: a part of tier 3 or more, a part of a higher tier, a rare material. Each is a line the open stock doesn't already have.
        // The first was a blueprint of that part and tier; it is placed after the second is rolled, so that one stays what it was.
        PartKind first = PartKind.Hull;
        int firstTier = 3, firstAt = offers.Count;
        var better = new List<PartKind>();
        foreach (PartKind k in Enum.GetValues(typeof(PartKind))) if (Sellable(k) && PartRecipes.CanMake(k) && PartDef.Of(k).MaxTier >= 3) better.Add(k);
        for (int tries = 0; tries < 40 && better.Count > 0; tries++)
        {
            PartKind kind = better[rng.Next(better.Count)];
            int tier = Math.Min(PartDef.Of(kind).MaxTier, 3 + rng.Next(3));
            if (!oldBlueprints.Contains(BlueprintKey(SoldAs(kind), tier))) { first = kind; firstTier = tier; break; }
        }
        for (int tries = 0; tries < 40; tries++)
        {
            PartKind kind = (PartKind)rng.Next(RolledKindCount);
            if (!Sellable(kind)) continue;
            int tier = Math.Min(PartDef.Of(kind).MaxTier, rng.Range(4, 7));
            if (tier < 2 || seen.Contains(PartKey(SoldAs(kind), tier))) continue;
            Part(kind, tier, 1, 1);
            break;
        }
        int firstTop = PartDef.Of(SoldAs(first)).MaxTier;
        while (firstTier < firstTop && seen.Contains(PartKey(SoldAs(first), firstTier))) firstTier++; // sold openly already: the next tier up
        int before = offers.Count;
        Part(first, firstTier, 1, 0);
        if (offers.Count > before) { StockOffer slot = offers[before]; offers.RemoveAt(before); offers.Insert(firstAt, slot); }
        for (int tries = 0; tries < 40; tries++)
        {
            Matter m = RareMatter[rng.Next(RareMatter.Length)];
            if (seen.Contains(MatterKey(m))) continue;
            MatterLine(m, rng.Range(50, 200), 2);
            break;
        }

        // The Warp Drive: about 1 trade station in 4 sells tiers 1 to 3. Its own random stream (seeded from the station's), after everything
        // else, so no other line of any station changes.
        if (!home)
        {
            var warpRng = new TradeRng(Seed(generatedId, key) ^ 0x3A9F5C17D2B84E61L);
            if (warpRng.Next01() < WarpDriveStationChance)
            {
                Part(PartKind.WarpDrive, 1, warpRng.Range(1, 3));
                Part(PartKind.WarpDrive, 2, warpRng.Range(1, 2));
                Part(PartKind.WarpDrive, 3, 1);
            }
        }

        // The converters: each at about 1 trade station in 4, tiers 1 to 3, in its own stream after everything else for the same reason.
        if (!home)
            foreach (PartKind converter in new[] { PartKind.FusionConverter, PartKind.FissionConverter })
            {
                var converterRng = new TradeRng(Seed(generatedId, key) ^ (0x5C6E91B7A3D8204FL + (int)converter * 7919L));
                if (converterRng.Next01() >= ConverterStationChance) continue;
                Part(converter, 1, converterRng.Range(1, 3));
                Part(converter, 2, converterRng.Range(1, 2));
                Part(converter, 3, 1);
            }

        // The Tractor beam: the same again, last.
        if (!home)
        {
            var beamRng = new TradeRng(Seed(generatedId, key) ^ 0x2D47C9E1586AB30BL);
            if (beamRng.Next01() < TractorStationChance)
            {
                Part(PartKind.TractorProjector, 1, beamRng.Range(1, 3));
                Part(PartKind.TractorProjector, 2, beamRng.Range(1, 2));
                Part(PartKind.TractorProjector, 3, 1);
            }
        }

        // What the dying sun calls for, last of all in its own stream: the home station always has a Shield generator, half the others do, and some
        // sell the Voidglass to make one or a little Neutronium.
        {
            var sunRng = new TradeRng(Seed(generatedId, key) ^ 0x534F4C4152464C52L);
            if (home || sunRng.Next01() < ShieldStationChance)
            {
                Part(PartKind.ShieldGenerator, 1, sunRng.Range(2, 4));
                Part(PartKind.ShieldGenerator, 2, sunRng.Range(1, 2));
                Part(PartKind.ShieldGenerator, 3, 1);
            }
            if (!home && sunRng.Next01() < RareLineChance) MatterLine(Matter.Voidglass, sunRng.Range(200, 1000));
            if (!home && sunRng.Next01() < RareLineChance) MatterLine(Matter.Neutronium, sunRng.Range(50, 200));
        }
        return offers;
    }

    /// <summary>How long, as short text: "less than a minute", "18 min", "1 h 5 min".</summary>
    public static string Duration(double seconds)
    {
        if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "a long time";
        int minutes = (int)Math.Ceiling(seconds / 60.0);
        if (minutes <= 0) return "less than a minute";
        if (minutes < 60) return minutes + " min";
        int h = minutes / 60, m = minutes % 60;
        return m == 0 ? h + " h" : h + " h " + m + " min";
    }
}
