using System;
using System.Collections.Generic;

/// <summary>Moons and planets are told apart by Mass (BODIES.md): a moon is up to 100 million, a planet from there up.</summary>
public enum BigBodyKind { Moon, Planet }

/// <summary>
/// Where the moons and planets of the galaxy are. Like the asteroid fields (GalaxyLayout) it is worked out from the galaxy seed and the field
/// cells (14 km wide), in galactic doubles, so any cell's bodies can be found without generating anything else, and the same seed always
/// gives the same bodies with the same ids. A body is a GeneratedAsteroid (the same data an asteroid has), so the streamer builds it the same
/// way and saves what the player does to it the same way.
///
/// What a cell gets: a planet with chance PlanetChance, and moons: none (half the cells), 1, 2 or 3 (rare). A moon goes near its cell's
/// planet when it has one (1.5 to 5 km from its surface), else anywhere free. Moons are made like asteroids (a family of 2 to 5 elements and
/// one natural material, as lumpy as asteroids are); a planet is a much wider mix and much smoother.
///
/// Keep-outs, all in the cell's own metres: a body's reach (its bounding radius) and EdgeKeepOut stay inside the cell, so bodies in
/// neighbouring cells are always far apart; at least FieldClearance clear of the cell's field lobes; clear of every star's clear zone (StarLayout: radius plus hard altitude; the home cell is exempt, its star is 20 km or more from zero); at least BodyGap surface to surface
/// from the other bodies in the cell; and in the home cell at least HomeKeepOut from galactic zero. Each body is placed by rejection sampling
/// with a fixed number of attempts from a stream of its own, so nothing depends on what else was generated. If a spot can't be found the
/// body is made lighter (so smaller) and tried again; if that fails too it is dropped.
///
/// The guarantee: every aligned block of 3x3x3 field cells (a region) holds at least one planet and one moon. If its cells rolled none, one is
/// forced into a cell of the region (the cells are tried in a hashed order until one has room). The home cell, at galactic zero, always has a
/// planet and a moon, 3 to 7 km from zero and clear of the home field, so the nearest ones can be reached without a hyperdrive. (The home
/// planet is a lighter one, so it fits.) Stars can fill a region (a clear zone is up to 62 km across, a region 42 km): when no spot outside the
/// zones can be found for the forced planet or moon, the region goes without it. The home cell's bodies never depend on stars.
///
/// All of that is for galaxies made before 2026-12-24. In one with solar systems (SolarSystems.Uses) only the home cell's planet and moon are made that
/// way: every other body is its system's (SolarSystem), and this class just hands them out by field cell.
///
/// An instance caches what it works out, so keep one per galaxy seed. Not thread safe.
/// </summary>
public sealed class BigBodyLayout
{
    // ---- Mass (BODIES.md)
    public const double MoonMinMass = 100000.0, MoonMaxMass = 100000000.0;
    public const double PlanetMinMass = 100000000.0, PlanetMaxMass = 100000000000.0;
    /// <summary>The home planet's Mass range: lighter than a planet can be, so it fits between the home area and the cell's edge.</summary>
    public const double HomePlanetMinMass = 300000000.0, HomePlanetMaxMass = 3000000000.0;

    // ---- how many
    public const double PlanetChance = 0.3;
    /// <summary>Cells along each side of a region.</summary>
    public const int RegionCells = 3;

    // ---- keep-outs, metres
    /// <summary>Half the width of a field cell.</summary>
    public const double CellHalf = GalacticPosition.SectorSize * GalaxyRules.FieldCellSectors * 0.5;
    /// <summary>A body's reach stays this far inside its cell's edge.</summary>
    public const double EdgeKeepOut = 1500.0;
    /// <summary>From a body's surface to the nearest field lobe.</summary>
    public const double FieldClearance = 1500.0;
    /// <summary>Between two bodies' surfaces.</summary>
    public const double BodyGap = 2000.0;
    /// <summary>In the home cell: from a body's surface to galactic zero (the start and the home field around it).</summary>
    public const double HomeKeepOut = 2000.0;
    /// <summary>A moon with a planet in its cell sits this far from the planet's surface, at least and at most.</summary>
    public const double MoonNearMin = 1500.0, MoonNearMax = 5000.0;
    /// <summary>The home cell's moon and planet are between these distances (centre) from galactic zero.</summary>
    public const double HomeMinDistance = 3000.0, HomeMaxDistance = 7000.0;

