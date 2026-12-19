using System;
using System.Collections.Generic;

/// <summary>
/// Makes the asteroids of one sector from the galaxy seed alone: the same seed and sector always give the same asteroids, whatever was
/// generated before and in whatever order, and it can be called from any thread.
///
/// Space is cut into cells (GalaxyRules.CellSize, 100 m, 20 to a sector side). Each cell may hold one asteroid ("candidate"), placed
/// somewhere in the middle of the cell, if its place is inside a field (GalaxyLayout) and a roll against the field's density and tightness
/// allows it. A candidate's size, shape and makeup come from its field's family and its own cell's hash.
///
/// The gap rule (surfaces at least GalaxyRules.MinGap apart, by each asteroid's bounding radius) is settled with no memory of other sectors:
/// every candidate has a random priority from its hash, and a candidate stays unless a higher-priority neighbour that itself stays is too
/// close. That is the same answer a single pass over the whole galaxy would give, found by looking at the neighbouring cells' candidates,
/// including those in the next sector. Candidates in cells two apart can never conflict (the cell size and jitter see to it), so only the 26
/// adjacent cells are checked.
///
/// Candidates too near the start (galactic zero) or a home station (GalaxyRules.ClearOfHome) are dropped before any of this.
///
/// Planets have loose asteroids of their own too (Satellites): 0 to 20 of them, each of a family of its own (not a field's), scattered
/// SatelliteMinAltitude to SatelliteMaxAltitude above the planet's surface. They are in the sector they sit in, at indices from
/// SatelliteFirstIndex (above any cell's, below a moon's or planet's), so they are asteroids to everything else.
/// </summary>
public sealed class AsteroidGenerator
{
    readonly long seed;
    // The planets, for their satellites: shared by the threads that generate, so behind a lock.
    readonly object planetGate = new object();
    BigBodyLayout planets;
    readonly Dictionary<Long3, GeneratedAsteroid[]> satellitesOfCell = new Dictionary<Long3, GeneratedAsteroid[]>();

    /// <summary>A planet's satellites: how many at most, the first index, and how high above its surface they sit (metres, surface to surface).</summary>
    public const int MaxSatellites = 20, SatelliteFirstIndex = 1 << 20;
    public const double SatelliteMinAltitude = 100.0, SatelliteMaxAltitude = 900.0;

    public AsteroidGenerator(long galaxySeed) { seed = galaxySeed; }

    public long Seed => seed;

    /// <summary>The asteroids of a sector, in index order: a field's, then any planet's satellites in it. Empty for a sector in a void.</summary>
    public GeneratedAsteroid[] Generate(Long3 sector)
    {
        var result = new List<GeneratedAsteroid>();
        GenerateField(sector, result);
        foreach (GeneratedAsteroid a in SatellitesOfCell(GalaxyLayout.CellOf(sector)))
            if (a.Position.Sector == sector) result.Add(a);
        return result.Count == 0 ? Array.Empty<GeneratedAsteroid>() : result.ToArray();
    }

