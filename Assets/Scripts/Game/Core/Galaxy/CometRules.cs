using System;
using System.Collections.Generic;

/// <summary>Where a comet is spawned, by what is near: the weights in CometRules say how often it happens there.</summary>
public enum CometPlace
{
    /// <summary>Within CometRules.NearStarRange of a star's surface.</summary>
    NearStar,
    /// <summary>In a star cell with a star, CometRules.SystemEdge or more from the star's centre.</summary>
    SystemEdge,
    /// <summary>In a star cell with a star, between the two.</summary>
    Between,
    /// <summary>In a star cell with no star: empty space.</summary>
    Empty,
}

/// <summary>What a comet is made of, as shares of its Mass (0 to 1). Never Organic Goo (that is made only by warping).</summary>
public sealed class CometMakeup
{
    public double Water, Ammonia, Carbon, Iron, Magnesium, Silicon, Cryonite;
    /// <summary>The traces together: Iron, Magnesium and Silicon.</summary>
    public double Traces => Iron + Magnesium + Silicon;
    public double Total => Water + Ammonia + Carbon + Iron + Magnesium + Silicon + Cryonite;
}

/// <summary>
/// One comet worked out from a seed: its path relative to the ship it was spawned for, its size and its makeup. Everything follows from the
/// seed, so the same seed always gives the same comet.
/// </summary>
public sealed class CometPlan
{
    public ulong Seed;
    /// <summary>Where it starts, in metres from the ship's position at the moment of spawning (CometRules.SpawnMin to SpawnMax away).</summary>
    public Double3 Offset;
    /// <summary>Its velocity, a straight line at constant speed (CometRules.SpeedMin to SpeedMax).</summary>
    public Double3 Velocity;
    public double Speed;
    /// <summary>How close its line passes the ship's spawn position (CometRules.ApproachMin to ApproachMax).</summary>
    public double Closest;
    public double Mass;
    /// <summary>The radius of a sphere of its Mass, in metres.</summary>
    public double Radius;
    public CometMakeup Makeup;
    /// <summary>Everything the voxel body is built from.</summary>
    public BodySpec Spec;
    /// <summary>Spin in degrees a second about each axis (small).</summary>
    public Double3 SpinDegrees;
    public Quat4 Rotation;
    /// <summary>Seconds from the spawn to its closest approach, if the ship stood still.</summary>
    public double SecondsToClosest => Math.Sqrt(Math.Max(0.0, Offset.SqrLength - Closest * Closest)) / Math.Max(0.01, Speed);
}

/// <summary>
/// The rules for comets (user-approved 2026-12-20). A comet is transient: in flight it is only data (a position and a velocity in doubles,
/// moved along a straight line), turned into a real voxel body only while it is within LiveEnter of the ship, and forgotten once it has
/// passed. It is never saved, unless the player touches it: then it becomes an ordinary body (CometSpawner hands it to the asteroid
/// streamer). No UnityEngine here, so it is all unit tested (CometRulesTests).
///
/// How often they come depends on where the ship is (PlaceAt, WeightOf): often near a star and at the edge of its system, a little less
/// in between, and rarely in empty space. A new one starts every BaseIntervalSeconds divided by the weight on average, never sooner than
/// MinIntervalSeconds after the last.
/// </summary>
public static class CometRules
{
    // ---- where and how often
    /// <summary>Within this of a star's surface is "near a star".</summary>
    public const double NearStarRange = 30000.0;
    /// <summary>In a star cell with a star, this far from the star's centre or more is the system's edge.</summary>
    public const double SystemEdge = 45000.0;
    public const double WeightHigh = 1.0, WeightBetween = 0.45, WeightEmpty = 0.25;
    /// <summary>Seconds between new comets on average where the weight is 1 (the interval is this divided by the weight).</summary>
    public const double BaseIntervalSeconds = 360.0;
    /// <summary>Seconds, the least between two new comets.</summary>
    public const double MinIntervalSeconds = 90.0;
    /// <summary>Comets in flight (data or live) at once.</summary>
    public const int MaxInFlight = 3;
    /// <summary>Comets that are real voxel bodies at once.</summary>
    public const int MaxLive = 2;

    // ---- paths
    /// <summary>A new comet starts this far from the ship, in metres.</summary>
    public const double SpawnMin = 5000.0, SpawnMax = 8000.0;
    /// <summary>Its line passes the ship's spawn position this close, in metres.</summary>
    public const double ApproachMin = 1000.0, ApproachMax = 2000.0;
    /// <summary>Its speed, metres a second.</summary>
    public const double SpeedMin = 3.0, SpeedMax = 10.0;

