using System;

/// <summary>The engine site's works that fill the vault: the ground grinder (whole bodies, by hand or by the tractor array).</summary>
public sealed partial class EngineProject
{
    /// <summary>Why the ground grinder can't take a body of this Mass now, or null when it can. A body goes in whole or not at all.</summary>
    public string WhyNotGrind(double mass)
    {
        if (!Done(EngineSection.GroundGrinder)) return "The ground grinder isn't built yet";
        if (!Done(EngineSection.Vault)) return "The ground grinder needs the Planet vault to fill";
        if (mass > Vault.FreeRoom + 0.5) return $"The vault has room for {Vault.FreeRoom:#,0} Mass: hand some over or take some out";
        return null;
    }

    /// <summary>Grinds a whole body into the vault (never straight into the project: the player picks what to give). Returns the Mass that went in.</summary>
    public double Grind(BodyContents contents)
    {
        if (contents == null || WhyNotGrind(contents.TotalMass) != null) return 0.0;
        double into = 0.0;
        for (int i = 0; i < MatterInfo.Count; i++) into += Vault.Add((Matter)i, contents.Mass((Matter)i));
        return into;
    }

    /// <summary>Grinds a body that was never loaded: its makeup and Mass are all that is known of it, and all that is needed.</summary>
    public double Grind(AsteroidMakeup makeup, double mass)
    {
        if (makeup == null || WhyNotGrind(mass) != null) return 0.0;
        Matter[] palette = makeup.Palette();
        float[] shares = makeup.Shares();
        double into = 0.0;
        for (int i = 0; i < palette.Length; i++) into += Vault.Add(palette[i], mass * shares[i]);
        return into;
    }
}
