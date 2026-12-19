using System;

/// <summary>Map look rules, shared by the renderer and the tests: how big a star is drawn and how much things fade.</summary>
public static class MapStyle
{
    /// <summary>Pixels of core per kilometre of star radius, and the smallest core.</summary>
    public const double CorePixelsPerKm = 1.05, MinCorePixels = 1.5;
    /// <summary>A star's glow is this many times its core.</summary>
    public const float GlowFactor = 3.4f;
    /// <summary>The dimmest a star gets with distance.</summary>
    public const float MinStarDim = 0.55f;
    /// <summary>How sharply a grid fades toward its edge.</summary>
    public const double GridFadePower = 1.3;

    /// <summary>A star's core radius on screen, in pixels, from its true radius in metres (a red dwarf about 2.5, a yellow 4, a blue giant 10), at least 1.5. Never depends on distance.</summary>
    public static float StarCorePixels(double radiusMetres) =>
        (float)Math.Max(MinCorePixels, radiusMetres / 1000.0 * CorePixelsPerKm);

    /// <summary>A star's glow radius in pixels.</summary>
    public static float StarGlowPixels(double radiusMetres) => StarCorePixels(radiusMetres) * GlowFactor;

    /// <summary>How much a star dims with distance from the centre of the view: 1 at the centre, falling to MinStarDim at the edge of the range.</summary>
    public static float StarDim(double distanceFromCentre, double range)
    {
        if (range <= 0) return 1f;
        double t = Math.Min(1.0, Math.Max(0.0, distanceFromCentre / range));
        return (float)(1.0 - (1.0 - MinStarDim) * t);
    }

    /// <summary>A grid line's opacity at a distance from the centre: the peak at the centre, fading to nothing at half (the grid's half width).</summary>
    public static float GridFade(double distanceFromCentre, double half, float peak)
    {
        if (half <= 0) return 0f;
        double t = 1.0 - Math.Min(1.0, Math.Max(0.0, distanceFromCentre / half));
        return (float)(peak * Math.Pow(t, GridFadePower));
    }
}
