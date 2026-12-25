using System;
using System.Collections.Generic;

/// <summary>What travels in one orbit of a solar system.</summary>
public enum LaneKind { Planet, GasGiant, Belt }

/// <summary>
/// One orbit of a solar system: a circle round the star. Nothing moves along it: it says where its planet or giant was put, and where its belt runs.
/// </summary>
public sealed class SystemLane
{
    public readonly LaneKind Kind;
    /// <summary>From the star's centre, in metres.</summary>
    public readonly double Radius;
    /// <summary>What is in it stays within this of the circle (its moons and clear zone too), so two lanes never meet.</summary>
    public readonly double HalfWidth;
    /// <summary>Two unit vectors at right angles that the circle turns through. A planet sits at U.</summary>
    public Double3 U, V;
    /// <summary>A Belt lane's belt.</summary>
    public AsteroidBelt Belt;

    public SystemLane(LaneKind kind, double radius, double halfWidth) { Kind = kind; Radius = radius; HalfWidth = halfWidth; }

    /// <summary>A point of the circle, from the star's centre.</summary>
    public Double3 At(double angle) => (U * Math.Cos(angle) + V * Math.Sin(angle)) * Radius;
}

/// <summary>
/// A ring of asteroids round a star: hundreds of overlapping round clumps strung along a circle, thick here and thin there, with gaps to fly through.
/// The asteroids themselves are the field generator's (GalaxyLayout hands it a field made of the clumps that reach into a field cell).
/// </summary>
public sealed class AsteroidBelt
{
    /// <summary>The ring reaches this far in and out of its circle, and this far above and below it, in metres.</summary>
    public const double HalfWidth = 5000.0, HalfThickness = 2100.0;
    /// <summary>One clump is tried for every this many metres of the circle.</summary>
    public const double LobeSpacing = 750.0;
    public const double MinLobe = 700.0, MaxLobe = 1500.0;
    /// <summary>The share of the ring that is gaps, about.</summary>
    public const double GapShare = 0.22;
    /// <summary>How thick with asteroids the middle of a clump is, against a field's.</summary>
    public const double Density = 0.6;

    /// <summary>The clumps, from the star's centre. Strung the first time they are asked for (a map asks for hundreds of systems, and draws the clumps of the near ones only). Safe from any thread.</summary>
    public FieldLobe[] Lobes => lobes ?? (lobes = String()); // two threads at once make the same ones
    volatile FieldLobe[] lobes;
    /// <summary>The clumps have been strung (tests).</summary>
    public bool Strung => lobes != null;
    public readonly double Radius;
    readonly ulong hash;
    readonly Double3 u, v;

    public AsteroidBelt(ulong hash, SystemLane lane)
    {
        this.hash = hash;
        Radius = lane.Radius; u = lane.U; v = lane.V;
    }

    FieldLobe[] String()
    {
        Double3 up = SolarSystem.Cross(u, v);
        var rng = new Rng(hash);
        int tries = Math.Max(24, (int)(2.0 * Math.PI * Radius / LobeSpacing));
        // How thick the ring is, all the way round: random heights at evenly spaced points, eased between. Below GapShare is a gap.
        int knots = Math.Max(8, tries / 14);
        var thick = new double[knots];
        for (int i = 0; i < knots; i++) thick[i] = rng.NextDouble();
        var made = new List<FieldLobe>(tries);
        for (int i = 0; i < tries; i++)
        {
            double turn = (i + rng.NextDouble()) / tries;
            double wide = rng.Range(-1.0, 1.0) + rng.Range(-1.0, 1.0), high = rng.Range(-1.0, 1.0), size = rng.NextDouble();
            double at = turn * knots;
            int k = (int)at;
            double t = at - k;
            t = t * t * (3.0 - 2.0 * t);
            double here = thick[k % knots] + (thick[(k + 1) % knots] - thick[k % knots]) * t;
            if (here < GapShare) continue;
            double radius = MinLobe + (MaxLobe - MinLobe) * size * (0.5 + 0.5 * here);
            double angle = turn * 2.0 * Math.PI;
            Double3 outward = u * Math.Cos(angle) + v * Math.Sin(angle);
            made.Add(new FieldLobe(outward * (Radius + wide * 0.5 * (HalfWidth - MaxLobe)) + up * (high * (HalfThickness - MaxLobe)), radius));
        }
        return made.ToArray();
    }
}