    /// <summary>
    /// Index of the first moon or planet in a sector. Asteroids count up from 0 (a sector has 8,000 cells), so ids from here up are never an
    /// asteroid's. A cell's planet is FirstIndex, its moons FirstIndex + 1 to + 3. (Two cells never share a sector, so the id is unique.)
    /// </summary>
    public const int FirstIndex = 1 << 24;

    const int Attempts = 64;
    const int Rounds = 4;
    /// <summary>Each retry makes the body this much lighter.</summary>
    const double ShrinkPerRound = 0.35;

    readonly long seed;
    readonly bool systems;
    readonly Dictionary<Long3, GalaxyField> fields = new Dictionary<Long3, GalaxyField>();
    readonly Dictionary<Long3, Placed[]> naturals = new Dictionary<Long3, Placed[]>();
    readonly Dictionary<Long3, Dictionary<Long3, List<Placed>>> forcedByRegion = new Dictionary<Long3, Dictionary<Long3, List<Placed>>>();
    Dictionary<Long3, GeneratedAsteroid[]> results = new Dictionary<Long3, GeneratedAsteroid[]>();

    // Shared empties, so a cell or region with nothing in it allocates nothing (read only: never add to these).
    static readonly GeneratedAsteroid[] NoBodies = new GeneratedAsteroid[0];
    static readonly Placed[] NoPlaced = new Placed[0];
    static readonly Dictionary<Long3, List<Placed>> NoForced = new Dictionary<Long3, List<Placed>>();

    // Scratch buffers, reused so working out a cell makes no garbage (the class is not thread safe).
    readonly List<Placed> naturalScratch = new List<Placed>();
    readonly List<Placed> obstacleScratch = new List<Placed>();
    readonly List<Star> starScratch = new List<Star>(4);
    readonly List<GasGiant> giantScratch = new List<GasGiant>(4);
    readonly Long3[] regionCells = new Long3[RegionCells * RegionCells * RegionCells];
    readonly Long3[] regionOrder = new Long3[RegionCells * RegionCells * RegionCells];
    Double3[] lobeCentres = new Double3[4];
    double[] lobeRadii = new double[4];
    Double3[] starCentres = new Double3[8];
    double[] starClear = new double[8];

    readonly double planetChance;
    readonly bool naturalMoons;
    readonly int cacheCells = MaxCachedCells;

    /// <summary>The layout of a galaxy. The two optional numbers are for tests: with no planets and no moons rolled, every region is filled by the guarantee alone.</summary>
    public BigBodyLayout(long galaxySeed, double planetChance = PlanetChance, bool naturalMoons = true)
    {
        seed = galaxySeed;
        systems = SolarSystems.Uses(galaxySeed);
        this.planetChance = planetChance;
        this.naturalMoons = naturalMoons;
    }

    /// <summary>
    /// A layout that keeps up to cacheCells cells before it forgets them (instead of MaxCachedCells). The map sweeps tens of thousands of cells:
    /// with the usual limit every recentre generated them all again (hundreds of MB of garbage each time, enough to run the web build out of
    /// memory on a long warp with the map open). Its bodies are kept by the map anyway, so the cache costs little more.
    /// </summary>
    public BigBodyLayout(long galaxySeed, int cacheCells) : this(galaxySeed)
    {
        this.cacheCells = Math.Max(MaxCachedCells, cacheCells);
        if (systems) return; // its systems keep the bodies: nothing is cached here
        // Sized for a full sweep at once, so the results don't grow by doubling (each doubling leaves a big dead array behind).
        if (this.cacheCells > MaxCachedCells) results = new Dictionary<Long3, GeneratedAsteroid[]>(this.cacheCells);
    }

    public long Seed => seed;
    /// <summary>This galaxy's moons and planets are in solar systems (SolarSystems).</summary>
    public bool HasSystems => systems;

