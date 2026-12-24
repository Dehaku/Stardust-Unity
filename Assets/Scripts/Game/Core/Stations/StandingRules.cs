using System;

/// <summary>
/// A Quest station's standing with the player: every finished job gives points (bigger jobs more), points make levels, and levels open the station's
/// locked blueprints, bigger and better-paid jobs, job chains and a small discount. One job never skips a level. Pure numbers; QuestRecord holds a
/// station's points.
/// </summary>
public static class StandingRules
{
    public const int MaxLevel = 5;
    /// <summary>The points each level starts at (level 1 first).</summary>
    public static readonly int[] LevelPoints = { 0, 3, 9, 20, 40 };
    static readonly string[] names = { "Newcomer", "Known", "Trusted", "Partner", "Ally" };
    /// <summary>The level that opens each locked blueprint slot.</summary>
    public static readonly int[] SlotLevels = { 2, 3, 5 };
    /// <summary>The level a station starts offering job chains at.</summary>
    public const int ChainLevel = 2;
    /// <summary>Off every blueprint, for each level above the first.</summary>
    public const float DiscountPerLevel = 0.03f;

    /// <summary>What a job must be worth, in credits, to give 2, 3 and 4 points (any job gives 1).</summary>
    static readonly int[] worthSteps = { 400, 2000, 8000 };

    // By level: how big a job is against the first ones, what a Delivery pays per credit of matter, a Clearing against the first ones, a body against its value.
    static readonly float[] size = { 1f, 2f, 4f, 6f, 8f };
    static readonly float[] deliveryPay = { 2f, 3f, 4f, 5f, 6f };
    static readonly float[] clearingPay = { 1f, 2f, 4f, 8f, 12f };
    static readonly float[] bodyPay = { 2f, 2.25f, 2.5f, 2.75f, 3f };
    static readonly int[] craftBudget = { 200, 1000, 4000, 8000, 12000 };

    static int Index(int level) => Math.Min(Math.Max(level, 1), MaxLevel) - 1;

    public static string NameOf(int level) => names[Index(level)];
    public static float Size(int level) => size[Index(level)];
    public static float DeliveryPay(int level) => deliveryPay[Index(level)];
    public static float ClearingPay(int level) => clearingPay[Index(level)];
    public static float BodyPay(int level) => bodyPay[Index(level)];
    /// <summary>About what a craft order pays (it pays 2x the price of the parts, so this sets how many and what tier).</summary>
    public static int CraftBudget(int level) => craftBudget[Index(level)];
    public static float Discount(int level) => DiscountPerLevel * Index(level);

    /// <summary>The level some points make (1 to MaxLevel).</summary>
    public static int LevelOf(int points)
    {
        int level = 1;
        while (level < MaxLevel && points >= LevelPoints[level]) level++;
        return level;
    }

    /// <summary>Points still to earn to reach a level (0 when it is reached).</summary>
    public static int PointsTo(int points, int level) => Math.Max(0, LevelPoints[Index(level)] - points);

    /// <summary>How far the points are from the start of their level to the next one, 0 to 1 (1 at the top level).</summary>
    public static float LevelFraction(int points)
    {
        int level = LevelOf(points);
        if (level >= MaxLevel) return 1f;
        int from = LevelPoints[level - 1], to = LevelPoints[level];
        return Math.Min(1f, (points - from) / (float)(to - from));
    }

    /// <summary>How far the points are toward a level, 0 to 1, counted from nothing.</summary>
    public static float FractionTo(int points, int level)
    {
        int need = LevelPoints[Index(level)];
        return need <= 0 ? 1f : Math.Min(1f, Math.Max(0, points) / (float)need);
    }

    /// <summary>The points a finished job gives, by what it was worth in credits.</summary>
    public static int PointsFor(int worth)
    {
        int points = 1;
        foreach (int step in worthSteps) if (worth >= step) points++;
        return points;
    }

    /// <summary>The points after a job: never past the end of the next level, so a level can't be skipped.</summary>
    public static int Add(int points, int gained)
    {
        points = Math.Max(0, points);
        if (gained <= 0) return points;
        int level = LevelOf(points);
        int sum = points + gained;
        return level + 2 <= MaxLevel ? Math.Min(sum, LevelPoints[level + 1] - 1) : sum;
    }

    /// <summary>How many of the locked slots a level opens.</summary>
    public static int SlotsOpen(int level)
    {
        int n = 0;
        while (n < SlotLevels.Length && level >= SlotLevels[n]) n++;
        return n;
    }

    /// <summary>The level that opens a locked slot (1 for an open line, Lock -1).</summary>
    public static int LevelForSlot(int slot) => slot < 0 ? 1 : SlotLevels[Math.Min(slot, SlotLevels.Length - 1)];
}
