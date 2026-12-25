using System;
using System.Collections.Generic;

/// <summary>The kinds of star. Of the first three, hotter ones are bigger, hotter to approach, brighter and richer in Helium-3. A neutron star is a dead one: tiny, fierce close in, and the place to scoop Neutronium.</summary>
public enum StarKind { RedDwarf, Yellow, BlueGiant, NeutronStar }

/// <summary>A star kind's numbers (BODIES.md: stars are 100 billion Mass and up, radius 1.3 to 13 km). Placeholder tuning.</summary>
public sealed class StarKindDef
{
    public readonly StarKind Kind;
    public readonly string Name;
    /// <summary>How often this kind is rolled, against the others.</summary>
    public readonly double Weight;
    public readonly double MinRadius, MaxRadius;
    /// <summary>The space at its surface, in °C, and the altitude where it reaches BodyEnvelope.HardC (about where approach gets hard).</summary>
    public readonly double SurfaceC, HardAltitude;
    /// <summary>A Solar generator makes 1 + this times its output at the surface.</summary>
    public readonly double LightBoost;
    /// <summary>Within this far of its centre its light is at full strength; past it the light falls as the inverse square (BodyEnvelope.LightRange).</summary>
    public readonly double LightRange;
    /// <summary>Mass a second one Scoop gathers at the surface.</summary>
    public readonly double ScoopMax;
    /// <summary>Helium-3's share of what is scooped (the rest is about 3 parts Hydrogen to 1 Helium, plus traces).</summary>
    public readonly double Helium3Share;
    /// <summary>Its colour, 0 to 1, for its surface, light and marker.</summary>
    public readonly float R, G, B;

    public StarKindDef(StarKind kind, string name, double weight, double minRadius, double maxRadius, double surfaceC, double hardAltitude,
                       double lightBoost, double scoopMax, double helium3Share, float r, float g, float b, double lightRange = 50000.0)
    {
        LightRange = lightRange;
        Kind = kind; Name = name; Weight = weight; MinRadius = minRadius; MaxRadius = maxRadius; SurfaceC = surfaceC; HardAltitude = hardAltitude;
        LightBoost = lightBoost; ScoopMax = scoopMax; Helium3Share = helium3Share; R = r; G = g; B = b;
    }

    public static readonly StarKindDef[] All =
    {
        new StarKindDef(StarKind.RedDwarf, "Red dwarf", 50, 1500, 3000, 3000, 5000, 3, 1.0, 0.004, 1.00f, 0.42f, 0.22f, 30000.0),
        new StarKindDef(StarKind.Yellow, "Yellow star", 35, 3000, 5000, 5500, 10000, 9, 2.0, 0.010, 1.00f, 0.88f, 0.62f, 60000.0),
        new StarKindDef(StarKind.BlueGiant, "Blue giant", 15, 7000, 11000, 20000, 20000, 20, 5.0, 0.030, 0.62f, 0.74f, 1.00f, 120000.0),
        // Never rolled (weight 0): StarLayout turns a few of the other stars into them, and the home star ends as one (DyingSun).
        new StarKindDef(StarKind.NeutronStar, "Neutron star", 0, 150, 250, 60000, 4000, 12, 6.0, 0.020, 0.74f, 0.88f, 1.00f, 40000.0),
    };

    public static StarKindDef Of(StarKind kind) => All[(int)kind];
}

/// <summary>One star: where, what kind, how big, and its envelope (heat, light, scooping).</summary>
public sealed class Star
{
    public readonly long Id;
    public readonly StarKind Kind;
    public readonly GalacticPosition Centre;
    public readonly double Radius;
    public readonly BodyEnvelope Envelope;
    /// <summary>The star cell it belongs to (StarLayout).</summary>
    public readonly Long3 Cell;
    /// <summary>Its name as four packed list positions (BodyNames); follows from the galaxy seed and its id, so it is never saved.</summary>
    public readonly uint NameCode;
    readonly StarKindDef def;
    readonly double clearRadius;
    string name;

