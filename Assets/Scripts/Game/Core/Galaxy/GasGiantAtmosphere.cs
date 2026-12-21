using System;

/// <summary>
/// The weather of a gas giant, as pure rules the weather component calls every physics step for every ship and loose body inside the
/// atmosphere. No damage: the giant pushes and drags, and a soft floor 1.5 km below the cloud tops keeps ships from going deeper.
///
/// All positions are offsets from the giant's centre in metres, velocities are relative to the giant's centre (the giant does not move), and
/// time is any steadily increasing seconds (the weather component passes Time.timeAsDouble or similar; gusts are deterministic in it).
/// Allocation-free.
///
/// Density: 1 at the cloud tops, exp(-altitude / DensityScale) rescaled to reach 0 at the top of the atmosphere, growing below the cloud tops.
/// Wind: the giant has BandCount latitude bands around its SpinAxis; the wind blows round the axis, alternating direction band to band, each
/// band with its own 15-60 m/s speed at the cloud tops (calmer higher up, with the density), easing to calm at the band edges, with slow
/// gusts of +-30%.
/// Drag: acceleration = -(Quadratic x density x |v_rel| + Linear x density) x v_rel, v_rel = velocity - wind. At 50 m/s relative at the cloud tops that is
/// 1.5 m/s^2 (a ship makes about 3.7).
/// Floor: past FloorDepth below the cloud tops, an outward acceleration that grows quickly with depth plus heavy damping.
/// </summary>
public static class GasGiantAtmosphere
{
    /// <summary>The density falls by a factor of e every this many metres up from the cloud tops.</summary>
    public const double DensityScale = 800.0;
    /// <summary>Drag coefficients: per (m/s) of relative speed per second (Quadratic) and per second (Linear), at density 1.</summary>
    public const double Quadratic = 0.00048, Linear = 0.006;
    /// <summary>Wind speed range at the cloud tops, in m/s (a band's own speed lies in it).</summary>
    public const double MinWind = 15.0, MaxWind = 60.0;
    /// <summary>The gusts change the wind by up to this fraction either way.</summary>
    public const double GustSize = 0.3;
    /// <summary>The soft floor lies this far below the cloud tops, in metres.</summary>
    public const double FloorDepth = 1500.0;
    /// <summary>Below the floor: outward acceleration (m/s^2) at FloorSoft metres past it (it grows with the square past that), and the metres over which that builds.</summary>
    public const double FloorPush = 8.0, FloorSoft = 200.0;
    /// <summary>Below the floor: extra damping of the velocity relative to the wind, in 1/s, at full strength (reached 100 m past the floor).</summary>
    public const double FloorDamping = 1.2;

    /// <summary>Metres above the cloud tops of an offset from the centre (negative inside).</summary>
    public static double Altitude(GasGiant g, Double3 offset) => offset.Length - g.Radius;

    /// <summary>Whether an offset from the centre is inside the atmosphere (above the centre's sphere of the cloud tops minus nothing, below its top).</summary>
    public static bool InAtmosphere(GasGiant g, Double3 offset) => offset.Length < g.Radius + GasGiant.AtmosphereHeight;

    /// <summary>The density at an altitude above the cloud tops: 1 at the cloud tops, rising below them, 0 at and above the top of the atmosphere.</summary>
    public static double Density(double altitude)
    {
        if (altitude >= GasGiant.AtmosphereHeight) return 0.0;
        double a = Math.Max(altitude, -3.0 * FloorDepth);
        double top = Math.Exp(-GasGiant.AtmosphereHeight / DensityScale);
        return (Math.Exp(-a / DensityScale) - top) / (1.0 - top);
    }

    /// <summary>How fast the band's own wind is at the cloud tops, in m/s (15 to 60, set by the giant's seed and the band).</summary>
    public static double BandSpeed(GasGiant g, int band)
    {
        ulong h = SeedHash.Hash(g.ColourSeed, 0x57494E44, band); // "WIND"
        return MinWind + (MaxWind - MinWind) * SeedHash.Unit(h);
    }

