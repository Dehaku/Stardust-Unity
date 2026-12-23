using System;

/// <summary>
/// The colour a far asteroid's stand-in is drawn in, worked out from what the real body will be made of, so a rock does not change colour when it
/// becomes real. Pure arithmetic (no Unity types): a body's surface is patches of each matter in its palette, so its average colour is the matters'
/// texture colours weighted by how much of the surface each covers.
/// <para>Albedo is the average colour (linear) of each matter's tile in Textures/Asteroids/MatterArray.png (the texture AsteroidOre.shader blends),
/// one RGB triple per body slice (MatterInfo.BodySlice). Regenerate it if the textures change. Abundance mirrors AsteroidOres' default settings
/// (the share of the rock a matter makes up before richness): if those are tuned, tune this table with them.</para>
/// </summary>
public static class StandInLook
{
    /// <summary>What the outer crust leaves of an ore's share at the surface (1 - AsteroidOres' default Crust Purity): natural materials aren't hidden.</summary>
    public const float SurfaceOreScale = 0.6f;

    /// <summary>A natural material's share when it is held as a trace rather than the bulk (AsteroidOres.TraceNaturalAbundance).</summary>
    const float TraceNatural = 0.25f;

    /// <summary>Linear RGB per body slice, three floats each.</summary>
    static readonly float[] albedo =
    {
        0.120f, 0.091f, 0.062f, // 0 Regolith
        0.072f, 0.052f, 0.049f, // 1 Iron
        0.436f, 0.224f, 0.028f, // 2 Gold
        0.350f, 0.395f, 0.330f, // 3 Nickel
        0.241f, 0.189f, 0.081f, // 4 Copper
        0.138f, 0.178f, 0.252f, // 5 Titanium
        0.362f, 0.370f, 0.393f, // 6 Platinum
        0.081f, 0.109f, 0.199f, // 7 Silicon
        0.010f, 0.010f, 0.010f, // 8 Carbon
        0.418f, 0.400f, 0.366f, // 9 Magnesium
        0.392f, 0.377f, 0.394f, // 10 Aluminum
        0.034f, 0.046f, 0.010f, // 11 Uranium
        0.045f, 0.047f, 0.054f, // 12 Basalt
        0.508f, 0.688f, 0.862f, // 13 WaterIce
        0.623f, 0.537f, 0.302f, // 14 Ammonia
        0.120f, 0.091f, 0.062f, // 15 Hydrogen
        0.120f, 0.091f, 0.062f, // 16 Helium
        0.201f, 0.217f, 0.256f, // 17 Lithium
        0.133f, 0.167f, 0.176f, // 18 Beryllium
        0.104f, 0.056f, 0.039f, // 19 Boron
        0.120f, 0.091f, 0.062f, // 20 Nitrogen
        0.120f, 0.091f, 0.062f, // 21 Oxygen
        0.120f, 0.091f, 0.062f, // 22 Fluorine
        0.120f, 0.091f, 0.062f, // 23 Neon
        0.222f, 0.044f, 0.033f, // 24 Phosphorus
        0.278f, 0.223f, 0.025f, // 25 Sulfur
        0.120f, 0.091f, 0.062f, // 26 Chlorine
        0.120f, 0.091f, 0.062f, // 27 Argon
        0.182f, 0.146f, 0.250f, // 28 Potassium
        0.231f, 0.221f, 0.182f, // 29 Calcium
        0.182f, 0.225f, 0.299f, // 30 Chromium
        0.202f, 0.111f, 0.133f, // 31 Manganese
        0.111f, 0.149f, 0.204f, // 32 Zinc
        0.093f, 0.100f, 0.120f, // 33 Tungsten
        0.084f, 0.096f, 0.140f, // 34 Lead
        0.248f, 0.219f, 0.127f, // 35 Neodymium
        0.849f, 0.213f, 0.700f, // 36 Moovium
        0.150f, 0.092f, 0.462f, // 37 Gravitite
    };

