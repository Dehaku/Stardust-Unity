using System;
using System.Collections.Generic;

/// <summary>The two kinds of gas giant.</summary>
public enum GasGiantKind { Hydrogen, Ice }

/// <summary>A gas giant kind's numbers: how big, how common, how richly it scoops, and the colours of its bands (for the shader). Placeholder tuning.</summary>
public sealed class GasGiantKindDef
{
    public readonly GasGiantKind Kind;
    public readonly string Name;
    /// <summary>How often this kind is rolled, against the other.</summary>
    public readonly double Weight;
    /// <summary>Cloud-top radius range, in metres.</summary>
    public readonly double MinRadius, MaxRadius;
    /// <summary>Mass a second one Scoop gathers at the cloud tops (a Yellow star is 9).</summary>
    public readonly double ScoopMax;
    /// <summary>The band colours, 0 to 1, as red, green, blue triples one after the other (BandColourCount x 3 floats). The shader picks and blends them by band.</summary>
    public readonly float[] BandColours;
    public int BandColourCount => BandColours.Length / 3;

    public GasGiantKindDef(GasGiantKind kind, string name, double weight, double minRadius, double maxRadius, double scoopMax, float[] bandColours)
    {
        Kind = kind; Name = name; Weight = weight; MinRadius = minRadius; MaxRadius = maxRadius; ScoopMax = scoopMax; BandColours = bandColours;
    }

    public static readonly GasGiantKindDef[] All =
    {
        // Creams, tans, browns and orange.
        new GasGiantKindDef(GasGiantKind.Hydrogen, "Hydrogen giant", 65, 6000, 9000, 12.0, new[]
        {
            0.93f, 0.86f, 0.70f,   // cream
            0.80f, 0.65f, 0.45f,   // tan
            0.60f, 0.40f, 0.26f,   // brown
            0.86f, 0.52f, 0.24f,   // orange
            0.72f, 0.56f, 0.42f,   // dusty
        }),
        // Cyan, teal and blue.
        new GasGiantKindDef(GasGiantKind.Ice, "Ice giant", 35, 4000, 6000, 10.0, new[]
        {
            0.62f, 0.90f, 0.95f,   // pale cyan
            0.35f, 0.75f, 0.82f,   // cyan
            0.20f, 0.58f, 0.64f,   // teal
            0.20f, 0.42f, 0.78f,   // blue
            0.12f, 0.28f, 0.58f,   // deep blue
        }),
    };

    public static GasGiantKindDef Of(GasGiantKind kind) => All[(int)kind];
}

/// <summary>
/// One gas giant: no solid surface. Radius is the cloud tops; the atmosphere reaches AtmosphereHeight above them and ships inside it feel
/// the wind and drag of GasGiantAtmosphere (no damage). It is data and a drawn sphere, never a voxel body.
/// </summary>
public sealed class GasGiant
{
    /// <summary>The atmosphere reaches this far above the cloud tops, in metres.</summary>
    public const double AtmosphereHeight = 4000.0;
    /// <summary>Nothing else is generated within the cloud tops plus the atmosphere plus this much, in metres.</summary>
    public const double ClearMargin = 1000.0;

    /// <summary>Unique, in GasGiantLayout.FirstId and up (clear of every body id and every star id).</summary>
    public readonly long Id;
    public readonly GasGiantKind Kind;
    public readonly GalacticPosition Centre;
    /// <summary>The cloud tops' radius.</summary>
    public readonly double Radius;
    /// <summary>The unit vector the bands wind around (its north pole).</summary>
    public readonly Double3 SpinAxis;
    /// <summary>How many latitude bands, 8 to 12 (even or odd; they alternate in wind direction).</summary>
    public readonly int BandCount;
    /// <summary>A number for the shader and the weather to hash: it varies the colours, storm and wind speeds of this giant.</summary>
    public readonly int ColourSeed;
    /// <summary>Helium-3's share of what is scooped (0.2% to 0.5% for a Hydrogen giant, 0.2% for an Ice giant).</summary>
    public readonly double Helium3Share;
    public readonly BodyEnvelope Envelope;
    /// <summary>The star cell it belongs to.</summary>
    public readonly Long3 Cell;
    /// <summary>Its name as four packed list positions (BodyNames); follows from the galaxy seed and its id, so it is never saved.</summary>
    public readonly uint NameCode;
    string name;

