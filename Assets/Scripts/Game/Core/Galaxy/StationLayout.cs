using System;
using System.Collections.Generic;

/// <summary>What a generated station does (the same jobs as the hand-placed stations: Station.Kind; Exchange has no hand-placed one).</summary>
public enum StationRole { Trade, Cargo, Quest, Exchange }

/// <summary>One generated station: where, what it does and what it is called. Everything follows from the galaxy seed and its cell.</summary>
public sealed class GeneratedStation
{
    /// <summary>Unique, never 0, and never a star's (StarLayout.FirstId) or a body's id.</summary>
    public readonly long Id;
    public readonly StationRole Role;
    public readonly GalacticPosition Position;
    public readonly string Name;
    /// <summary>The station cell (StationLayout.CellOf, the same 130 km cells as the stars).</summary>
    public readonly Long3 Cell;

    public GeneratedStation(long id, StationRole role, GalacticPosition position, string name, Long3 cell)
    {
        Id = id; Role = role; Position = position; Name = name; Cell = cell;
    }
}

/// <summary>
/// Where the generated stations of the galaxy are, worked out from the galaxy seed alone (like StarLayout), in galactic doubles.
/// Space is cut into the same 130 km cells as the stars; a cell holds a station with chance StationChance (as common as the stars), its role
/// rolled by weight (Trade 40, Cargo 35, Quest 25).
///
/// A station is placed by trying up to Attempts points inside the cell (EdgeMargin from its walls) and taking the first that is
/// clear of every star (Star.ClearRadius plus StarClearance, in the cell's own star and its neighbours'), at least BodyClearance from the
/// surface of every moon and planet, and at least HomeKeepOut from galactic zero (home has its own stations). Among those, the first
/// point in a field cell with no asteroid field wins, so no asteroid is ever generated inside a station and the asteroid layout is
/// never changed by stations (fields never reach into another field cell); if every clear point is in a field cell, the one furthest from
/// that field's lobes is used. A cell with no clear point gets no station.
///
/// Exchange stations are a second, separate roll made only in cells that have none of the three above (so every existing station stays where
/// and what it was): a cell without a station holds an Exchange with chance ExchangeChance, at a clear point in empty space (never in a field
/// cell). They are not returned by InCell or Within (which keep the classic stations); ExchangeInCell, InCellAny and WithinAll include them.
///
/// An instance caches what it works out, so keep one per galaxy seed. Not thread safe.
/// </summary>
public sealed class StationLayout
{
    public const int CellSectors = StarLayout.CellSectors;
    public const double CellSize = StarLayout.CellSize;
    /// <summary>Chance a cell has a station: the same as a star.</summary>
    public const double StationChance = StarLayout.StarChance;
    /// <summary>A station stays this far inside its cell's walls.</summary>
    public const double EdgeMargin = 3000.0;
    /// <summary>A station is this far outside every star's clear zone, at least.</summary>
    public const double StarClearance = 20000.0;
    /// <summary>Stations stay this far outside a gas giant's clear zone (GasGiant.ClearRadius), in metres.</summary>
    public const double GiantClearance = 5000.0;
    /// <summary>From a moon or planet's surface to a station, at least.</summary>
    public const double BodyClearance = 5000.0;
    /// <summary>From galactic zero to a station, at least.</summary>
    public const double HomeKeepOut = 30000.0;
    /// <summary>Role weights: Trade, Cargo, Quest.</summary>
    public const double TradeWeight = 40, CargoWeight = 35, QuestWeight = 25;
    /// <summary>Chance a cell with no Trade, Mining or Quest station holds an Exchange station.</summary>
    public const double ExchangeChance = 0.2;
    /// <summary>Station ids start here, clear of star ids (below 1 &lt;&lt; 57) and body ids.</summary>
    public const long FirstId = 1L << 57;

    const long CellsPerAxis = 1L << 18;
    const int Attempts = 48;
    const int CachedBodyCellsMax = 4000;