    /// <summary>Whether an id belongs to a moon or planet (rather than an asteroid or a piece made in play).</summary>
    public static bool IsBigId(BodyId id) => id.Index >= FirstIndex;

    /// <summary>A body is a planet from 100 million Mass up, a moon below.</summary>
    public static BigBodyKind KindOf(double mass) => mass >= PlanetMinMass ? BigBodyKind.Planet : BigBodyKind.Moon;

    /// <summary>The region (a 3x3x3 block of field cells, the home cell in the middle of region zero) a cell is in.</summary>
    public static Long3 RegionOf(Long3 cell) =>
        new Long3(SeedHash.FloorDiv(cell.X + 1, RegionCells), SeedHash.FloorDiv(cell.Y + 1, RegionCells), SeedHash.FloorDiv(cell.Z + 1, RegionCells));

    /// <summary>The field cell holding a position.</summary>
    public static Long3 CellOf(GalacticPosition position) => GalaxyLayout.CellOf(position.Sector);

    /// <summary>The centre of a field cell.</summary>
    public static GalacticPosition CellCentreOf(Long3 cell) => GalacticPosition.CentreOf(CentreSectorOf(cell));

    /// <summary>
    /// Adds the moons and planets round a place (into is not cleared): those of the field cells up to Cells away from its own, or, with solar systems,
    /// all of the system it is in.
    /// </summary>
    public void Around(GalacticPosition at, int cells, List<GeneratedAsteroid> into)
    {
        if (systems) { into.AddRange(SolarSystems.At(seed, at).Bodies); return; }
        Long3 c = CellOf(at);
        for (long x = -cells; x <= cells; x++)
            for (long y = -cells; y <= cells; y++)
                for (long z = -cells; z <= cells; z++) into.AddRange(BodiesOfCell(c + new Long3(x, y, z)));
    }

    /// <summary>What every galaxy has in its home cell: the home planet and its moon, worked out from the seed the old way.</summary>
    internal static GeneratedAsteroid[] HomeBodies(long seed)
    {
        Placed[] placed = new BigBodyLayout(seed).Naturals(Long3.Zero);
        var made = new GeneratedAsteroid[placed.Length];
        for (int i = 0; i < made.Length; i++) made[i] = placed[i].Body;
        return made;
    }

    /// <summary>The moons and planets in a field cell, planet first, then moons.</summary>
    public GeneratedAsteroid[] BodiesOfCell(Long3 cell)
    {
        if (systems) return SolarSystems.Of(seed, SolarSystems.CellOfFieldCell(cell)).BodiesIn(cell);
        if (results.TryGetValue(cell, out GeneratedAsteroid[] known)) return known;
        if (results.Count > cacheCells || fields.Count > cacheCells * 4 || naturals.Count > cacheCells * 4) TrimFor(cell); // callers trim too; this is the backstop
        if (forcedByRegion.Count > cacheCells / 10) forcedByRegion.Clear(); // a few bytes a region, but a long journey adds them all
        Placed[] own = Naturals(cell);
        ForcedOf(RegionOf(cell)).TryGetValue(cell, out List<Placed> forced);
        int count = own.Length + (forced != null ? forced.Count : 0);
        GeneratedAsteroid[] array = NoBodies; // about half the cells hold nothing: they share one empty array
        if (count > 0)
        {
            array = new GeneratedAsteroid[count];
            int n = 0;
            for (int i = 0; i < own.Length; i++) array[n++] = own[i].Body;
            if (forced != null) for (int i = 0; i < forced.Count; i++) array[n++] = forced[i].Body;
            // By id, planet first: a few items, so an insertion sort (ids are unique, so the order is the same as any sort's).
            for (int i = 1; i < count; i++)
            {
                GeneratedAsteroid item = array[i];
                int k = i - 1;
                while (k >= 0 && array[k].Id.Index > item.Id.Index) { array[k + 1] = array[k]; k--; }
                array[k + 1] = item;
            }
        }
        results[cell] = array;
        // Once a cell has its result, its field and rolls are only needed to work out its region's forced bodies, which are done by now.
        naturals.Remove(cell);
        fields.Remove(cell);
        return array;
    }

