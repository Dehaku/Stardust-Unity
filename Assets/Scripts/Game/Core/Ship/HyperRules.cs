using System;
using System.Collections.Generic;

/// <summary>
/// The hyperdrive's numbers and rules (PARTS.md: lets the vessel go really fast, as long as it's on). Plain C#; the Hyperdrive component
/// in Game does the moving.
///
/// The hyperdrive never gives the Rigidbody its speed (CLAUDE.md, rule 8): the ship, and everything travelling with it, is carried through
/// the galaxy by Speed x dt each physics step, and the floating origin follows. Its life is: the player switches it on, it spools up for
/// SpoolSeconds, then the speed ramps to the top over AccelSeconds. Switched off (or dropped by mass lock, power loss or heat), the
/// speed ramps to nothing over DropSeconds, and the ship carries on at the sub-light speed it never lost.
///
/// Drives add up by their blocks: top speed grows with the square root of the blocks (a drive twice as big is about 41% faster, not twice),
/// while the power and the heat grow with the blocks, so a bigger drive is faster but costs more per metre; it is capped at MaxSpeed.
/// With part tiers a drive is always counted as one block for its speed (the Hyperdrive component passes the number of working drives): a
/// higher tier spools up faster (SpoolSecondsAt), draws and heats by its tier, and goes no faster than a tier 1 drive.
/// </summary>
public static class HyperRules
{
    /// <summary>The top speed of one block of drive, in m/s.</summary>
    public const float TopSpeedPerBlock = 2500f;
    /// <summary>No drive goes faster than this, in m/s: the braking distance (and so how far ahead the mass lock must see) grows with the speed.</summary>
    public const float MaxSpeed = 6000f;
    /// <summary>Seconds from switching on to the drive engaging (the part builds up its field; nothing moves yet).</summary>
    public const float SpoolSeconds = 2f;
    /// <summary>Seconds from engaging to the top speed.</summary>
    public const float AccelSeconds = 4f;
    /// <summary>Seconds from the top speed to a stop: the ramp down when the player switches off, or the drive drops out.</summary>
    public const float DropSeconds = 2f;
    /// <summary>The speed under which the drive counts as stopped, in m/s.</summary>
    public const float StoppedSpeed = 1f;

    /// <summary>Extra distance the mass lock looks ahead of the braking distance, in metres.</summary>
    public const double LookaheadMargin = 150.0;

    /// <summary>
    /// Seconds from switching on to the drive engaging, for the best working drive of this tier: the spool time divided by the tier (a tier 10
    /// drive spools in a fifth of a second). A higher tier spools faster but is no faster: see <see cref="TopSpeed"/>, where a drive counts as one block however big.
    /// </summary>
    public static float SpoolSecondsAt(int tier) => SpoolSeconds / Math.Max(1, tier);

    /// <summary>The top speed of drives with this many working blocks together, in m/s (0 with none).</summary>
    public static float TopSpeed(int blocks) => blocks <= 0 ? 0f : Math.Min(MaxSpeed, TopSpeedPerBlock * (float)Math.Sqrt(blocks));

    /// <summary>How fast the speed climbs, in m/s per second.</summary>
    public static float Acceleration(float topSpeed) => Math.Max(TopSpeedPerBlock, topSpeed) / AccelSeconds;

    /// <summary>How fast the speed falls when the drive is dropping, in m/s per second.</summary>
    public static float Deceleration(float topSpeed) => Math.Max(TopSpeedPerBlock, topSpeed) / DropSeconds;

    /// <summary>
    /// The speed after one step. Wanted: it climbs toward the top speed (and falls toward it if it is over, say a drive shut down). Not
    /// wanted: it falls to nothing.
    /// </summary>
    public static float Step(float speed, float topSpeed, bool wanted, float dt)
    {
        float target = wanted ? topSpeed : 0f;
        if (speed < target) return Math.Min(target, speed + Acceleration(topSpeed) * dt);
        return Math.Max(target, speed - Deceleration(topSpeed) * dt);
    }

    /// <summary>The distance the drive covers while it brakes from this speed to a stop, in metres.</summary>
    public static double BrakingDistance(float speed, float topSpeed)
    {
        float decel = Deceleration(topSpeed);
        return (double)speed * speed / (2.0 * decel);
    }

    /// <summary>
    /// How far ahead the mass lock must look at this speed: the braking distance from the speed the next step reaches, plus the margin and a
    /// couple of steps of travel.
    /// </summary>
    public static double Lookahead(float speed, float topSpeed, bool wanted, float dt)
    {
        float next = Step(speed, topSpeed, wanted, dt);
        return BrakingDistance(next, topSpeed) + LookaheadMargin + 2.0 * next * dt;
    }

