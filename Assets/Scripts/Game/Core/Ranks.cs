using System;

/// <summary>Where a Mass falls on the rank ladder.</summary>
public struct RankStatus
{
    public int Index;
    public string Title;
    /// <summary>The next rank's title, or null at the top.</summary>
    public string NextTitle;
    /// <summary>Progress to the next rank on a log scale, 0 to 1 (1 at the top).</summary>
    public float Progress;
    public bool IsTop;
}

/// <summary>
/// Rank titles from a ship's total Mass, by the Mass ranges of the bodies: Asteroid 10 to 100,000, Moon to 100 million,
/// Planet to 100 billion, Star to about 100 trillion. Below 10 the ship is just Dust. Titles only; progress to the
/// next one is on a log scale (each rank spans a few orders of magnitude).
/// </summary>
public static class Ranks
{
    public static readonly string[] Titles = { "Dust", "Asteroid", "Moon", "Planet", "Star" };
    /// <summary>Lowest Mass of each rank; the last entry is the top of the Star range.</summary>
    public static readonly double[] Thresholds = { 1.0, 10.0, 1e5, 1e8, 1e11, 1e14 };

    public static RankStatus Evaluate(float mass)
    {
        double m = mass > 0f ? mass : 0.0;
        int index = 0;
        for (int i = 1; i < Titles.Length; i++) if (m >= Thresholds[i]) index = i;
        bool top = index == Titles.Length - 1;
        double lo = Thresholds[index], hi = Thresholds[index + 1];
        double progress = m <= lo ? 0.0 : (Math.Log10(m) - Math.Log10(lo)) / (Math.Log10(hi) - Math.Log10(lo));
        if (top && m >= hi) progress = 1.0;
        return new RankStatus
        {
            Index = index,
            Title = Titles[index],
            NextTitle = top ? null : Titles[index + 1],
            Progress = (float)Math.Min(1.0, Math.Max(0.0, progress)),
            IsTop = top,
        };
    }

    /// <summary>The Mass still needed to reach the next rank (the next class size), or 0 at the top.</summary>
    public static double MassToNext(float mass)
    {
        RankStatus r = Evaluate(mass);
        if (r.IsTop) return 0.0;
        double m = mass > 0f ? mass : 0.0;
        return Math.Max(0.0, Thresholds[r.Index + 1] - m);
    }
}
