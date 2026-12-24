using System;
using System.Globalization;

/// <summary>
/// The kinds of job a Quest station gives (POIS.md "Quests"): Craft is parts built by the player's own Factories, Chain is three linked jobs. Saved as
/// numbers: new ones go at the end. Volatile packages come later (they need the bay explosion).
/// </summary>
public enum JobKind { Delivery, Clearing, Body, Craft, Chain }

/// <summary>A job a station offers right now: the same offer every time for the same station and the same count of jobs it has had done.</summary>
public sealed class JobOffer
{
    public JobKind Kind;
    /// <summary>Delivery: the matter wanted.</summary>
    public Matter Wanted;
    /// <summary>Delivery: the Mass wanted.</summary>
    public int GoalMass;
    /// <summary>Clearing: how many of the nearest asteroids to harvest.</summary>
    public int BodyCount;
    /// <summary>What it pays when done, in credits. A job that PaysPart is worth this much, but pays the part instead.</summary>
    public int Reward;
    /// <summary>It pays a Specialized producer (RewardPart, at tier 1) instead of credits.</summary>
    public bool PaysPart;
    /// <summary>The producer part it pays when PaysPart.</summary>
    public PartKind RewardPart;
    /// <summary>Craft: the part to build and how many.</summary>
    public PartType Part;
    public int Count;
    /// <summary>It pays this blueprint instead of credits (the credits after all when the player owns it by then).</summary>
    public bool PaysBlueprint;
    public PartType Blueprint;
    /// <summary>Chain: its jobs in order, and the blueprints one can be picked from at the end. Reward is what the steps pay together.</summary>
    public JobStep[] Steps;
    public PartType[] Choices;

    public string Title => Kind == JobKind.Chain ? Steps.Length + " linked jobs" : JobRules.TitleOf(Kind, Wanted, GoalMass, BodyCount, Part, Count);
}

/// <summary>
/// The numbers of the Delivery and Clearing jobs (POIS.md, ECONOMY.md "Quests"): a default job pays 100 credits, which is 50 Mass of a
/// 1 credit matter at 2x its price; Clearing pays 2x that for its default size. The offers a station makes are seeded, so the same station
/// with the same history always asks the same. Plain logic, no scene.
/// </summary>
public static class JobRules
{
    /// <summary>A default Delivery job pays this many credits.</summary>
    public const int DefaultReward = 100;
    /// <summary>A Delivery job pays this many times the matter's price per Mass.</summary>
    public const float DeliveryMultiplier = 2f;
    /// <summary>A Clearing job pays this many times a default Delivery job, for its default size.</summary>
    public const float ClearingMultiplier = 2f;
    /// <summary>The number of asteroids a default Clearing job asks for (it pays ClearingMultiplier x DefaultReward).</summary>
    public const int DefaultClearCount = 4;
    public const int MinClearCount = 3, MaxClearCount = 5;
    /// <summary>The most jobs the player can have accepted at once.</summary>
    public const int MaxActive = 5;
    /// <summary>Each job a station has had done (of a kind) makes its next offer this much bigger, up to MaxGrowth jobs.</summary>
    public const float GrowthPerJob = 0.25f;
    public const int MaxGrowth = 8;
    /// <summary>The chance a first job pays a Specialized producer instead of credits (placeholder: 1 in 25); bigger jobs (Scale) get more.</summary>
    public const float ProducerChance = 1f / 25f;
    /// <summary>The tier of the producer a job pays.</summary>
    public const int ProducerTier = 1;

    /// <summary>A job's plain title ("Deliver 50 Mass of Iron", "Build 3 × T1 Battery").</summary>
    public static string TitleOf(JobKind kind, Matter wanted, int mass, int bodies, PartType part, int count)
    {
        switch (kind)
        {
            case JobKind.Delivery: return "Deliver " + mass.ToString("N0", CultureInfo.InvariantCulture) + " Mass of " + MatterInfo.DisplayName(wanted);
            case JobKind.Clearing: return "Clear the " + bodies + " nearest asteroids";
            case JobKind.Craft: return "Build " + count + " × " + part.Name;
            default: return "Deliver a body";
        }
    }

