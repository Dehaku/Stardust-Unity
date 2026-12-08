using System;
using System.Collections.Generic;

/// <summary>
/// What the hyperdrive's mass lock knows about the asteroids along its way. The generator's asteroids (position and bounding radius, in
/// galactic doubles) of each sector the way crosses, whether or not the streamer has loaded them: a sector is generated once and kept
/// (Supply), then each question is a few hundred sphere tests. Asteroids used up are gone and changed or moved ones are where their record
/// says (WorldRecords), so the scan follows the world.
///
/// An asteroid only stops the drive when it is really in the way: the path passes within its Clearance of its surface. One beside the path,
/// or behind it, doesn't. The drive may start inside the clearance of an asteroid and fly away, or past it at a decent distance (Inner); it
/// refuses only when its path aims at the rock closer than that.
///
/// The scan never generates anything itself (the game does that on worker threads, nearest sector first): Look says which sectors it still
/// needs (Missing) and how far ahead the nearest of them is.
/// </summary>
public sealed class AsteroidScan
{
    /// <summary>Clear distance kept from any asteroid's surface, in metres, plus the share of its own size below.</summary>
    public const double ClearanceBase = 40.0;
    /// <summary>More clearance for a bigger asteroid: this many metres per metre of its bounding radius.</summary>
    public const double ClearanceScale = 1.0;
    /// <summary>Starting already inside the clearance, only a path this share of the clearance from the surface or nearer counts.</summary>
    public const double InnerShare = 0.5;

    /// <summary>The clearance kept from an asteroid of this bounding radius, in metres.</summary>
    public static double Clearance(double reach) => ClearanceBase + ClearanceScale * reach;

    /// <summary>How big a sphere around a path takes in every asteroid that could matter (the largest clearance).</summary>
    public static readonly double MaxClearance = Clearance(GalaxyRules.MaxBoundingRadius) + GalaxyRules.MaxBoundingRadius;

    sealed class Cell
    {
        public GeneratedRock[] Generated = Array.Empty<GeneratedRock>();
        public readonly List<LockZone> Zones = new List<LockZone>();
        public int Version = -1;
    }

    readonly struct GeneratedRock
    {
        public readonly BodyId Id;
        public readonly GalacticPosition Position;
        public readonly double Reach;
        public GeneratedRock(BodyId id, GalacticPosition position, double reach) { Id = id; Position = position; Reach = reach; }
    }

    readonly long seed;
    readonly WorldRecords records;
    readonly Dictionary<Long3, Cell> cells = new Dictionary<Long3, Cell>();
    readonly Dictionary<Long3, bool> fieldCells = new Dictionary<Long3, bool>();
    readonly List<(Long3 sector, double along)> tubeAlong = new List<(Long3, double)>();

    public AsteroidScan(long galaxySeed, WorldRecords records)
    {
        seed = galaxySeed;
        this.records = records;
    }

    /// <summary>Sectors held.</summary>
    public int Count => cells.Count;

    /// <summary>The sector's asteroids are known.</summary>
    public bool Has(Long3 sector) => cells.ContainsKey(sector);

    /// <summary>
    /// Whether the sector is open space with no field at all, so it holds no generated asteroid and needs no generating (it is kept as empty
    /// right now). False means the generator has to be run for it.
    /// </summary>
    public bool MarkVoid(Long3 sector)
    {
        if (cells.ContainsKey(sector)) return true;
        Long3 fieldCell = GalaxyLayout.CellOf(sector);
        if (!fieldCells.TryGetValue(fieldCell, out bool hasField)) fieldCells[fieldCell] = hasField = GalaxyLayout.FieldOfCell(seed, fieldCell) != null;
        if (hasField) return false;
        cells[sector] = new Cell();
        return true;
    }

