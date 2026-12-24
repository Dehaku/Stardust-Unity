using System;

/// <summary>
/// A position in the galaxy: which sector it is in (a cube SectorSize metres wide, numbered with 64-bit whole numbers) plus where in that
/// sector (a double offset from the sector's centre, each axis kept within half a sector). It is exact anywhere: the sector number never
/// loses precision, and the offset is always small, so it stays precise to well under a micrometre.
///
/// This is the true position of anything persistent or far away: saves, generation, quests, regions. Unity never sees it directly:
/// WorldOrigin turns it into a Unity position relative to the current origin, which is always a sector's centre. See CLAUDE.md, Floating
/// origin.
/// </summary>
public readonly struct GalacticPosition : IEquatable<GalacticPosition>
{
    /// <summary>Width of a sector in metres. Sectors are also the asteroid generation cells.</summary>
    public const double SectorSize = 2000.0;
    public const double HalfSector = SectorSize / 2.0;

    public readonly Long3 Sector;
    /// <summary>Metres from the sector's centre; each axis in [-HalfSector, HalfSector).</summary>
    public readonly Double3 Offset;

    /// <summary>A position from a sector and any offset from its centre; the offset is carried into neighbouring sectors as needed.</summary>
    public GalacticPosition(Long3 sector, Double3 offset)
    {
        Carry(sector.X, offset.X, out long sx, out double ox);
        Carry(sector.Y, offset.Y, out long sy, out double oy);
        Carry(sector.Z, offset.Z, out long sz, out double oz);
        Sector = new Long3(sx, sy, sz);
        Offset = new Double3(ox, oy, oz);
    }

    public static readonly GalacticPosition Zero = new GalacticPosition(Long3.Zero, Double3.Zero);

    /// <summary>The centre of a sector.</summary>
    public static GalacticPosition CentreOf(Long3 sector) => new GalacticPosition(sector, Double3.Zero);

    /// <summary>The position this many metres from the centre of sector zero (for places near the galaxy's zero and for tests).</summary>
    public static GalacticPosition FromMetres(Double3 metres) => new GalacticPosition(Long3.Zero, metres);

    /// <summary>This position moved by an offset in metres.</summary>
    public static GalacticPosition operator +(GalacticPosition p, Double3 metres) => new GalacticPosition(p.Sector, p.Offset + metres);
    public static GalacticPosition operator -(GalacticPosition p, Double3 metres) => new GalacticPosition(p.Sector, p.Offset - metres);

    /// <summary>
    /// The offset in metres from b to a. Exact while the two are near each other (anything loaded); for far-apart positions it is as precise
    /// as a double of that size allows, which is plenty for directions and distances.
    /// </summary>
    public static Double3 operator -(GalacticPosition a, GalacticPosition b)
    {
        Long3 s = a.Sector - b.Sector;
        return new Double3(s.X * SectorSize, s.Y * SectorSize, s.Z * SectorSize) + (a.Offset - b.Offset);
    }

    /// <summary>Metres between two positions.</summary>
    public static double Distance(GalacticPosition a, GalacticPosition b) => (a - b).Length;

    /// <summary>The sector holding the point this many metres from the centre of sector zero.</summary>
    public static long SectorIndex(double metres) => (long)Math.Floor((metres + HalfSector) / SectorSize);

    static void Carry(long sector, double offset, out long s, out double o)
    {
        s = sector;
        o = offset;
        if (o >= -HalfSector && o < HalfSector) return;
        double carry = Math.Floor((o + HalfSector) / SectorSize);
        s += (long)carry;
        o -= carry * SectorSize;
        // Rounding can leave the offset a hair outside the range; nudge it in.
        if (o >= HalfSector) { o -= SectorSize; s++; }
        else if (o < -HalfSector) { o += SectorSize; s--; }
    }

    public bool Equals(GalacticPosition o) => Sector == o.Sector && Offset == o.Offset;
    public override bool Equals(object obj) => obj is GalacticPosition o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Sector, Offset);
    public static bool operator ==(GalacticPosition a, GalacticPosition b) => a.Equals(b);
    public static bool operator !=(GalacticPosition a, GalacticPosition b) => !a.Equals(b);

    /// <summary>Sector and offset, e.g. "sector (12, -3, 0) + (123.456, 0, -999.5)".</summary>
    public override string ToString() => $"sector {Sector} + {Offset}";

    public GalacticPositionData ToData() => new GalacticPositionData
    {
        sx = Sector.X, sy = Sector.Y, sz = Sector.Z, x = Offset.X, y = Offset.Y, z = Offset.Z,
    };
}

/// <summary>A GalacticPosition in save files (JsonUtility friendly).</summary>
[Serializable]
public struct GalacticPositionData
{
    public long sx, sy, sz;
    public double x, y, z;

    public GalacticPosition ToPosition() => new GalacticPosition(new Long3(sx, sy, sz), new Double3(Fine(x), Fine(y), Fine(z)));
    static double Fine(double d) => double.IsNaN(d) || double.IsInfinity(d) ? 0.0 : d; // a damaged save's: carried into sectors it would be nowhere at all
}