    // ---- ranges
    /// <summary>A comet becomes a real body this close to the ship (LiveEnter), and goes back to data past LiveExit (so it does not flicker).</summary>
    public const double LiveEnter = 2500.0, LiveExit = 2800.0;
    /// <summary>The coma, tails and marker are shown within this of the ship.</summary>
    public const double SeenRange = 12000.0;
    /// <summary>A comet moving away that is further than this is forgotten.</summary>
    public const double ForgetRange = 9000.0;
    /// <summary>Whatever it is doing, a comet further than this is forgotten (the ship left it behind).</summary>
    public const double HardForgetRange = 40000.0;
    /// <summary>Seconds a touched comet's tails take to fade out.</summary>
    public const double TouchFadeSeconds = 10.0;
    /// <summary>Seconds a new comet's tails take to fade in.</summary>
    public const double FadeInSeconds = 4.0;

    // ---- size
    public const double MassMin = 500.0, MassMax = 20000.0;
    /// <summary>The roll is raised to this before it picks a Mass on the log scale: above 1 skews comets to the small end.</summary>
    public const double MassSkew = 1.35;
    public const double SpinMax = 2.0;

    // ---- makeup (shares of Mass)
    public const double WaterMin = 0.55, WaterMax = 0.75;
    public const double AmmoniaMin = 0.10, AmmoniaMax = 0.20;
    public const double CarbonMin = 0.05, CarbonMax = 0.15;
    /// <summary>Each of Iron, Magnesium and Silicon.</summary>
    public const double TraceMin = 0.004, TraceMax = 0.02;
    public const double CryoniteMin = 0.005, CryoniteMax = 0.02;

    // ---- looks
    /// <summary>The coma reaches this many times the body's radius, at least ComaMinRadius metres.</summary>
    public const double ComaRadii = 3.0, ComaMinRadius = 25.0;
    /// <summary>Tail length: this in empty space, TailLengthMax within TailNearDistance of a star's surface, easing between out to TailFarDistance.</summary>
    public const double TailLengthMin = 300.0, TailLengthMax = 3000.0;
    public const double TailNearDistance = 10000.0, TailFarDistance = 80000.0;
    /// <summary>The dust tail is this much of the ion tail's length, and curves toward -velocity by this fraction of its length.</summary>
    public const double DustLengthFactor = 0.7, DustCurve = 0.3;

    // ------------------------------------------------------------------ where

    /// <summary>
    /// The kind of place a position is in. Near a star (any star in the cells around, NearStarRange from its surface) comes first;
    /// otherwise the star of the position's own cell decides: the system's edge, or in between, or empty space when there is none.
    /// </summary>
    public static CometPlace PlaceAt(GalacticPosition at, Func<Long3, Star> starInCell)
    {
        Long3 cell = StarLayout.CellOf(at);
        for (long x = -StarLayout.SearchCells; x <= StarLayout.SearchCells; x++)
            for (long y = -StarLayout.SearchCells; y <= StarLayout.SearchCells; y++)
                for (long z = -StarLayout.SearchCells; z <= StarLayout.SearchCells; z++)
                {
                    Star s = starInCell(new Long3(cell.X + x, cell.Y + y, cell.Z + z));
                    if (s != null && GalacticPosition.Distance(at, s.Centre) - s.Radius <= NearStarRange) return CometPlace.NearStar;
                }
        Star own = starInCell(cell);
        if (own == null) return CometPlace.Empty;
        return GalacticPosition.Distance(at, own.Centre) >= SystemEdge ? CometPlace.SystemEdge : CometPlace.Between;
    }

    /// <summary>PlaceAt for a galaxy seed alone (no cache: for tests and tools).</summary>
    public static CometPlace PlaceAt(long galaxySeed, GalacticPosition at) =>
        SolarSystems.Uses(galaxySeed) ? PlaceIn(SolarSystems.At(galaxySeed, at), at) : PlaceAt(at, c => StarLayout.StarOfCell(galaxySeed, c));

    /// <summary>With solar systems the edge is where its last lane is: from EdgeFrom of the way there to EdgeTo past it. Beyond is empty space.</summary>
    const double EdgeFrom = 0.75, EdgeTo = 1.2;

    static CometPlace PlaceIn(SolarSystem system, GalacticPosition at)
    {
        if (system.Star == null) return CometPlace.Empty;
        double distance = GalacticPosition.Distance(at, system.Star.Centre), edge = Math.Max(SystemEdge, system.Edge);
        if (distance - system.Star.Radius <= NearStarRange) return CometPlace.NearStar;
        return distance > edge * EdgeTo ? CometPlace.Empty : distance >= edge * EdgeFrom ? CometPlace.SystemEdge : CometPlace.Between;
    }


