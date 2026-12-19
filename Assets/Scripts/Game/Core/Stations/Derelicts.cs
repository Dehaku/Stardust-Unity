using System;
using System.Collections.Generic;
using System.Text;

/// <summary>The kinds of derelict ship (POIS.md), with how common each is.</summary>
public enum DerelictKind { Freighter, MiningBarge, SurveyShip }

/// <summary>One thing in a derelict's hold: a stack of parts, or some Mass of a matter. Plain data; a derelict's contents are a list of these.</summary>
public sealed class DerelictItem
{
    /// <summary>A part's PartType.Slot, or -1 for matter.</summary>
    public int PartSlot = -1;
    /// <summary>How many parts (when PartSlot is 0 or more).</summary>
    public int Count;
    public Matter Matter;
    /// <summary>The Mass of matter left (when PartSlot is -1).</summary>
    public float Amount;

    public bool IsPart => PartSlot >= 0;
    /// <summary>Nothing of it is left.</summary>
    public bool Empty => IsPart ? Count <= 0 : Amount < 0.5f;

    public static DerelictItem Parts(PartType type, int count) => new DerelictItem { PartSlot = type.Slot, Count = count };
    public static DerelictItem Of(Matter matter, float amount) => new DerelictItem { Matter = matter, Amount = amount };

    public DerelictItem Copy() => new DerelictItem { PartSlot = PartSlot, Count = Count, Matter = Matter, Amount = Amount };

    /// <summary>The part type of a part stack (null for matter).</summary>
    public PartType? Part => IsPart && PartType.TryFromSlot(PartSlot, out PartType t) ? t : (PartType?)null;

    /// <summary>What the item is called with its amount: "6 Hull" or "40 Steel".</summary>
    public string Describe()
    {
        if (IsPart) { PartType? p = Part; return Count + " " + (p.HasValue ? p.Value.Name : "part"); }
        return Whole(Amount) + " " + MatterInfo.DisplayName(Matter);
    }

    static string Whole(float v) => ((int)Math.Round(v)).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>What a derelict ship is and holds: its weights, its names and its loot, all worked out from its seed. Plain C#.</summary>
public static class DerelictRules
{
    /// <summary>Spawn weights (POIS.md): freighter 12, mining barge 6, survey ship 1.</summary>
    public const double FreighterWeight = 12, BargeWeight = 6, SurveyWeight = 1;

    /// <summary>The kind a roll in 0 to 1 gives, by the weights.</summary>
    public static DerelictKind KindFor(double roll)
    {
        double r = roll * (FreighterWeight + BargeWeight + SurveyWeight);
        if (r < FreighterWeight) return DerelictKind.Freighter;
        return r < FreighterWeight + BargeWeight ? DerelictKind.MiningBarge : DerelictKind.SurveyShip;
    }

    /// <summary>What a kind of derelict is called in the world.</summary>
    public static string KindName(DerelictKind kind) =>
        kind == DerelictKind.Freighter ? "Derelict freighter" : kind == DerelictKind.MiningBarge ? "Derelict mining barge" : "Derelict survey ship";

    static readonly string[] Starts = { "Va", "Ke", "Im", "Tor", "Sa", "Ni", "Bel", "Ro", "Qua", "Dre", "Ul", "Mar", "Ixa", "Fe", "Hol", "Zen" };
    static readonly string[] Ends = { "ro", "ssa", "rin", "dax", "lis", "na", "tus", "vek", "mar", "len", "ta", "dor" };

    /// <summary>A derelict's name: the kind and a made-up ship's name ("Derelict freighter Valis").</summary>
    public static string NameFor(DerelictKind kind, ulong seed)
    {
        var rng = new Rng(SeedHash.Combine(seed, 0x4E414D45));
        return KindName(kind) + " " + Starts[rng.Range(0, Starts.Length)] + Ends[rng.Range(0, Ends.Length)];
    }

    static readonly PartKind[] CommonParts = { PartKind.Hull, PartKind.Thruster, PartKind.Gyroscope, PartKind.Battery, PartKind.SolarGenerator, PartKind.Radiator, PartKind.CargoBay };
    static readonly Matter[] CommonMaterials = { Matter.Steel, Matter.TitaniumAlloy, Matter.Polymer, Matter.Glass, Matter.CopperWire, Matter.CarbonFiber, Matter.Iron, Matter.Aluminum };
    /// <summary>The mining tool parts a barge may hold.</summary>
    public static readonly PartKind[] MiningTools = { PartKind.Drill, PartKind.MassCannon, PartKind.ChargeLauncher, PartKind.LaserCutter };