/// <summary>
/// One solar system, worked out from the galaxy seed and its system cell alone: a star, and round it, in one flat plane like ours, small rocky
/// planets, a belt of asteroids, then gas giants, and often a second belt far out. Planets have moons, giants a family of them. Nothing moves.
/// About one system cell in ten has no star: a planet or a giant adrift on its own, with its moons.
///
/// Its lanes are laid from the star outward, each clear of the last by LaneGap, so nothing in one can touch anything in another. A planet then takes
/// the first of a number of random places along its circle that fits (Fits, OrbitTries); a lane nothing fits in is dropped.
///
/// Home's system is built round what was always at home: its star, home planet and moon are the ones the seed gives any galaxy (StarLayout,
/// BigBodyLayout), and the plane goes through them. It always has a belt and both kinds of gas giant beyond it.
///
/// Its moons and planets are made the first time they are asked for (a map asks for many systems' stars and giants only). Safe from any thread.
/// </summary>
public sealed class SolarSystem
{
    // ---- lanes, metres
    /// <summary>The furthest lane from its star.</summary>
    public const double MaxOrbit = 175000.0;
    /// <summary>The first lane's inside is this far past the star's clear zone.</summary>
    public const double FirstGap = 4000.0;
    public const double LaneGap = 2500.0;
    /// <summary>Half the width of the lane of a planet with moons, and of one without.</summary>
    public const double PlanetHalf = 9000.0, BarePlanetHalf = 3500.0;
    /// <summary>How far past a giant's clear zone its moons go.</summary>
    public const double GiantMoonReach = 9000.0;
    /// <summary>How much further than it must be a lane may be, as a share of its radius.</summary>
    public const double Spread = 0.22, HomeSpread = 0.05;
    /// <summary>A planet sits up to this share of its distance above or below the system's plane (more past the belt, so the way there passes over or under it).</summary>
    public const double Tilt = 0.03, OuterTiltMin = 0.035, OuterTiltMax = 0.07;
    /// <summary>Everything of a system stays this far inside its cell.</summary>
    public const double EdgeMargin = 16000.0;

    // ---- moons, metres
    public const double MoonGap = 700.0;
    public const double PlanetMoonMin = 1500.0, PlanetMoonMax = 2600.0, PlanetMoonStepMin = 1000.0, PlanetMoonStepMax = 1900.0;
    public const double GiantMoonMin = 1000.0, GiantMoonMax = 2500.0, GiantMoonStepMin = 900.0, GiantMoonStepMax = 1900.0;
    public const int MaxGiants = 4, MostMoons = 6;

    const int OrbitTries = 200;
    /// <summary>Ids: a planet and its moons take the indices from BigBodyLayout.FirstIndex + GroupSize x their group. Home's own planet and moon are group 0.</summary>
    const int GroupSize = 8;

    public readonly long Seed;
    /// <summary>The system cell (SolarSystems.CellOf).</summary>
    public readonly Long3 Cell;
    /// <summary>Null in a cell without one.</summary>
    public readonly Star Star;
    public readonly GasGiant[] Giants;
    public readonly SystemLane[] Lanes;
    /// <summary>The star, or where the lone planet or giant is.</summary>
    public readonly GalacticPosition Centre;
    /// <summary>From the star to the outside of its last lane (0 with none).</summary>
    public readonly double Edge;
    /// <summary>The way up from the plane the planets are in.</summary>
    public readonly Double3 Up;