    /// <summary>
    /// How long a straight trip of this length takes with a drive of this top speed, from switching on to the stop: the spool, the climb to
    /// the top speed, the cruise and the ramp down (the drive is switched off one braking distance before the end). A trip too short for
    /// the top speed never reaches it.
    /// </summary>
    public static double TripSeconds(double distance, float topSpeed)
    {
        double climb = topSpeed * AccelSeconds / 2.0, brake = topSpeed * DropSeconds / 2.0;
        if (distance >= climb + brake) return SpoolSeconds + AccelSeconds + DropSeconds + (distance - climb - brake) / topSpeed;
        // Never gets to the top: climbs at the acceleration, then brakes at the deceleration, meeting at the peak.
        double a = Acceleration(topSpeed), d = Deceleration(topSpeed);
        double peak = Math.Sqrt(2.0 * distance * a * d / (a + d));
        return SpoolSeconds + peak / a + peak / d;
    }

    /// <summary>The direction of travel turned toward the ship's facing by an exponential follow, in the usual form: the share to turn this step.</summary>
    public static float FollowShare(float sharpness, float dt) => 1f - (float)Math.Exp(-sharpness * dt);

    /// <summary>A hyperdrive's heat while it runs, per block, in kW (tuned so a ship with its radiators blocked can make about a 40 km trip).</summary>
    public static float HeatKW(int blocks) => PartHeat.HyperKW * blocks;

    /// <summary>A hyperdrive's electricity while it runs, per block, in kW.</summary>
    public static float PowerKW(int blocks) => PartDef.HyperdrivePowerUse * blocks;
}

/// <summary>What a place is that the mass lock keeps the hyperdrive away from.</summary>
public enum LockKind
{
    Station,
    Asteroid,
    Moon,
    Planet,
    /// <summary>A star: not solid, but the drive stops short of its surface and hard altitude (Star.ClearRadius) plus a margin.</summary>
    Star,
    /// <summary>Anything else solid.</summary>
    Object,
    /// <summary>Not solid: the sectors ahead are still being scanned for asteroids, so the way isn't known to be clear.</summary>
    Scanning,
    /// <summary>A gas giant: not solid, but the drive stops short of its clear zone (GasGiant.ClearRadius: cloud tops, atmosphere and 1 km) plus a margin.</summary>
    GasGiant,
}

/// <summary>
/// A round place the hyperdrive keeps clear of: a solid reaching Reach metres from Centre, and Safe more metres beyond that. The hyperdrive
/// may not engage inside, and drops out so as to stop outside it.
/// </summary>
public readonly struct LockZone
{
    public readonly GalacticPosition Centre;
    public readonly double Reach;
    public readonly double Safe;
    public readonly LockKind Kind;

    public LockZone(GalacticPosition centre, double reach, double safe, LockKind kind)
    {
        Centre = centre; Reach = reach; Safe = safe; Kind = kind;
    }

    /// <summary>Metres from a place to the solid's surface (negative inside it).</summary>
    public double Surface(GalacticPosition from) => (Centre - from).Length - Reach;

    /// <summary>Metres from a place to the edge of the zone (negative inside it).</summary>
    public double Gap(GalacticPosition from) => (Centre - from).Length - Reach - Safe;

    /// <summary>
    /// Metres along a ray from this place, in this direction (a unit vector), to where it enters the zone: 0 if it starts inside, infinity if
    /// it doesn't reach the zone within MaxDistance.
    /// </summary>
    public double Entry(GalacticPosition from, Double3 direction, double maxDistance)
    {
        Double3 toCentre = Centre - from;
        double radius = Reach + Safe;
        double c = toCentre.SqrLength - radius * radius;
        if (c <= 0.0) return 0.0;
        double along = toCentre.Dot(direction);
        if (along <= 0.0) return double.PositiveInfinity; // moving away
        double closest = toCentre.SqrLength - along * along; // squared distance from the centre to the ray
        double disc = radius * radius - closest;
        if (disc < 0.0) return double.PositiveInfinity;
        double entry = along - Math.Sqrt(disc);
        return entry <= maxDistance ? Math.Max(0.0, entry) : double.PositiveInfinity;
    }
}

/// <summary>The mass lock's verdict: the nearest zone a ray meets, if any.</summary>
public readonly struct LockVerdict
{
    public readonly bool Locked;
    /// <summary>Metres along the ray to the zone's edge (0 when inside it).</summary>
    public readonly double Distance;
    /// <summary>Metres from the start to the solid's surface (what the player is told).</summary>
    public readonly double Surface;
    public readonly LockKind Kind;
    /// <summary>The start is inside the zone already.</summary>
    public bool Inside => Locked && Distance <= 0.0;

    public LockVerdict(double distance, double surface, LockKind kind)
    {
        Locked = true; Distance = distance; Surface = surface; Kind = kind;
    }

    public static LockVerdict Clear => default;

    public string Describe() => !Locked ? "Clear" : Kind + " " + (Surface < 1000.0 ? Math.Max(0.0, Math.Round(Surface)).ToString("0") + " m" : (Surface / 1000.0).ToString("0.0") + " km");
}