    public GasGiant(long id, GasGiantKind kind, GalacticPosition centre, double radius, Double3 spinAxis, int bandCount, int colourSeed,
                    double helium3Share, BodyEnvelope envelope, Long3 cell, uint nameCode = 0)
    {
        NameCode = nameCode;
        Id = id; Kind = kind; Centre = centre; Radius = radius; SpinAxis = spinAxis; BandCount = bandCount; ColourSeed = colourSeed;
        Helium3Share = helium3Share; Envelope = envelope; Cell = cell;
    }

    public GasGiantKindDef Def => GasGiantKindDef.Of(Kind);
    /// <summary>"Hydrogen giant" or "Ice giant".</summary>
    public string KindName => Def.Name;
    /// <summary>Its own name (BodyNames), built the first time it is asked for and kept.</summary>
    public string Name => name ??= BodyNames.Name(NameCode);
    // Two copies of the same giant (the layout may forget and recompute one) are the same giant.
    public override bool Equals(object obj) => obj is GasGiant o && o.Id == Id;
    public override int GetHashCode() => Id.GetHashCode();
    /// <summary>The top of the atmosphere's radius from the centre.</summary>
    public double AtmosphereRadius => Radius + AtmosphereHeight;
    /// <summary>Nothing else is generated within this of its centre, and the hyperdrive stops outside it: cloud tops + atmosphere + 1 km.</summary>
    public double ClearRadius => Radius + AtmosphereHeight + ClearMargin;
    /// <summary>The envelope body for the HUD, the scoop card and Scoops.</summary>
    public EnvelopeBody AsBody => new EnvelopeBody(Id, Centre, Radius, Envelope, KindName);
}

/// <summary>
/// Where the gas giants of the galaxy are, worked out from the galaxy seed alone, in galactic doubles (like StarLayout, on the same 130 km star cells).
///
/// Placement, per star cell:
///  - the home cell (the one holding galactic zero) never has one, so the start and early saves are untouched;
///  - a cell with no star has a giant with chance EmptyChance, its centre anywhere inside the cell that keeps its clear zone, plus StarLayout.EdgeMargin, inside;
///  - a cell with a star has an "edge" giant with chance EdgeChance, EdgeMinDistance to EdgeMaxDistance from the star's centre, several directions
///    tried, none if none fits (inside the cell margin, and its clear zone never meets the star's).
/// A giant's clear zone is always inside its own star cell, so only the cell of a place and its neighbours matter.
///
/// In a galaxy with solar systems (SolarSystems.Uses) the giants are the systems' instead, home's too, and a star cell can hold more than one.
///
/// An instance caches what it works out; keep one per galaxy seed (Envelopes.GasGiants). Not thread safe. Generators on other threads use the
/// static, cache-free GiantOfCell / GiantKeepOut.
/// </summary>
public sealed class GasGiantLayout : IEnvelopeSource
{
    /// <summary>Gas giant ids start here: above every star id (from 1 &lt;&lt; 56), every station id (from 1 &lt;&lt; 57) and every body id.</summary>
    public const long FirstId = 1L << 58;
    public const double EmptyChance = 0.5, EdgeChance = 0.35;
    /// <summary>An edge giant's centre is this far from its star's centre, in metres.</summary>
    public const double EdgeMinDistance = 40000.0, EdgeMaxDistance = 55000.0;
    /// <summary>Cells searched along each axis from a position's own (Near, Nearest and GiantsNear look this many cells out at least).</summary>
    public const int SearchCells = 1;
    /// <summary>Extra gap kept between a giant's clear zone and its star's, in metres.</summary>
    public const double StarGap = 1000.0;

    const long CellsPerAxis = 1L << 18;
    const int Attempts = 48;

    readonly long seed;
    readonly bool systems;
    readonly List<SolarSystem> systemScratch = new List<SolarSystem>();
    readonly Dictionary<Long3, GasGiant> cache = new Dictionary<Long3, GasGiant>();

    public GasGiantLayout(long galaxySeed) { seed = galaxySeed; systems = SolarSystems.Uses(galaxySeed); }

    /// <summary>This galaxy's giants are in solar systems (SolarSystems).</summary>
    public bool HasSystems => systems;

    /// <summary>Whether an id is a gas giant's.</summary>
    public static bool IsGiantId(long id) => id >= FirstId;