    readonly object gate = new object();
    readonly List<PlannedPlanet> planned = new List<PlannedPlanet>();
    readonly GeneratedAsteroid homePlanet;
    readonly GeneratedAsteroid[] homeBodies = Array.Empty<GeneratedAsteroid>();
    GeneratedAsteroid[] bodies;
    Dictionary<Long3, GeneratedAsteroid[]> byCell;
    Dictionary<Long3, List<FieldLobe>> beltByCell;

    static readonly GeneratedAsteroid[] NoBodies = new GeneratedAsteroid[0];

    /// <summary>A planet's numbers and place, kept until its bodies are asked for.</summary>
    struct PlannedPlanet { public int Group; public GalacticPosition At; public double Shrink; }

    public static Double3 Cross(Double3 a, Double3 b) => new Double3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>A unit vector at right angles to a unit vector, turned about it by an angle.</summary>
    static Double3 Across(Double3 axis, double angle)
    {
        Double3 a = Cross(axis, Math.Abs(axis.X) < 0.7 ? new Double3(1, 0, 0) : new Double3(0, 1, 0)).Normalized;
        return a * Math.Cos(angle) + Cross(axis, a) * Math.Sin(angle);
    }

    // ------------------------------------------------------------------ laying it out

    public SolarSystem(long seed, Long3 cell)
    {
        Seed = seed; Cell = cell;
        bool home = cell == Long3.Zero;
        var starCell = new Long3(cell.X * SolarSystems.StarCells, cell.Y * SolarSystems.StarCells, cell.Z * SolarSystems.StarCells);
        Star = StarLayout.RolledStar(seed, starCell, SolarSystems.StarChance);
        var rng = new Rng(SeedHash.Hash(seed, 0x53595354454D, cell.X, cell.Y, cell.Z)); // "SYSTEM"
        var giants = new List<GasGiant>();
        var lanes = new List<SystemLane>();
        Up = rng.Direction();
        if (Star == null)
        {
            Giants = Adrift(ref rng, starCell, out Centre);
            Lanes = Array.Empty<SystemLane>();
            return;
        }
        Centre = Star.Centre;

        double inside = Star.ClearRadius + FirstGap, spread = home ? HomeSpread : Spread;
        int planets, giantsWanted;
        bool belt = true, outerBelt = rng.Chance(0.45);
        if (home)
        {
            homeBodies = BigBodyLayout.HomeBodies(seed);
            Double3 toHome = default;
            foreach (GeneratedAsteroid body in homeBodies)
                if (BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet) { homePlanet = body; toHome = body.Position - Centre; break; }
            if (toHome.SqrLength < 1.0) toHome = GalacticPosition.Zero - Centre; // no home planet (never seen): the plane goes through the start
            double distance = toHome.Length;
            var lane = new SystemLane(LaneKind.Planet, distance, PlanetHalf) { U = toHome / distance };
            Up = Across(lane.U, rng.Range(0.0, 2.0 * Math.PI));
            lane.V = Cross(Up, lane.U);
            // One planet nearer the sun than home, when there is room for it.
            double nearest = inside + BarePlanetHalf, furthest = distance - PlanetHalf - LaneGap - BarePlanetHalf;
            if (furthest > nearest) AddPlanet(ref rng, lanes, rng.Range(nearest, furthest), BarePlanetHalf, 1, false);
            lanes.Add(lane);
            inside = distance + PlanetHalf;
            planets = 1; giantsWanted = 2;
        }
        else if (Star.Kind == StarKind.NeutronStar) { planets = rng.Range(0, 3); giantsWanted = rng.Range(0, 2); } // what was left of one
        else
        {
            planets = rng.Range(1, 5);
            belt = rng.Chance(0.8);
            giantsWanted = Star.Kind == StarKind.RedDwarf ? rng.Range(0, 3) : rng.Range(1, 4);
        }

        int group = 2; // 0 is home's, 1 the planet inside its orbit
        bool first = true;
        for (int i = 0; i < planets; i++, group++, first = false)
        {
            double half = first && !home ? BarePlanetHalf : PlanetHalf; // the first is too near the star to have kept its moons
            if (NextLane(ref rng, ref inside, half, spread, out double r)) AddPlanet(ref rng, lanes, r, half, group, false);
        }
        if (belt) AddBelt(ref rng, lanes, ref inside, spread, 1);
        for (int i = 0; i < giantsWanted; i++)
        {
            // Hydrogen giants nearer, Ice giants further out. Home has one of each.
            GasGiantKind kind = home ? (i == 0 ? GasGiantKind.Hydrogen : GasGiantKind.Ice) : rng.Chance(i == 0 ? 0.8 : i == 1 ? 0.45 : 0.15) ? GasGiantKind.Hydrogen : GasGiantKind.Ice;
            AddGiant(ref rng, lanes, giants, kind, ref inside, spread);
        }
        if (outerBelt) AddBelt(ref rng, lanes, ref inside, spread, 2);
        else if (!home && rng.Chance(0.5) && NextLane(ref rng, ref inside, PlanetHalf, spread, out double last)) AddPlanet(ref rng, lanes, last, PlanetHalf, group, true);

        Giants = giants.ToArray();
        Lanes = lanes.ToArray();
        foreach (SystemLane l in Lanes) Edge = Math.Max(Edge, l.Radius + l.HalfWidth);
    }