    /// <summary>The contents of a fresh derelict of a kind, from its seed (always the same for the same seed).</summary>
    public static List<DerelictItem> LootFor(DerelictKind kind, ulong seed)
    {
        var rng = new Rng(SeedHash.Combine(seed, 0x4C4F4F54));
        var items = new List<DerelictItem>();
        switch (kind)
        {
            case DerelictKind.Freighter:
                foreach (PartKind part in Pick(CommonParts, 3 + rng.Range(0, 2), ref rng))
                    items.Add(DerelictItem.Parts(new PartType(part, 1), part == PartKind.Hull ? 4 + rng.Range(0, 6) : 1 + rng.Range(0, 3)));
                foreach (Matter m in Pick(CommonMaterials, 3, ref rng))
                    items.Add(DerelictItem.Of(m, (float)Math.Round(rng.Range(25.0, 110.0))));
                break;
            case DerelictKind.MiningBarge:
                foreach (PartKind tool in Pick(MiningTools, 1 + rng.Range(0, 2), ref rng))
                    items.Add(DerelictItem.Parts(new PartType(tool, 1), 1 + rng.Range(0, 2)));
                items.Add(DerelictItem.Of(Matter.KineticAmmo, (float)Math.Round(rng.Range(60.0, 240.0))));
                break;
            default:
                if (SpecializedProducers.All.Length > 0)
                    items.Add(DerelictItem.Parts(new PartType(SpecializedProducers.All[rng.Range(0, SpecializedProducers.All.Length)], 1), 1));
                else // no Specialized producer exists yet: rare material instead
                    items.Add(DerelictItem.Of(ExchangeRules.Rares[rng.Range(0, ExchangeRules.Rares.Length)], (float)Math.Round(rng.Range(25.0, 60.0))));
                break;
        }
        return items;
    }

    static List<T> Pick<T>(T[] pool, int count, ref Rng rng)
    {
        var left = new List<T>(pool);
        var picked = new List<T>();
        for (int i = 0; i < count && left.Count > 0; i++)
        {
            int at = rng.Range(0, left.Count);
            picked.Add(left[at]);
            left.RemoveAt(at);
        }
        return picked;
    }

    /// <summary>A stable hash of a text (FNV-1a), for seeding from a derelict's key.</summary>
    public static ulong HashOf(string text)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in text) { h ^= c; h *= 1099511628211UL; }
        return SeedHash.Mix(h);
    }
}

/// <summary>What looting took: the lines to tell the player and whether anything is still in the derelict.</summary>
public sealed class LootResult
{
    public readonly List<string> Taken = new List<string>();
    /// <summary>Items (stacks of parts, kinds of matter) that are still in the hold afterwards.</summary>
    public int LeftItems;
    public bool Any => Taken.Count > 0;

    /// <summary>"Took 6 Hull, 40 Steel" (or why nothing came).</summary>
    public string Line()
    {
        if (!Any) return LeftItems > 0 ? "No room in the hold: nothing could be taken" : "Nothing left to take";
        var sb = new StringBuilder("Took ");
        for (int i = 0; i < Taken.Count; i++) sb.Append(i > 0 ? ", " : "").Append(Taken[i]);
        if (LeftItems > 0) sb.Append(". No room for the rest: it stays aboard");
        return sb.ToString();
    }
}

/// <summary>Moves what is in a derelict into a ship's cargo, as much as fits. Plain C#, so the rules are tested.</summary>
public static class DerelictLoot
{
    /// <summary>Takes what fits from Items into the hold, removing what went (Items is changed in place). Parts go in one at a time, matter as much as there is room for.</summary>
    public static LootResult Take(List<DerelictItem> items, IMatterStore matter, IPartStore parts, Vec3 door)
    {
        var result = new LootResult();
        foreach (DerelictItem item in items)
        {
            if (item.IsPart)
            {
                PartType? type = item.Part;
                int moved = 0;
                if (type.HasValue && parts != null)
                    while (item.Count > 0 && parts.DepositPart(type.Value, 1, door)) { item.Count--; moved++; }
                if (moved > 0) result.Taken.Add(moved + " " + type.Value.Name);
            }
            else if (matter != null)
            {
                float got = matter.Deposit(item.Matter, item.Amount, door);
                if (got > 0f)
                {
                    item.Amount -= got;
                    result.Taken.Add(Math.Round(got) + " " + MatterInfo.DisplayName(item.Matter));
                }
            }
        }
        items.RemoveAll(i => i.Empty);
        result.LeftItems = items.Count;
        return result;
    }
}
