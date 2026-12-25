using System;
using System.Collections.Generic;

/// <summary>
/// What a solar flare does (IDEAS.md, Solar flares): it heats the parts that face the star, drains the batteries, makes Solar generators surge and
/// blows Hydrogen, Helium and Helium-3 past the Scoops. A body between the ship and the star shelters it (SunShade), and a Shield generator covers
/// the parts in its range (ShieldRules). Hot parts shut down and come back: a flare never destroys anything. A strength of 1 is the dying red giant's.
/// </summary>
public static class FlareRules
{
    /// <summary>A flare is announced this long before it arrives, and blows for this long.</summary>
    public const double WarningSeconds = 60.0, Seconds = 30.0;
    const double RiseSeconds = 3.0, FallSeconds = 9.0;
    /// <summary>The collapse's own blast.</summary>
    public const float BlastStrength = 2f;
    /// <summary>Weaker than this it is only a sight: no heat, no drain.</summary>
    public const float HarmlessBelow = 0.2f;
    /// <summary>Within this of the star's centre a flare is at its full strength; further out it falls as the inverse square.</summary>
    public const double FullRange = 60000.0;
    /// <summary>Heat on a square metre that faces the star, in kW, at strength 1: an open block goes up by about 300 °C over the whole flare, less what it passes on.</summary>
    public const float HeatKWPerSquareMetre = 20f;
    /// <summary>The share of a ship's battery capacity a flare of strength 1 drains each second: half of it over the whole flare.</summary>
    public const float DrainPerSecond = 0.02f;
    /// <summary>A flare never takes the last of a battery: this share of what it holds full stays, so no one is stranded.</summary>
    public const float DrainLeaves = 0.1f;
    /// <summary>Solar generators make this many times more on top, at strength 1.</summary>
    public const float SolarSurge = 3f;
    /// <summary>What the flare blows into one fully exposed Scoop, Mass a second at strength 1, on top of the usual.</summary>
    public const float ScoopRate = 0.5f;
    public static readonly KeyValuePair<Matter, float>[] ScoopMix =
        { new KeyValuePair<Matter, float>(Matter.Hydrogen, 0.55f), new KeyValuePair<Matter, float>(Matter.Helium, 0.25f), new KeyValuePair<Matter, float>(Matter.Helium3, 0.2f) };
    /// <summary>The player's ships further than this from the one flown take AwayShare of the harm (there is no one there to shelter them).</summary>
    public const double AwayMetres = 2000.0;
    public const float AwayShare = 0.5f;

    /// <summary>How strong it is this many seconds after it arrived, 0 to 1.</summary>
    public static float Shape(double since)
    {
        if (since < 0 || since >= Seconds) return 0f;
        return (float)Math.Min(1.0, Math.Min(since / RiseSeconds, (Seconds - since) / FallSeconds));
    }

    // How it looks. Its looks never fall as low as its harm can: a harmless flare is there to be seen (the user, 2026-12-24).

    /// <summary>How strongly even the weakest flare shows, against one of strength 1.</summary>
    public const float LeastSight = 0.6f;
    /// <summary>The share of its full size the eruption at the star has grown to when the flare arrives here.</summary>
    const float EruptedBefore = 0.4f;
    /// <summary>The flare's front takes this long to sweep past the ship: a warm glow across the view and a swell of light.</summary>
    public const double FrontSeconds = 3.0;

    /// <summary>How strongly a flare of this strength shows (looks only): at least LeastSight, and never under its strength.</summary>
    public static float Sight(float strength) => strength <= 0f ? 0f : Math.Max(strength, LeastSight + (1f - LeastSight) * strength);

    /// <summary>How far the eruption at the star has come up, 0 to 1, by the seconds until the flare arrives: it grows through the warning, bursts as the flare arrives and dies away with it.</summary>
    public static float Eruption(double arrivesIn)
    {
        if (arrivesIn >= WarningSeconds) return 0f;
        if (arrivesIn > 0) return EruptedBefore * (float)(1.0 - arrivesIn / WarningSeconds);
        return -arrivesIn < RiseSeconds ? EruptedBefore + (1f - EruptedBefore) * Shape(-arrivesIn) : Shape(-arrivesIn);
    }

    /// <summary>How far the front has swept past, 0 to 1, or below 0 while it isn't passing.</summary>
    public static float Front(double arrivesIn) => arrivesIn > 0 || -arrivesIn >= FrontSeconds ? -1f : (float)(-arrivesIn / FrontSeconds);

    /// <summary>The share of a flare that reaches this far from the star's centre.</summary>
    public static float Reach(double distance) => distance <= FullRange ? 1f : (float)(FullRange / distance * (FullRange / distance));

    /// <summary>The harm of a flare of this strength where the ship is: none under HarmlessBelow.</summary>
    public static float Harm(float level, float strengthAtHeight) => strengthAtHeight < HarmlessBelow ? 0f : Math.Max(0f, level);

    /// <summary>"weak", "strong"...</summary>
    public static string Word(float strength) =>
        strength < HarmlessBelow ? "harmless" : strength < 0.5f ? "weak" : strength < 0.7f ? "medium" : strength < 0.95f ? "strong" : strength < 1.5f ? "violent" : "devastating";
}

/// <summary>How much of a star a round body hides (a planet, a moon, a gas giant or a big rock): the shade from its light and the shelter from its flares.</summary>
public static class SunShade
{
    /// <summary>
    /// The share of the star's disc hidden from a place, 0 to 1. Both vectors go from that place to a centre. A place inside the body is hidden from it all.
    /// </summary>
    public static double Hidden(Double3 toStar, double starRadius, Double3 toBody, double bodyRadius)
    {
        double ds = toStar.Length, db = toBody.Length;
        if (bodyRadius <= 0 || ds <= starRadius || ds < 1e-6) return 0.0;
        if (db <= bodyRadius) return 1.0;
        if (db >= ds) return 0.0; // behind the star, or beside it
        double cos = toStar.Dot(toBody) / (ds * db);
        double apart = Math.Acos(Math.Max(-1.0, Math.Min(1.0, cos)));
        double a = Math.Asin(Math.Min(1.0, starRadius / ds)), b = Math.Asin(Math.Min(1.0, bodyRadius / db));
        if (apart >= a + b) return 0.0;
        if (apart <= b - a) return 1.0;
        if (apart <= a - b) return b * b / (a * a);
        // Two overlapping discs: the lens they share, against the star's.
        double x = (apart * apart + a * a - b * b) / (2 * apart), y = (apart * apart + b * b - a * a) / (2 * apart);
        double lens = a * a * Math.Acos(Clamp(x / a)) + b * b * Math.Acos(Clamp(y / b))
                      - 0.5 * Math.Sqrt(Math.Max(0.0, (-apart + a + b) * (apart + a - b) * (apart - a + b) * (apart + a + b)));
        return Math.Max(0.0, Math.Min(1.0, lens / (Math.PI * a * a)));
    }

    static double Clamp(double v) => Math.Max(-1.0, Math.Min(1.0, v));
}

/// <summary>The Shield generator (PARTS.md): while a flare blows, everything within its range is safe from it, on any ship.</summary>
public static class ShieldRules
{
    /// <summary>A tier 1 one's draw while it holds the shield up, in kW.</summary>
    public const float PowerKW = 100f;
    /// <summary>It comes up by itself this long before a flare arrives.</summary>
    public const double ReadySeconds = 5.0;

    /// <summary>How far from its middle it covers, in metres.</summary>
    public static float Range(int tier) => 25f + 10f * (Math.Max(1, tier) - 1);
}