    /// <summary>The home planet: the planet of the home cell (at galactic zero), the one with a home planet's Mass. False if the cell has none.</summary>
    public bool HomePlanet(out GeneratedAsteroid planet)
    {
        planet = default;
        bool found = false;
        foreach (GeneratedAsteroid body in BodiesOfCell(Long3.Zero))
        {
            if (KindOf(body.Mass) != BigBodyKind.Planet) continue;
            bool isHome = body.Mass >= HomePlanetMinMass * 0.999 && body.Mass <= HomePlanetMaxMass * 1.001;
            if (found && !isHome) continue; // the first planet, unless a later one is in the home planet's Mass range
            planet = body; found = true;
            if (isHome) break;
        }
        return found;
    }

    /// <summary>Every moon and planet in a region.</summary>
    public List<GeneratedAsteroid> BodiesOfRegion(Long3 region)
    {
        var list = new List<GeneratedAsteroid>();
        foreach (Long3 cell in CellsOfRegion(region)) list.AddRange(BodiesOfCell(cell));
        return list;
    }


    /// <summary>
    /// How far from the camera a distant stand-in is drawn, from its true distance. Out to near it is drawn where it is. Beyond, the distance
    /// is squeezed smoothly toward most (which should sit inside the far clip): nearer and further bodies keep their order, nothing jumps where
    /// the squeeze starts, and the stand-in never reaches the far plane. The body is drawn at the same ratio of its size, so it looks the same
    /// from the camera.
    /// </summary>
    public static double StandInDistance(double distance, double near, double most)
    {
        if (distance <= near) return distance;
        // Logarithmic, not exponential: an exponential squeeze reaches `most` within a few `room`s, so a planet at 100 km and a star at 5,000 km
        // were drawn at the same float distance and fought over depth (the sun showed through the planet's edge). With u = ln(distance / near)
        // the drawn distance is near + room * u / (u + c): strictly increasing with a gap that stays visible to the depth buffer out to
        // millions of km, slope 1 where the squeeze starts (c = room / near), always below `most` and never beyond the true distance.
        double room = most - near;
        double u = Math.Log(distance / near);
        double c = room / near;
        return near + room * u / (u + c);
    }

    /// <summary>Drops what was cached (a long journey would otherwise keep every cell it passed).</summary>
    public void Trim()
    {
        fields.Clear();
        naturals.Clear();
        forcedByRegion.Clear();
        results.Clear();
    }

    /// <summary>
    /// The backstop's trim. A layout with a big cache (the map's) drops only the cells farthest from the one being asked for, down to 90 percent
    /// of the limit, so a recentre keeps the cells it still needs; the usual small layout forgets everything, as it always did.
    /// </summary>
    void TrimFor(Long3 centre)
    {
        if (cacheCells <= MaxCachedCells || results.Count <= cacheCells) { Trim(); return; }
        const int Rings = 512;
        var rings = new int[Rings];
        foreach (KeyValuePair<Long3, GeneratedAsteroid[]> kv in results) rings[RingOf(kv.Key, centre, Rings)]++;
        int keep = (int)(cacheCells * 0.9), kept = 0, limit = 0;
        while (limit < Rings - 1 && kept + rings[limit] <= keep) kept += rings[limit++];
        var drop = new List<Long3>(results.Count - kept);
        foreach (KeyValuePair<Long3, GeneratedAsteroid[]> kv in results)
            if (RingOf(kv.Key, centre, Rings) >= limit) drop.Add(kv.Key);
        for (int i = 0; i < drop.Count; i++) results.Remove(drop[i]);
        fields.Clear(); // small, and worked out again when asked for
        naturals.Clear();
    }

    static int RingOf(Long3 cell, Long3 centre, int rings)
    {
        double dx = cell.X - centre.X, dy = cell.Y - centre.Y, dz = cell.Z - centre.Z;
        return (int)Math.Min(rings - 1, Math.Sqrt(dx * dx + dy * dy + dz * dz));
    }

    /// <summary>Most result cells kept before the layout forgets them all (the same limit the streamer trims at).</summary>
    public const int MaxCachedCells = 4000;