    /// <summary>The band (0 at the south pole) a unit direction from the centre is in.</summary>
    public static int BandOf(GasGiant g, Double3 unitFromCentre)
    {
        double s = Math.Max(-1.0, Math.Min(1.0, unitFromCentre.Dot(g.SpinAxis)));
        double t = (Math.Asin(s) / Math.PI + 0.5) * g.BandCount;
        return Math.Max(0, Math.Min(g.BandCount - 1, (int)Math.Floor(t)));
    }

    /// <summary>+1 or -1: the direction the wind blows round the spin axis in a band (alternating; positive is anticlockwise seen from the north pole).</summary>
    public static int BandDirection(int band) => (band & 1) == 0 ? 1 : -1;

    /// <summary>The wind at an offset from the centre, in m/s (zero outside the atmosphere). It blows round the spin axis.</summary>
    public static Double3 Wind(GasGiant g, Double3 offset, double time)
    {
        double r = offset.Length;
        double altitude = r - g.Radius;
        double density = Density(altitude);
        if (density <= 0.0 || r < 1.0) return Double3.Zero;
        Double3 up = offset / r;
        double s = Math.Max(-1.0, Math.Min(1.0, up.Dot(g.SpinAxis)));
        double t = (Math.Asin(s) / Math.PI + 0.5) * g.BandCount;
        int band = Math.Max(0, Math.Min(g.BandCount - 1, (int)Math.Floor(t)));
        double frac = t - band;
        // Round the axis: axis x up, unit length (zero at the poles, where there is no wind to speak of).
        Double3 east = Cross(g.SpinAxis, up);
        double el = east.Length;
        if (el < 1e-6) return Double3.Zero;
        east = east / el;
        double profile = Math.Sqrt(Math.Max(0.0, Math.Sin(Math.PI * Math.Max(0.0, Math.Min(1.0, frac)))));
        double calm = 0.25 + 0.75 * Math.Min(1.0, density); // calmer high up
        double speed = BandDirection(band) * BandSpeed(g, band) * profile * calm * Gust(g, up, time);
        return east * speed;
    }

    /// <summary>The gust factor, 1 +- GustSize: slow noise in time and place (a few sines at unrelated rates, set by the giant's seed).</summary>
    public static double Gust(GasGiant g, Double3 unit, double time)
    {
        ulong h = SeedHash.Hash(g.ColourSeed, 0x47555354); // "GUST"
        double p1 = SeedHash.Unit(h) * 6.2831853, p2 = SeedHash.Unit(h * 0x9E3779B97F4A7C15UL + 1) * 6.2831853;
        double n = 0.5 * Math.Sin(time * 0.071 + p1 + 4.1 * unit.X + 2.3 * unit.Y)
                 + 0.3 * Math.Sin(time * 0.043 + p2 + 3.3 * unit.Y - 5.2 * unit.Z)
                 + 0.2 * Math.Sin(time * 0.117 + p1 * 0.5 + 6.0 * unit.Z - 1.7 * unit.X);
        return 1.0 + GustSize * n;
    }

    /// <summary>
    /// The acceleration, in m/s^2, a body at this offset from the centre moving at this velocity (relative to the giant) feels: drag toward the
    /// local wind, plus the soft floor. Zero outside the atmosphere. Add it to the body's velocity over the step (or apply it as a force x mass).
    /// </summary>
    public static Double3 Acceleration(GasGiant g, Double3 offset, Double3 velocity, double time)
    {
        double r = offset.Length;
        double altitude = r - g.Radius;
        double density = Density(altitude);
        if (density <= 0.0 || r < 1.0) return Double3.Zero;
        Double3 rel = velocity - Wind(g, offset, time);
        double speed = rel.Length;
        double c = (Quadratic * speed + Linear) * density;
        Double3 a = rel * -c;
        double past = -FloorDepth - altitude; // metres below the floor
        if (past > 0.0)
        {
            double x = past / FloorSoft;
            a = a + (offset / r) * (FloorPush * (x + x * x));
            a = a - rel * (FloorDamping * Math.Min(1.0, past / 100.0));
        }
        return a;
    }

    static Double3 Cross(Double3 a, Double3 b) => new Double3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
