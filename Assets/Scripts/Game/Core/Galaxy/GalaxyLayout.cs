using System;
using System.Collections.Generic;

/// <summary>
/// The coarse layout of the galaxy: where the asteroid fields are and, by what is left over, the voids between them. Everything is worked
/// out from the galaxy seed and galactic coordinates (sector numbers and doubles, never Unity floats), so any field can be found without
/// generating anything else first.
///
/// The galaxy is cut into field cells, FieldCellSectors sectors (14 km) wide, each centred on a sector. A cell holds a field (about 7 in 10 do)
/// or none. A field is one to three overlapping round lobes, each 0.6 to 1.4 km in radius, so it is a clump a few km across, not a ball. Its
/// centre can be anywhere in the cell that keeps every lobe at least FieldKeepOut (1.5 km) from the cell's edge, so two fields in
/// neighbouring cells are always at least 3 km apart, and usually much more. A field never reaches into another cell, so the field a sector
/// belongs to is found from its own cell alone.
///
/// The cell at galactic zero always has a field, centred within HomeCentreOffset of zero and smaller than most (HomeReach), so the ship starts
/// among generated asteroids (kept clear of the start and the stations, GalaxyRules.ClearOfHome).
///
/// Stars (StarLayout) keep fields out: a field whose lobes (Reach from its centre) would reach into a star's clear zone (radius plus hard
/// altitude) is dropped whole, so its cell is a void. The home field is never touched: the home star sits 20 to 40 km from zero.
/// </summary>
public static class GalaxyLayout
{
    /// <summary>Furthest a lobe may reach from its field's centre, in metres.</summary>
    public const double MaxReach = 2600.0;
    /// <summary>The furthest a field's centre may be from the middle of its cell along an axis, in metres.</summary>
    public const double MaxCentreOffset = GalacticPosition.SectorSize * GalaxyRules.FieldCellSectors * 0.5 - GalaxyRules.FieldKeepOut - MaxReach;
    /// <summary>The home field's lobes reach no further than this from its centre (smaller, so the home planet and moon are near).</summary>
    public const double HomeReach = 1200.0;
    /// <summary>The home field's centre is up to this far from galactic zero along each axis: the ship starts inside the field.</summary>
    public const double HomeCentreOffset = 250.0;

    /// <summary>The field cell a sector is in.</summary>
    public static Long3 CellOf(Long3 sector)
    {
        long h = GalaxyRules.FieldCellSectors / 2;
        return new Long3(SeedHash.FloorDiv(sector.X + h, GalaxyRules.FieldCellSectors),
                         SeedHash.FloorDiv(sector.Y + h, GalaxyRules.FieldCellSectors),
                         SeedHash.FloorDiv(sector.Z + h, GalaxyRules.FieldCellSectors));
    }

    /// <summary>The field in a field cell, or null when the cell is void.</summary>
    public static GalaxyField FieldOfCell(long seed, Long3 cell)
    {
        ulong hash = SeedHash.Hash(seed, cell.X, cell.Y, cell.Z, 0x4649454C44);
        var rng = new Rng(hash);
        bool home = cell == Long3.Zero;
        double roll = rng.NextDouble();
        if (!home && roll >= GalaxyRules.FieldChance) return null;

        var centreSector = new Long3(cell.X * GalaxyRules.FieldCellSectors, cell.Y * GalaxyRules.FieldCellSectors, cell.Z * GalaxyRules.FieldCellSectors);
        Double3 offset = new Double3(rng.Range(-MaxCentreOffset, MaxCentreOffset), rng.Range(-MaxCentreOffset, MaxCentreOffset), rng.Range(-MaxCentreOffset, MaxCentreOffset));
        double reach = home ? HomeReach : MaxReach;
        if (home)
        {
            // Around the start: the ship starts among the home field's asteroids (clear of the start and stations, GalaxyRules.ClearOfHome).
            offset = new Double3(rng.Range(-HomeCentreOffset, HomeCentreOffset), rng.Range(-HomeCentreOffset, HomeCentreOffset),
                                 rng.Range(-HomeCentreOffset, HomeCentreOffset));
        }

        int lobeCount = 1 + rng.Range(0, 3);
        var lobes = new FieldLobe[lobeCount];
        double first = rng.Range(0.8, 1.4) * 1000.0;
        lobes[0] = new FieldLobe(Double3.Zero, Math.Min(first, reach));
        for (int i = 1; i < lobeCount; i++)
        {
            double distance = rng.Range(0.6, 1.2) * 1000.0;
            Double3 direction = rng.Direction();
            double radius = rng.Range(0.6, 1.3) * 1000.0;
            // Keep the lobe inside the reach: shrink it, then pull it in, if it would stick out.
            radius = Math.Min(radius, reach - distance);
            if (radius < 400.0) { radius = 400.0; distance = reach - radius; }
            lobes[i] = new FieldLobe(direction * distance, radius);
        }

        AsteroidFamily family = AsteroidFamily.Make(SeedHash.Combine(hash, 0x464D));
        var made = new GalaxyField(cell, GalacticPosition.CentreOf(centreSector) + offset, lobes, family, home);
        if (!home && !StarKeepOut.IsClear(seed, made.Centre, made.Reach)) return null; // reaches into a star's clear zone: no field here
        return made;
    }