    public static double WeightOf(CometPlace place)
    {
        switch (place)
        {
            case CometPlace.NearStar: case CometPlace.SystemEdge: return WeightHigh;
            case CometPlace.Between: return WeightBetween;
            default: return WeightEmpty;
        }
    }

    public static double WeightAt(long galaxySeed, GalacticPosition at) => WeightOf(PlaceAt(galaxySeed, at));

    /// <summary>Seconds until the first comet after a world loads (see FirstMinSeconds).</summary>
    public static double FirstInterval(ref Rng rng) => FirstMinSeconds + (FirstMaxSeconds - FirstMinSeconds) * rng.NextDouble();

    /// <summary>
    /// The first comet after a world loads comes sooner (this many "weight 1" seconds, at least and at most), so a player sees one early on
    /// (the user wants them "often seen").
    /// </summary>
    public const double FirstMinSeconds = 40.0, FirstMaxSeconds = 150.0;

    /// <summary>
    /// Seconds until the next comet starts: MinIntervalSeconds plus a random wait, so that on average it is BaseIntervalSeconds / weight.
    /// </summary>
    public static double NextInterval(double weight, ref Rng rng)
    {
        double w = Math.Max(0.01, Math.Min(1.0, weight));
        double mean = BaseIntervalSeconds / w;
        double extra = Math.Max(1.0, mean - MinIntervalSeconds);
        double wait = -Math.Log(1.0 - rng.NextDouble());
        return MinIntervalSeconds + extra * Math.Min(wait, 5.0);
    }

    // ------------------------------------------------------------------ a comet

    /// <summary>
    /// A comet from a seed: path, size, makeup and its voxel body's spec. startDistance above zero puts its start that far from the ship in
    /// place of the rolled SpawnMin to SpawnMax (the debug spawn uses it; at least just over ApproachMax so the path still fits).
    /// </summary>
    public static CometPlan Plan(ulong seed, double startDistance = 0.0)
    {
        var rng = new Rng(SeedHash.Combine(seed, 0x434F4D45));
        var plan = new CometPlan { Seed = seed };

        // Path: a line with closest approach b to the ship, starting D away. The start is the closest point (b along u, which is square to the
        // direction d) minus sqrt(D^2 - b^2) back along d, so it is exactly D from the ship and the line's nearest point is exactly b.
        Double3 d = rng.Direction();
        double speed = rng.Range(SpeedMin, SpeedMax);
        double distance = rng.Range(SpawnMin, SpawnMax);
        if (startDistance > 0.0) distance = Math.Max(startDistance, ApproachMax + 1.0);
        double closest = rng.Range(ApproachMin, ApproachMax);
        Double3 u = Perpendicular(d, rng.Range(0.0, 2.0 * Math.PI));
        double back = Math.Sqrt(Math.Max(0.0, distance * distance - closest * closest));
        plan.Offset = u * closest - d * back;
        plan.Velocity = d * speed;
        plan.Speed = speed;
        plan.Closest = closest;

        // Size: log-uniform between MassMin and MassMax, skewed to the small end.
        double roll = Math.Pow(rng.NextDouble(), MassSkew);
        plan.Mass = MassMin * Math.Pow(MassMax / MassMin, roll);
        plan.Radius = BodyResolution.RadiusOfMass(plan.Mass);

        plan.Makeup = RollMakeup(ref rng);
        plan.Spec = SpecFor(plan.Mass, plan.Makeup, ref rng, seed);

        double spinning = rng.Range(0.3, SpinMax);
        plan.SpinDegrees = rng.Direction() * spinning;
        plan.Rotation = RandomRotation(ref rng);
        return plan;
    }

    /// <summary>A unit vector square to d, at an angle around it.</summary>
    public static Double3 Perpendicular(Double3 d, double angle)
    {
        Double3 helper = Math.Abs(d.X) < 0.9 ? new Double3(1, 0, 0) : new Double3(0, 1, 0);
        Double3 a = Cross(d, helper).Normalized;
        Double3 b = Cross(d, a);
        return a * Math.Cos(angle) + b * Math.Sin(angle);
    }

    public static Double3 Cross(Double3 a, Double3 b) => new Double3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    static Quat4 RandomRotation(ref Rng rng)
    {
        double u1 = rng.NextDouble(), u2 = rng.NextDouble() * 2.0 * Math.PI, u3 = rng.NextDouble() * 2.0 * Math.PI;
        double a = Math.Sqrt(1.0 - u1), b = Math.Sqrt(u1);
        return new Quat4((float)(a * Math.Sin(u2)), (float)(a * Math.Cos(u2)), (float)(b * Math.Sin(u3)), (float)(b * Math.Cos(u3)));
    }

