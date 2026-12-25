using System;
using System.Collections.Generic;

/// <summary>What a map marker is (drives its icon and colour). Stars are separate (Star). GasGiant is ready for when they exist.</summary>
public enum MapBodyKind { Planet, Moon, GasGiant, Station }

/// <summary>Questions the map asks of the galaxy, pure: which stars are near a point, how they link, and which cell a point is in.</summary>
public static class MapQuery
{
    /// <summary>Stars link to their nearest others, no further apart than this.</summary>
    public const double LinkMaxLength = 190_000.0;
    /// <summary>The same in a galaxy with solar systems, whose stars are three times as far apart.</summary>
    public const double SystemLinkMaxLength = 560_000.0;
    /// <summary>How many nearest stars each star links to.</summary>
    public const int LinksPerStar = 3;

    /// <summary>Replaces 'into' with the stars whose centre is within range of a point, nearest first (only the star cells that can reach are looked at).</summary>
    public static void StarsWithin(StarLayout layout, GalacticPosition centre, double range, List<Star> into)
    {
        into.Clear();
        if (range < 0) return;
        if (layout.HasSystems)
        {
            layout.WithinSystems(centre, range, into);
            into.RemoveAll(s => GalacticPosition.Distance(s.Centre, centre) > range);
            into.Sort((a, b) => GalacticPosition.Distance(a.Centre, centre).CompareTo(GalacticPosition.Distance(b.Centre, centre)));
            return;
        }
        Long3 c = StarLayout.CellOf(centre);
        long n = (long)Math.Ceiling(range / StarLayout.CellSize);
        const double half = StarLayout.CellSize * 0.5;
        var found = new List<KeyValuePair<double, Star>>();
        for (long x = -n; x <= n; x++)
            for (long y = -n; y <= n; y++)
                for (long z = -n; z <= n; z++)
                {
                    var cell = new Long3(c.X + x, c.Y + y, c.Z + z);
                    // Skip a cell whose box cannot reach the range.
                    Double3 d = StarLayout.CellCentre(cell) - centre;
                    double ex = Math.Max(0.0, Math.Abs(d.X) - half), ey = Math.Max(0.0, Math.Abs(d.Y) - half), ez = Math.Max(0.0, Math.Abs(d.Z) - half);
                    if (ex * ex + ey * ey + ez * ez > range * range) continue;
                    Star s = layout.InCell(cell);
                    if (s == null) continue;
                    double dist = GalacticPosition.Distance(s.Centre, centre);
                    if (dist <= range) found.Add(new KeyValuePair<double, Star>(dist, s));
                }
        found.Sort((a, b) => a.Key.CompareTo(b.Key));
        foreach (var f in found) into.Add(f.Value);
    }

    /// <summary>
    /// Replaces 'into' with undirected links: each star to its LinksPerStar nearest others no further than LinkMaxLength. Each pair appears once
    /// (a below b), as indices into stars, sorted. A star can end up with more than three links when others pick it.
    /// </summary>
    public static void Links(IReadOnlyList<Star> stars, List<(int a, int b)> into, double maxLength = LinkMaxLength)
    {
        into.Clear();
        int count = stars.Count;
        var seen = new HashSet<long>();
        var near = new List<KeyValuePair<double, int>>();
        for (int i = 0; i < count; i++)
        {
            near.Clear();
            for (int j = 0; j < count; j++)
            {
                if (j == i) continue;
                double d = GalacticPosition.Distance(stars[i].Centre, stars[j].Centre);
                if (d <= maxLength) near.Add(new KeyValuePair<double, int>(d, j));
            }
            near.Sort((p, q) => p.Key != q.Key ? p.Key.CompareTo(q.Key) : p.Value.CompareTo(q.Value));
            for (int k = 0; k < near.Count && k < LinksPerStar; k++)
            {
                int j = near[k].Value;
                int a = Math.Min(i, j), b = Math.Max(i, j);
                if (seen.Add((long)a * count + b)) into.Add((a, b));
            }
        }
        into.Sort((p, q) => p.a != q.a ? p.a.CompareTo(q.a) : p.b.CompareTo(q.b));
    }

    /// <summary>The star cell (130 km cube) a point is in.</summary>
    public static Long3 StarCellOf(GalacticPosition p) => StarLayout.CellOf(p);

    /// <summary>A star cell's two opposite corners (lowest and highest on each axis).</summary>
    public static void StarCellBounds(Long3 cell, out GalacticPosition min, out GalacticPosition max)
    {
        GalacticPosition c = StarLayout.CellCentre(cell);
        double h = StarLayout.CellSize * 0.5;
        min = c - new Double3(h, h, h);
        max = c + new Double3(h, h, h);
    }
}