    /// <summary>The field a sector belongs to, or null in a void.</summary>
    public static GalaxyField FieldOfSector(long seed, Long3 sector) => FieldOfCell(seed, CellOf(sector));
}

/// <summary>A round part of a field: an offset from the field's centre and a radius, in metres.</summary>
public readonly struct FieldLobe
{
    public readonly Double3 Offset;
    public readonly double Radius;
    public FieldLobe(Double3 offset, double radius) { Offset = offset; Radius = radius; }
}

/// <summary>One asteroid field: a clump of lobes with a family. Asteroids are placed inside where its density is above zero.</summary>
public sealed class GalaxyField
{
    public readonly Long3 Cell;
    public readonly GalacticPosition Centre;
    public readonly FieldLobe[] Lobes;
    public readonly AsteroidFamily Family;
    /// <summary>The field at galactic zero's cell, put where the player can reach it from the start.</summary>
    public readonly bool IsHome;

    public GalaxyField(Long3 cell, GalacticPosition centre, FieldLobe[] lobes, AsteroidFamily family, bool isHome)
    {
        Cell = cell; Centre = centre; Lobes = lobes; Family = family; IsHome = isHome;
    }

    /// <summary>
    /// How dense the field is at a place, 0 (outside) to 1 (the dense core): full inside half a lobe's radius, then falling smoothly to
    /// nothing at the lobe's edge. Where lobes overlap the denser one counts.
    /// </summary>
    public double DensityAt(GalacticPosition position)
    {
        Double3 fromCentre = position - Centre;
        double best = 0.0;
        foreach (FieldLobe lobe in Lobes)
        {
            double t = (fromCentre - lobe.Offset).Length / lobe.Radius;
            if (t >= 1.0) continue;
            double d;
            if (t <= 0.5) d = 1.0;
            else
            {
                double x = (t - 0.5) * 2.0;
                d = 1.0 - x * x * (3.0 - 2.0 * x);
            }
            if (d > best) best = d;
        }
        return best;
    }

    /// <summary>The furthest any lobe reaches from the field's centre.</summary>
    public double Reach
    {
        get
        {
            double reach = 0.0;
            foreach (FieldLobe lobe in Lobes) reach = Math.Max(reach, lobe.Offset.Length + lobe.Radius);
            return reach;
        }
    }
}

/// <summary>
/// Asks where stars are for the generators (fields, moons and planets, satellites), which run on any thread: a small per-thread cache of
/// the stars of the cells looked at (StarLayout.StarOfCell is pure but builds a mix each time), so a query is a couple of dictionary reads.
/// A star's clear zone always lies inside its own star cell (StarLayout.EdgeMargin), so only the star cell of a place, plus the neighbours
/// it is within reach of, can hold a star that matters.
/// </summary>
public static class StarKeepOut
{
    [ThreadStatic] static Dictionary<Long3, Star> cache;
    [ThreadStatic] static long cacheSeed;
    const int MaxCached = 2048;

    static Star StarIn(long seed, Long3 cell)
    {
        if (cache == null || cacheSeed != seed || cache.Count > MaxCached) { cache = new Dictionary<Long3, Star>(); cacheSeed = seed; }
        if (cache.TryGetValue(cell, out Star s)) return s;
        s = StarLayout.StarOfCell(seed, cell);
        cache[cell] = s;
        return s;
    }

    /// <summary>Adds the stars whose clear zone may be within reach of a sphere at this place (into is not cleared).</summary>
    public static void StarsNear(long seed, GalacticPosition centre, double reach, List<Star> into)
    {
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
                    Star s = StarIn(seed, new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (s != null) into.Add(s);
                }
    }

    /// <summary>Whether a sphere of this reach at this place stays out of every star's clear zone (same answer as StarLayout.IsClear, cheaper).</summary>
    public static bool IsClear(long seed, GalacticPosition centre, double reach)
    {
        var near = new List<Star>(2);
        StarsNear(seed, centre, reach, near);
        foreach (Star s in near)
            if (GalacticPosition.Distance(centre, s.Centre) < s.ClearRadius + reach) return false;
        return GiantKeepOut.IsClear(seed, centre, reach); // gas giants' clear zones are kept out of exactly like stars'
    }
}