    /// <summary>The next lane out: as near as it may be plus a random bit more. False when it would be past MaxOrbit.</summary>
    static bool NextLane(ref Rng rng, ref double inside, double half, double spread, out double radius)
    {
        double least = inside + LaneGap + half;
        radius = Math.Min(MaxOrbit, least + least * spread * rng.NextDouble());
        if (least > MaxOrbit) return false;
        inside = radius + half;
        return true;
    }

    void AddBelt(ref Rng rng, List<SystemLane> lanes, ref double inside, double spread, int number)
    {
        double before = inside;
        if (!NextLane(ref rng, ref inside, AsteroidBelt.HalfWidth, spread, out double r)) return;
        // The whole ring has to be inside the cell.
        if ((Centre - SolarSystems.CentreOf(Cell)).MaxAbs + r + AsteroidBelt.HalfWidth > SolarSystems.CellSize * 0.5 - EdgeMargin) { inside = before; return; }
        var lane = new SystemLane(LaneKind.Belt, r, AsteroidBelt.HalfWidth) { U = Across(Up, 0.0) };
        lane.V = Cross(Up, lane.U);
        lane.Belt = new AsteroidBelt(SeedHash.Hash(Seed, 0x42454C54, Cell.X, Cell.Y, Cell.Z) + (ulong)number, lane);
        lanes.Add(lane);
    }

    void AddPlanet(ref Rng rng, List<SystemLane> lanes, double radius, double half, int group, bool outer)
    {
        // Room for its satellites and its own ground inside one field cell, as every galaxy's planets have (AsteroidGenerator.SatellitesOfCell).
        double shrink = 1.0;
        for (int round = 0; round < 3; round++, shrink *= 0.35)
        {
            double reach = BigBodyLayout.TraitsFor(HashOf(group * GroupSize), BigBodyKind.Planet, shrink).Reach;
            if (!FindPlace(ref rng, radius, reach, true, outer, out GalacticPosition at)) continue;
            planned.Add(new PlannedPlanet { Group = group, At = at, Shrink = shrink });
            lanes.Add(LaneThrough(LaneKind.Planet, at, half));
            return;
        }
    }

    void AddGiant(ref Rng rng, List<SystemLane> lanes, List<GasGiant> giants, GasGiantKind kind, ref double inside, double spread)
    {
        if (giants.Count >= MaxGiants) return;
        GasGiantKindDef def = GasGiantKindDef.Of(kind);
        double size = rng.Range(def.MinRadius, def.MaxRadius), clear = size + GasGiant.AtmosphereHeight + GasGiant.ClearMargin, half = clear + GiantMoonReach;
        double before = inside;
        if (!NextLane(ref rng, ref inside, half, spread, out double r)) return;
        if (!FindPlace(ref rng, r, half, false, true, out GalacticPosition at)) { inside = before; return; }
        giants.Add(MakeGiant(ref rng, kind, size, at, giants.Count));
        lanes.Add(LaneThrough(LaneKind.GasGiant, at, half));
    }