    /// <summary>With no def it is its kind's; with no clearRadius it is worked out from the def (the dying sun and the neutron stars give their own).</summary>
    public Star(long id, StarKind kind, GalacticPosition centre, double radius, BodyEnvelope envelope, Long3 cell, uint nameCode = 0, StarKindDef def = null, double clearRadius = 0)
    {
        this.def = def ?? StarKindDef.Of(kind);
        this.clearRadius = clearRadius > 0 ? clearRadius : radius + this.def.HardAltitude;
        NameCode = nameCode;
        Id = id; Kind = kind; Centre = centre; Radius = radius; Envelope = envelope; Cell = cell;
    }

    // Two copies of the same star (the layout may forget and recompute one) are the same star.
    public override bool Equals(object obj) => obj is Star o && o.Id == Id;
    public override int GetHashCode() => Id.GetHashCode();

    public StarKindDef Def => def;
    /// <summary>"Yellow star", "Blue giant", "Neutron star"...</summary>
    public string KindName => Def.Name;
    /// <summary>Its own name (BodyNames), built the first time it is asked for and kept.</summary>
    public string Name => name ??= BodyNames.Name(NameCode);
    /// <summary>
    /// Nothing else is generated within this of its centre: its surface plus its hard altitude (fields, moons and planets keep out). A star that has died
    /// keeps the one it had, so nothing around it moves.
    /// </summary>
    public double ClearRadius => clearRadius;
    public EnvelopeBody AsBody => new EnvelopeBody(Id, Centre, Radius, Envelope, KindName);
}

/// <summary>
/// Where the stars of the galaxy are, worked out from the galaxy seed alone (like GalaxyLayout and BigBodyLayout), in galactic doubles,
/// so any star can be found without generating anything else and the same seed always gives the same stars. Stars are not voxel bodies:
/// they are drawn, give heat and light, and are scooped, but never touched or drilled.
///
/// Space is cut into star cells, CellSectors sectors (130 km) along each side, the home cell centred on galactic zero. A cell holds a star
/// with chance StarChance (about one in every 50 regions of 3 x 3 x 3 field cells, so the nearest other star is usually well over 100 km away), its kind rolled by weight and its centre kept far enough
/// inside the cell that two stars' clear zones (Star.ClearRadius) never meet. The home cell always has a Yellow star whose surface is
/// HomeMinSurface to HomeMaxSurface from galactic zero, so the start has a sun nearby but clear of the home area.
///
/// In a galaxy with solar systems (SolarSystems.Uses) only one star cell in 27, the middle one of a system cell, can hold a star, so the nearest other
/// is a few hundred km away; the star itself is rolled the same way.
///
/// An instance caches what it works out, so keep one per galaxy seed. Not thread safe.
/// </summary>
public sealed class StarLayout : IEnvelopeSource
{
    /// <summary>Sectors along each side of a star cell (odd, so the home cell is centred on galactic zero's sector).</summary>
    public const int CellSectors = 65;
    public const double CellSize = CellSectors * GalacticPosition.SectorSize;
    /// <summary>Chance a star cell has a star.</summary>
    public const double StarChance = 0.6;
    /// <summary>A star's clear zone stays at least this far inside its cell, so neighbouring stars' zones are always this far apart doubled.</summary>
    public const double EdgeMargin = 2000.0;
    /// <summary>The home star's surface is this far from galactic zero, at least and at most.</summary>
    public const double HomeMinSurface = 20000.0, HomeMaxSurface = 40000.0;
    /// <summary>The home star's radius, at least and at most (a smaller Yellow, so the home area stays cool).</summary>
    public const double HomeMinRadius = 3000.0, HomeMaxRadius = 4000.0;
    /// <summary>Star ids start here, clear of every body id.</summary>
    public const long FirstId = 1L << 56;
    /// <summary>Star cells searched along each axis from a position's own (Near and Nearest look this many cells out).</summary>
    public const int SearchCells = 1;

    const long CellsPerAxis = 1L << 18;
    const int Attempts = 64;

    readonly long seed;
    readonly bool systems;
    readonly List<SolarSystem> systemScratch = new List<SolarSystem>();
    readonly Dictionary<Long3, Star> cache = new Dictionary<Long3, Star>();

    public StarLayout(long galaxySeed) { seed = galaxySeed; systems = SolarSystems.Uses(galaxySeed); }

    public long Seed => seed;
    /// <summary>This galaxy's stars are each in a solar system (SolarSystems).</summary>
    public bool HasSystems => systems;

