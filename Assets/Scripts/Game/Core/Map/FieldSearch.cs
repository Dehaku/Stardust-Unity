using System;
using System.Collections.Generic;

/// <summary>A field the Observatory found: the field, and how far its centre is from where the search began.</summary>
public struct FieldHit
{
    public GalaxyField Field;
    public double Distance;
}

/// <summary>What an asteroid field is mostly made of, for the player: its top matters and about what share of its rock each is.</summary>
public static class FieldFacts
{
    const int Samples = 8;

    /// <summary>What a field can be searched for: the elements that can be its ore, then the rocks that can be its bulk.</summary>
    public static readonly Matter[] Searchable = MakeSearchable();

    static Matter[] MakeSearchable()
    {
        var list = new List<Matter>();
        for (int i = 0; i < MatterInfo.Count; i++) if (AsteroidFamily.InBodies((Matter)i) && !AsteroidFamily.InRarePool((Matter)i)) list.Add((Matter)i);
        list.Sort((a, b) => string.CompareOrdinal(MatterInfo.DisplayName(a), MatterInfo.DisplayName(b)));
        list.Add(Matter.Basalt); list.Add(Matter.Regolith); list.Add(Matter.WaterIce);
        return list.ToArray();
    }

    /// <summary>The matter is one of the field's three main ones (its rock, its main ore or its second ore). Traces don't count: they differ from rock to rock.</summary>
    public static bool Has(AsteroidFamily family, Matter matter) => family.Signature == matter || family.Second == matter || family.Natural == matter;

    /// <summary>The field's three main matters, the largest share first, with their shares (0 to 1): the average of a few of its rocks.</summary>
    public static void Top(AsteroidFamily family, Matter[] matter, float[] share)
    {
        matter[0] = family.Natural; matter[1] = family.Signature; matter[2] = family.Second;
        share[0] = share[1] = share[2] = 0f;
        for (int s = 0; s < Samples; s++)
        {
            AsteroidMakeup makeup = family.MakeupFor(SeedHash.Combine(family.Id, 0x544F50 + s));
            Matter[] palette = makeup.Palette();
            float[] shares = makeup.Shares();
            for (int i = 0; i < palette.Length; i++)
                for (int k = 0; k < 3; k++)
                    if (palette[i] == matter[k]) { share[k] += shares[i] / Samples; break; }
        }
        for (int i = 0; i < 2; i++)
            for (int k = i + 1; k < 3; k++)
                if (share[k] > share[i]) { (share[i], share[k]) = (share[k], share[i]); (matter[i], matter[k]) = (matter[k], matter[i]); }
    }
}

/// <summary>
/// The Observatory's search for asteroid fields: the nearest fields to a place, or the nearest that have a matter as one of their three main ones. It walks
/// the field cells in cubic shells outward a few at a time, so it never stops a frame, and is over once it has the wanted number and nothing nearer can be left.
/// </summary>
public sealed class FieldSearch
{
    /// <summary>How far out it looks, in shells of cells (14 km each): about 200 km.</summary>
    public const int MaxShells = 14;
    const double CellSize = GalacticPosition.SectorSize * GalaxyRules.FieldCellSectors;

    readonly long seed;
    readonly Matter? matter;
    readonly int want;
    readonly GalacticPosition from;
    readonly Long3 home;
    readonly double inset; // from the start to the nearest side of its own cell
    int shell, x, y, z;

    /// <summary>What was found, nearest first. While the search goes on a nearer one may still come.</summary>
    public readonly List<FieldHit> Found = new List<FieldHit>();
    public bool Done { get; private set; }
    public int CellsLooked { get; private set; }

    public FieldSearch(long seed, GalacticPosition from, Matter? matter, int want)
    {
        this.seed = seed; this.from = from; this.matter = matter; this.want = want;
        home = GalaxyLayout.CellOf(from.Sector);
        Double3 o = from - GalacticPosition.CentreOf(new Long3(home.X * GalaxyRules.FieldCellSectors, home.Y * GalaxyRules.FieldCellSectors, home.Z * GalaxyRules.FieldCellSectors));
        inset = Math.Max(0.0, CellSize * 0.5 - Math.Max(Math.Abs(o.X), Math.Max(Math.Abs(o.Y), Math.Abs(o.Z))));
    }

    /// <summary>Looks at up to Cells more cells. Returns whether the search is over.</summary>
    public bool Step(int cells)
    {
        while (cells-- > 0 && !Done)
        {
            Look(new Long3(home.X + x, home.Y + y, home.Z + z));
            Next();
        }
        return Done;
    }

    void Look(Long3 cell)
    {
        CellsLooked++;
        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
        if (field == null || (matter.HasValue && !FieldFacts.Has(field.Family, matter.Value))) return;
        double distance = GalacticPosition.Distance(from, field.Centre);
        if (Found.Count >= want && distance >= Found[Found.Count - 1].Distance) return;
        int at = Found.Count;
        while (at > 0 && Found[at - 1].Distance > distance) at--;
        Found.Insert(at, new FieldHit { Field = field, Distance = distance });
        if (Found.Count > want) Found.RemoveAt(Found.Count - 1);
    }

    /// <summary>The next cell of this shell (only its faces), or the next shell; done when no cell further out can hold a nearer field.</summary>
    void Next()
    {
        bool inside = Math.Abs(x) < shell && Math.Abs(y) < shell;
        z += inside ? 2 * shell : 1; // between the faces only the two ends are in the shell
        if (z <= shell) return;
        z = -shell;
        if (++y <= shell) return;
        y = -shell;
        if (++x <= shell) return;
        // Everything in the next shell is at least this far away.
        double nearest = inset + shell * CellSize;
        shell++;
        x = y = z = -shell;
        if (shell > MaxShells || (Found.Count >= want && Found[Found.Count - 1].Distance <= nearest)) Done = true;
    }
}