    /// <summary>How many cells are cached.</summary>
    public int CachedCells => results.Count;

    // ------------------------------------------------------------------ the cell

    /// <summary>A body with where it sits in its cell, for the keep-out checks.</summary>
    sealed class Placed
    {
        public GeneratedAsteroid Body;
        /// <summary>Metres from the cell's centre.</summary>
        public Double3 Local;
        public double Reach;
        public BigBodyKind Kind;
    }

    /// <summary>The numbers a body is made from before it has a place.</summary>
    internal struct Traits
    {
        public BigBodyKind Kind;
        public double Mass, Reach, Spacing, Lump, Frequency;
        public AsteroidFamily Family;
        public ulong Hash;
    }

    static Long3 CentreSectorOf(Long3 cell) =>
        new Long3(cell.X * GalaxyRules.FieldCellSectors, cell.Y * GalaxyRules.FieldCellSectors, cell.Z * GalaxyRules.FieldCellSectors);

    GalaxyField FieldOf(Long3 cell)
    {
        if (fields.TryGetValue(cell, out GalaxyField known)) return known;
        return fields[cell] = GalaxyLayout.FieldOfCell(seed, cell);
    }

    static IEnumerable<Long3> CellsOfRegion(Long3 region)
    {
        for (long z = 0; z < RegionCells; z++)
            for (long y = 0; y < RegionCells; y++)
                for (long x = 0; x < RegionCells; x++)
                    yield return new Long3(region.X * RegionCells - 1 + x, region.Y * RegionCells - 1 + y, region.Z * RegionCells - 1 + z);
    }

    /// <summary>The same cells as CellsOfRegion, in the same order, into an array (no iterator object).</summary>
    static void FillRegionCells(Long3 region, Long3[] into)
    {
        int n = 0;
        for (long z = 0; z < RegionCells; z++)
            for (long y = 0; y < RegionCells; y++)
                for (long x = 0; x < RegionCells; x++)
                    into[n++] = new Long3(region.X * RegionCells - 1 + x, region.Y * RegionCells - 1 + y, region.Z * RegionCells - 1 + z);
    }

    /// <summary>What the cell's own rolls give: the planet, then up to three moons (the home cell: a planet and a moon).</summary>
    Placed[] Naturals(Long3 cell)
    {
        if (naturals.TryGetValue(cell, out Placed[] known)) return known;
        List<Placed> list = naturalScratch;
        list.Clear();
        GalaxyField field = FieldOf(cell);
        Placed planet = null;
        if (cell == Long3.Zero)
        {
            planet = TryPlace(cell, 0, BigBodyKind.Planet, list, field, null);
            if (planet != null) list.Add(planet);
            Placed moon = TryPlace(cell, 1, BigBodyKind.Moon, list, field, planet);
            if (moon != null) list.Add(moon);
        }
        else
        {
            var rng = new Rng(SeedHash.Hash(seed, cell.X, cell.Y, cell.Z, 0x42494742)); // "BIGB"
            bool hasPlanet = rng.Chance(planetChance);
            double moonRoll = rng.NextDouble();
            int moons = !naturalMoons ? 0 : moonRoll < 0.5 ? 0 : moonRoll < 0.8 ? 1 : moonRoll < 0.95 ? 2 : 3;
            if (hasPlanet)
            {
                planet = TryPlace(cell, 0, BigBodyKind.Planet, list, field, null);
                if (planet != null) list.Add(planet);
            }
            for (int slot = 1; slot <= moons; slot++)
            {
                Placed moon = TryPlace(cell, slot, BigBodyKind.Moon, list, field, planet);
                if (moon != null) list.Add(moon);
            }
        }
        Placed[] array = list.Count == 0 ? NoPlaced : list.ToArray();
        list.Clear();
        naturals[cell] = array;
        return array;
    }

    // ------------------------------------------------------------------ the region guarantee

