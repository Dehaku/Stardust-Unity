using System;

/// <summary>
/// How far the region map looks round its centre, and what it leaves out far away so a long range stays cheap (MAP.md, "Scan range and memory").
/// What costs is not the distance but how many things are kept: a galaxy with solar systems has few bodies to the volume and may look twice as far as
/// one without. The system the centre is in always shows whole, whatever the range.
/// </summary>
public static class MapScanRules
{
    // ---- the slider, km
    public const float LeastKm = 50f, StepKm = 10f;
    /// <summary>The longest range with solar systems, and in an older galaxy (its stars are 27 times as many to the volume).</summary>
    public const float MostSystemKm = 1200f, MostOldKm = 800f;
    public const float DefaultSystemKm = 400f, DefaultOldKm = 100f;

    // ---- what is left out far away, km
    /// <summary>Stations are looked for no further out than this: every place one could be has to be tried, and all that are found are kept.</summary>
    public const float StationKm = 600f;

    /// <summary>In an older galaxy, planets and moons (tens of thousands of them) are looked for no further out than this, and its gas giants no further than GiantKm.</summary>
    public const float OldBodyKm = 330f, OldGiantKm = 600f;

    public static float MostKm(bool systems) => systems ? MostSystemKm : MostOldKm;
    public static float DefaultKm(bool systems) => systems ? DefaultSystemKm : DefaultOldKm;

    /// <summary>A range as the slider can have it: on a step, between its ends.</summary>
    public static float Fit(float km, bool systems)
    {
        if (float.IsNaN(km)) return DefaultKm(systems);
        float stepped = (float)Math.Round(km / StepKm) * StepKm;
        return Math.Min(MostKm(systems), Math.Max(LeastKm, stepped));
    }

    /// <summary>
    /// The range to open with, from what was saved (negative: nothing was). SavedOld is the one range there was before galaxies with systems had their own;
    /// they could not go under their default then, so a lower one is some older galaxy's and doesn't count for them.
    /// </summary>
    public static float FirstKm(bool systems, float savedSystem, float savedOld)
    {
        if (!systems) return Fit(savedOld >= 0f ? savedOld : DefaultOldKm, false);
        return Fit(savedSystem >= 0f ? savedSystem : Math.Max(DefaultSystemKm, savedOld), true);
    }

    public static float StationsKm(float scanKm) => Math.Min(scanKm, StationKm);
    public static float BodiesKm(float scanKm, bool systems) => systems ? scanKm : Math.Min(scanKm, OldBodyKm);
    public static float GiantsKm(float scanKm, bool systems) => systems ? scanKm : Math.Min(scanKm, OldGiantKm);

    /// <summary>Whether a place shows: within range (metres) of the centre or, with solar systems, anywhere in the system the centre is in.</summary>
    public static bool Shows(GalacticPosition at, GalacticPosition centre, double range, bool systems) =>
        GalacticPosition.Distance(at, centre) <= range || (systems && SolarSystems.CellOf(at) == SolarSystems.CellOf(centre));

    /// <summary>Kilometres between the grids' lines, and between the rulers' numbers, for a range.</summary>
    public static float GridKm(float scanKm) => scanKm <= 100f ? 10f : scanKm <= 330f ? 25f : scanKm <= 600f ? 50f : 100f;
    public static float TickKm(float scanKm) => scanKm < 100f ? 20f : scanKm <= 600f ? 100f : 200f;
}