    /// <summary>
    /// The home star as it is now (DyingSun), given back in place of the one the seed makes; null: the seed's. Only for what the game shows and feels:
    /// the static queries, which generate the world, always use the seed's, so a dying sun moves nothing.
    /// </summary>
    public Star HomeOverride { get => homeOverride; set { if (ReferenceEquals(homeOverride, value)) return; homeOverride = value; Version++; } }
    Star homeOverride;
    /// <summary>Goes up when a star changes: whoever keeps stars looks again.</summary>
    public int Version { get; private set; }

    /// <summary>The star cell holding a position.</summary>
    public static Long3 CellOf(GalacticPosition p) =>
        new Long3(CellIndex(p.Sector.X), CellIndex(p.Sector.Y), CellIndex(p.Sector.Z));

    static long CellIndex(long sector) => SeedHash.FloorDiv(sector + CellSectors / 2, CellSectors);

    /// <summary>The centre of a star cell.</summary>
    public static GalacticPosition CellCentre(Long3 cell) =>
        GalacticPosition.CentreOf(new Long3(cell.X * CellSectors, cell.Y * CellSectors, cell.Z * CellSectors));

    /// <summary>Whether an id is a star's.</summary>
    public static bool IsStarId(long id) => id >= FirstId && id < StationLayout.FirstId;

    /// <summary>The star in a cell, or null.</summary>
    public Star InCell(Long3 cell)
    {
        if (HomeOverride != null && cell == Long3.Zero) return HomeOverride;
        if (cache.TryGetValue(cell, out Star s)) return s;
        if (cache.Count >= MaxCached) EvictFar(cell);
        s = StarOfCell(seed, cell);
        cache[cell] = s;
        return s;
    }

    /// <summary>Most cells kept (a long journey would otherwise keep every cell it passed). Far above what a map or a station scan looks at.</summary>
    public const int MaxCached = 2048;
    /// <summary>Cells farther than this (Chebyshev) from the cell asked for are forgotten when the cache is full.</summary>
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

    /// <summary>The stars in the cells around a position's (SearchCells out; with solar systems, those of the systems around it), nearest first.</summary>
    public void Around(GalacticPosition at, List<Star> into)
    {
        into.Clear();
        if (systems) { WithinSystems(at, SolarSystems.CellSize, into); SortFrom(at, into); return; }
        Long3 c = CellOf(at);
        for (long x = -SearchCells; x <= SearchCells; x++)
            for (long y = -SearchCells; y <= SearchCells; y++)
                for (long z = -SearchCells; z <= SearchCells; z++)
                {
                    Star s = InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (s != null) into.Add(s);
                }
        SortFrom(at, into);
    }

    static void SortFrom(GalacticPosition at, List<Star> stars) =>
        stars.Sort((a, b) => GalacticPosition.Distance(at, a.Centre).CompareTo(GalacticPosition.Distance(at, b.Centre)));

    /// <summary>With solar systems: adds the stars of the systems whose cell is within range of a place, in no order (into is not cleared).</summary>
    public void WithinSystems(GalacticPosition at, double range, List<Star> into)
    {
        systemScratch.Clear();
        SolarSystems.Near(seed, at, range, systemScratch);
        foreach (SolarSystem s in systemScratch)
        {
            Star star = s.Star == null ? null : InCell(s.Star.Cell); // through InCell, for the home star as it is now
            if (star != null) into.Add(star);
        }
        systemScratch.Clear();
    }

    readonly List<Star> scratch = new List<Star>();

    /// <summary>The nearest star to a position among the cells around it, or null if they are all empty.</summary>
    public Star Nearest(GalacticPosition at)
    {
        Around(at, scratch);
        return scratch.Count > 0 ? scratch[0] : null;
    }

    /// <summary>Adds the stars whose envelope reaches a position (IEnvelopeSource).</summary>
    public void Near(GalacticPosition at, List<EnvelopeBody> into)
    {
        Around(at, scratch);
        foreach (Star s in scratch)
            if (GalacticPosition.Distance(at, s.Centre) - s.Radius <= s.Envelope.Reach) into.Add(s.AsBody);
    }

