using System;
using System.Collections.Generic;

/// <summary>
/// Walks the field cells (14 km, BigBodyLayout) around a centre, nearest first, a few at a time, and hands out their planets and moons.
/// The map keeps one and calls Step each frame so thousands of bodies appear without a hitch. In a galaxy with solar systems it walks those instead: all of the
/// one the centre is in, whatever the range, and what is in range of the others.
/// </summary>
public sealed class BodySweep
{
    readonly BigBodyLayout layout;
    struct Entry { public double Distance; public int X, Y, Z; }
    readonly List<Entry> order = new List<Entry>();
    Long3 centreCell;
    int next;
    GalacticPosition from;
    double reach;
    readonly List<SolarSystem> systems = new List<SolarSystem>();

    public BodySweep(BigBodyLayout layout) { this.layout = layout; }

    /// <summary>Cells handled so far, and how many there are in the sweep (those whose nearest point is within range).</summary>
    public int CellsDone => next;
    public int CellsTotal => layout.HasSystems ? systems.Count : order.Count;

    /// <summary>Forgets progress and lines up the cells within range of a centre (metres), nearest first. The next Step starts at the centre's own cell.</summary>
    public void Restart(GalacticPosition centre, double range)
    {
        order.Clear();
        next = 0;
        systems.Clear();
        from = centre; reach = range;
        if (layout.HasSystems)
        {
            if (range < 0) return;
            SolarSystems.Within(layout.Seed, centre, range, systems); // the centre's own first
            systems.Sort((a, b) => SolarSystems.GapTo(a.Cell, centre).CompareTo(SolarSystems.GapTo(b.Cell, centre)));
            return;
        }
        centreCell = BigBodyLayout.CellOf(centre);
        if (range < 0) return;

        // Where the centre sits against the middle of its own cell, so no galactic positions are needed per cell.
        double size = GalacticPosition.SectorSize * GalaxyRules.FieldCellSectors;
        double half = size * 0.5;
        Double3 o = centre - GalacticPosition.CentreOf(new Long3(centreCell.X * GalaxyRules.FieldCellSectors, centreCell.Y * GalaxyRules.FieldCellSectors,
                                                                  centreCell.Z * GalaxyRules.FieldCellSectors));
        int n = (int)Math.Ceiling(range / size) + 1;
        double r2 = range * range;
        for (int i = -n; i <= n; i++)
        {
            double ex = Gap(i * size - o.X, half);
            for (int j = -n; j <= n; j++)
            {
                double ey = Gap(j * size - o.Y, half);
                for (int k = -n; k <= n; k++)
                {
                    double ez = Gap(k * size - o.Z, half);
                    double d2 = ex * ex + ey * ey + ez * ez;
                    if (d2 <= r2) order.Add(new Entry { Distance = d2, X = i, Y = j, Z = k });
                }
            }
        }
        order.Sort((a, b) => a.Distance.CompareTo(b.Distance));
    }

    /// <summary>Distance from the centre to a cell's box along one axis: d is the cell middle's offset, half its half width.</summary>
    static double Gap(double d, double half) => Math.Max(0.0, Math.Abs(d) - half);

    /// <summary>Adds the planets and moons of up to cellBudget more cells to 'into'. Returns true when every cell has been done.</summary>
    public bool Step(int cellBudget, List<GeneratedAsteroid> into)
    {
        if (layout.HasSystems)
        {
            if (next < systems.Count) // one a step: about as long to work out as the cells it stands for
            {
                SolarSystem system = systems[next++];
                bool own = system.Cell == SolarSystems.CellOf(from);
                foreach (GeneratedAsteroid body in system.Bodies)
                    if (own || GalacticPosition.Distance(body.Position, from) <= reach) into.Add(body);
            }
            return next >= systems.Count;
        }
        for (int done = 0; done < cellBudget && next < order.Count; done++, next++)
        {
            Entry e = order[next];
            var cell = new Long3(centreCell.X + e.X, centreCell.Y + e.Y, centreCell.Z + e.Z);
            into.AddRange(layout.BodiesOfCell(cell));
        }
        return next >= order.Count;
    }

    /// <summary>Planet or Moon, by mass (BigBodyLayout.KindOf).</summary>
    public static MapBodyKind KindOf(GeneratedAsteroid body) =>
        BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet ? MapBodyKind.Planet : MapBodyKind.Moon;
}