    /// <summary>The giant in a star cell (the first, with solar systems), or null.</summary>
    public GasGiant InCell(Long3 cell)
    {
        if (cache.TryGetValue(cell, out GasGiant g)) return g;
        if (cache.Count >= MaxCached) EvictFar(cell);
        g = GiantOfCell(seed, cell);
        cache[cell] = g;
        return g;
    }

    /// <summary>Most cells kept (a long journey would otherwise keep every cell it passed).</summary>
    public const int MaxCached = 2048;
    const long KeepRadius = 12;
    /// <summary>How many cells are cached.</summary>
    public int CachedCells => cache.Count;
    readonly List<Long3> evict = new List<Long3>();

    void EvictFar(Long3 near)
    {
        evict.Clear();
        foreach (Long3 k in cache.Keys)
            if (Math.Abs(k.X - near.X) > KeepRadius || Math.Abs(k.Y - near.Y) > KeepRadius || Math.Abs(k.Z - near.Z) > KeepRadius) evict.Add(k);
        foreach (Long3 k in evict) cache.Remove(k);
        evict.Clear();
        if (cache.Count >= MaxCached) cache.Clear();
    }

    /// <summary>Adds the giants whose cloud tops are within range of a position (into is not cleared), looking in the cells that range reaches (at least SearchCells out).</summary>
    public void GiantsNear(GalacticPosition at, double range, List<GasGiant> into)
    {
        if (systems)
        {
            systemScratch.Clear();
            SolarSystems.Within(seed, at, range + MaxRadius, systemScratch);
            foreach (SolarSystem s in systemScratch)
                foreach (GasGiant g in s.Giants) if (GalacticPosition.Distance(at, g.Centre) - g.Radius <= range) into.Add(g);
            systemScratch.Clear();
            return;
        }
        Long3 c = StarLayout.CellOf(at);
        long n = Math.Max(SearchCells, (long)Math.Ceiling(range / StarLayout.CellSize));
        for (long x = -n; x <= n; x++)
            for (long y = -n; y <= n; y++)
                for (long z = -n; z <= n; z++)
                {
                    GasGiant g = InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (g != null && GalacticPosition.Distance(at, g.Centre) - g.Radius <= range) into.Add(g);
                }
    }

    readonly List<GasGiant> scratch = new List<GasGiant>();

    /// <summary>The nearest giant (by cloud tops) to a position among the cells around it, or null.</summary>
    public GasGiant Nearest(GalacticPosition at)
    {
        GasGiant best = null;
        double bestD = double.PositiveInfinity;
        if (systems)
        {
            scratch.Clear();
            GiantsNear(at, SolarSystems.CellSize, scratch);
            foreach (GasGiant g in scratch)
            {
                double d = GalacticPosition.Distance(at, g.Centre);
                if (d < bestD) { bestD = d; best = g; }
            }
            return best;
        }
        Long3 c = StarLayout.CellOf(at);
        for (long x = -SearchCells; x <= SearchCells; x++)
            for (long y = -SearchCells; y <= SearchCells; y++)
                for (long z = -SearchCells; z <= SearchCells; z++)
                {
                    GasGiant g = InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (g == null) continue;
                    double d = GalacticPosition.Distance(at, g.Centre);
                    if (d < bestD) { bestD = d; best = g; }
                }
        return best;
    }

    /// <summary>Adds the giants whose envelope reaches a position (IEnvelopeSource).</summary>
    public void Near(GalacticPosition at, List<EnvelopeBody> into)
    {
        scratch.Clear();
        if (systems)
        {
            GiantsNear(at, EnvelopeReach, scratch);
            foreach (GasGiant g in scratch) if (GalacticPosition.Distance(at, g.Centre) - g.Radius <= g.Envelope.Reach) into.Add(g.AsBody);
            return;
        }
        Long3 c = StarLayout.CellOf(at);
        for (long x = -SearchCells; x <= SearchCells; x++)
            for (long y = -SearchCells; y <= SearchCells; y++)
                for (long z = -SearchCells; z <= SearchCells; z++)
                {
                    GasGiant g = InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (g != null && GalacticPosition.Distance(at, g.Centre) - g.Radius <= g.Envelope.Reach) into.Add(g.AsBody);
                }
    }

    /// <summary>Drops what was cached.</summary>
    public void ClearCache() => cache.Clear();