    /// <summary>
    /// A makeup: Ammonia, Carbon, the three traces and Cryonite each rolled in their range, Water ice the rest. Rolled again until the
    /// Water ice share is in WaterMin to WaterMax (it nearly always is first time); a fixed typical mix if none fits.
    /// </summary>
    public static CometMakeup RollMakeup(ref Rng rng)
    {
        for (int attempt = 0; attempt < 64; attempt++)
        {
            var m = new CometMakeup
            {
                Ammonia = rng.Range(AmmoniaMin, AmmoniaMax),
                Carbon = rng.Range(CarbonMin, CarbonMax),
                Iron = rng.Range(TraceMin, TraceMax),
                Magnesium = rng.Range(TraceMin, TraceMax),
                Silicon = rng.Range(TraceMin, TraceMax),
                Cryonite = rng.Range(CryoniteMin, CryoniteMax),
            };
            m.Water = 1.0 - m.Total;
            if (m.Water >= WaterMin && m.Water <= WaterMax) return m;
        }
        var typical = new CometMakeup { Ammonia = 0.15, Carbon = 0.10, Iron = 0.01, Magnesium = 0.01, Silicon = 0.01, Cryonite = 0.01 };
        typical.Water = 1.0 - typical.Total;
        return typical;
    }

    // ------------------------------------------------------------------ the voxel body

    /// <summary>
    /// How much of a body the ore setting for a matter covers at richness 1 (Asteroids/AsteroidOres.cs defaults: the scene can change them,
    /// so shares are estimates). Cryonite is not a body matter yet: this is the figure it would get, like the other rare ones.
    /// </summary>
    public static double AbundanceOf(Matter m)
    {
        switch (m)
        {
            case Matter.Iron: return 0.25;
            case Matter.Silicon: return 0.20;
            case Matter.Carbon: return 0.20;
            case Matter.Magnesium: return 0.15;
            case Matter.Ammonia: return 0.15;
            case Matter.WaterIce: return 0.30;
            case Matter.Cryonite: return 0.08;
            default: return 0.15;
        }
    }

    /// <summary>The ore layers of a body claim rock in palette order, so they go rare and small first, the larger shares last.</summary>
    static readonly Matter[] ClaimOrder = { Matter.Cryonite, Matter.Iron, Matter.Magnesium, Matter.Silicon, Matter.Carbon, Matter.Ammonia };

    /// <summary>
    /// Whether the voxel bodies can hold Cryonite (it needs a body slice: MatterInfo.BodySlice). It cannot today, so a comet's Cryonite share
    /// is rolled but stays out of its voxels (the Water ice fills it); it turns on by itself the day Cryonite gets a slice.
    /// </summary>
    public static bool CryoniteInVoxels => MatterInfo.BodySlice(Matter.Cryonite) >= 0;

    static double ShareOf(CometMakeup m, Matter matter)
    {
        switch (matter)
        {
            case Matter.Iron: return m.Iron;
            case Matter.Magnesium: return m.Magnesium;
            case Matter.Silicon: return m.Silicon;
            case Matter.Carbon: return m.Carbon;
            case Matter.Ammonia: return m.Ammonia;
            case Matter.Cryonite: return m.Cryonite;
            default: return 0.0;
        }
    }

    /// <summary>
    /// The spec of a comet's voxel body: Water ice (slot 0, the bulk, which fills what the rest leave) and the other matters in claim order,
    /// each with the richness that makes its layer cover its share: a layer covers abundance x richness of what the earlier ones left.
    /// </summary>
    public static BodySpec SpecFor(double mass, CometMakeup makeup, ref Rng rng, ulong seed)
    {
        double spacing = BodyResolution.SpacingFor(mass);
        double lump = rng.Range(0.08, 0.16);
        double lumpsPerRadius = rng.Range(0.8, 1.6);
        BodyLayout layout = BodyResolution.LayoutFor(mass, lump, spacing);

        var palette = new List<int> { (int)Matter.WaterIce };
        var richness = new List<float> { 1f };
        double remaining = 1.0;
        foreach (Matter matter in ClaimOrder)
        {
            if (matter == Matter.Cryonite && !CryoniteInVoxels) continue;
            double share = ShareOf(makeup, matter);
            if (share <= 0.0 || remaining <= 0.01) continue;
            double coverage = Math.Min(0.6, share / remaining);
            palette.Add((int)matter);
            richness.Add((float)(coverage / AbundanceOf(matter)));
            remaining -= coverage * remaining;
        }
        return new BodySpec
        {
            mass = (float)mass,
            spacing = (float)spacing,
            bodySize = (float)layout.BodySize,
            radiusFraction = (float)layout.RadiusFraction,
            lumpiness = (float)layout.AmplitudeFraction,
            lumpFrequency = (float)(lumpsPerRadius / layout.RadiusFraction),
            detailLayers = GalaxyRules.DetailLayersFor(lump),
            palette = palette.ToArray(),
            richness = richness.ToArray(),
            worldSeed = "comet-" + seed.ToString("x16"),
        };
    }

