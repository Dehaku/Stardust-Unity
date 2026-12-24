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

    /// <summary>
    /// The body slices: every kind of matter a body's voxels can hold has one, for its texture slice, its look and its ore settings. The ores
    /// keep their own index (0 to OreCount - 1); the rare materials found in moons and planets (Moovium, Gravitite) follow.
    /// </summary>
    public const int BodySliceCount = OreCount + 2;

    /// <summary>The body slice of a kind of matter, or -1 for one bodies never hold (made materials and the rest).</summary>
    public static int BodySlice(Matter m) => (int)m >= 0 && (int)m < OreCount ? (int)m : m == Matter.Moovium ? OreCount : m == Matter.Gravitite ? OreCount + 1 : -1;

    /// <summary>The kind of matter a body slice stands for (BodySlice's inverse).</summary>
    public static Matter OfBodySlice(int slice) => slice < OreCount ? (Matter)slice : slice == OreCount ? Matter.Moovium : Matter.Gravitite;

    /// <summary>A gas: never part of a body's rock.</summary>
    public static bool IsGas(Matter m) => m == Matter.Hydrogen || m == Matter.Helium || m == Matter.Nitrogen || m == Matter.Oxygen || m == Matter.Fluorine
                                          || m == Matter.Neon || m == Matter.Chlorine || m == Matter.Argon;

    /// <summary>What bodies can be made of: the natural materials and every element that isn't a gas.</summary>
    public static bool IsOre(Matter m) => (int)m >= 0 && (int)m < OreCount && !IsGas(m);
    /// <summary>A rare material (MATERIALS.md, Rare Materials): made from elements, but worth Economy.RarePremium times its recipe.</summary>
    public static bool IsRare(Matter m) => m == Matter.Moovium || m == Matter.Gravitite || m == Matter.Helium3 || m == Matter.Cryonite
                                             || m == Matter.Neutronium || m == Matter.Voidglass;
    /// <summary>Whether stations deal in it at all (buy, sell, stock or exchange it). Organic Goo, made only by warping, never is: no one will buy it.</summary>
    public static bool Tradeable(Matter m) => m != Matter.OrganicGoo;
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
            if ((Matter)k == Matter.Helium3) { result[k] = "Helium-3"; continue; }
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