    readonly long seed;
    readonly StarLayout stars;
    readonly BigBodyLayout bodies;
    readonly Dictionary<Long3, GeneratedStation> cache = new Dictionary<Long3, GeneratedStation>();
    readonly HashSet<Long3> rolledNone = new HashSet<Long3>();
    readonly Dictionary<Long3, GeneratedStation> exchangeCache = new Dictionary<Long3, GeneratedStation>();
    readonly HashSet<Long3> exchangeNone = new HashSet<Long3>();
    // Place's points in a field's cell, and how far each is from that field.
    readonly GalacticPosition[] spotAt = new GalacticPosition[Attempts];
    readonly double[] spotScore = new double[Attempts];

    public StationLayout(long galaxySeed)
    {
        seed = galaxySeed;
        stars = new StarLayout(galaxySeed);
        bodies = new BigBodyLayout(galaxySeed);
    }

    /// <summary>The station cell holding a position (the same cells as the stars').</summary>
    public static Long3 CellOf(GalacticPosition p) => StarLayout.CellOf(p);

    /// <summary>Whether an id is a generated station's.</summary>
    public static bool IsStationId(long id) => id >= FirstId && id < GasGiantLayout.FirstId;

    /// <summary>The station in a cell, or null when the cell rolled none (or had no clear place).</summary>
    public GeneratedStation InCell(Long3 cell)
    {
        if (cache.TryGetValue(cell, out GeneratedStation known)) return known;
        if (rolledNone.Contains(cell)) return null;
        GeneratedStation made = Make(cell);
        if (made != null) cache[cell] = made; else rolledNone.Add(cell);
        return made;
    }

    /// <summary>The Exchange station in a cell, or null (the cell has a classic station, rolled none, or had no clear place in empty space).</summary>
    public GeneratedStation ExchangeInCell(Long3 cell)
    {
        if (exchangeCache.TryGetValue(cell, out GeneratedStation known)) return known;
        if (exchangeNone.Contains(cell)) return null;
        GeneratedStation made = InCell(cell) == null ? MakeExchange(cell) : null;
        if (made != null) exchangeCache[cell] = made; else exchangeNone.Add(cell);
        return made;
    }

    /// <summary>The station of any role in a cell (the classic one, else the Exchange), or null.</summary>
    public GeneratedStation InCellAny(Long3 cell) => InCell(cell) ?? ExchangeInCell(cell);

    /// <summary>Clears the list and fills it with the classic stations (Trade, Cargo, Quest) within range of a position, nearest first.</summary>
    public void Within(GalacticPosition centre, double range, List<GeneratedStation> into) => Gather(centre, range, into, false);

    /// <summary>Like Within, with the Exchange stations too.</summary>
    public void WithinAll(GalacticPosition centre, double range, List<GeneratedStation> into) => Gather(centre, range, into, true);

    /// <summary>
    /// WithinAll done a few cells at a time, for a range so big that working it all out at once would stop the game (the map at 600 km: about
    /// 1,000 cells). Step until it returns true; Found is then what WithinAll gives, in the same order. Until then it holds what was found so far.
    /// </summary>
    public sealed class Sweep
    {
        readonly StationLayout layout;
        readonly GalacticPosition centre;
        readonly double range;
        readonly Long3 lo, hi;
        long x, y, z;
        public readonly List<GeneratedStation> Found;
        public bool Done { get; private set; }

        /// <summary>The list is cleared and becomes Found.</summary>
        public Sweep(StationLayout layout, GalacticPosition centre, double range, List<GeneratedStation> into)
        {
            this.layout = layout; this.centre = centre; this.range = range;
            Found = into;
            into.Clear();
            lo = CellOf(centre - new Double3(range, range, range));
            hi = CellOf(centre + new Double3(range, range, range));
            x = lo.X; y = lo.Y; z = lo.Z;
        }

        /// <summary>Looks at up to this many more cells. True when all are done.</summary>
        public bool Step(int cells)
        {
            while (!Done && cells-- > 0)
            {
                GeneratedStation s = layout.InCellAny(new Long3(x, y, z));
                if (s != null && GalacticPosition.Distance(centre, s.Position) <= range) Found.Add(s);
                if (++z <= hi.Z) continue;
                z = lo.Z;
                if (++y <= hi.Y) continue;
                y = lo.Y;
                if (++x <= hi.X) continue;
                Found.Sort((a, b) => GalacticPosition.Distance(centre, a.Position).CompareTo(GalacticPosition.Distance(centre, b.Position)));
                Done = true;
            }
            return Done;
        }
    }