    /// <summary>The giant in a star cell, or null, worked out from the seed alone (no cache; safe from any thread).</summary>
    public static GasGiant GiantOfCell(long seed, Long3 cell)
    {
        if (SolarSystems.Uses(seed))
        {
            foreach (GasGiant g in SolarSystems.Of(seed, SolarSystems.CellOfStarCell(cell)).Giants) if (g.Cell == cell) return g;
            return null;
        }
        if (cell == Long3.Zero) return null;
        var rng = new Rng(SeedHash.Hash(seed, 0x47415347, cell.X, cell.Y, cell.Z)); // "GASG"
        Star star = StarLayout.StarOfCell(seed, cell);
        double chance = star == null ? EmptyChance : EdgeChance;
        // Everything is rolled in a fixed order whether or not it is used, so the draws never depend on the placement.
        bool has = rng.Chance(chance);
        GasGiantKind kind = RollKind(ref rng);
        GasGiantKindDef def = GasGiantKindDef.Of(kind);
        double radius = rng.Range(def.MinRadius, def.MaxRadius);
        Double3 axis = rng.Direction();
        int bands = rng.Range(8, 13);
        int colourSeed = (int)(rng.NextULong() & 0x7FFFFFFF);
        double he3 = kind == GasGiantKind.Hydrogen ? rng.Range(0.002, 0.005) : 0.002;
        if (!has) return null;

        double clear = radius + GasGiant.AtmosphereHeight + GasGiant.ClearMargin;
        double room = StarLayout.CellSize * 0.5 - clear - StarLayout.EdgeMargin;
        if (room <= 0) return null;
        GalacticPosition cellCentre = StarLayout.CellCentre(cell);
        Double3 offset = Double3.Zero;
        bool found = false;
        if (star == null)
        {
            offset = new Double3(rng.Range(-room, room), rng.Range(-room, room), rng.Range(-room, room));
            found = true;
        }
        else
        {
            Double3 starOffset = star.Centre - cellCentre;
            double minApart = star.ClearRadius + clear + StarGap;
            for (int i = 0; i < Attempts && !found; i++)
            {
                double distance = rng.Range(EdgeMinDistance, EdgeMaxDistance);
                Double3 d = starOffset + rng.Direction() * distance;
                if (distance < minApart || d.MaxAbs > room) continue;
                offset = d; found = true;
            }
        }
        if (!found) return null;
        return Make(seed, cell, 0, kind, cellCentre + offset, radius, axis, bands, colourSeed, he3);
    }

    /// <summary>The largest a giant's cloud tops get, and further than any giant's envelope reaches, in metres.</summary>
    const double MaxRadius = 9000.0, EnvelopeReach = 20000.0;

    /// <summary>A giant from its numbers. Number tells apart the giants of one star cell (0 to 3): it is part of the id.</summary>
    internal static GasGiant Make(long seed, Long3 cell, int number, GasGiantKind kind, GalacticPosition at, double radius, Double3 axis, int bands, int colourSeed, double he3)
    {
        long id = FirstId + ((long)number << 54) + IdOf(cell);
        return new GasGiant(id, kind, at, radius, axis, bands, colourSeed, he3, EnvelopeOf(GasGiantKindDef.Of(kind), kind, he3), cell, BodyNames.CodeFor(seed, BodyNames.Kind.GasGiant, id));
    }

    static long IdOf(Long3 cell)
    {
        long h = CellsPerAxis / 2;
        return ((SeedHash.FloorMod(cell.X + h, CellsPerAxis) * CellsPerAxis) + SeedHash.FloorMod(cell.Y + h, CellsPerAxis)) * CellsPerAxis
               + SeedHash.FloorMod(cell.Z + h, CellsPerAxis);
    }

    static GasGiantKind RollKind(ref Rng rng)
    {
        double total = 0;
        foreach (GasGiantKindDef d in GasGiantKindDef.All) total += d.Weight;
        double roll = rng.NextDouble() * total;
        foreach (GasGiantKindDef d in GasGiantKindDef.All)
        {
            if (roll < d.Weight) return d.Kind;
            roll -= d.Weight;
        }
        return GasGiantKind.Hydrogen;
    }

    /// <summary>The scooping rate falls by a factor of e every this many metres up.</summary>
    public const double ScoopFalloff = 1200.0;