    GasGiant MakeGiant(ref Rng rng, GasGiantKind kind, double size, GalacticPosition at, int number)
    {
        // Its poles lean from the system's up by up to about 35 degrees; its moons go round its middle.
        Double3 axis = (Up + rng.Direction() * rng.Range(0.0, 0.6)).Normalized;
        double he3 = kind == GasGiantKind.Hydrogen ? rng.Range(0.002, 0.005) : 0.002;
        return GasGiantLayout.Make(Seed, StarLayout.CellOf(at), number, kind, at, size, axis, rng.Range(8, 13), (int)(rng.NextULong() & 0x7FFFFFFF), he3);
    }

    SystemLane LaneThrough(LaneKind kind, GalacticPosition at, double half)
    {
        Double3 to = at - Centre;
        double r = to.Length;
        var lane = new SystemLane(kind, r, half) { U = to / r };
        lane.V = Cross(Up, lane.U).Normalized;
        return lane;
    }

    /// <summary>A place on a circle round the star, a little off the plane, inside the system's cell and, for a planet, well inside its field cell.</summary>
    bool FindPlace(ref Rng rng, double radius, double reach, bool inFieldCell, bool outer, out GalacticPosition at)
    {
        Double3 u = Across(Up, 0.0), v = Cross(Up, u);
        for (int i = 0; i < OrbitTries; i++)
        {
            double angle = rng.Range(0.0, 2.0 * Math.PI);
            double high = outer ? rng.Range(OuterTiltMin, OuterTiltMax) * (rng.Chance(0.5) ? 1.0 : -1.0) : rng.Range(-Tilt, Tilt);
            Double3 way = ((u * Math.Cos(angle) + v * Math.Sin(angle)) + Up * high).Normalized;
            at = Centre + way * radius;
            if (Fits(at, reach, inFieldCell)) return true;
        }
        at = default;
        return false;
    }

    bool Fits(GalacticPosition at, double reach, bool inFieldCell)
    {
        if ((at - SolarSystems.CentreOf(Cell)).MaxAbs + reach > SolarSystems.CellSize * 0.5 - EdgeMargin) return false;
        if (!inFieldCell) return true;
        Double3 local = at - BigBodyLayout.CellCentreOf(BigBodyLayout.CellOf(at));
        return local.MaxAbs + reach + BigBodyLayout.EdgeKeepOut <= BigBodyLayout.CellHalf;
    }

    /// <summary>A cell with no star: a giant, or a planet, on its own near the middle.</summary>
    GasGiant[] Adrift(ref Rng rng, Long3 starCell, out GalacticPosition at)
    {
        GalacticPosition middle = SolarSystems.CentreOf(Cell);
        if (rng.Chance(0.6))
        {
            GasGiantKind kind = rng.Chance(0.5) ? GasGiantKind.Hydrogen : GasGiantKind.Ice;
            GasGiantKindDef def = GasGiantKindDef.Of(kind);
            double size = rng.Range(def.MinRadius, def.MaxRadius);
            at = middle + rng.Direction() * rng.Range(0.0, 60000.0);
            return new[] { MakeGiant(ref rng, kind, size, at, 0) };
        }
        double reach = BigBodyLayout.TraitsFor(HashOf(GroupSize), BigBodyKind.Planet, 0.35).Reach;
        at = middle;
        for (int i = 0; i < OrbitTries; i++)
        {
            at = middle + rng.Direction() * rng.Range(0.0, 60000.0);
            if (!Fits(at, reach, true)) continue;
            planned.Add(new PlannedPlanet { Group = 1, At = at, Shrink = 0.35 });
            break;
        }
        return Array.Empty<GasGiant>();
    }

    // ------------------------------------------------------------------ planets and moons

