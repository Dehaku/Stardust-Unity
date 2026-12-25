using System;
using System.Collections.Generic;

/// <summary>One step of a job chain: the work, how much of it, and what it pays.</summary>
[Serializable]
public sealed class JobStep
{
    /// <summary>JobKind.Delivery or JobKind.Craft.</summary>
    public JobKind Task;
    public Matter Wanted;
    public int Goal;
    /// <summary>Craft: the part (PartType.Slot).</summary>
    public int Part;
    public int Reward;
}

/// <summary>What a station's offers depend on besides its seed: the player's standing there, its theme, the blueprints owned and the target.</summary>
public sealed class OfferContext
{
    public int Level = 1;
    public StationTheme Theme;
    /// <summary>Null counts as a new game's (the Hull up to T3).</summary>
    public Blueprints Owned;
    /// <summary>The target blueprint when this station is the one it is to come from; null otherwise.</summary>
    public PartType? Target;
    /// <summary>
    /// The First Hour hasn't got to these yet: no chains, and no craft orders (nor chains, as each has a craft order in it). The other offers are the same as ever, and
    /// these are what they would have been once the flag goes.
    /// </summary>
    public bool NoChains, NoCraft;
}

/// <summary>
/// The jobs a Quest station offers at a standing (JobRules has the first level's numbers): Deliveries, Clearings and craft orders grow with it, some pay a
/// blueprint instead of credits, and from StandingRules.ChainLevel there is a chain of three linked jobs that ends in a choice of one blueprint out of
/// three. Seeded like JobRules' offers. Jobs give blueprints of T1 and T2 only, and one T3 at the end of a chain. Pure rules.
/// </summary>
public static class QuestOffers
{
    /// <summary>A craft order pays this many times the parts' price.</summary>
    public const float CraftMultiplier = 2f;
    public const int MaxCraftCount = 12;
    /// <summary>A blueprint a job pays is worth at least this share of the credits it stands for.</summary>
    public const float PrizeWorth = 0.6f;
    /// <summary>The chance a job pays a blueprint, and the chance when the target is one it could pay.</summary>
    public const float BlueprintChance = 0.25f, TargetBlueprintChance = 0.5f;
    /// <summary>A job that pays a blueprint is this much bigger.</summary>
    public const float BlueprintJobSize = 1.5f;
    /// <summary>The highest tiers a job and the end of a chain can pay.</summary>
    public const int MaxJobTier = 2, MaxChainTier = 3;
    /// <summary>The level a chain's choice has its T3 blueprint from.</summary>
    public const int ChainTier3Level = 3;
    public const int ChainSteps = 3, ChainChoices = 3;
    /// <summary>The share of a themed station's picks that keep to its theme.</summary>
    public const double ThemeShare = 0.7;

    // The dearest blueprint a job pays, by level, and the dearest at the end of a chain (its T3 has its own).
    static readonly int[] jobCap = { 600, 5000, 12000, 20000, 40000 };
    const int ChainT3Cap = 60000;
    static readonly float[] chainSize = { 1f, 1.5f, 3f };

    static int CapOf(int level) => jobCap[Math.Min(Math.Max(level, 1), jobCap.Length) - 1];

    static bool Owns(OfferContext c, PartKind kind, int tier) => c.Owned != null ? c.Owned.Has(kind, tier) : kind == PartKind.Hull && tier <= 3;
    static int Top(OfferContext c, PartKind kind) => c.Owned != null ? c.Owned.Top(kind) : kind == PartKind.Hull ? 3 : 0;

    /// <summary>The station's offer of a kind now, or null when it has none (a Body request is the station's own; chains start at ChainLevel).</summary>
    public static JobOffer Make(JobKind kind, long stationSeed, int completed, OfferContext context)
    {
        OfferContext c = context ?? new OfferContext();
        if ((kind == JobKind.Chain && (c.NoChains || c.NoCraft)) || (kind == JobKind.Craft && c.NoCraft)) return null;
        switch (kind)
        {
            case JobKind.Delivery:
            case JobKind.Clearing:
            case JobKind.Craft:
            {
                JobOffer Of(float bigger) => kind == JobKind.Craft ? Craft(stationSeed, completed, c, bigger) : Grown(kind, stationSeed, completed, c.Level, bigger);
                JobOffer offer = Of(1f);
                if (offer == null || offer.PaysPart) return offer;
                JobOffer big = Of(BlueprintJobSize);
                if (!(Prize(kind, stationSeed, completed, c, big.Reward) is PartType prize)) return offer;
                big.PaysBlueprint = true;
                big.Blueprint = prize;
                return big;
            }
            case JobKind.Chain: return Chain(stationSeed, completed, c);
            default: return null;
        }
    }

