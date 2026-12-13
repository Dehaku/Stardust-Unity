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
    /// <summary>
    /// Voxels, palettes and the matter shader index matter below this (Regolith to Neodymium): one texture slice and one look each. The gases in
    /// that range (Hydrogen, Helium, Nitrogen, Oxygen, Fluorine, Neon, Chlorine, Argon) are never in a body: IsOre says what is.
    /// </summary>
    public const int OreCount = (int)Matter.Neodymium + 1;

    /// <summary>A gas: never part of a body's rock.</summary>
    public static bool IsGas(Matter m) => m == Matter.Hydrogen || m == Matter.Helium || m == Matter.Nitrogen || m == Matter.Oxygen || m == Matter.Fluorine
                                          || m == Matter.Neon || m == Matter.Chlorine || m == Matter.Argon;

    /// <summary>What bodies can be made of: the natural materials and every element that isn't a gas.</summary>
    public static bool IsOre(Matter m) => (int)m >= 0 && (int)m < OreCount && !IsGas(m);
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