    static BodyEnvelope EnvelopeOf(GasGiantKindDef def, GasGiantKind kind, double he3)
    {
        var mix = new List<KeyValuePair<Matter, float>>();
        if (kind == GasGiantKind.Hydrogen)
        {
            const float helium = 0.22f, neon = 0.006f, argon = 0.003f, nitrogen = 0.003f;
            mix.Add(new KeyValuePair<Matter, float>(Matter.Hydrogen, 1f - helium - (float)he3 - neon - argon - nitrogen));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Helium, helium));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Helium3, (float)he3));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Neon, neon));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Argon, argon));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Nitrogen, nitrogen));
        }
        else
        {
            const float helium = 0.15f, nitrogen = 0.12f, ammonia = 0.12f, water = 0.10f, cryonite = 0.01f, argon = 0.002f;
            mix.Add(new KeyValuePair<Matter, float>(Matter.Hydrogen, 1f - helium - nitrogen - ammonia - water - cryonite - (float)he3 - argon));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Helium, helium));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Nitrogen, nitrogen));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Ammonia, ammonia));
            mix.Add(new KeyValuePair<Matter, float>(Matter.WaterIce, water));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Cryonite, cryonite));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Helium3, (float)he3));
            mix.Add(new KeyValuePair<Matter, float>(Matter.Argon, argon));
        }
        // No heat (surface at ambient), no light, rich scooping.
        return new BodyEnvelope(PartHeat.AmbientC, 1.0, 0.0, def.ScoopMax, ScoopFalloff, mix);
    }
}

/// <summary>
/// Asks where gas giants are for the generators (fields, asteroids, moons and planets, stations), which run on any thread: a small per-thread cache
/// of the giants of the cells looked at, so a query is a couple of dictionary reads. Like StarKeepOut.
/// </summary>
public static class GiantKeepOut
{
    [ThreadStatic] static Dictionary<Long3, GasGiant> cache;
    [ThreadStatic] static long cacheSeed;
    const int MaxCached = 2048;

    static GasGiant GiantIn(long seed, Long3 cell)
    {
        if (cache == null || cacheSeed != seed || cache.Count > MaxCached) { cache = new Dictionary<Long3, GasGiant>(); cacheSeed = seed; }
        if (cache.TryGetValue(cell, out GasGiant g)) return g;
        g = GasGiantLayout.GiantOfCell(seed, cell);
        cache[cell] = g;
        return g;
    }

    /// <summary>Adds the giants whose clear zone may be within reach of a sphere at this place (into is not cleared).</summary>
    public static void GiantsNear(long seed, GalacticPosition centre, double reach, List<GasGiant> into)
    {
        if (SolarSystems.Uses(seed))
        {
            foreach (SolarSystem s in StarKeepOut.SystemsNear(seed, centre, reach)) into.AddRange(s.Giants);
            return;
        }
        Long3 c = StarLayout.CellOf(centre);
        Double3 o = centre - StarLayout.CellCentre(c);
        double half = StarLayout.CellSize * 0.5;
        int x0 = o.X < -half + reach ? -1 : 0, x1 = o.X > half - reach ? 1 : 0;
        int y0 = o.Y < -half + reach ? -1 : 0, y1 = o.Y > half - reach ? 1 : 0;
        int z0 = o.Z < -half + reach ? -1 : 0, z1 = o.Z > half - reach ? 1 : 0;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    GasGiant g = GiantIn(seed, new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (g != null) into.Add(g);
                }
    }

    /// <summary>Whether a sphere of this reach at this place stays out of every gas giant's clear zone.</summary>
    public static bool IsClear(long seed, GalacticPosition centre, double reach)
    {
        if (SolarSystems.Uses(seed))
        {
            foreach (SolarSystem s in StarKeepOut.SystemsNear(seed, centre, reach))
                foreach (GasGiant g in s.Giants) if (GalacticPosition.Distance(centre, g.Centre) < g.ClearRadius + reach) return false;
            return true;
        }
        Long3 c = StarLayout.CellOf(centre);
        Double3 o = centre - StarLayout.CellCentre(c);
        double half = StarLayout.CellSize * 0.5;
        // A giant's clear zone is inside its own cell, so a sphere well inside its cell only meets that cell's giant: skip the neighbours then.
        int x0 = o.X < -half + reach ? -1 : 0, x1 = o.X > half - reach ? 1 : 0;
        int y0 = o.Y < -half + reach ? -1 : 0, y1 = o.Y > half - reach ? 1 : 0;
        int z0 = o.Z < -half + reach ? -1 : 0, z1 = o.Z > half - reach ? 1 : 0;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    GasGiant g = GiantIn(seed, new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (g != null && GalacticPosition.Distance(centre, g.Centre) < g.ClearRadius + reach) return false;
                }
        return true;
    }
}
