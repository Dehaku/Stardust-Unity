using System;
using System.Collections.Generic;

/// <summary>The sections of the Celestial Engine's site, in build order. Saved by name: a new one can go anywhere.</summary>
public enum EngineSection
{
    SurveyCamp, Observatory,
    Vault, GroundGrinder,
    Refinery, VaultFactories, HomeShipyard,
    TractorArray, MooviumThruster, MooviumOmniThruster,
    PlanetLaser, Dicing,
}

/// <summary>One line of what a section is built from: a Mass of one matter, or of any of a few (Planetcrete is pressed from Basalt or Regolith).</summary>
public sealed class EngineNeed
{
    public string Name { get; }
    public IReadOnlyList<Matter> Accepts { get; }
    public double Mass { get; }
    public EngineNeed(Matter matter, double mass) : this(MatterInfo.DisplayName(matter), mass, matter) { }
    public EngineNeed(string name, double mass, params Matter[] accepts) { Name = name; Mass = mass; Accepts = accepts; }
    public bool Takes(Matter m) { foreach (Matter a in Accepts) if (a == m) return true; return false; }
}

/// <summary>One section: what it takes and what it gives the moment it is done.</summary>
public sealed class EngineSectionDef
{
    public EngineSection Section { get; }
    /// <summary>The stage it belongs to, 1 to EngineRules.StageCount.</summary>
    public int Stage { get; }
    public string Name { get; }
    /// <summary>What it unlocks, in one line.</summary>
    public string Gives { get; }
    public IReadOnlyList<EngineNeed> Needs { get; }
    public double Mass { get; }
    public EngineSectionDef(EngineSection section, int stage, string name, string gives, params EngineNeed[] needs)
    {
        Section = section; Stage = stage; Name = name; Gives = gives; Needs = needs;
        foreach (EngineNeed n in needs) Mass += n.Mass;
    }
}

/// <summary>
/// The Celestial Engine's numbers (ENDGAME.md): its stages and sections and what they take, what the site pays, the council's contracts, the vault's
/// room. Five stages can be built; Ignition, the sixth, is for later. Each stage takes ten times the Mass of the one before. Plain C#.
/// </summary>
public static class EngineRules
{
    public const int StageCount = 5;
    static readonly string[] stageNames = { "Survey", "Foundations", "Works", "Thrust frame", "Power core" };
    public static string StageName(int stage) => stage >= 1 && stage <= StageCount ? stageNames[stage - 1] : "Ignition";

    /// <summary>What the site pays for matter handed over, as a share of its price: under a Trade station's 0.8, so trading stays worth it.</summary>
    public const float PayRate = 0.5f;
    /// <summary>What a council contract pays for the matter it asks for.</summary>
    public const float ContractRate = 0.7f;
    /// <summary>What it pays more for each stage the sun has gone through (DyingSun): the council grows desperate, but a station still pays more (the user's rule).</summary>
    public const float ContractRatePerSunStage = 0.015f;
    public static float ContractRateAt(int sunStage) => ContractRate + ContractRatePerSunStage * Math.Max(0, Math.Min(DyingSun.CollapseStage, sunStage));

    static EngineNeed Planetcrete(double mass) => new EngineNeed("Planetcrete (Basalt or Regolith)", mass, Matter.Basalt, Matter.Regolith);