    /// <summary>The planet and moon forced into the region, if it rolled none, by the cell they are in.</summary>
    Dictionary<Long3, List<Placed>> ForcedOf(Long3 region)
    {
        if (forcedByRegion.TryGetValue(region, out Dictionary<Long3, List<Placed>> known)) return known;
        FillRegionCells(region, regionCells);
        bool hasPlanet = false, hasMoon = false;
        for (int c = 0; c < regionCells.Length && !(hasPlanet && hasMoon); c++) // one of each is enough: nothing is forced then
            foreach (Placed p in Naturals(regionCells[c]))
            {
                if (p.Kind == BigBodyKind.Planet) hasPlanet = true; else hasMoon = true;
            }

        Dictionary<Long3, List<Placed>> forced = null; // most regions need nothing forced: they share the empty one
        if (!hasPlanet || !hasMoon) forced = new Dictionary<Long3, List<Placed>>();

        if (!hasPlanet)
        {
            HashedOrder(region, 0x504C4E54); // "PLNT"
            for (int c = 0; c < regionOrder.Length; c++)
            {
                Long3 cell = regionOrder[c];
                obstacleScratch.Clear();
                obstacleScratch.AddRange(Naturals(cell));
                Placed planet = TryPlace(cell, 0, BigBodyKind.Planet, obstacleScratch, FieldOf(cell), null);
                if (planet == null) continue;
                forced[cell] = new List<Placed> { planet };
                break;
            }
        }

        if (!hasMoon)
        {
            HashedOrder(region, 0x4D4F4F4E); // "MOON"
            for (int c = 0; c < regionOrder.Length; c++)
            {
                Long3 cell = regionOrder[c];
                List<Placed> obstacles = obstacleScratch;
                obstacles.Clear();
                obstacles.AddRange(Naturals(cell));
                Placed planet = null;
                if (forced.TryGetValue(cell, out List<Placed> already)) { obstacles.AddRange(already); planet = already[0]; }
                else foreach (Placed p in obstacles) if (p.Kind == BigBodyKind.Planet) planet = p;
                Placed moon = TryPlace(cell, 1, BigBodyKind.Moon, obstacles, FieldOf(cell), planet);
                if (moon == null) continue;
                if (!forced.TryGetValue(cell, out List<Placed> list)) forced[cell] = list = new List<Placed>();
                list.Add(moon);
                break;
            }
        }

        if (forced == null || forced.Count == 0) forced = NoForced;
        forcedByRegion[region] = forced;
        return forced;
    }

    /// <summary>The region's cells (regionCells, filled by the caller) into regionOrder, in an order that depends only on the seed, the region and a tag.</summary>
    void HashedOrder(Long3 region, long tag)
    {
        Array.Copy(regionCells, regionOrder, regionCells.Length);
        var rng = new Rng(SeedHash.Hash(seed, region.X, region.Y, region.Z, tag));
        for (int i = regionOrder.Length - 1; i > 0; i--)
        {
            int j = rng.Range(0, i + 1);
            Long3 swap = regionOrder[i]; regionOrder[i] = regionOrder[j]; regionOrder[j] = swap;
        }
    }

    // ------------------------------------------------------------------ making and placing a body

    Traits MakeTraits(Long3 cell, int slot, BigBodyKind kind, double shrink, ref AsteroidFamily familyOf)
    {
        bool home = cell == Long3.Zero && kind == BigBodyKind.Planet;
        return TraitsOf(SeedHash.Hash(seed, cell.X, cell.Y, cell.Z, 0x4249474200L + slot), kind, home, shrink, 0.0, ref familyOf);
    }

    /// <summary>The numbers of a solar system's planet or moon (SolarSystem). LeastMass, 0 to 1, keeps it out of the light end of its kind.</summary>
    internal static Traits TraitsFor(ulong hash, BigBodyKind kind, double shrink, double leastMass = 0.0)
    {
        AsteroidFamily family = null;
        return TraitsOf(hash, kind, false, shrink, leastMass, ref family);
    }