    /// <summary>Share of the rock per body slice (0 for matter bodies don't hold).</summary>
    static readonly float[] abundance = { 0f, 0.25f, 0.1f, 0.15f, 0.12f, 0.12f, 0.15f, 0.2f, 0.2f, 0.15f, 0.15f, 0.15f, 0.35f, 0.3f, 0.15f, 0f, 0f, 0.12f, 0.12f, 0.12f, 0f, 0f, 0f, 0f, 0.12f, 0.15f, 0f, 0f, 0.12f, 0.18f, 0.12f, 0.12f, 0.12f, 0.12f, 0.12f, 0.12f, 0.08f, 0.08f };

    /// <summary>The usual share of the rock a matter claims at a richness of 1 (0 for matter bodies don't hold).</summary>
    public static float AbundanceOf(Matter m)
    {
        int slice = MatterInfo.BodySlice(m);
        float share = slice >= 0 ? abundance[slice] : 0f;
        return MatterInfo.IsNatural(m) && share <= 0f ? TraceNatural : share;
    }

    /// <summary>The colour of a body slice's texture (linear RGB), or Regolith's for anything bodies don't hold.</summary>
    public static void AlbedoOf(Matter m, out float r, out float g, out float b)
    {
        int slice = MatterInfo.BodySlice(m);
        if (slice < 0) slice = 0;
        r = albedo[slice * 3]; g = albedo[slice * 3 + 1]; b = albedo[slice * 3 + 2];
    }

    /// <summary>
    /// The average surface colour of a body with this palette (slot 0 first) and richness per slot (null = all 1). Each element slot claims its
    /// abundance times its richness of what the slots before it left; slot 0 is the rest.
    /// </summary>
    public static void Colour(Matter[] palette, float[] richness, out float r, out float g, out float b)
    {
        r = g = b = 0f;
        if (palette == null || palette.Length == 0) { AlbedoOf(Matter.Regolith, out r, out g, out b); return; }
        float remaining = 1f;
        for (int slot = 1; slot < palette.Length; slot++)
        {
            Matter m = palette[slot];
            float share = AbundanceOf(m);
            float rich = richness != null && slot < richness.Length ? richness[slot] : 1f;
            share = Math.Min(Math.Max(share * rich, 0f), 0.6f);
            if (!MatterInfo.IsNatural(m)) share *= SurfaceOreScale;
            float taken = share * remaining;
            remaining -= taken;
            Add(m, taken, ref r, ref g, ref b);
        }
        Add(palette[0], remaining, ref r, ref g, ref b);
    }

    /// <summary>The colour for a makeup (see AsteroidMakeup.Palette, PaletteRichness).</summary>
    public static void Colour(AsteroidMakeup makeup, out float r, out float g, out float b) => Colour(makeup.Palette(), makeup.PaletteRichness(), out r, out g, out b);

    /// <summary>The colour for a saved body's spec palette (Matter values as ints) and richness.</summary>
    public static void Colour(int[] palette, float[] richness, out float r, out float g, out float b)
    {
        if (palette == null || palette.Length == 0) { Colour((Matter[])null, null, out r, out g, out b); return; }
        var matter = new Matter[palette.Length];
        for (int i = 0; i < matter.Length; i++) matter[i] = (Matter)palette[i];
        Colour(matter, richness, out r, out g, out b);
    }

    /// <summary>The colour of a typical rock of a field: the family's natural material, its signature element and its second ore at the family's richness.</summary>
    public static void Colour(AsteroidFamily family, out float r, out float g, out float b)
    {
        if (family == null) { Colour((Matter[])null, null, out r, out g, out b); return; }
        if (family.SecondRichness > 0f) Colour(new[] { family.Natural, family.Signature, family.Second }, new[] { 1f, family.Richness[0], family.SecondRichness }, out r, out g, out b);
        else Colour(new[] { family.Natural, family.Signature }, new[] { 1f, family.Richness.Length > 0 ? family.Richness[0] : 1f }, out r, out g, out b);
    }

    static void Add(Matter m, float weight, ref float r, ref float g, ref float b)
    {
        if (weight <= 0f) return;
        AlbedoOf(m, out float mr, out float mg, out float mb);
        r += mr * weight; g += mg * weight; b += mb * weight;
    }
}
