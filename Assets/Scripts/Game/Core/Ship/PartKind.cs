using System.Collections.Generic;

/// <summary>The kinds of ship part. The order is the build palette's (keys 1 to 9, then 0). New kinds go at the end: saves store the part inventory by index.</summary>
public enum PartKind
{
    Hull,
    Thruster,
    Gyroscope,
    StorageBay,
    Battery,
    SolarGenerator,
    Grinder,
    TractorBeam,
    BuilderBay,
    Cockpit,
}

/// <summary>
/// What one kind of part is: its size in cells, Mass, and what it does. The tier 1 catalog (PARTS.md): every cell weighs
/// 10 Mass, so the 5 x 5 x 5 grinder is 1,250, the Mass of the rig before parts. A part is built facing +Z; see Rot24.
/// </summary>
public sealed class PartDef
{
    /// <summary>Mass of one cell of any part.</summary>
    public const float MassPerCell = 10f;
    /// <summary>A thruster's push along its facing, in newtons.</summary>
    public const float ThrusterForce = 3000f;
    /// <summary>A gyroscope's turning torque, in newton metres.</summary>
    public const float GyroTorque = 15000f;
    /// <summary>The cargo capacity a storage bay adds, in Mass.</summary>
    public const float StorageBayCapacity = 500f;
    /// <summary>The Mass of the grinder (5 x 5 x 5 cells at tier 1).</summary>
    public const float GrinderMass = 5 * 5 * 5 * MassPerCell;
    /// <summary>A solar generator's output at full exposure, facing the star, in kW.</summary>
    public const float SolarOutput = 150f;
    /// <summary>What a battery stores, in kJ.</summary>
    public const float BatteryCapacity = 10000f;
    /// <summary>Drones in a tier 1 Builder bay.</summary>
    public const int BuilderBayDrones = 2;
    /// <summary>Drones in the cockpit.</summary>
    public const int CockpitDrones = 1;
    /// <summary>What the cockpit draws while its drone is out, in kW: a Builder bay's 100 kW for 2 drones, pro rata for one.</summary>
    public const float CockpitPowerUse = 50f;
    /// <summary>The default build time, in seconds.</summary>
    public const float DefaultBuildSeconds = 10f;

    public PartKind Kind { get; }
    public string Name { get; }
    /// <summary>One line on what it does.</summary>
    public string Summary { get; }
    /// <summary>Size in cells before it is turned (x, y, z).</summary>
    public Int3 Size { get; }
    /// <summary>Newtons along the facing; 0 for anything that isn't a thruster.</summary>
    public float Thrust { get; }
    /// <summary>Newton metres of turning torque; 0 for anything that isn't a gyroscope.</summary>
    public float Torque { get; }
    /// <summary>Cargo capacity it adds, in Mass.</summary>
    public float Storage { get; }
    /// <summary>Only one of these fits on a ship (the ship has one grinder component and one tractor).</summary>
    public bool Unique { get; }
    /// <summary>Station price at tier 1, in credits (ECONOMY.md). Stations sell at this and buy back at Economy.StationBuyRate.</summary>
    public float Price { get; }
    /// <summary>Seconds a Builder drone takes to build it (IDEAS.md: 10 by default, some parts take longer).</summary>
    public float BuildSeconds { get; }
    /// <summary>Electricity it draws while running, in kW (PARTS.md). 0 for parts that use none.</summary>
    public float PowerUse { get; }
    /// <summary>Electricity it makes at best (full exposure, facing the star), in kW. Solar generator only.</summary>
    public float PowerOutput { get; }
    /// <summary>Electricity it stores, in kJ (kW x seconds). Battery only.</summary>
    public float EnergyCapacity { get; }
    /// <summary>Builder drones it holds. Builder bay and cockpit.</summary>
    public int Drones { get; }

    /// <summary>It holds Builder drones (a Builder bay or the cockpit), so it counts as a drone dock everywhere.</summary>
    public bool HoldsDrones => Drones > 0;

    public int Cells => Size.Volume;
    public float Mass => Cells * MassPerCell;

    PartDef(PartKind kind, string name, string summary, Int3 size, float price, float thrust = 0f, float torque = 0f, float storage = 0f,
        bool unique = false, float buildSeconds = DefaultBuildSeconds, float powerUse = 0f, float powerOutput = 0f, float energyCapacity = 0f, int drones = 0)
    {
        Kind = kind; Name = name; Summary = summary; Size = size; Price = price; Thrust = thrust; Torque = torque; Storage = storage; Unique = unique;
        BuildSeconds = buildSeconds; PowerUse = powerUse; PowerOutput = powerOutput; EnergyCapacity = energyCapacity; Drones = drones;
    }

    static readonly PartDef[] defs =
    {
        new PartDef(PartKind.Hull, "Hull", "Plain structure.", new Int3(1, 1, 1), 28.1f),
        new PartDef(PartKind.Thruster, "Thruster", "Pushes the ship along its facing. Its nozzle needs a clear line to space.", new Int3(1, 1, 1), 27.4f, thrust: ThrusterForce),
        new PartDef(PartKind.Gyroscope, "Gyroscope", "Turns the ship. Uses 10 kW while turning.", new Int3(1, 1, 1), 15.8f, torque: GyroTorque, powerUse: 10f),
        new PartDef(PartKind.StorageBay, "Storage bay", "Adds cargo capacity. The grinder needs one.", new Int3(1, 1, 1), 27.4f, storage: StorageBayCapacity),
        new PartDef(PartKind.Battery, "Battery", "Stores electricity for the ship.", new Int3(1, 1, 1), 31.2f, energyCapacity: BatteryCapacity),
        new PartDef(PartKind.SolarGenerator, "Solar generator", "Makes electricity from the star. Its face needs a clear view of it.", new Int3(3, 3, 1), 252.4f, buildSeconds: 15f, powerOutput: SolarOutput),
        new PartDef(PartKind.Grinder, "Grinder", "Melts the rock in front of it. One per ship. Uses 100 kW while grinding.", new Int3(5, 5, 5), 1980f, unique: true, buildSeconds: 30f, powerUse: 100f),
        new PartDef(PartKind.TractorBeam, "Tractor beam", "Latches bodies and tows them. One per ship. Uses 100 kW while latched.", new Int3(1, 1, 1), 336f, unique: true, powerUse: 100f),
        new PartDef(PartKind.BuilderBay, "Builder bay", "Holds 2 Builder drones that build and remove parts. Uses 100 kW while its drones are out.", new Int3(1, 1, 1), 35.6f, powerUse: 100f, drones: BuilderBayDrones),
        new PartDef(PartKind.Cockpit, "Cockpit", "The starter block. Holds 1 Builder drone. One per ship. Uses 50 kW while its drone is out.", new Int3(1, 1, 1), 120f, unique: true, powerUse: CockpitPowerUse, drones: CockpitDrones),
    };

    /// <summary>Every part, in palette order.</summary>
    public static IReadOnlyList<PartDef> All => defs;

    public static PartDef Of(PartKind kind) => defs[(int)kind];

    public override string ToString() => $"{Name} {Size.X}x{Size.Y}x{Size.Z}";
}
