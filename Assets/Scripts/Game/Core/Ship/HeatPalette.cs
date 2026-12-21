using System;

/// <summary>
/// The colours of the heat overlay. A part's colour runs along a ramp by how far it is from ambient toward its own shutdown temperature
/// (ShipThermal.Fraction): cool blue at ambient, through cyan, green and yellow, to orange and red at shutdown. A part that has shut down
/// is a pulsing magenta, which no point of the ramp resembles. Colours are red, green and blue from 0 to 1.
/// </summary>
public static class HeatPalette
{
    /// <summary>The ramp's colours, evenly spaced from fraction 0 to fraction 1: blue, cyan, green, yellow, orange, red.</summary>
    static readonly Vec3[] Ramp =
    {
        new Vec3(0.10f, 0.25f, 0.95f),
        new Vec3(0.05f, 0.85f, 0.95f),
        new Vec3(0.25f, 0.85f, 0.20f),
        new Vec3(0.98f, 0.90f, 0.10f),
        new Vec3(1.00f, 0.50f, 0.05f),
        new Vec3(0.95f, 0.08f, 0.05f),
    };

    static readonly Vec3 DeadDim = new Vec3(0.40f, 0f, 0.40f);
    static readonly Vec3 DeadBright = new Vec3(1f, 0.1f, 1f);

    /// <summary>The colour at this share of the way from ambient (0) to shutdown (1); values outside 0 to 1 are clamped.</summary>
    public static Vec3 Rgb(float fraction)
    {
        float f = fraction < 0f ? 0f : fraction > 1f ? 1f : fraction;
        if (float.IsNaN(f)) f = 0f;
        float at = f * (Ramp.Length - 1);
        int i = Math.Min((int)at, Ramp.Length - 2);
        return Lerp(Ramp[i], Ramp[i + 1], at - i);
    }

    /// <summary>The Heat Specific scale's stops in °C: coldest, low medium, high medium, hottest (and above).</summary>
    public const float SpecificCold = 21f, SpecificLow = 150f, SpecificHigh = 400f, SpecificHot = 1000f;

    /// <summary>
    /// The ramp fraction (for Rgb) of an actual temperature in °C on the Heat Specific scale: 21 °C is 0 (the coldest colour), 150 is 1/3,
    /// 400 is 2/3 and 1000 and above is 1 (the hottest), straight lines between; below 21 °C is 0.
    /// </summary>
    public static float SpecificFraction(float celsius)
    {
        if (float.IsNaN(celsius) || celsius <= SpecificCold) return 0f;
        if (celsius >= SpecificHot) return 1f;
        if (celsius <= SpecificLow) return (celsius - SpecificCold) / (SpecificLow - SpecificCold) / 3f;
        if (celsius <= SpecificHigh) return (1f + (celsius - SpecificLow) / (SpecificHigh - SpecificLow)) / 3f;
        return (2f + (celsius - SpecificHigh) / (SpecificHot - SpecificHigh)) / 3f;
    }

    /// <summary>The colour of a part that has shut down: pulse 0 is a dim magenta, 1 a bright one.</summary>
    public static Vec3 ShutdownRgb(float pulse) => Lerp(DeadDim, DeadBright, pulse < 0f ? 0f : pulse > 1f ? 1f : pulse);

    static Vec3 Lerp(Vec3 a, Vec3 b, float t) => a + (b - a) * t;
}