    void GenerateField(Long3 sector, List<GeneratedAsteroid> result)
    {
        var run = new Run(seed);
        // A sector in a void (the common case: most space is) has no field at all.
        GalaxyField field = run.FieldOfSector(sector);
        if (field == null) return;

        const int n = CellsPerAxis;
        long baseX = sector.X * n, baseY = sector.Y * n, baseZ = sector.Z * n;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var cell = new Long3(baseX + i, baseY + j, baseZ + k);
                    if (!run.Stays(cell)) continue;
                    result.Add(run.Build(sector, i + n * j + n * n * k, cell));
                }
    }

    /// <summary>The satellites of the planet in a field cell (none when it has no planet), worked out once per cell.</summary>
    public GeneratedAsteroid[] SatellitesOfCell(Long3 cell)
    {
        lock (planetGate)
        {
            if (satellitesOfCell.TryGetValue(cell, out GeneratedAsteroid[] known)) return known;
            planets ??= new BigBodyLayout(seed);
            if (planets.CachedCells > 4000) planets.Trim();
            if (satellitesOfCell.Count > 4000) satellitesOfCell.Clear();
            GeneratedAsteroid[] bodies = planets.BodiesOfCell(cell);
            var made = new List<GeneratedAsteroid>();
            foreach (GeneratedAsteroid planet in bodies)
                if (BigBodyLayout.KindOf(planet.Mass) == BigBodyKind.Planet) Satellites(seed, planet, bodies, made);
            GeneratedAsteroid[] array = made.ToArray();
            satellitesOfCell[cell] = array;
            return array;
        }
    }

    /// <summary>
    /// A planet's 0 to MaxSatellites loose asteroids, each of a family of its own: placed by rejection sampling, MinGap clear of each other and
    /// of the cell's moons, and clear of the home area as field asteroids are. Everything follows from the planet's id.
    /// </summary>
    static void Satellites(long seed, GeneratedAsteroid planet, GeneratedAsteroid[] neighbours, List<GeneratedAsteroid> into)
    {
        ulong planetHash = SeedHash.Combine(SeedHash.Hash(seed, planet.Id.Sector.X, planet.Id.Sector.Y, planet.Id.Sector.Z, planet.Id.Index), 0x534154);
        var count = new Rng(planetHash);
        int n = count.Range(0, MaxSatellites + 1);
        int first = into.Count;
        for (int i = 0; i < n; i++)
        {
            ulong hash = SeedHash.Combine(planetHash, i + 1);
            var rng = new Rng(hash);
            AsteroidFamily family = AsteroidFamily.Make(SeedHash.Combine(hash, 0x46414D53));
            double massRoll = rng.NextDouble(), lumpRoll = rng.NextDouble(), frequencyRoll = rng.NextDouble(), roughRoll = rng.NextDouble();
            double mass = Math.Min(GalaxyRules.MaxMass, Math.Max(GalaxyRules.MinMass, family.MassAt(massRoll)));
            Shape(mass, family, lumpRoll, frequencyRoll, roughRoll, out double bound, out float lump, out float frequency);

            bool placed = false;
            GalacticPosition position = default;
            for (int attempt = 0; attempt < 16 && !placed; attempt++)
            {
                Double3 direction = rng.Direction();
                double altitude = rng.Range(SatelliteMinAltitude, SatelliteMaxAltitude);
                position = planet.Position + direction * (planet.BoundingRadius + altitude + bound);
                placed = Clear(seed, position, bound, planet, neighbours, into, first);
            }
            if (!placed) continue;

            var shape = new Rng(SeedHash.Combine(hash, 0x4C4F4F4B));
            ulong shapeSeed = shape.NextULong();
            ulong paletteSeed = shape.NextULong();
            double u1 = shape.NextDouble(), u2 = shape.NextDouble() * 2.0 * Math.PI, u3 = shape.NextDouble() * 2.0 * Math.PI;
            double a = Math.Sqrt(1.0 - u1), b = Math.Sqrt(u1);
            var rotation = new Quat4((float)(a * Math.Sin(u2)), (float)(a * Math.Cos(u2)), (float)(b * Math.Sin(u3)), (float)(b * Math.Cos(u3)));
            Double3 spin = Double3.Zero;
            double spinRoll = shape.NextDouble();
            double rate = shape.Range(GalaxyRules.MinSpin, GalaxyRules.MaxSpin);
            Double3 axis = shape.Direction();
            if (spinRoll < GalaxyRules.SpinChance) spin = axis * rate;

            family.MakeupFor(paletteSeed, out byte mask);
            into.Add(new GeneratedAsteroid(new BodyId(position.Sector, SatelliteFirstIndex + i), position, mass, (float)bound, (float)BodyResolution.SpacingFor(mass), family, mask,
                                           shapeSeed, paletteSeed, lump, frequency, rotation, spin));
        }
    }

    /// <summary>A satellite there would be MinGap clear of the planet's other satellites so far, of the cell's moons, of the home area, and of every star's clear zone.</summary>
    static bool Clear(long seed, GalacticPosition at, double bound, GeneratedAsteroid planet, GeneratedAsteroid[] neighbours, List<GeneratedAsteroid> made, int first)
    {
        for (int k = first; k < made.Count; k++)
            if (GalacticPosition.Distance(at, made[k].Position) < bound + made[k].BoundingRadius + GalaxyRules.MinGap) return false;
        foreach (GeneratedAsteroid body in neighbours)
            if (body.Id != planet.Id && GalacticPosition.Distance(at, body.Position) < bound + body.BoundingRadius + GalaxyRules.MinGap) return false;
        if (!StarKeepOut.IsClear(seed, at, bound)) return false; // never inside a star's clear zone (a planet's own keep-out makes this rare)
        Double3 metres = at - GalacticPosition.Zero;
        if (metres.Length - bound < GalaxyRules.HomeAreaReach && !GalaxyRules.ClearOfHome(metres.X, metres.Y, metres.Z, bound)) return false;
        return true;
    }

    /// <summary>An asteroid's shape from its Mass, its family and its rolls: how far it reaches, how lumpy it is and how many lumps go round it.</summary>
    static void Shape(double mass, AsteroidFamily family, double lumpRoll, double frequencyRoll, double roughRoll, out double bound, out float lump, out float frequency)
    {
        // Smooth shape first, then pulled toward the home asteroids' roughness by how rough this one is.
        double smoothLump = Math.Min(GalaxyRules.MaxLump * 1.25, (GalaxyRules.MinLump + (GalaxyRules.MaxLump - GalaxyRules.MinLump) * lumpRoll) * family.LumpBias);
        double smoothLumps = GalaxyRules.MinLumpsPerRadius + (GalaxyRules.MaxLumpsPerRadius - GalaxyRules.MinLumpsPerRadius) * frequencyRoll;
        double rough = GalaxyRules.Roughness(roughRoll, mass);
        double lumpValue = smoothLump + (GalaxyRules.HomeLump - smoothLump) * rough;
        double lumpsPerRadius = smoothLumps + (GalaxyRules.HomeLumpsPerRadius - smoothLumps) * rough;
        lump = (float)lumpValue;
        BodyLayout layout = BodyResolution.LayoutFor(mass, lump, BodyResolution.SpacingFor(mass));
        bound = layout.BoundingRadius;
        // Body Shape's Lump Frequency counts cycles across the whole body volume, which is snapped to a power of two voxels.
        frequency = (float)(lumpsPerRadius / layout.RadiusFraction);
    }

    const int CellsPerAxis = GalaxyRules.CellsPerSector;

    /// <summary>One call's working memory: raw candidates and their outcomes, so a cell is worked out once.</summary>
    sealed class Run
    {
        readonly long seed;
        readonly Dictionary<Long3, Raw> raws = new Dictionary<Long3, Raw>();
        readonly Dictionary<Long3, bool> stays = new Dictionary<Long3, bool>();
        readonly Dictionary<Long3, GalaxyField> fields = new Dictionary<Long3, GalaxyField>();
        readonly HashSet<Long3> noField = new HashSet<Long3>();

        public Run(long seed) { this.seed = seed; }

        public GalaxyField FieldOfSector(Long3 sector)
        {
            Long3 cell = GalaxyLayout.CellOf(sector);
            if (fields.TryGetValue(cell, out GalaxyField known)) return known;
            if (noField.Contains(cell)) return null;
            GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
            if (field == null) noField.Add(cell); else fields[cell] = field;
            return field;
        }

        /// <summary>A candidate in a cell before the gap rule: whether there is one, and the numbers that rule needs.</summary>
        struct Raw
        {
            public bool Present;
            public double Mass;
            public float Bound, Lump, LumpFrequency;
            public double Jx, Jy, Jz;
            public ulong Priority, Hash;
            public AsteroidFamily Family;
        }

        static Long3 SectorOf(Long3 cell) =>
            new Long3(SeedHash.FloorDiv(cell.X, CellsPerAxis), SeedHash.FloorDiv(cell.Y, CellsPerAxis), SeedHash.FloorDiv(cell.Z, CellsPerAxis));

        /// <summary>Where the cell's centre is from its sector's centre, along one axis.</summary>
        static double CentreInSector(long cellAxis) => (SeedHash.FloorMod(cellAxis, CellsPerAxis) + 0.5) * GalaxyRules.CellSize - GalacticPosition.HalfSector;

        Raw RawOf(Long3 cell)
        {
            if (raws.TryGetValue(cell, out Raw known)) return known;
            Raw raw = MakeRaw(cell);
            raws[cell] = raw;
            return raw;
        }

        Raw MakeRaw(Long3 cell)
        {
            var none = new Raw();
            Long3 sector = SectorOf(cell);
            GalaxyField field = FieldOfSector(sector);
            if (field == null) return none;

            var centre = new GalacticPosition(sector, new Double3(CentreInSector(cell.X), CentreInSector(cell.Y), CentreInSector(cell.Z)));
            double density = field.DensityAt(centre);
            if (density <= 0.0) return none;

            ulong hash = SeedHash.Hash(seed, cell.X, cell.Y, cell.Z, 0x4153544552);
            var rng = new Rng(hash);
            // Draw in a fixed order whatever is decided, so every value depends only on the cell.
            double roll = rng.NextDouble();
            double massRoll = rng.NextDouble();
            double lumpRoll = rng.NextDouble();
            double frequencyRoll = rng.NextDouble();
            double jx = rng.Range(-0.5, 0.5) * GalaxyRules.Jitter * GalaxyRules.CellSize;
            double jy = rng.Range(-0.5, 0.5) * GalaxyRules.Jitter * GalaxyRules.CellSize;
            double jz = rng.Range(-0.5, 0.5) * GalaxyRules.Jitter * GalaxyRules.CellSize;
            ulong priority = rng.NextULong();
            double roughRoll = rng.NextDouble(); // drawn last, so it changes none of the values above

            AsteroidFamily family = field.Family;
            if (roll >= density * family.Tightness) return none;

            double mass = Math.Min(GalaxyRules.MaxMass, Math.Max(GalaxyRules.MinMass, family.MassAt(massRoll)));
            Shape(mass, family, lumpRoll, frequencyRoll, roughRoll, out double bound, out float lumpValue, out float frequency);

            // The home area: clear of the start and the home stations. (Only cells near zero can be that close.)
            if (Math.Abs(cell.X) < 400 && Math.Abs(cell.Y) < 400 && Math.Abs(cell.Z) < 400)
            {
                double px = cell.X * GalaxyRules.CellSize + GalaxyRules.CellSize * 0.5 - GalacticPosition.HalfSector + jx;
                double py = cell.Y * GalaxyRules.CellSize + GalaxyRules.CellSize * 0.5 - GalacticPosition.HalfSector + jy;
                double pz = cell.Z * GalaxyRules.CellSize + GalaxyRules.CellSize * 0.5 - GalacticPosition.HalfSector + jz;
                if (Math.Sqrt(px * px + py * py + pz * pz) - bound < GalaxyRules.HomeAreaReach &&
                    !GalaxyRules.ClearOfHome(px, py, pz, bound)) return none;
            }

            return new Raw
            {
                Present = true, Mass = mass, Bound = (float)bound, Lump = lumpValue, LumpFrequency = frequency,
                Jx = jx, Jy = jy, Jz = jz, Priority = priority, Hash = hash, Family = family,
            };
        }

        /// <summary>Whether the cell's candidate stays: there is one, and no higher-priority candidate that stays is too close.</summary>
        public bool Stays(Long3 cell)
        {
            if (stays.TryGetValue(cell, out bool known)) return known;
            Raw mine = RawOf(cell);
            bool result = mine.Present;
            for (int dz = -1; dz <= 1 && result; dz++)
                for (int dy = -1; dy <= 1 && result; dy++)
                    for (int dx = -1; dx <= 1 && result; dx++)
                    {
                        if (dx == 0 && dy == 0 && dz == 0) continue;
                        var other = new Long3(cell.X + dx, cell.Y + dy, cell.Z + dz);
                        Raw theirs = RawOf(other);
                        if (!theirs.Present) continue;
                        bool theyWin = theirs.Priority > mine.Priority || (theirs.Priority == mine.Priority && Compare(other, cell) > 0);
                        if (!theyWin || !TooClose(cell, mine, other, theirs)) continue;
                        if (Stays(other)) result = false;
                    }
            stays[cell] = result;
            return result;
        }

        static int Compare(Long3 a, Long3 b)
        {
            int c = a.X.CompareTo(b.X);
            if (c != 0) return c;
            c = a.Y.CompareTo(b.Y);
            return c != 0 ? c : a.Z.CompareTo(b.Z);
        }

        static bool TooClose(Long3 cellA, Raw a, Long3 cellB, Raw b)
        {
            double dx = (cellA.X - cellB.X) * GalaxyRules.CellSize + (a.Jx - b.Jx);
            double dy = (cellA.Y - cellB.Y) * GalaxyRules.CellSize + (a.Jy - b.Jy);
            double dz = (cellA.Z - cellB.Z) * GalaxyRules.CellSize + (a.Jz - b.Jz);
            double reach = a.Bound + b.Bound + GalaxyRules.MinGap;
            return dx * dx + dy * dy + dz * dz < reach * reach;
        }

        public GeneratedAsteroid Build(Long3 sector, int index, Long3 cell)
        {
            Raw raw = RawOf(cell);
            var position = new GalacticPosition(sector, new Double3(CentreInSector(cell.X) + raw.Jx, CentreInSector(cell.Y) + raw.Jy, CentreInSector(cell.Z) + raw.Jz));

            var rng = new Rng(SeedHash.Combine(raw.Hash, 0x4C4F4F4B));
            ulong shapeSeed = rng.NextULong();
            ulong paletteSeed = rng.NextULong();
            // A random orientation (uniform over rotations).
            double u1 = rng.NextDouble(), u2 = rng.NextDouble() * 2.0 * Math.PI, u3 = rng.NextDouble() * 2.0 * Math.PI;
            double a = Math.Sqrt(1.0 - u1), b = Math.Sqrt(u1);
            var rotation = new Quat4((float)(a * Math.Sin(u2)), (float)(a * Math.Cos(u2)), (float)(b * Math.Sin(u3)), (float)(b * Math.Cos(u3)));

            Double3 spin = Double3.Zero;
            double spinRoll = rng.NextDouble();
            double rate = rng.Range(GalaxyRules.MinSpin, GalaxyRules.MaxSpin);
            Double3 axis = rng.Direction();
            if (spinRoll < GalaxyRules.SpinChance) spin = axis * rate;

            raw.Family.MakeupFor(paletteSeed, out byte mask);
            return new GeneratedAsteroid(new BodyId(sector, index), position, raw.Mass, raw.Bound, (float)BodyResolution.SpacingFor(raw.Mass), raw.Family, mask,
                                         shapeSeed, paletteSeed, raw.Lump, raw.LumpFrequency, rotation, spin);
        }
    }
}
