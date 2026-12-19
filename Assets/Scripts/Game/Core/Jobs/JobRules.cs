using System;
using System.Globalization;

/// <summary>The kinds of job a Quest station gives (POIS.md "Quests"). Volatile packages come later (they need the bay explosion).</summary>
public enum JobKind { Delivery, Clearing, Body }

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
    /// <summary>What it pays when done, in credits.</summary>
    public int Reward;

    public string Title => Kind == JobKind.Delivery
        ? "Deliver " + GoalMass.ToString("N0", CultureInfo.InvariantCulture) + " Mass of " + MatterInfo.DisplayName(Wanted)
        : Kind == JobKind.Clearing ? "Clear the " + BodyCount + " nearest asteroids" : "Deliver a body";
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
    /// The offer of a kind a station makes, seeded from the station's seed and how many of that kind it has had done. Body delivery is
    /// not made here (the station's own request is that job); asking for it gives null.
    /// </summary>
    public static JobOffer MakeOffer(JobKind kind, long stationSeed, int completed)
    {
        if (kind == JobKind.Body) return null;
        var rng = new Rng(SeedHash.Hash(stationSeed, 7919, (long)kind, completed));
        float scale = Scale(completed);
        if (kind == JobKind.Clearing)
        {
            int count = rng.Range(MinClearCount, MaxClearCount + 1);
            return new JobOffer { Kind = kind, BodyCount = count, Reward = ClearingReward(count, completed) };
        }
        var pool = new System.Collections.Generic.List<Matter>();
        for (int i = 0; i < MatterInfo.Count; i++) if (CanAskFor((Matter)i)) pool.Add((Matter)i);
        Matter wanted = pool[rng.Range(0, pool.Count)];
        double price = Math.Max(0.1, Economy.BasePrice(wanted));
        int goal = Tidy(DefaultReward * scale / (DeliveryMultiplier * price));
        return new JobOffer { Kind = kind, Wanted = wanted, GoalMass = goal, Reward = DeliveryReward(wanted, goal) };
    }
}
