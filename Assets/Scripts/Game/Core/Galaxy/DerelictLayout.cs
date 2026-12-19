using System;
using System.Collections.Generic;

/// <summary>One derelict ship: where, what kind, and the seed its contents and look come from. Everything follows from the galaxy seed and its field.</summary>
public sealed class GeneratedDerelict
{
    /// <summary>Unique among derelicts, stable: the field cell and the number in it ("d3_-1_0_1"). Saves and the map name a derelict by it.</summary>
    public readonly string Key;
    public readonly DerelictKind Kind;
    public readonly GalacticPosition Position;
    public readonly string Name;
    /// <summary>Seeds the contents (DerelictRules.LootFor), the tumble and the wreck's details.</summary>
    public readonly ulong Seed;
    /// <summary>The field cell it belongs to (GalaxyLayout.CellOf).</summary>
    public readonly Long3 FieldCell;

    public GeneratedDerelict(string key, DerelictKind kind, GalacticPosition position, string name, ulong seed, Long3 fieldCell)
    {
        Key = key; Kind = kind; Position = position; Name = name; Seed = seed; FieldCell = fieldCell;
    }
}

/// <summary>
/// Where the derelict ships of the galaxy are, worked out from the galaxy seed alone, in galactic doubles. Each asteroid field (GalaxyLayout)
/// holds 0 to 2 (a quarter none, 45% one, 30% two), each rolled by weight (freighter 12, mining barge 6, survey ship 1). A derelict sits in or
/// just outside one of the field's lobes, 55% to 115% of a lobe's radius from its centre, at a point clear of every asteroid of the field
/// (the generator is asked, so the hulk never sits inside a rock) and, in the home field, at least HomeKeepOut from galactic zero. A try that
/// finds no clear point is dropped, so a field can hold fewer than it rolled; the same seed always gives the same ones. An instance caches what it works out, so
/// keep one per galaxy seed. Not thread safe.
/// </summary>
public sealed class DerelictLayout
{
    /// <summary>How far an asteroid's surface must be from a derelict's centre, at least, in metres (the biggest wreck is about 30 m long).</summary>
    public const double AsteroidClearance = 45.0;
    /// <summary>In the home field, from galactic zero to a derelict, at least.</summary>
    public const double HomeKeepOut = 500.0;
    /// <summary>How far past a field's lobes a derelict can be (a lobe's radius, times this, from its centre).</summary>
    public const double LobeReachFactor = 1.15;
    const int Attempts = 10;

    readonly long seed;
    readonly AsteroidGenerator generator;
    readonly Dictionary<Long3, GeneratedDerelict[]> cache = new Dictionary<Long3, GeneratedDerelict[]>();
    static readonly GeneratedDerelict[] None = new GeneratedDerelict[0];

    public DerelictLayout(long galaxySeed)
    {
        seed = galaxySeed;
        generator = new AsteroidGenerator(galaxySeed);
    }

    /// <summary>The derelicts of one field cell (empty when it is a void).</summary>
    public GeneratedDerelict[] OfFieldCell(Long3 cell)
    {
        if (cache.TryGetValue(cell, out GeneratedDerelict[] known)) return known;
        GeneratedDerelict[] made = Make(cell);
        cache[cell] = made;
        return made;
    }

    /// <summary>Clears the list and fills it with the derelicts within range of a position, nearest first.</summary>
    public void Within(GalacticPosition centre, double range, List<GeneratedDerelict> into)
    {
        into.Clear();
        double pad = range + GalaxyLayout.MaxReach * LobeReachFactor; // a derelict is up to a field's reach from the field's centre, but belongs to the field's cell
        Long3 lo = GalaxyLayout.CellOf((centre - new Double3(pad, pad, pad)).Sector);
        Long3 hi = GalaxyLayout.CellOf((centre + new Double3(pad, pad, pad)).Sector);
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++)
                    foreach (GeneratedDerelict d in OfFieldCell(new Long3(x, y, z)))
                        if (GalacticPosition.Distance(centre, d.Position) <= range) into.Add(d);
        into.Sort((a, b) => GalacticPosition.Distance(centre, a.Position).CompareTo(GalacticPosition.Distance(centre, b.Position)));
    }

    /// <summary>The derelict with a key (as GeneratedDerelict.Key makes it), or null when there is none.</summary>
    public GeneratedDerelict Find(string key)
    {
        if (string.IsNullOrEmpty(key) || key[0] != 'd') return null;
        string[] parts = key.Substring(1).Split('_');
        if (parts.Length != 4 || !long.TryParse(parts[0], out long x) || !long.TryParse(parts[1], out long y) || !long.TryParse(parts[2], out long z)) return null;
        foreach (GeneratedDerelict d in OfFieldCell(new Long3(x, y, z))) if (d.Key == key) return d;
        return null;
    }

    /// <summary>Drops what was cached.</summary>
    public void ClearCache() => cache.Clear();

    // ------------------------------------------------------------------ making them

    GeneratedDerelict[] Make(Long3 cell)
    {
        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
        if (field == null) return None;
        var rng = new Rng(SeedHash.Hash(seed, 0x4445524C4943, cell.X, cell.Y, cell.Z));
        double roll = rng.NextDouble();
        int count = roll < 0.25 ? 0 : roll < 0.70 ? 1 : 2;
        var made = new List<GeneratedDerelict>();
        for (int i = 0; i < count; i++)
        {
            DerelictKind kind = DerelictRules.KindFor(rng.NextDouble());
            ulong derelictSeed = SeedHash.Hash(seed, 0x57524B, cell.X, cell.Y, cell.Z) ^ SeedHash.Mix((ulong)(i + 1));
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                FieldLobe lobe = field.Lobes[rng.Range(0, field.Lobes.Length)];
                GalacticPosition p = field.Centre + lobe.Offset + rng.Direction() * (lobe.Radius * rng.Range(0.55, LobeReachFactor));
                if (!Clear(field, p, made)) continue;
                string key = "d" + cell.X + "_" + cell.Y + "_" + cell.Z + "_" + i;
                made.Add(new GeneratedDerelict(key, kind, p, DerelictRules.NameFor(kind, derelictSeed), derelictSeed, cell));
                break;
            }
        }
        return made.ToArray();
    }

    bool Clear(GalaxyField field, GalacticPosition p, List<GeneratedDerelict> others)
    {
        if (field.IsHome && GalacticPosition.Distance(p, GalacticPosition.Zero) < HomeKeepOut) return false;
        foreach (GeneratedDerelict o in others) if (GalacticPosition.Distance(p, o.Position) < 200.0) return false;
        // The asteroids of the sector it is in, and of the neighbours it is close to the edge of.
        double edge = GalacticPosition.HalfSector - 300.0;
        for (int dx = Near(p.Offset.X, edge); dx <= (p.Offset.X > edge ? 1 : 0); dx++)
            for (int dy = Near(p.Offset.Y, edge); dy <= (p.Offset.Y > edge ? 1 : 0); dy++)
                for (int dz = Near(p.Offset.Z, edge); dz <= (p.Offset.Z > edge ? 1 : 0); dz++)
                    foreach (GeneratedAsteroid a in generator.Generate(new Long3(p.Sector.X + dx, p.Sector.Y + dy, p.Sector.Z + dz)))
                        if (GalacticPosition.Distance(p, a.Position) - a.BoundingRadius < AsteroidClearance) return false;
        return true;
    }

    static int Near(double offset, double edge) => offset < -edge ? -1 : 0;
}
