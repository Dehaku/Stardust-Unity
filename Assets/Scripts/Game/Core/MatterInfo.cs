using System;

/// <summary>What kind of thing a Matter is (MATERIALS.md).</summary>
public enum MatterGroup
{
    /// <summary>Found in bodies and broken down whole: Regolith, Basalt, Water ice, Ammonia.</summary>
    Natural,
    Element,
    /// <summary>Made by a Fabricator or Assembler.</summary>
    Material,
}

/// <summary>Facts about each kind of Matter: its group, its display name, and which kinds bodies can be made of.</summary>
public static class MatterInfo
{
    /// <summary>Every kind of matter.</summary>
    public static readonly int Count = Enum.GetValues(typeof(Matter)).Length;
    /// <summary>The kinds bodies are made of come first (Regolith to Ammonia): voxels, palettes and the matter shader use only these.</summary>
    public const int OreCount = (int)Matter.Ammonia + 1;

    public static bool IsOre(Matter m) => (int)m < OreCount;
    public static bool IsNatural(Matter m) => m == Matter.Regolith || m == Matter.Basalt || m == Matter.WaterIce || m == Matter.Ammonia;
    public static MatterGroup Group(Matter m) => IsNatural(m) ? MatterGroup.Natural : m >= Matter.TitaniumAlloy ? MatterGroup.Material : MatterGroup.Element;

    static readonly string[] names = MakeNames();

    /// <summary>The name players see: the enum's name with spaces, "Water Ice", "Titanium Alloy".</summary>
    public static string DisplayName(Matter m) => (uint)m < (uint)names.Length ? names[(int)m] : m.ToString();

    static string[] MakeNames()
    {
        var result = new string[Count];
        for (int k = 0; k < Count; k++)
        {
            string raw = ((Matter)k).ToString();
            var sb = new System.Text.StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                if (i > 0 && char.IsUpper(raw[i])) sb.Append(' ');
                sb.Append(raw[i]);
            }
            result[k] = sb.ToString();
        }
        return result;
    }
}
