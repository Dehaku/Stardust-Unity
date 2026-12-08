using System;

/// <summary>
/// A body's stable name: the sector it was generated in and its index there. The same galaxy seed always gives the same ids, which is how
/// a changed or consumed body is told apart from the one generated again. A negative index is a body made while playing (a piece split off
/// another body): its sector is the one it was made in, and the index counts down from -1 for the whole game.
/// </summary>
public readonly struct BodyId : IEquatable<BodyId>
{
    public readonly Long3 Sector;
    public readonly int Index;

    public BodyId(Long3 sector, int index) { Sector = sector; Index = index; }

    /// <summary>Made by the generator, so it is regenerated from the seed. False for a piece made while playing.</summary>
    public bool IsGenerated => Index >= 0;

    /// <summary>Text form for save files and file names, e.g. "3_-1_0_217".</summary>
    public string Key => $"{Sector.X}_{Sector.Y}_{Sector.Z}_{Index}";

    public static bool TryParse(string key, out BodyId id)
    {
        id = default;
        if (string.IsNullOrEmpty(key)) return false;
        string[] parts = key.Split('_');
        if (parts.Length != 4) return false;
        if (!long.TryParse(parts[0], out long x) || !long.TryParse(parts[1], out long y) || !long.TryParse(parts[2], out long z) || !int.TryParse(parts[3], out int i)) return false;
        id = new BodyId(new Long3(x, y, z), i);
        return true;
    }

    public bool Equals(BodyId o) => Sector == o.Sector && Index == o.Index;
    public override bool Equals(object obj) => obj is BodyId o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Sector, Index);
    public static bool operator ==(BodyId a, BodyId b) => a.Equals(b);
    public static bool operator !=(BodyId a, BodyId b) => !a.Equals(b);
    public override string ToString() => Key;
}