    ulong HashOf(int slot) => SeedHash.Hash(Seed, Cell.X, Cell.Y, Cell.Z, 0x53594200000L + slot);

    /// <summary>Every planet and moon of the system.</summary>
    public GeneratedAsteroid[] Bodies
    {
        get
        {
            lock (gate)
            {
                if (bodies != null) return bodies;
                var made = new List<GeneratedAsteroid>(homeBodies);
                foreach (PlannedPlanet p in planned)
                {
                    int slot = p.Group * GroupSize;
                    BigBodyLayout.Traits t = BigBodyLayout.TraitsFor(HashOf(slot), BigBodyKind.Planet, p.Shrink);
                    GeneratedAsteroid planet = BigBodyLayout.Build(slot, t, p.At);
                    made.Add(planet);
                    bool bare = p.Group == 1 && Star != null || p.Group == 2 && Cell != Long3.Zero && Star != null; // the lanes with no room for moons
                    if (bare) continue;
                    var rng = new Rng(SeedHash.Combine(t.Hash, 0x4D4F4F4E53)); // "MOONS"
                    double roll = rng.NextDouble();
                    int moons = roll < 0.2 ? 0 : roll < 0.55 ? 1 : roll < 0.85 ? 2 : 3;
                    Double3 axis = (Up + rng.Direction() * rng.Range(0.0, 0.5)).Normalized;
                    double start = t.Reach + rng.Range(PlanetMoonMin, PlanetMoonMax);
                    AddMoons(ref rng, made, slot, p.At, axis, moons, start, PlanetMoonStepMin, PlanetMoonStepMax, PlanetHalf - 500.0, 0.0);
                }
                for (int g = 0; g < Giants.Length; g++)
                {
                    GasGiant giant = Giants[g];
                    int slot = (16 + g) * GroupSize;
                    var rng = new Rng(SeedHash.Combine(HashOf(slot), 0x4D4F4F4E53));
                    int moons = giant.Kind == GasGiantKind.Hydrogen ? rng.Range(3, MostMoons + 1) : rng.Range(2, MostMoons);
                    double start = giant.ClearRadius + rng.Range(GiantMoonMin, GiantMoonMax);
                    // A giant's moons run bigger than a planet's.
                    AddMoons(ref rng, made, slot, giant.Centre, giant.SpinAxis, moons, start, GiantMoonStepMin, GiantMoonStepMax, giant.ClearRadius + GiantMoonReach - 500.0, 0.35);
                }
                return bodies = made.ToArray();
            }
        }
    }

    /// <summary>Moons on circles round a planet or giant, each further out than the last, all near one plane, and never past Most.</summary>
    void AddMoons(ref Rng rng, List<GeneratedAsteroid> into, int slot, GalacticPosition round, Double3 axis, int count, double start, double stepMin, double stepMax, double most, double leastMass)
    {
        Double3 u = Across(axis, 0.0), v = Cross(axis, u);
        double edge = start;
        for (int m = 1; m <= count; m++)
        {
            double angle = rng.Range(0.0, 2.0 * Math.PI), high = rng.Range(-0.08, 0.08), step = rng.Range(stepMin, stepMax);
            BigBodyLayout.Traits t = BigBodyLayout.TraitsFor(HashOf(slot + m), BigBodyKind.Moon, 1.0, leastMass);
            double distance = edge + t.Reach;
            if (distance + t.Reach > most) return;
            Double3 way = ((u * Math.Cos(angle) + v * Math.Sin(angle)) + axis * high).Normalized;
            into.Add(BigBodyLayout.Build(slot + m, t, round + way * distance));
            edge = distance + t.Reach + Math.Max(MoonGap, step);
        }
    }

