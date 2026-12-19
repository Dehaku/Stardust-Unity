using System;

/// <summary>
/// The recipes of the bodies the menu's vignettes show (asteroids and a scaled-down moon): a BodySpec made straight from a Mass, with no galaxy
/// behind it. The same layout rules as a generated body (BodyResolution), so they look and behave like the real ones. Plain C#, tested in EditMode.
/// </summary>
public static class ShowBodies
{
    /// <summary>The spec of a body of about this Mass, made of a natural material and ores (palette slot 0 first, then Ores), shaped from Seed.</summary>
    public static BodySpec Make(double mass, string seed, Matter natural, Matter[] ores, float[] oreRichness, double lumpFraction = 0.12, float lumpFrequency = 2.5f)
    {
        double spacing = BodyResolution.SpacingFor(mass);
        BodyLayout layout = BodyResolution.LayoutFor(mass, lumpFraction, spacing);
        ores = ores ?? new Matter[0];
        var palette = new int[ores.Length + 1];
        var richness = new float[ores.Length + 1];
        palette[0] = (int)natural;
        richness[0] = 1f;
        for (int i = 0; i < ores.Length; i++)
        {
            palette[i + 1] = (int)ores[i];
            richness[i + 1] = oreRichness != null && i < oreRichness.Length ? oreRichness[i] : 0.6f;
        }
        return new BodySpec
        {
            mass = (float)mass,
            spacing = (float)spacing,
            bodySize = (float)layout.BodySize,
            radiusFraction = (float)layout.RadiusFraction,
            lumpiness = (float)layout.AmplitudeFraction,
            lumpFrequency = lumpFrequency,
            detailLayers = GalaxyRules.DetailLayersFor(lumpFraction),
            palette = palette,
            richness = richness,
            worldSeed = "menu-" + seed,
        };
    }

    /// <summary>A small rocky asteroid with iron and a little gold, for the cutting, clamping and grinding scenes.</summary>
    public static BodySpec Rock(double mass, string seed) =>
        Make(mass, seed, Matter.Basalt, new[] { Matter.Iron, Matter.Nickel, Matter.Gold }, new[] { 0.8f, 0.5f, 0.6f });

    /// <summary>A rock with no gold (the scan scene's decoys).</summary>
    public static BodySpec PlainRock(double mass, string seed) =>
        Make(mass, seed, Matter.Regolith, new[] { Matter.Iron, Matter.Silicon }, new[] { 0.8f, 0.6f });

    /// <summary>A scaled-down moon: far smaller than the game's (a real one is 100,000 Mass and up) but built the same way, grey with iron and titanium.</summary>
    public static BodySpec Moon(double mass, string seed) =>
        Make(mass, seed, Matter.Basalt, new[] { Matter.Iron, Matter.Titanium }, new[] { 0.7f, 0.5f }, 0.07, 2f);
}
