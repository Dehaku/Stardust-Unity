using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>What the ground grinder does, or did, with a body while there is no vault to put it in.</summary>
public struct EngineWaste
{
    /// <summary>The body's Mass, and how much of it goes to projects and contracts. The rest is lost.</summary>
    public double Mass, Used;
    /// <summary>What the used part pays.</summary>
    public int Credits;
    /// <summary>A contract was filled by it.</summary>
    public bool ContractFilled;
    public double Wasted => Math.Max(0.0, Mass - Used);

    static string N(double v) => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>The warning before it is done.</summary>
    public string Warning =>
        Used < 0.5 ? $"No vault yet: none of its {N(Mass)} Mass is needed now, so all of it is wasted"
        : Wasted < 0.5 ? $"No vault yet: all of its {N(Mass)} Mass is used"
        : $"No vault yet: {N(Used)} of {N(Mass)} Mass is used, the rest is wasted";

    /// <summary>What was done, afterwards.</summary>
    public string Report => Used < 0.5 ? $"all {N(Mass)} Mass wasted" : Wasted < 0.5 ? $"all {N(Mass)} Mass used" : $"{N(Used)} Mass used, {N(Wasted)} wasted";
}

/// <summary>The engine site's works that fill the vault: the ground grinder (whole bodies, by hand or by the tractor array).</summary>
public sealed partial class EngineProject
{
    /// <summary>Why the ground grinder can't fill the vault with a body of this Mass now, or null when it can. A body goes in whole or not at all.</summary>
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

    // ------------------------------------------------------------------ grinding with no vault

    /// <summary>The grinder is built and the vault isn't: a body can go in, but what no project or contract needs of it is lost.</summary>
    public bool GrindsToWaste => Done(EngineSection.GroundGrinder) && !Done(EngineSection.Vault);

    /// <summary>True while a body is only being tried on the project (QuoteWaste): nobody is told of what it would finish.</summary>
    bool trying;

    /// <summary>What GrindToWaste would do with this body now. Changes nothing.</summary>
    public EngineWaste QuoteWaste(BodyContents contents)
    {
        if (!GrindsToWaste || contents == null) return default;
        // Done for real on the project and then put back: one matter can finish a project and so open the next stage for the one after it.
        var givenWas = new double[given.Length][];
        for (int i = 0; i < given.Length; i++) givenWas[i] = (double[])given[i].Clone();
        var doneWas = (bool[])done.Clone();
        var contractsWere = new (double given, double mass, long next)[contracts.Count];
        for (int i = 0; i < contractsWere.Length; i++) contractsWere[i] = (contracts[i].Given, contracts[i].Mass, contracts[i].NextTicks);
        double centsWere = centsCarried;
        trying = true;
        try { return Waste(contents); }
        finally
        {
            trying = false;
            centsCarried = centsWere;
            for (int i = 0; i < given.Length; i++) Array.Copy(givenWas[i], given[i], given[i].Length);
            Array.Copy(doneWas, done, done.Length);
            for (int i = 0; i < contractsWere.Length; i++) (contracts[i].Given, contracts[i].Mass, contracts[i].NextTicks) = contractsWere[i];
        }
    }

    /// <summary>
    /// Grinds a whole body with no vault to put it in: of each matter, what the open projects need and what contracts ask for is handed over (and paid as
    /// any hand-over is), and the rest is gone. The caller pays Credits.
    /// </summary>
    public EngineWaste GrindToWaste(BodyContents contents) => GrindsToWaste && contents != null ? Waste(contents) : default;

    EngineWaste Waste(BodyContents contents)
    {
        var w = new EngineWaste { Mass = contents.TotalMass };
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            double have = contents.Mass(m);
            if (!(have > 0.0)) continue;
            double asked = 0.0;
            foreach (EngineContract c in contracts) if (c.Open && c.Matter == m) asked += c.Left;
            double use = Math.Min(have, Math.Max(Needed(m), asked)); // what fills a project counts toward the contract too
            if (!(use > 0.0)) continue;
            EngineDelivery d = HandOver(m, use);
            w.Used += d.Taken;
            w.Credits += d.Credits;
            w.ContractFilled |= d.ContractFilled;
        }
        return w;
    }
}