    static readonly EngineSectionDef[] sections =
    {
        new EngineSectionDef(EngineSection.SurveyCamp, 1, "Survey camp", "The site pays for matter, and the council posts contracts",
            new EngineNeed(Matter.Steel, 300), new EngineNeed(Matter.Glass, 100)),
        new EngineSectionDef(EngineSection.Observatory, 1, "Observatory", "Scan any body from the map, and search for fields by matter",
            new EngineNeed(Matter.Steel, 200), new EngineNeed(Matter.Glass, 400)),
        new EngineSectionDef(EngineSection.Vault, 2, "Planet vault", "A huge store for your matter and parts",
            Planetcrete(3400), new EngineNeed(Matter.Steel, 600)),
        new EngineSectionDef(EngineSection.GroundGrinder, 2, "Ground grinder", "Grinds whole bodies into the vault. With no vault, what no project needs is lost",
            Planetcrete(4800), new EngineNeed(Matter.Steel, 1200)),
        new EngineSectionDef(EngineSection.Refinery, 3, "Refinery and Electrolysis", "Work through the vault's Regolith, Basalt, Water ice and Ammonia",
            new EngineNeed(Matter.Steel, 20000), new EngineNeed(Matter.Actuator, 6000), new EngineNeed(Matter.CircuitBoard, 4000)),
        new EngineSectionDef(EngineSection.VaultFactories, 3, "Vault factories", "Make materials and parts straight from the vault",
            new EngineNeed(Matter.Steel, 15000), new EngineNeed(Matter.Actuator, 8000), new EngineNeed(Matter.CircuitBoard, 7000)),
        new EngineSectionDef(EngineSection.HomeShipyard, 3, "Home shipyard", "Build a design from the Ship catalog out of the vault",
            new EngineNeed(Matter.Steel, 28000), new EngineNeed(Matter.Actuator, 8000), new EngineNeed(Matter.CircuitBoard, 4000)),
        new EngineSectionDef(EngineSection.TractorArray, 4, "Tractor array", "Reels bodies in to the ground grinder by itself",
            new EngineNeed(Matter.Steel, 280000), new EngineNeed(Matter.TitaniumAlloy, 110000), new EngineNeed(Matter.Moovium, 10000)),
        new EngineSectionDef(EngineSection.MooviumThruster, 4, "Moovium thruster", "The Moovium thruster's blueprint, every tier",
            new EngineNeed(Matter.TitaniumAlloy, 180000), new EngineNeed(Matter.Steel, 105000), new EngineNeed(Matter.Moovium, 15000)),
        new EngineSectionDef(EngineSection.MooviumOmniThruster, 4, "Moovium omni-thruster", "The Moovium omni-thruster's blueprint, every tier",
            new EngineNeed(Matter.TitaniumAlloy, 180000), new EngineNeed(Matter.Steel, 105000), new EngineNeed(Matter.Moovium, 15000)),
        new EngineSectionDef(EngineSection.PlanetLaser, 5, "Planet laser", "Your Laser cutter can call the planet's laser down, at any range",
            new EngineNeed(Matter.SuperconductorCoil, 4000000), new EngineNeed(Matter.Gold, 1500000), new EngineNeed(Matter.Gravitite, 500000)),
        new EngineSectionDef(EngineSection.Dicing, 5, "Dicing", "The planet laser can cut a body into a 3 x 3 grid",
            new EngineNeed(Matter.SuperconductorCoil, 2600000), new EngineNeed(Matter.Gold, 1000000), new EngineNeed(Matter.Gravitite, 400000)),
    };

    /// <summary>Every section, in build order.</summary>
    public static IReadOnlyList<EngineSectionDef> Sections => sections;
    public static EngineSectionDef Of(EngineSection section) => sections[(int)section];

    /// <summary>The part whose blueprint a section gives, if it gives one.</summary>
    public static PartKind? BlueprintOf(EngineSection section) =>
        section == EngineSection.MooviumThruster ? PartKind.MooviumThruster : section == EngineSection.MooviumOmniThruster ? PartKind.MooviumOmniThruster : (PartKind?)null;

    // ------------------------------------------------------------------ where it is

    /// <summary>The engine site's station id (a generated station's is a hash, never this).</summary>
    public const long SiteId = -1;
    /// <summary>How far the site's deck stands above the highest the planet's ground can reach, in metres: more than the grinder's hole is deep, so no rock pokes into it (SiteLayout.PitDepth).</summary>
    public const double DeckHeight = 50.0;

    /// <summary>Which way is up at the site: from the planet's centre toward galactic zero, where the player starts.</summary>
    public static Double3 SiteUp(GeneratedAsteroid planet)
    {
        Double3 d = GalacticPosition.Zero - planet.Position;
        return d.SqrLength > 1.0 ? d * (1.0 / d.Length) : new Double3(0, 1, 0);
    }

    /// <summary>The middle of the site's deck: on the side of the home planet that faces galactic zero.</summary>
    public static GalacticPosition SitePosition(GeneratedAsteroid planet) => planet.Position + SiteUp(planet) * (planet.BoundingRadius + DeckHeight);

    // ------------------------------------------------------------------ the vault

    /// <summary>The vault's room with 3, 4, 5... projects done (it is the 3rd at the earliest). Never under what the same progress gave when it grew by stage.</summary>
    static readonly double[] vaultRooms = { 100000, 170000, 300000, 500000, 850000, 1500000, 2500000, 4300000, 7300000, 12500000 };