    static Traits TraitsOf(ulong hash, BigBodyKind kind, bool home, double shrink, double leastMass, ref AsteroidFamily familyOf)
    {
        var rng = new Rng(hash);
        double massRoll = rng.NextDouble(), lumpRoll = rng.NextDouble(), frequencyRoll = rng.NextDouble(), roughRoll = rng.NextDouble();
        if (leastMass > 0.0) massRoll = leastMass + (1.0 - leastMass) * massRoll;

        double min = kind == BigBodyKind.Moon ? MoonMinMass : home ? HomePlanetMinMass : PlanetMinMass;
        double max = kind == BigBodyKind.Moon ? MoonMaxMass : home ? HomePlanetMaxMass : PlanetMaxMass;
        double mass = Math.Pow(10.0, Math.Log10(min) + (Math.Log10(max) - Math.Log10(min)) * massRoll); // log-uniform
        if (shrink < 1.0) mass = Math.Max(kind == BigBodyKind.Moon ? MoonMinMass : PlanetMinMass, mass * shrink);

        double lump, lumpsPerRadius;
        AsteroidFamily family;
        if (kind == BigBodyKind.Moon)
        {
            // Made like an asteroid: a family of its own, and a roughness from smooth to as lumpy as the home asteroids.
            if (familyOf == null) familyOf = AsteroidFamily.Make(SeedHash.Combine(hash, 0x4D464D), moon: true); // the same every round: made once
            family = familyOf;
            double smoothLump = Math.Min(GalaxyRules.MaxLump * 1.25, (GalaxyRules.MinLump + (GalaxyRules.MaxLump - GalaxyRules.MinLump) * lumpRoll) * family.LumpBias);
            double smoothLumps = GalaxyRules.MinLumpsPerRadius + (GalaxyRules.MaxLumpsPerRadius - GalaxyRules.MinLumpsPerRadius) * frequencyRoll;
            double rough = GalaxyRules.Roughness(roughRoll, mass);
            lump = smoothLump + (GalaxyRules.HomeLump - smoothLump) * rough;
            lumpsPerRadius = smoothLumps + (GalaxyRules.HomeLumpsPerRadius - smoothLumps) * rough;
        }
        else
        {
            // A planet is pulled round by its own gravity: mountains of 1 to 4 percent of its radius, a couple of broad swells.
            if (familyOf == null) familyOf = AsteroidFamily.MakeWide(SeedHash.Combine(hash, 0x504657));
            family = familyOf;
            lump = 0.01 + 0.03 * lumpRoll;
            lumpsPerRadius = 1.5 + 2.0 * frequencyRoll;
        }

        double spacing = BodyResolution.SpacingFor(mass);
        BodyLayout layout = BodyResolution.LayoutFor(mass, lump, spacing);
        return new Traits
        {
            Kind = kind, Mass = mass, Reach = layout.BoundingRadius, Spacing = spacing, Lump = lump, Family = family, Hash = hash,
            Frequency = lumpsPerRadius / layout.RadiusFraction, // Body Shape's Lump Frequency counts cycles across the whole volume
        };
    }

    /// <summary>Whether a body of this reach fits at this place in the cell (metres from the cell's centre).</summary>
    bool Fits(Long3 cell, Double3 local, double reach, List<Placed> others, int lobeCount, int starCount)
    {
        double half = CellHalf - EdgeKeepOut - reach;
        if (Math.Abs(local.X) > half || Math.Abs(local.Y) > half || Math.Abs(local.Z) > half) return false;
        for (int i = 0; i < lobeCount; i++)
            if ((local - lobeCentres[i]).Length - lobeRadii[i] - reach < FieldClearance) return false;
        for (int i = 0; i < starCount; i++)
            if ((local - starCentres[i]).Length < starClear[i] + reach) return false;
        foreach (Placed other in others)
            if ((local - other.Local).Length - other.Reach - reach < BodyGap) return false;
        if (cell == Long3.Zero)
        {
            double fromZero = local.Length;
            if (fromZero - reach < HomeKeepOut || fromZero < HomeMinDistance || fromZero > HomeMaxDistance) return false;
        }
        return true;
    }