    /// <summary>The generator's asteroids for a sector (what AsteroidGenerator.Generate gave).</summary>
    public void Supply(Long3 sector, GeneratedAsteroid[] asteroids)
    {
        var made = new GeneratedRock[asteroids.Length];
        for (int i = 0; i < made.Length; i++) made[i] = new GeneratedRock(asteroids[i].Id, asteroids[i].Position, asteroids[i].BoundingRadius);
        cells[sector] = new Cell { Generated = made };
    }

    /// <summary>Forgets sectors further than this many sectors from a place (a cube around it), once more than keepAtLeast are held.</summary>
    public void Trim(Long3 around, long sectors, int keepAtLeast)
    {
        if (cells.Count <= keepAtLeast) return;
        var far = new List<Long3>();
        foreach (Long3 key in cells.Keys)
        {
            Long3 d = key - around;
            if (Math.Max(Math.Abs(d.X), Math.Max(Math.Abs(d.Y), Math.Abs(d.Z))) > sectors) far.Add(key);
        }
        foreach (Long3 key in far) cells.Remove(key);
    }

    /// <summary>The sector's zones: the generated asteroids not replaced or used up, and the records in it now. Rebuilt when the records changed.</summary>
    Cell Refresh(Long3 sector, Cell cell)
    {
        int version = records != null ? records.Version : 0;
        if (cell.Version == version) return cell;
        cell.Version = version;
        cell.Zones.Clear();
        foreach (GeneratedRock rock in cell.Generated)
        {
            if (records != null && records.Replaced(rock.Id)) continue;
            cell.Zones.Add(new LockZone(rock.Position, rock.Reach, Clearance(rock.Reach), LockKind.Asteroid));
        }
        if (records == null) return cell;
        IReadOnlyList<BodyId> recorded = records.InSector(sector);
        for (int i = 0; i < recorded.Count; i++)
        {
            if (BigBodyLayout.IsBigId(recorded[i])) continue; // moons and planets are zones of their own
            BodyRecord record = records.Get(recorded[i]);
            if (record?.Spec == null) continue;
            double reach = record.Spec.BoundingRadius;
            cell.Zones.Add(new LockZone(record.Position, reach, Clearance(reach), LockKind.Asteroid));
        }
        return cell;
    }