    /// <summary>The vault's room, in Mass, by how many projects are done (0 before the vault itself is built).</summary>
    public static double VaultCapacity(bool vaultDone, int projectsDone) =>
        vaultDone ? vaultRooms[Math.Max(0, Math.Min(vaultRooms.Length - 1, projectsDone - 3))] : 0.0;

    // ------------------------------------------------------------------ the tractor array

    /// <summary>How many projects are done, at the earliest, when the tractor array is: every one after that makes it better.</summary>
    const int ArrayAt = 8;
    /// <summary>Its beams at first, and one more with each project after it.</summary>
    const int FirstBeams = 4;
    /// <summary>How far from the site its beams reach at first, and how much further with each project after it, in metres.</summary>
    const double FirstReach = 12000.0;
    public const double ReachPerProject = 5000.0;

    static int ProjectsPastArray(int projectsDone) => Math.Max(0, Math.Min(sections.Length, projectsDone) - ArrayAt);
    public static int ArrayBeams(int projectsDone) => FirstBeams + ProjectsPastArray(projectsDone);
    public static double ArrayReach(int projectsDone) => FirstReach + ReachPerProject * ProjectsPastArray(projectsDone);

    // ------------------------------------------------------------------ contracts

    /// <summary>How many contracts the council has up at once: three with the Survey camp, and one more for every project after it (14 with all of them).</summary>
    public static int ContractSlots(int projectsDone) => FirstContracts + Math.Max(0, Math.Min(sections.Length, projectsDone) - 1);
    const int FirstContracts = 3;
    /// <summary>One contract in this many asks for something the open stage needs.</summary>
    const int NeededEvery = 3;
    /// <summary>Seconds (real time) before the council posts a new contract in place of one that was filled or turned down.</summary>
    public const double ContractSeconds = 600.0;
    /// <summary>About what a contract's matter is worth, in credits at full price, by the stage being built (index 0: the Survey).</summary>
    static readonly double[] contractWorth = { 1500, 6000, 40000, 300000, 2000000 };

    /// <summary>
    /// The contract with this number: the same for the same game and stage. One in three asks for something the open stage needs (which then also goes
    /// into the section), the others for any element or simple made material.
    /// </summary>
    public static EngineContract MakeContract(long gameSeed, int number, int stage)
    {
        stage = Math.Max(1, Math.Min(StageCount, stage));
        var rng = new TradeRng(unchecked(gameSeed * 31 + number * 7919L) ^ 0x2D5F7A11C3L);
        Matter matter;
        if (number % NeededEvery == 0)
        {
            var wanted = new List<Matter>();
            foreach (EngineSectionDef s in sections)
                if (s.Stage == stage) foreach (EngineNeed n in s.Needs) foreach (Matter m in n.Accepts) if (!wanted.Contains(m)) wanted.Add(m);
            matter = wanted[rng.Next(wanted.Count)];
        }
        else
        {
            var any = new List<Matter>();
            for (int i = 0; i < MatterInfo.Count; i++)
            {
                var m = (Matter)i;
                if (MatterInfo.IsGas(m) || !MatterInfo.Tradeable(m) || m == Matter.BuilderDrone) continue;
                if (MatterInfo.IsRare(m) && stage < 4) continue;
                any.Add(m);
            }
            matter = any[rng.Next(any.Count)];
        }
        double mass = contractWorth[stage - 1] * (0.6 + 0.8 * rng.Next01()) / Math.Max(0.5, Economy.BasePrice(matter));
        return new EngineContract { Matter = matter, Mass = Math.Max(20.0, TwoDigits(mass)) };
    }

    /// <summary>Rounded to two figures: 1,234 is 1,200.</summary>
    static double TwoDigits(double v)
    {
        if (v < 10.0) return Math.Max(1.0, Math.Round(v));
        double step = Math.Pow(10.0, Math.Floor(Math.Log10(v)) - 1.0);
        return Math.Round(v / step) * step;
    }
}

/// <summary>One of the council's contracts: a matter, how much is asked for and how much has come. Matter is null-like (Mass 0) while the slot waits for a new one.</summary>
public sealed class EngineContract
{
    public Matter Matter;
    public double Mass, Given;
    /// <summary>When a new contract is posted in this slot, UTC ticks; 0 while this one stands.</summary>
    public long NextTicks;
    public bool Open => NextTicks == 0 && Mass > 0.0;
    public double Left => Open ? Math.Max(0.0, Mass - Given) : 0.0;
}