    /// <summary>The planets and moons whose centre is in a field cell, by id.</summary>
    public GeneratedAsteroid[] BodiesIn(Long3 fieldCell)
    {
        lock (gate)
        {
            if (byCell == null)
            {
                var lists = new Dictionary<Long3, List<GeneratedAsteroid>>();
                foreach (GeneratedAsteroid body in Bodies)
                {
                    Long3 at = BigBodyLayout.CellOf(body.Position);
                    if (!lists.TryGetValue(at, out List<GeneratedAsteroid> list)) lists[at] = list = new List<GeneratedAsteroid>();
                    list.Add(body);
                }
                byCell = new Dictionary<Long3, GeneratedAsteroid[]>();
                foreach (KeyValuePair<Long3, List<GeneratedAsteroid>> pair in lists)
                {
                    pair.Value.Sort((a, b) => a.Id.Index.CompareTo(b.Id.Index));
                    byCell[pair.Key] = pair.Value.ToArray();
                }
            }
            return byCell.TryGetValue(fieldCell, out GeneratedAsteroid[] found) ? found : NoBodies;
        }
    }

    // ------------------------------------------------------------------ belts

    /// <summary>The belts' clumps that reach into a field cell, from the star's centre, or null.</summary>
    public List<FieldLobe> BeltIn(Long3 fieldCell)
    {
        lock (gate)
        {
            if (beltByCell == null)
            {
                beltByCell = new Dictionary<Long3, List<FieldLobe>>();
                foreach (SystemLane lane in Lanes)
                {
                    if (lane.Belt == null) continue;
                    foreach (FieldLobe lobe in lane.Belt.Lobes)
                    {
                        GalacticPosition at = Centre + lobe.Offset;
                        var span = new Double3(lobe.Radius, lobe.Radius, lobe.Radius);
                        Long3 lo = BigBodyLayout.CellOf(at - span), hi = BigBodyLayout.CellOf(at + span);
                        for (long x = lo.X; x <= hi.X; x++)
                            for (long y = lo.Y; y <= hi.Y; y++)
                                for (long z = lo.Z; z <= hi.Z; z++)
                                {
                                    var cell = new Long3(x, y, z);
                                    if (!Reaches(cell, at, lobe.Radius)) continue;
                                    if (!beltByCell.TryGetValue(cell, out List<FieldLobe> list)) beltByCell[cell] = list = new List<FieldLobe>();
                                    list.Add(lobe);
                                }
                    }
                }
            }
            return beltByCell.TryGetValue(fieldCell, out List<FieldLobe> found) ? found : null;
        }
    }

    static bool Reaches(Long3 fieldCell, GalacticPosition at, double radius)
    {
        Double3 d = at - BigBodyLayout.CellCentreOf(fieldCell);
        double x = Math.Max(0.0, Math.Abs(d.X) - BigBodyLayout.CellHalf), y = Math.Max(0.0, Math.Abs(d.Y) - BigBodyLayout.CellHalf), z = Math.Max(0.0, Math.Abs(d.Z) - BigBodyLayout.CellHalf);
        return x * x + y * y + z * z < radius * radius;
    }
}

/// <summary>
/// The galaxy's solar systems (user, 2026-12-24). Space is cut into system cells of StarCells x StarCells x StarCells star cells (390 km), the home one
/// round galactic zero, each with one system well inside it.
///
/// Only galaxies made since then have them: Uses says so from the seed itself (NewSeed marks it), because every other galaxy has saves in it, and
/// must stay exactly as it was. In those, stars, giants, planets and moons are scattered on their own (StarLayout, GasGiantLayout, BigBodyLayout),
/// and nothing here is ever asked. Those three and GalaxyLayout ask here for a marked seed, so whoever asks them need not care which it is.
///
/// Systems are kept once worked out, up to MaxKept. Safe from any thread.
/// </summary>
public static class SolarSystems
{
    /// <summary>Star cells along each side of a system cell (odd, so home is in the middle of its own).</summary>
    public const int StarCells = 3;
    public const int CellSectors = StarLayout.CellSectors * StarCells;
    public const double CellSize = CellSectors * GalacticPosition.SectorSize;
    /// <summary>Chance a system cell has a star.</summary>
    public const double StarChance = 0.9;
    public const int MaxKept = 700;