    /// <summary>
    /// The nearest asteroid whose clearance the path meets within the distance, or Clear. The sectors the path crosses out to scanAhead (at
    /// least the look-ahead) that the scan doesn't know yet are added to missing, nearest first, for the caller to generate; missingAt is the
    /// distance along the path to the first of them (infinity when all it needs is known).
    /// </summary>
    public LockVerdict Look(GalacticPosition from, Double3 direction, double lookahead, double scanAhead, List<Long3> missing, out double missingAt)
    {
        missingAt = double.PositiveInfinity;
        SectorsAlong(from, direction, Math.Max(lookahead, scanAhead), MaxClearance, tubeAlong);
        bool found = false;
        double best = double.PositiveInfinity, surface = 0.0;
        foreach ((Long3 sector, double along) in tubeAlong)
        {
            if (!cells.TryGetValue(sector, out Cell cell))
            {
                if (missing != null) missing.Add(sector);
                missingAt = Math.Min(missingAt, along);
                continue;
            }
            if (along >= best) continue; // can't hold anything nearer than what is found
            List<LockZone> zones = Refresh(sector, cell).Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                double entry = PathEntry(zones[i], from, direction, lookahead);
                if (entry >= best) continue;
                found = true;
                best = entry;
                surface = zones[i].Surface(from);
            }
        }
        return found ? new LockVerdict(best, surface, LockKind.Asteroid) : LockVerdict.Clear;
    }

    /// <summary>
    /// Metres along a path to where it meets an asteroid's clearance (0 if it is already in the way), or infinity if it doesn't within the
    /// distance. Moving away or past never counts; starting inside the clearance counts only if the path aims at the rock within Inner.
    /// </summary>
    public static double PathEntry(LockZone rock, GalacticPosition from, Double3 direction, double maxDistance)
    {
        Double3 toCentre = rock.Centre - from;
        double along = toCentre.Dot(direction);
        if (along <= 0.0) return double.PositiveInfinity; // behind, or beside at the start: moving away
        double outer = rock.Reach + rock.Safe;
        double closest = toCentre.SqrLength - along * along; // squared distance from the centre to the path
        if (toCentre.SqrLength <= outer * outer)
        {
            double inner = rock.Reach + rock.Safe * InnerShare;
            return closest < inner * inner ? 0.0 : double.PositiveInfinity;
        }
        double disc = outer * outer - closest;
        if (disc < 0.0) return double.PositiveInfinity;
        double entry = along - Math.Sqrt(disc);
        return entry <= maxDistance ? Math.Max(0.0, entry) : double.PositiveInfinity;
    }

    /// <summary>
    /// The sectors a capsule (the segment from a place along a direction, thickened by a radius) touches, with how far along the segment
    /// each starts, nearest first.
    /// </summary>
    public static void SectorsAlong(GalacticPosition from, Double3 direction, double length, double radius, List<(Long3 sector, double along)> result)
    {
        result.Clear();
        Double3 end = direction * length;
        double reach = radius + 1e-6;
        // Work in metres from the centre of the sector the path starts in.
        double lo(double a, double b) => Math.Min(a, b) - reach;
        double hi(double a, double b) => Math.Max(a, b) + reach;
        const double half = GalacticPosition.HalfSector, size = GalacticPosition.SectorSize;
        Double3 s = from.Offset, e = from.Offset + end;
        long x0 = (long)Math.Floor((lo(s.X, e.X) + half) / size), x1 = (long)Math.Floor((hi(s.X, e.X) + half) / size);
        long y0 = (long)Math.Floor((lo(s.Y, e.Y) + half) / size), y1 = (long)Math.Floor((hi(s.Y, e.Y) + half) / size);
        long z0 = (long)Math.Floor((lo(s.Z, e.Z) + half) / size), z1 = (long)Math.Floor((hi(s.Z, e.Z) + half) / size);
        for (long z = z0; z <= z1; z++)
            for (long y = y0; y <= y1; y++)
                for (long x = x0; x <= x1; x++)
                {
                    // The sector's box, relative to the start's sector centre.
                    var min = new Double3(x * size - half, y * size - half, z * size - half);
                    var max = new Double3(min.X + size, min.Y + size, min.Z + size);
                    double along = CapsuleEntry(s, direction, length, reach, min, max);
                    if (double.IsPositiveInfinity(along)) continue;
                    result.Add((from.Sector + new Long3(x, y, z), along));
                }
        result.Sort((a, b) => a.along.CompareTo(b.along));
    }

    /// <summary>
    /// How far along the segment it first comes within the radius of the box, or infinity if never: the segment is sampled finely enough
    /// (a quarter of the sector's width) that no sector it grazes is missed, and the radius is padded for the sampling.
    /// </summary>
    static double CapsuleEntry(Double3 start, Double3 direction, double length, double radius, Double3 min, Double3 max)
    {
        double step = GalacticPosition.SectorSize * 0.25;
        double pad = radius + step * 0.5;
        int n = Math.Max(1, (int)Math.Ceiling(length / step));
        for (int i = 0; i <= n; i++)
        {
            double t = Math.Min(length, i * length / n);
            Double3 p = start + direction * t;
            double dx = Math.Max(Math.Max(min.X - p.X, 0.0), p.X - max.X);
            double dy = Math.Max(Math.Max(min.Y - p.Y, 0.0), p.Y - max.Y);
            double dz = Math.Max(Math.Max(min.Z - p.Z, 0.0), p.Z - max.Z);
            if (dx * dx + dy * dy + dz * dz <= pad * pad) return Math.Max(0.0, t - step);
        }
        return double.PositiveInfinity;
    }
}