    /// <summary>The chance the next offer pays a producer: ProducerChance times how much bigger than the default it is (Scale), so 1 in 25 at first and up to 3 in 25 later.</summary>
    public static float ProducerChanceFor(int completed) => ProducerChance * Scale(completed);

    /// <summary>What a Delivery pays for Mass of a matter: 2x its price per Mass (the full price, not the station's 0.8x buy rate).</summary>
    public static int DeliveryReward(Matter matter, float mass) => Economy.Credits(Economy.BasePrice(matter) * DeliveryMultiplier * mass);

    /// <summary>The size of the next offer compared with the default: 1 for a station with nothing done, growing with what it has had done.</summary>
    public static float Scale(int completed) => 1f + GrowthPerJob * Math.Min(Math.Max(0, completed), MaxGrowth);

    /// <summary>What a Clearing job of this many asteroids pays: 200 credits for the default size, in proportion to its size.</summary>
    public static int ClearingReward(int count, int completed = 0) =>
        Economy.Credits(DefaultReward * ClearingMultiplier * Scale(completed) * count / DefaultClearCount);

    /// <summary>A goal as a tidy number: whole Mass for small ones, steps of 5 and 10 above.</summary>
    public static int Tidy(double mass)
    {
        if (mass >= 100.0) return (int)(Math.Round(mass / 10.0) * 10.0);
        if (mass >= 20.0) return (int)(Math.Round(mass / 5.0) * 5.0);
        return Math.Max(1, (int)Math.Round(mass));
    }

    /// <summary>The matter a Delivery job can ask for: what the bodies hold (the ores).</summary>
    public static bool CanAskFor(Matter matter) => MatterInfo.IsOre(matter);

    /// <summary>
    /// The offer of a kind a station makes, seeded from the station's seed and how many of that kind it has had done. Only
    /// Delivery and Clearing are made here, at the first standing level (QuestOffers makes the rest); asking for another gives null.
    /// </summary>
    public static JobOffer MakeOffer(JobKind kind, long stationSeed, int completed)
    {
        if (kind != JobKind.Delivery && kind != JobKind.Clearing) return null;
        var rng = new Rng(SeedHash.Hash(stationSeed, 7919, (long)kind, completed));
        float scale = Scale(completed);
        if (kind == JobKind.Clearing)
        {
            int count = rng.Range(MinClearCount, MaxClearCount + 1);
            return WithProducer(new JobOffer { Kind = kind, BodyCount = count, Reward = ClearingReward(count, completed) }, stationSeed, completed);
        }
        var pool = new System.Collections.Generic.List<Matter>();
        for (int i = 0; i < MatterInfo.Count; i++) if (CanAskFor((Matter)i)) pool.Add((Matter)i);
        Matter wanted = pool[rng.Range(0, pool.Count)];
        double price = Math.Max(0.1, Economy.BasePrice(wanted));
        int goal = Tidy(DefaultReward * scale / (DeliveryMultiplier * price));
        return WithProducer(new JobOffer { Kind = kind, Wanted = wanted, GoalMass = goal, Reward = DeliveryReward(wanted, goal) }, stationSeed, completed);
    }

    /// <summary>
    /// Sometimes (ProducerChanceFor) makes the offer pay a Specialized producer instead of credits. Drawn from a stream of its own, so the
    /// rest of the offer is the same as ever. Nothing changes while there are no producers.
    /// </summary>
    static JobOffer WithProducer(JobOffer offer, long stationSeed, int completed)
    {
        if (SpecializedProducers.All.Length == 0) return offer;
        var rng = new Rng(SeedHash.Hash(stationSeed, 104729, (long)offer.Kind, completed));
        if (!rng.Chance(ProducerChanceFor(completed))) return offer;
        offer.PaysPart = true;
        offer.RewardPart = SpecializedProducers.All[rng.Range(0, SpecializedProducers.All.Length)];
        return offer;
    }
}