    /// <summary>The top 24 bits of a seed whose galaxy has solar systems (one older galaxy in 16 million has them by chance).</summary>
    const ulong Mark = 0x501A25;

    public static bool Uses(long seed) => unchecked((ulong)seed) >> 40 == Mark;

    /// <summary>A new galaxy's seed from a random number.</summary>
    public static long NewSeed(long random) => unchecked((long)((Mark << 40) | ((ulong)random & 0xFFFFFFFFFFUL)));

    public static Long3 CellOf(GalacticPosition p) => new Long3(Index(p.Sector.X), Index(p.Sector.Y), Index(p.Sector.Z));
    static long Index(long sector) => SeedHash.FloorDiv(sector + CellSectors / 2, CellSectors);
    /// <summary>The system cell a star cell is in.</summary>
    public static Long3 CellOfStarCell(Long3 c) => new Long3(SeedHash.FloorDiv(c.X + StarCells / 2, StarCells), SeedHash.FloorDiv(c.Y + StarCells / 2, StarCells), SeedHash.FloorDiv(c.Z + StarCells / 2, StarCells));
    /// <summary>The system cell the middle of a field cell is in. Everything in a system is far enough inside its cell for that to be the right one.</summary>
    public static Long3 CellOfFieldCell(Long3 c) => new Long3(Index(c.X * GalaxyRules.FieldCellSectors), Index(c.Y * GalaxyRules.FieldCellSectors), Index(c.Z * GalaxyRules.FieldCellSectors));
    public static GalacticPosition CentreOf(Long3 cell) => GalacticPosition.CentreOf(new Long3(cell.X * CellSectors, cell.Y * CellSectors, cell.Z * CellSectors));

    static readonly object gate = new object();
    static readonly Dictionary<Long3, SolarSystem> kept = new Dictionary<Long3, SolarSystem>();
    static long keptSeed;

    /// <summary>The system of a system cell. Only for a seed that Uses them.</summary>
    public static SolarSystem Of(long seed, Long3 cell)
    {
        lock (gate)
        {
            if (keptSeed != seed || kept.Count >= MaxKept) { kept.Clear(); keptSeed = seed; }
            if (kept.TryGetValue(cell, out SolarSystem known)) return known;
            return kept[cell] = new SolarSystem(seed, cell);
        }
    }

    /// <summary>The system a place is in.</summary>
    public static SolarSystem At(long seed, GalacticPosition p) => Of(seed, CellOf(p));

    /// <summary>Adds the systems whose cell is within Range of a place on every axis (into is not cleared), the place's own first.</summary>
    public static void Near(long seed, GalacticPosition at, double range, List<SolarSystem> into)
    {
        var span = new Double3(range, range, range);
        Long3 own = CellOf(at), lo = CellOf(at - span), hi = CellOf(at + span);
        into.Add(Of(seed, own));
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++)
                {
                    var cell = new Long3(x, y, z);
                    if (cell != own) into.Add(Of(seed, cell));
                }
    }

    /// <summary>Like Near, but only the systems whose cell comes within Range of the place itself: about half of what Near gives for a long range.</summary>
    public static void Within(long seed, GalacticPosition at, double range, List<SolarSystem> into)
    {
        var span = new Double3(range, range, range);
        Long3 own = CellOf(at), lo = CellOf(at - span), hi = CellOf(at + span);
        into.Add(Of(seed, own));
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++)
                {
                    var cell = new Long3(x, y, z);
                    if (cell != own && GapTo(cell, at) <= range) into.Add(Of(seed, cell));
                }
    }

    /// <summary>From a place to the nearest point of a system cell, in metres (0 inside it).</summary>
    public static double GapTo(Long3 cell, GalacticPosition at)
    {
        Double3 d = CentreOf(cell) - at;
        const double half = CellSize * 0.5;
        double x = Math.Max(0.0, Math.Abs(d.X) - half), y = Math.Max(0.0, Math.Abs(d.Y) - half), z = Math.Max(0.0, Math.Abs(d.Z) - half);
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