    void Gather(GalacticPosition centre, double range, List<GeneratedStation> into, bool withExchange)
    {
        into.Clear();
        Long3 lo = CellOf(centre - new Double3(range, range, range));
        Long3 hi = CellOf(centre + new Double3(range, range, range));
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++)
                {
                    GeneratedStation s = withExchange ? InCellAny(new Long3(x, y, z)) : InCell(new Long3(x, y, z));
                    if (s != null && GalacticPosition.Distance(centre, s.Position) <= range) into.Add(s);
                }
        into.Sort((a, b) => GalacticPosition.Distance(centre, a.Position).CompareTo(GalacticPosition.Distance(centre, b.Position)));
    }

    /// <summary>Drops what was cached.</summary>
    public void ClearCache()
    {
        cache.Clear();
        rolledNone.Clear();
        exchangeCache.Clear();
        exchangeNone.Clear();
        bodies.Trim();
    }

    // ------------------------------------------------------------------ making one

    GeneratedStation Make(Long3 cell)
    {
        var rng = new Rng(SeedHash.Hash(seed, 0x53544154494F4E, cell.X, cell.Y, cell.Z));
        if (!rng.Chance(StationChance)) return null;
        StationRole role = RollRole(ref rng);
        GalacticPosition? at = Place(cell, ref rng, false);
        if (at == null) return null;
        long id = FirstId + IdOf(cell);
        return new GeneratedStation(id, role, at.Value, NameFor(id, role), cell);
    }

    /// <summary>The Exchange roll for a cell with no classic station: its own hash, then a clear point in empty space.</summary>
    GeneratedStation MakeExchange(Long3 cell)
    {
        var rng = new Rng(SeedHash.Hash(seed, 0x45584348414E47, cell.X, cell.Y, cell.Z));
        if (!rng.Chance(ExchangeChance)) return null;
        GalacticPosition? at = Place(cell, ref rng, true);
        if (at == null) return null;
        long id = FirstId + IdOf(cell);
        return new GeneratedStation(id, StationRole.Exchange, at.Value, NameFor(id, StationRole.Exchange), cell);
    }

    /// <summary>The place for a station in a cell (see the class summary), or null. VoidOnly: only a point with no asteroid field counts.</summary>
    GalacticPosition? Place(Long3 cell, ref Rng rng, bool voidOnly)
    {
        GalacticPosition cellCentre = StarLayout.CellCentre(cell);
        double room = CellSize * 0.5 - EdgeMargin;

        // The first clear point in empty space wins. Whether a point is clear of moons and planets is by far the slowest thing to ask (it works
        // out whole regions), so points in a field's cell only note their score, and are asked about, best first, when no empty space was found.
        int spots = 0;
        for (int i = 0; i < Attempts; i++)
        {
            GalacticPosition p = cellCentre + new Double3(rng.Range(-room, room), rng.Range(-room, room), rng.Range(-room, room));
            if (!ClearOfHomeAndStars(p)) continue;
            GalaxyField field = GalaxyLayout.FieldOfCell(seed, GalaxyLayout.CellOf(p.Sector));
            if (field == null) { if (ClearOfBodies(p)) return p; continue; } // empty space: no asteroid is ever generated here
            if (voidOnly) continue;
            spotAt[spots] = p;
            spotScore[spots++] = FieldGap(field, p);
        }
        while (spots > 0)
        {
            int best = 0;
            for (int i = 1; i < spots; i++) if (spotScore[i] > spotScore[best]) best = i; // the first of equals
            if (ClearOfBodies(spotAt[best])) return spotAt[best];
            spots--;
            for (int i = best; i < spots; i++) { spotAt[i] = spotAt[i + 1]; spotScore[i] = spotScore[i + 1]; }
        }
        return null;
    }

    bool ClearOfHomeAndStars(GalacticPosition p)
    {
        if (GalacticPosition.Distance(p, GalacticPosition.Zero) < HomeKeepOut) return false;
        Long3 c = StarLayout.CellOf(p);
        for (long x = -1; x <= 1; x++)
            for (long y = -1; y <= 1; y++)
                for (long z = -1; z <= 1; z++)
                {
                    Star s = stars.InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (s != null && GalacticPosition.Distance(p, s.Centre) < s.ClearRadius + StarClearance) return false;
                }
        return GiantKeepOut.IsClear(seed, p, GiantClearance); // and clear of every gas giant's clear zone
    }

    bool ClearOfBodies(GalacticPosition p)
    {
        if (bodies.CachedCells > CachedBodyCellsMax) bodies.Trim();
        double reach = BodyClearance;
        Long3 lo = BigBodyLayout.CellOf(p - new Double3(reach, reach, reach));
        Long3 hi = BigBodyLayout.CellOf(p + new Double3(reach, reach, reach));
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++)
                    foreach (GeneratedAsteroid body in bodies.BodiesOfCell(new Long3(x, y, z)))
                        if (GalacticPosition.Distance(p, body.Position) - body.BoundingRadius < BodyClearance) return false;
        return true;
    }

    /// <summary>How far a point is outside a field's nearest lobe (the bigger the better).</summary>
    static double FieldGap(GalaxyField field, GalacticPosition p)
    {
        Double3 fromCentre = p - field.Centre;
        double gap = double.PositiveInfinity;
        foreach (FieldLobe lobe in field.Lobes) gap = Math.Min(gap, (fromCentre - lobe.Offset).Length - lobe.Radius);
        return gap;
    }

    static long IdOf(Long3 cell)
    {
        long h = CellsPerAxis / 2;
        return ((SeedHash.FloorMod(cell.X + h, CellsPerAxis) * CellsPerAxis) + SeedHash.FloorMod(cell.Y + h, CellsPerAxis)) * CellsPerAxis
               + SeedHash.FloorMod(cell.Z + h, CellsPerAxis);
    }

    /// <summary>The cell a station's id was made from.</summary>
    public static Long3 CellOfId(long id)
    {
        long n = id - FirstId, h = CellsPerAxis / 2;
        return new Long3(n / (CellsPerAxis * CellsPerAxis) - h, n / CellsPerAxis % CellsPerAxis - h, n % CellsPerAxis - h);
    }

    static StationRole RollRole(ref Rng rng)
    {
        double roll = rng.NextDouble() * (TradeWeight + CargoWeight + QuestWeight);
        if (roll < TradeWeight) return StationRole.Trade;
        return roll < TradeWeight + CargoWeight ? StationRole.Cargo : StationRole.Quest;
    }

    // ------------------------------------------------------------------ names

    static readonly string[] Starts = { "Va", "Ke", "Im", "Tor", "Sa", "Ni", "Bel", "Ro", "Qua", "Dre", "Ul", "Mar", "Ixa", "Fe", "Hol", "Zen", "Ca", "Pel", "Ori", "Gan" };
    static readonly string[] Ends = { "ro", "ssa", "rin", "dax", "lis", "na", "tus", "vek", "mar", "len", "ta", "dor", "xis", "ra", "nu" };
    static readonly string[] TradeWords = { "Trade Post", "Market", "Exchange" };
    static readonly string[] CargoWords = { "Mining Station", "Mining Depot", "Mining Post" }; // as many as before 2026-12-23, so each keeps its made-up word
    static readonly string[] QuestWords = { "Quest Office", "Bounty Board", "Contract Desk" };
    static readonly string[] ExchangeWords = { "Rare Exchange", "Swap Hub", "Bourse" };

    /// <summary>A station's name, worked out from its id and role alone (a made-up word and a word for the job).</summary>
    public static string NameFor(long id, StationRole role)
    {
        var rng = new Rng(SeedHash.Hash(id, 0x4E414D45));
        string word = Starts[rng.Range(0, Starts.Length)] + Ends[rng.Range(0, Ends.Length)];
        if (rng.Chance(0.3)) word += Ends[rng.Range(0, Ends.Length)];
        string[] words = role == StationRole.Trade ? TradeWords : role == StationRole.Cargo ? CargoWords : role == StationRole.Exchange ? ExchangeWords : QuestWords;
        return word + " " + words[rng.Range(0, words.Length)];
    }
}