    /// <summary>JobRules' own offer, grown to a standing level.</summary>
    static JobOffer Grown(JobKind kind, long seed, int completed, int level, float bigger)
    {
        JobOffer o = JobRules.MakeOffer(kind, seed, completed);
        if (kind == JobKind.Clearing)
        {
            if (bigger > 1f) o.BodyCount++;
            o.Reward = Economy.Credits(JobRules.ClearingReward(o.BodyCount, completed) * StandingRules.ClearingPay(level));
            return o;
        }
        if (level <= 1 && bigger <= 1f) return o;
        o.GoalMass = JobRules.Tidy(o.GoalMass * (double)StandingRules.Size(level) * bigger);
        o.Reward = DeliveryReward(o.Wanted, o.GoalMass, level);
        return o;
    }

    static int DeliveryReward(Matter matter, int mass, int level) => Economy.Credits(Economy.BasePrice(matter) * StandingRules.DeliveryPay(level) * mass);

    static List<PartKind> Shuffle(ref Rng rng, Func<PartKind, bool> wanted)
    {
        long seed = (long)rng.NextULong();
        var order = new List<KeyValuePair<double, PartKind>>();
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind)))
            if (wanted(k)) order.Add(new KeyValuePair<double, PartKind>(SeedHash.Unit(SeedHash.Hash(seed, (long)k)), k));
        order.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Value.CompareTo(b.Value));
        var kinds = new List<PartKind>(order.Count);
        foreach (KeyValuePair<double, PartKind> o in order) kinds.Add(o.Value);
        return kinds;
    }

    // ------------------------------------------------------------------ craft orders

    /// <summary>
    /// "Build 3 Batteries": parts the player owns the blueprint of, at the highest tier and in the count that fit the level's budget. It pays 2x their price, and
    /// only parts the player's own Factories finish after accepting count (JobLog.NotePartMade).
    /// </summary>
    static JobOffer Craft(long seed, int completed, OfferContext c, float bigger)
    {
        double budget = StandingRules.CraftBudget(c.Level) * JobRules.Scale(completed) * bigger;
        if (!PickCraft(seed, completed, c, budget, out PartType part, out int count)) return null;
        return new JobOffer { Kind = JobKind.Craft, Part = part, Count = count, Reward = CraftReward(part, count) };
    }

    static int CraftReward(PartType part, int count) => Economy.Credits(PartShop.BuyPrice(part.Kind, part.Tier) * CraftMultiplier * count);

    static bool PickCraft(long seed, int completed, OfferContext c, double budget, out PartType part, out int count)
    {
        var rng = new Rng(SeedHash.Hash(seed, 15485863, completed));
        bool themed = rng.Chance(ThemeShare);
        List<PartKind> kinds = Shuffle(ref rng, k => Top(c, k) > 0 && PartRecipes.CanMake(k));
        for (int pass = themed ? 0 : 1; pass < 3; pass++) // the theme's parts, then any, then even ones too cheap to fill the budget
            foreach (PartKind k in kinds)
            {
                if (pass == 0 && !StationThemes.Has(c.Theme, k)) continue;
                for (int tier = Math.Min(Top(c, k), Math.Max(1, c.Level)); tier >= 1; tier--)
                {
                    double each = PartShop.BuyPrice(k, tier) * CraftMultiplier;
                    if (each <= 0.0 || each > budget * 1.5) continue;
                    if (pass < 2 && each * MaxCraftCount < budget * 0.5) break; // the lower tiers are cheaper still
                    part = new PartType(k, tier);
                    count = Math.Min(MaxCraftCount, Math.Max(1, (int)Math.Round(budget / each)));
                    return true;
                }
            }
        part = default;
        count = 0;
        return false;
    }

    // ------------------------------------------------------------------ blueprints as pay

    /// <summary>The highest tier of a part's blueprint the player lacks, up to MaxTier, priced within From and To (it unlocks the lower ones too).</summary>
    static bool BestTier(OfferContext c, PartKind kind, int maxTier, double from, double to, out int tier)
    {
        for (tier = Math.Min(maxTier, PartDef.Of(kind).MaxTier); tier > Top(c, kind); tier--)
        {
            int price = Blueprints.Price(kind, tier);
            if (price >= from && price <= to) return true;
        }
        return false;
    }

    /// <summary>The target counts as a prize when it is not owned and within the tier and price.</summary>
    static bool TargetFits(OfferContext c, int maxTier, int cap) =>
        c.Target is PartType t && !Owns(c, t.Kind, t.Tier) && t.Tier <= maxTier && BlueprintStock.Rolled(t.Kind) && Blueprints.Price(t.Kind, t.Tier) <= cap;

    static PartType? Prize(JobKind kind, long seed, int completed, OfferContext c, int worth)
    {
        var rng = new Rng(SeedHash.Hash(seed, 32452843, (long)kind, completed));
        int cap = CapOf(c.Level);
        bool target = TargetFits(c, MaxJobTier, cap) && Blueprints.Price(c.Target.Value.Kind, c.Target.Value.Tier) >= worth * PrizeWorth;
        if (!rng.Chance(target ? TargetBlueprintChance : BlueprintChance)) return null;
        if (target) return c.Target;
        List<PartType> picks = Prizes(ref rng, c, MaxJobTier, Math.Max(cap / 6, worth * PrizeWorth), cap, 1);
        return picks.Count > 0 ? picks[0] : (PartType?)null;
    }

    /// <summary>Up to Count different parts' blueprints between two prices, the theme's first (most of the time).</summary>
    static List<PartType> Prizes(ref Rng rng, OfferContext c, int maxTier, double from, double to, int count)
    {
        var picks = new List<PartType>();
        bool themed = rng.Chance(ThemeShare);
        List<PartKind> kinds = Shuffle(ref rng, BlueprintStock.Rolled);
        for (int pass = themed ? 0 : 1; pass < 2 && picks.Count < count; pass++)
            foreach (PartKind k in kinds)
            {
                if (picks.Count >= count) break;
                if (pass == 0 && !StationThemes.Has(c.Theme, k)) continue;
                if (BestTier(c, k, maxTier, from, to, out int tier) && !picks.Exists(p => p.Kind == k)) picks.Add(new PartType(k, tier));
            }
        return picks;
    }

    // ------------------------------------------------------------------ chains

    /// <summary>Three linked jobs, each bigger than the last (a Delivery, a craft order, a big Delivery), ending in a choice of one blueprint out of three.</summary>
    static JobOffer Chain(long seed, int completed, OfferContext c)
    {
        if (c.Level < StandingRules.ChainLevel) return null;
        long own = unchecked((long)SeedHash.Hash(seed, 49979687, completed)); // so its work isn't the ordinary offers' again
        var steps = new JobStep[ChainSteps];
        int total = 0;
        for (int i = 0; i < steps.Length; i++)
        {
            if (i == 1)
            {
                double budget = StandingRules.CraftBudget(c.Level) * (double)chainSize[i];
                if (!PickCraft(own, 0, c, budget, out PartType part, out int count)) return null;
                steps[i] = new JobStep { Task = JobKind.Craft, Part = part.Slot, Goal = count, Reward = CraftReward(part, count) };
            }
            else
            {
                JobOffer d = JobRules.MakeOffer(JobKind.Delivery, own, i);
                int goal = JobRules.Tidy(d.GoalMass * (double)StandingRules.Size(c.Level) * chainSize[i]);
                steps[i] = new JobStep { Task = JobKind.Delivery, Wanted = d.Wanted, Goal = goal, Reward = DeliveryReward(d.Wanted, goal, c.Level) };
            }
            total += steps[i].Reward;
        }

        var rng = new Rng(SeedHash.Hash(own, 7));
        var choices = new List<PartType>();
        bool third = c.Level >= ChainTier3Level;
        int cap = CapOf(c.Level);
        if (TargetFits(c, third ? MaxChainTier : MaxJobTier, third ? ChainT3Cap : cap)) choices.Add(c.Target.Value);
        if (third && !choices.Exists(p => p.Tier == 3)) // one T3, whatever tier of it the player has: it unlocks the lower ones too
        {
            List<PartKind> kinds = Shuffle(ref rng, k => BlueprintStock.Rolled(k) && PartDef.Of(k).MaxTier >= 3 && !Owns(c, k, 3) && Blueprints.Price(k, 3) <= ChainT3Cap);
            int themed = kinds.FindIndex(k => StationThemes.Has(c.Theme, k));
            if (kinds.Count > 0)
            {
                PartKind pick = kinds[Math.Max(0, themed)];
                choices.RemoveAll(p => p.Kind == pick); // the T3 unlocks a lower-tier target too
                choices.Add(new PartType(pick, 3));
            }
        }
        for (int pass = 0; pass < 2; pass++) // ones worth the work first, any after that
            foreach (PartType p in Prizes(ref rng, c, MaxJobTier, pass == 0 ? cap / 4 : 1, cap, ChainChoices + 1))
            {
                if (choices.Count >= ChainChoices) break;
                if (!choices.Exists(o => o.Kind == p.Kind)) choices.Add(p);
            }
        if (choices.Count == 0) return null; // the player owns all it could give
        return new JobOffer { Kind = JobKind.Chain, Steps = steps, Choices = choices.ToArray(), Reward = total };
    }
}