/// <summary>
/// The mass lock (PARTS.md has none: the lead's rule): the hyperdrive won't engage within a safe distance of anything solid, and drops out so
/// that it has stopped before it gets there. All in galactic doubles: nothing here knows about Unity's positions.
/// </summary>
public static class MassLock
{
    /// <summary>The station's reach is its own size; this much more is kept clear (stations are small: a ship drops out a couple of
    /// hundred metres off, with the look-ahead's margin).</summary>
    public const double StationSafe = 100.0;
    /// <summary>Clear distance kept from a hand-placed home body that is parked away from the scene's physics.</summary>
    public const double AsteroidSafe = 300.0;
    /// <summary>Clear distance kept from a live asteroid the physics sees (the generator's asteroids have their own: AsteroidScan.Clearance).</summary>
    public const double LiveRockSafe = AsteroidScan.ClearanceBase;
    /// <summary>Clear distance kept past a moon's surface: none (the lead's rule: its stand-in sphere is the zone).</summary>
    public const double MoonSafe = 0.0;
    /// <summary>Clear distance kept past a planet's surface (its stand-in sphere), in metres.</summary>
    public const double PlanetSafe = 100.0;
    /// <summary>Clear distance kept past a star's clear zone (its radius plus hard altitude), in metres: the drive stops outside the zone, never in it.</summary>
    public const double StarSafe = 300.0;
    /// <summary>Clear distance kept past a gas giant's clear zone, in metres.</summary>
    public const double GiantSafe = 300.0;

    public static double SafeFor(LockKind kind)
    {
        switch (kind)
        {
            case LockKind.Moon: return MoonSafe;
            case LockKind.Planet: return PlanetSafe;
            case LockKind.Station: return StationSafe;
            case LockKind.Star: return StarSafe;
            case LockKind.GasGiant: return GiantSafe;
            default: return AsteroidSafe;
        }
    }

    /// <summary>The nearest zone a ray from here meets within this distance, or Clear. A zone this place is inside counts as 0.</summary>
    public static LockVerdict Look(GalacticPosition from, Double3 direction, double lookahead, IReadOnlyList<LockZone> zones)
    {
        bool found = false;
        double best = double.PositiveInfinity, surface = 0.0;
        LockKind kind = LockKind.Object;
        for (int i = 0; i < zones.Count; i++)
        {
            double entry = zones[i].Entry(from, direction, lookahead);
            if (double.IsPositiveInfinity(entry) || entry >= best) continue;
            found = true;
            best = entry;
            surface = zones[i].Surface(from);
            kind = zones[i].Kind;
        }
        return found ? new LockVerdict(best, surface, kind) : LockVerdict.Clear;
    }

    /// <summary>
    /// A star as a zone: its surface is the solid (so the distance told to the player is to the star), and the hard altitude plus StarSafe is
    /// kept clear past it, so the drive stops outside the star's clear zone, where nothing else is generated and the heat is hard.
    /// </summary>
    public static LockZone OfStar(Star star) =>
        new LockZone(star.Centre, star.Radius, star.Def.HardAltitude + StarSafe, LockKind.Star);

    /// <summary>
    /// A gas giant as a zone: its cloud tops are the solid (so the distance told to the player is to the giant), and the atmosphere, the 1 km
    /// of clear margin and GiantSafe are kept clear past them, so the drive stops outside the giant's clear zone (GasGiant.ClearRadius).
    /// </summary>
    public static LockZone OfGiant(GasGiant giant) =>
        new LockZone(giant.Centre, giant.Radius, GasGiant.AtmosphereHeight + GasGiant.ClearMargin + GiantSafe, LockKind.GasGiant);

    /// <summary>
    /// A moon or planet as a zone: the sphere its far stand-in is drawn as (the body's mean surface, the radius of its Mass: BodyResolution.RadiusOfMass),
    /// and its kind's safe distance past it (none for a moon, PlanetSafe for a planet). Peaks above the mean surface are left to the physics look
    /// (HyperPhysicsLook), which sees the real ground once the body is loaded.
    /// </summary>
    public static LockZone OfBigBody(GeneratedAsteroid body)
    {
        LockKind kind = BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet ? LockKind.Planet : LockKind.Moon;
        return new LockZone(body.Position, BodyResolution.RadiusOfMass(body.Mass), SafeFor(kind), kind);
    }
}