    /// <summary>
    /// Places one body in a cell: the numbers from its own hash, the place by rejection sampling (a moon first tries near its planet).
    /// Null when no place was found even for a lighter body.
    /// </summary>
    Placed TryPlace(Long3 cell, int slot, BigBodyKind kind, List<Placed> others, GalaxyField field, Placed planet)
    {
        GalacticPosition cellCentre = GalacticPosition.CentreOf(CentreSectorOf(cell));
        int lobeCount = 0;
        if (field != null)
        {
            lobeCount = field.Lobes.Length;
            if (lobeCentres.Length < lobeCount) { lobeCentres = new Double3[lobeCount]; lobeRadii = new double[lobeCount]; }
            for (int i = 0; i < lobeCount; i++)
            {
                lobeCentres[i] = (field.Centre - cellCentre) + field.Lobes[i].Offset;
                lobeRadii[i] = field.Lobes[i].Radius;
            }
        }

        // Stars whose clear zone may touch the cell (none in the home cell: its star is far from zero), as centres in the cell's own metres.
        int starCount = 0;
        if (cell != Long3.Zero)
        {
            List<Star> near = starScratch;
            near.Clear();
            StarKeepOut.StarsNear(seed, cellCentre, CellHalf * 1.8, near);
            List<GasGiant> giants = giantScratch;
            giants.Clear();
            GiantKeepOut.GiantsNear(seed, cellCentre, CellHalf * 1.8, giants); // gas giants keep bodies out like stars
            starCount = near.Count + giants.Count;
            if (starCentres.Length < starCount) { starCentres = new Double3[starCount]; starClear = new double[starCount]; }
            for (int i = 0; i < near.Count; i++) { starCentres[i] = near[i].Centre - cellCentre; starClear[i] = near[i].ClearRadius; }
            for (int i = 0; i < giants.Count; i++)
            {
                starCentres[near.Count + i] = giants[i].Centre - cellCentre;
                starClear[near.Count + i] = giants[i].ClearRadius;
            }
            near.Clear();
            giants.Clear();
        }

        AsteroidFamily family = null;
        for (int round = 0; round < Rounds; round++)
        {
            Traits t = MakeTraits(cell, slot, kind, Math.Pow(ShrinkPerRound, round), ref family);
            var rng = new Rng(SeedHash.Hash(seed, cell.X, cell.Y, cell.Z, 0x504C414300L + slot * 16 + round)); // "PLAC"
            double half = CellHalf - EdgeKeepOut - t.Reach;
            if (half <= 0.0) continue;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                Double3 local;
                if (planet != null && kind == BigBodyKind.Moon && attempt < Attempts * 3 / 4)
                {
                    double distance = planet.Reach + rng.Range(MoonNearMin, MoonNearMax) + t.Reach;
                    local = planet.Local + rng.Direction() * distance;
                }
                else local = new Double3(rng.Range(-half, half), rng.Range(-half, half), rng.Range(-half, half));
                if (!Fits(cell, local, t.Reach, others, lobeCount, starCount)) continue;
                return new Placed { Body = Build(slot, t, cellCentre + local), Local = local, Reach = t.Reach, Kind = kind };
            }
        }
        return null;
    }

    internal static GeneratedAsteroid Build(int slot, Traits t, GalacticPosition position)
    {
        var rng = new Rng(SeedHash.Combine(t.Hash, 0x4C4F4F4B));
        ulong shapeSeed = rng.NextULong();
        ulong paletteSeed = rng.NextULong();
        // A random orientation (uniform over rotations), as the generator does.
        double u1 = rng.NextDouble(), u2 = rng.NextDouble() * 2.0 * Math.PI, u3 = rng.NextDouble() * 2.0 * Math.PI;
        double a = Math.Sqrt(1.0 - u1), b = Math.Sqrt(u1);
        var rotation = new Quat4((float)(a * Math.Sin(u2)), (float)(a * Math.Cos(u2)), (float)(b * Math.Sin(u3)), (float)(b * Math.Cos(u3)));

        byte mask = t.Family.MaskFor(paletteSeed);
        return new GeneratedAsteroid(new BodyId(position.Sector, FirstIndex + slot), position, t.Mass, (float)t.Reach, (float)t.Spacing, t.Family, mask,
                                     shapeSeed, paletteSeed, (float)t.Lump, (float)t.Frequency, rotation, Double3.Zero);
    }
}