    /// <summary>Whether a sphere (a field lobe, a moon, a planet) at Centre with this Reach stays out of every star's clear zone.</summary>
    public bool IsClear(GalacticPosition centre, double reach)
    {
        Around(centre, scratch);
        foreach (Star s in scratch)
            if (GalacticPosition.Distance(centre, s.Centre) < s.ClearRadius + reach) return false;
        return true;
    }

    /// <summary>Drops what was cached.</summary>
    public void ClearCache() => cache.Clear();

    /// <summary>
    /// Whether a sphere at Centre with this Reach stays out of every star's clear zone, worked out with no cache: safe from any thread
    /// (the field and body generators run off the main thread).
    /// </summary>
    public static bool IsClear(long galaxySeed, GalacticPosition centre, double reach)
    {
        if (SolarSystems.Uses(galaxySeed)) return StarKeepOut.IsClearOfStars(galaxySeed, centre, reach);
        Long3 c = CellOf(centre);
        for (long x = -SearchCells; x <= SearchCells; x++)
            for (long y = -SearchCells; y <= SearchCells; y++)
                for (long z = -SearchCells; z <= SearchCells; z++)
                {
                    Star s = StarOfCell(galaxySeed, new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (s != null && GalacticPosition.Distance(centre, s.Centre) < s.ClearRadius + reach) return false;
                }
        return true;
    }

    /// <summary>The star in a cell, or null, worked out from the seed alone (no cache; safe from any thread).</summary>
    public static Star StarOfCell(long seed, Long3 cell)
    {
        if (!SolarSystems.Uses(seed)) return RolledStar(seed, cell, StarChance);
        Star star = SolarSystems.Of(seed, SolarSystems.CellOfStarCell(cell)).Star;
        return star != null && star.Cell == cell ? star : null;
    }

    /// <summary>The star a star cell rolls with this chance of having one, whatever the galaxy (SolarSystem asks for its middle cell's).</summary>
    internal static Star RolledStar(long seed, Long3 cell, double chance)
    {
        bool home = cell == Long3.Zero;
        var rng = new Rng(SeedHash.Hash(seed, 0x5743A12, cell.X, cell.Y, cell.Z));
        if (!home && !rng.Chance(chance)) return null;
        StarKind kind = home ? StarKind.Yellow : RollKind(ref rng);
        StarKindDef def = StarKindDef.Of(kind);
        double radius = home ? rng.Range(HomeMinRadius, HomeMaxRadius) : rng.Range(def.MinRadius, def.MaxRadius);
        double clear = radius + def.HardAltitude;
        double room = CellSize * 0.5 - clear - EdgeMargin; // how far the centre may sit from the cell's centre, per axis
        GalacticPosition centreOfCell = CellCentre(cell);
        Double3 offset = Double3.Zero;
        if (home)
        {
            // A random direction whose point at the wanted distance fits in the cell; failing that, along a diagonal (always fits).
            double distance = radius + rng.Range(HomeMinSurface, HomeMaxSurface);
            bool found = false;
            for (int i = 0; i < Attempts && !found; i++)
            {
                Double3 d = rng.Direction() * distance;
                if (d.MaxAbs <= room) { offset = d; found = true; }
            }
            if (!found) offset = new Double3(1, 1, 1).Normalized * Math.Min(distance, room * Math.Sqrt(3.0));
        }
        else if (room > 0)
            offset = new Double3(rng.Range(-room, room), rng.Range(-room, room), rng.Range(-room, room));
        long id = FirstId + IdOf(cell);
        uint nameCode = BodyNames.CodeFor(seed, BodyNames.Kind.Star, id);
        if (!home && IsNeutron(seed, cell))
        {
            // One that has died: its place, name and clear zone are the old star's, so the world around it is as it was.
            StarKindDef dead = StarKindDef.Of(StarKind.NeutronStar);
            double small = dead.MinRadius + (dead.MaxRadius - dead.MinRadius) * SeedHash.Unit(SeedHash.Hash(seed, 0x4E53, cell.X, cell.Y, cell.Z));
            var left = new BodyEnvelope(dead.SurfaceC, dead.HardAltitude, dead.LightBoost, dead.ScoopMax, ScoopFalloff(dead), NeutronMix(), dead.LightRange);
            return new Star(id, StarKind.NeutronStar, centreOfCell + offset, small, left, cell, nameCode, dead, clear);
        }
        return new Star(id, kind, centreOfCell + offset, radius, EnvelopeOf(def, ref rng), cell, nameCode);
    }

    /// <summary>The share of the stars (never the home one) that are neutron stars: about one in a home's worth of neighbours.</summary>
    public const double NeutronChance = 0.1;
    /// <summary>Whether a cell's star, if it has one, is a neutron star: its own hash, so it changes no other roll.</summary>
    static bool IsNeutron(long seed, Long3 cell) => SeedHash.Unit(SeedHash.Hash(seed, 0x4E45555452, cell.X, cell.Y, cell.Z)) < NeutronChance;

    /// <summary>Neutronium's share of what is scooped at a neutron star.</summary>
    public const float NeutroniumShare = 0.05f;
    public static List<KeyValuePair<Matter, float>> NeutronMix()
    {
        float he3 = (float)StarKindDef.Of(StarKind.NeutronStar).Helium3Share, gas = 1f - he3 - NeutroniumShare - 0.05f;
        return new List<KeyValuePair<Matter, float>>
        {
            new KeyValuePair<Matter, float>(Matter.Hydrogen, gas * 0.4f), new KeyValuePair<Matter, float>(Matter.Helium, gas * 0.6f),
            new KeyValuePair<Matter, float>(Matter.Helium3, he3), new KeyValuePair<Matter, float>(Matter.Neutronium, NeutroniumShare),
            new KeyValuePair<Matter, float>(Matter.Iron, 0.05f),
        };
    }

    /// <summary>Scooping fades twice as slowly as the heat, so the richest scooping is always a trade against how hot it gets.</summary>
    public static double ScoopFalloff(StarKindDef def) => 2.0 * def.HardAltitude / Math.Log((def.SurfaceC - PartHeat.AmbientC) / (BodyEnvelope.HardC - PartHeat.AmbientC));

    static long IdOf(Long3 cell)
    {
        long h = CellsPerAxis / 2;
        return ((SeedHash.FloorMod(cell.X + h, CellsPerAxis) * CellsPerAxis) + SeedHash.FloorMod(cell.Y + h, CellsPerAxis)) * CellsPerAxis
               + SeedHash.FloorMod(cell.Z + h, CellsPerAxis);
    }

    static StarKind RollKind(ref Rng rng)
    {
        double total = 0;
        foreach (StarKindDef d in StarKindDef.All) total += d.Weight;
        double roll = rng.NextDouble() * total;
        foreach (StarKindDef d in StarKindDef.All)
        {
            if (roll < d.Weight) return d.Kind;
            roll -= d.Weight;
        }
        return StarKind.RedDwarf;
    }

    /// <summary>Elements a star may have a trace of, beside Hydrogen, Helium and Helium-3 (BODIES.md: stars hold all elements in varying amounts).</summary>
    static readonly Matter[] Traces =
        { Matter.Carbon, Matter.Oxygen, Matter.Nitrogen, Matter.Neon, Matter.Iron, Matter.Silicon, Matter.Magnesium, Matter.Sulfur };
    /// <summary>The traces' share of what is scooped, together.</summary>
    public const double TraceShare = 0.02;

    static BodyEnvelope EnvelopeOf(StarKindDef def, ref Rng rng)
    {
        var mix = new List<KeyValuePair<Matter, float>>();
        double gas = 1.0 - def.Helium3Share - TraceShare;
        mix.Add(new KeyValuePair<Matter, float>(Matter.Hydrogen, (float)(gas * 0.74)));
        mix.Add(new KeyValuePair<Matter, float>(Matter.Helium, (float)(gas * 0.26)));
        mix.Add(new KeyValuePair<Matter, float>(Matter.Helium3, (float)def.Helium3Share));
        int traces = rng.Range(2, 4);
        int first = rng.Range(0, Traces.Length);
        for (int i = 0; i < traces; i++)
            mix.Add(new KeyValuePair<Matter, float>(Traces[(first + i * 3) % Traces.Length], (float)(TraceShare / traces)));
        return new BodyEnvelope(def.SurfaceC, def.HardAltitude, def.LightBoost, def.ScoopMax, ScoopFalloff(def), mix, def.LightRange);
    }
}
