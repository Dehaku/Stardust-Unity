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
    PhotonThruster,
    Radiator,
    HeatSink,
    Insulation,
    Fabricator,
    Assembler,
    Refinery,
    Electrolysis,
    CargoBay,
    MooringClamp,
    ReinforcedHull,
    MassCannon,
    LaserCutter,
    ChargeLauncher,
    Hyperdrive,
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
    /// <summary>A tier 1 Laser cutter's draw while cutting, in kW (PARTS.md: 1 MW; kept expensive).</summary>
    public const float LaserCutterPowerUse = 1000f;
    /// <summary>A tier 1 Hyperdrive's draw while it runs, in kW (PARTS.md: 1 MW). More blocks draw more.</summary>
    public const float HyperdrivePowerUse = 1000f;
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
    /// <summary>A photon thruster's push: a twentieth of a Thruster's (PARTS.md), in newtons. Needs no propellant.</summary>
    public const float PhotonThrust = ThrusterForce / 20f;
    /// <summary>What a photon thruster draws while pushing, in kW (100 kW here; PARTS.md says 1 MW).</summary>
    public const float PhotonPowerUse = 100f;
    /// <summary>A tier 1 cargo bay's width in cells.</summary>
    public const int CargoBayWidth = 9;
    /// <summary>Mass of one block of the cargo bay's shell: half a normal block (PARTS.md).</summary>
    public const float CargoBayMassPerBlock = MassPerCell / 2f;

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
    /// <summary>Only the outer shell of its box is solid (the Cargo bay): the cells inside are empty, and other parts and bodies can be there.</summary>
    public bool Hollow { get; }
    /// <summary>Mass of each of its blocks (MassPerCell for everything but the cargo bay).</summary>
    public float MassPerBlock { get; }

    /// <summary>It holds Builder drones (a Builder bay or the cockpit), so it counts as a drone dock everywhere.</summary>
    public bool HoldsDrones => Drones > 0;

    /// <summary>The blocks it fills: its whole box, or only the shell when Hollow.</summary>
    public int Cells => Hollow ? Size.Volume - Inner(Size).Volume : Size.Volume;
    public float Mass => Cells * MassPerBlock;

    /// <summary>The cell is inside the shell of a box at Origin of this Footprint (one cell in from each face): empty when the part is hollow.</summary>
    public static bool InHollow(Int3 cell, Int3 origin, Int3 footprint) =>
        cell.X > origin.X && cell.Y > origin.Y && cell.Z > origin.Z &&
        cell.X < origin.X + footprint.X - 1 && cell.Y < origin.Y + footprint.Y - 1 && cell.Z < origin.Z + footprint.Z - 1;

    /// <summary>The empty inside of a hollow box of this size (one cell in from each face).</summary>
    public static Int3 Inner(Int3 size) => new Int3(System.Math.Max(0, size.X - 2), System.Math.Max(0, size.Y - 2), System.Math.Max(0, size.Z - 2));

    PartDef(PartKind kind, string name, string summary, Int3 size, float price, float thrust = 0f, float torque = 0f, float storage = 0f,
        bool unique = false, float buildSeconds = DefaultBuildSeconds, float powerUse = 0f, float powerOutput = 0f, float energyCapacity = 0f, int drones = 0,
        bool hollow = false, float massPerBlock = MassPerCell)
    {
        Kind = kind; Name = name; Summary = summary; Size = size; Price = price; Thrust = thrust; Torque = torque; Storage = storage; Unique = unique;
        BuildSeconds = buildSeconds; PowerUse = powerUse; PowerOutput = powerOutput; EnergyCapacity = energyCapacity; Drones = drones;
        Hollow = hollow; MassPerBlock = massPerBlock;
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
        new PartDef(PartKind.PhotonThruster, "Photon thruster", "Pushes with light: no propellant, a twentieth of a Thruster's push. Uses 100 kW while pushing.", new Int3(1, 1, 1), 36.1f, thrust: PhotonThrust, powerUse: PhotonPowerUse),
        new PartDef(PartKind.Radiator, "Radiator", "Sheds heat into space through its face. Needs a clear view of space.", new Int3(1, 1, 1), 15.1f),
        new PartDef(PartKind.HeatSink, "Heat sink", "Holds a lot of heat before it gets dangerous.", new Int3(1, 1, 1), 14.4f),
        new PartDef(PartKind.Insulation, "Insulation", "Blocks 95% of the heat passing between its neighbours.", new Int3(1, 1, 1), 25.2f),
        new PartDef(PartKind.Fabricator, "Fabricator", "Makes step 1 materials from elements. Uses 100 kW while working.", new Int3(1, 1, 1), 30.7f, powerUse: 100f),
        new PartDef(PartKind.Assembler, "Assembler", "Makes step 2 materials and Builder drones. Uses 100 kW while working.", new Int3(1, 1, 1), 35.6f, powerUse: 100f),
        new PartDef(PartKind.Refinery, "Refinery", "Breaks regolith and basalt into elements. Uses 100 kW while working.", new Int3(5, 5, 5), 2640f, buildSeconds: 30f, powerUse: 100f),
        new PartDef(PartKind.Electrolysis, "Electrolysis", "Splits water ice into hydrogen and oxygen, ammonia into nitrogen and hydrogen. Uses 100 kW while working.", new Int3(1, 1, 1), 41.8f, powerUse: 100f),
        new PartDef(PartKind.CargoBay, "Cargo bay", "A hollow box that carries a body inside, welded in place. Doors open and close. Uses 10 kW.", new Int3(CargoBayWidth, CargoBayWidth, CargoBayWidth), 2779.2f, buildSeconds: 30f, powerUse: 10f, hollow: true, massPerBlock: CargoBayMassPerBlock),
        new PartDef(PartKind.MooringClamp, "Mooring clamp", "Holds a touching body steady against the ship. Uses 10 kW while clamped.", new Int3(1, 1, 1), 24.5f, powerUse: 10f),
        new PartDef(PartKind.ReinforcedHull, "Reinforced hull", "Hull that collisions can't damage. For ramming and pushing bodies.", new Int3(1, 1, 1), 17.3f),
        new PartDef(PartKind.MassCannon, "Mass cannon", "Mining tool. Fires slugs that chip pieces off a body, and kicks the ship back. Uses Kinetic ammo, or Regolith slugs at a quarter of the effect.", new Int3(1, 1, 1), 28.8f),
        new PartDef(PartKind.LaserCutter, "Laser cutter", "Mining tool. Cuts a body in two along a flat plane. A cut keeps its progress if you stop. Uses 1 MW while cutting.", new Int3(1, 1, 1), 38.4f, powerUse: LaserCutterPowerUse),
        new PartDef(PartKind.ChargeLauncher, "Charge launcher", "Mining tool. Launches explosive charges that stick to a body and blast a chunk loose 10 seconds later. Uses Explosive charges.", new Int3(1, 1, 1), 24.5f),
        new PartDef(PartKind.Hyperdrive, "Hyperdrive", "Press H to spool it up, then the ship flies at kilometres a second along its facing. Mass lock stops it near stations, asteroids, moons and planets. Uses 1 MW while on.", new Int3(1, 1, 1), 196.9f, powerUse: HyperdrivePowerUse),
    };

    /// <summary>Every part, in palette order.</summary>
    public static IReadOnlyList<PartDef> All => defs;

    public static PartDef Of(PartKind kind) => defs[(int)kind];

    public override string ToString() => $"{Name} {Size.X}x{Size.Y}x{Size.Z}";
}