    /// <summary>The share of each palette slot a spec gives (an estimate from the ore rules: slot 0 gets what the others leave).</summary>
    public static double[] SharesOf(BodySpec spec)
    {
        var shares = new double[spec.palette.Length];
        double remaining = 1.0;
        for (int i = 1; i < shares.Length; i++)
        {
            double coverage = Math.Max(0.0, Math.Min(0.6, AbundanceOf((Matter)spec.palette[i]) * spec.richness[i]));
            shares[i] = coverage * remaining;
            remaining -= shares[i];
        }
        shares[0] = remaining;
        return shares;
    }

    // ------------------------------------------------------------------ looks

    /// <summary>The coma's radius, in metres.</summary>
    public static double ComaRadius(double bodyRadius) => Math.Max(ComaMinRadius, ComaRadii * bodyRadius);

    /// <summary>
    /// The tails' direction: away from the nearest star (the comet's offset from it, normalized), not behind the motion. With no star around
    /// it is a direction of the comet's own seed.
    /// </summary>
    public static Double3 TailDirection(Double3 starToComet, ulong seed)
    {
        if (starToComet.SqrLength > 1.0) return starToComet.Normalized;
        var rng = new Rng(SeedHash.Combine(seed, 0x5441494C));
        return rng.Direction();
    }

    /// <summary>
    /// The ion tail's length in metres from how far the comet is from the nearest star's surface (NaN: no star known):
    /// TailLengthMin in empty space, up to TailLengthMax within TailNearDistance, easing between.
    /// </summary>
    public static double TailLength(double distanceFromStarSurface)
    {
        if (double.IsNaN(distanceFromStarSurface)) return TailLengthMin;
        double t = (TailFarDistance - Math.Max(0.0, distanceFromStarSurface)) / (TailFarDistance - TailNearDistance);
        t = Math.Max(0.0, Math.Min(1.0, t));
        t = t * t * (3.0 - 2.0 * t);
        return TailLengthMin + (TailLengthMax - TailLengthMin) * t;
    }

    /// <summary>
    /// Where the dust tail's tip is, relative to the comet: along the tail direction for dustLength, bent toward -velocity (only the part of
    /// the velocity square to the tail) by DustCurve of that length.
    /// </summary>
    public static Double3 DustTip(Double3 tailDirection, Double3 velocity, double dustLength)
    {
        Double3 side = -(velocity - tailDirection * velocity.Dot(tailDirection));
        Double3 bend = side.SqrLength > 1e-12 ? side.Normalized * (dustLength * DustCurve) : Double3.Zero;
        return tailDirection * dustLength + bend;
    }

    // ------------------------------------------------------------------ flight

    /// <summary>Whether a comet is forgotten: relative is its position minus the ship's. Moving away and past ForgetRange, or past HardForgetRange.</summary>
    public static bool Forget(Double3 relative, Double3 velocity)
    {
        double d = relative.Length;
        if (d > HardForgetRange) return true;
        return d > ForgetRange && relative.Dot(velocity) > 0.0;
    }

    /// <summary>Whether a comet should be a real body at this distance, given whether it is one now (LiveEnter in, LiveExit out).</summary>
    public static bool ShouldBeLive(double distance, bool isLive) => isLive ? distance <= LiveExit : distance <= LiveEnter;

    /// <summary>Whether the coma, tails and marker are shown at this distance.</summary>
    public static bool Seen(double distance) => distance <= SeenRange;

    /// <summary>How visible a comet is, 0 to 1: it fades in after spawning (age) and out after being touched (secondsSinceTouched, negative if not).</summary>
    public static double Visibility(double age, double secondsSinceTouched)
    {
        double fadeIn = Math.Max(0.0, Math.Min(1.0, age / FadeInSeconds));
        double fadeOut = secondsSinceTouched < 0.0 ? 1.0 : Math.Max(0.0, 1.0 - secondsSinceTouched / TouchFadeSeconds);
        return fadeIn * fadeOut;
    }
}
