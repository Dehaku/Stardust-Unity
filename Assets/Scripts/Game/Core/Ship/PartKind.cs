using System;
using System.Collections.Generic;

/// <summary>The kinds of ship part. New kinds go at the end: saves store the part inventory by index.</summary>
public enum PartKind
{
    Hull,
    Thruster,
    Gyroscope,
    StorageBay,
    Battery,
    SolarGenerator,
    Grinder,
    TowingTether,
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
    Drill,
    TransportBay,
    SensorArray,
    DockingArm,
    ThermalGenerator,
    CombustionHeater,
    RadioisotopeHeater,
    OozeBeam,
    /// <summary>Makes parts from materials (PartRecipes), part by part, for orders and stock rules.</summary>
    Factory,
    /// <summary>Pushes every way at a sixth of a Thruster's push, burning Propellant; needs no clear line to space. For small craft.</summary>
    PropellantOmniThruster,
    /// <summary>Pushes every way at a sixth of a Moovium thruster's push, on electricity; needs no clear line to space. An unlock of the Celestial Engine.</summary>
    MooviumOmniThruster,
    /// <summary>Makes intense heat from Uranium, holding itself at a steady temperature (ReactorRules).</summary>
    FissionGenerator,
    /// <summary>Makes very intense heat from Helium-3 once ignited with battery power (ReactorRules).</summary>
    FusionGenerator,
    /// <summary>Moves heat from the part behind it to the part in front (ReactorRules).</summary>
    CoolantPump,
    /// <summary>A Coolant pump filled with Cryonite: ten times the heat.</summary>
    CryoniteCoolantPump,
    /// <summary>Gathers gas from open space, and lots of it near a star (ScoopRules, BodyEnvelope).</summary>
    Scoop,
    /// <summary>A Specialized producer (ProducerRules): slowly makes Moovium from its recipe's inputs. Can't be built or bought, only found.</summary>
    MooviumProducer,
    /// <summary>A Specialized producer: slowly makes Gravitite from its recipe's inputs. Can't be built or bought, only found.</summary>
    GravititeProducer,
    /// <summary>A Specialized producer: slowly makes Helium-3 from Helium. Can't be built or bought, only found.</summary>
    Helium3Producer,
    /// <summary>A Specialized producer: slowly makes Cryonite from its recipe's inputs. Can't be built or bought, only found.</summary>
    CryoniteProducer,
    /// <summary>Folds space to move the ship in an instant (WarpRules): range five times further each tier. Every warp turns 1% of the cargo into Organic Goo.</summary>
    WarpDrive,
    /// <summary>Pushes every way at a sixth of a Photon thruster's push, on electricity; needs no clear line to space.</summary>
    PhotonOmniThruster,
    /// <summary>Pushes with three times a Thruster's push, on electricity. An unlock of the Celestial Engine: stations never sell it.</summary>
    MooviumThruster,
    /// <summary>Fuses lighter elements from the hold into a heavier one (Conversions, ConverterRules), for a lot of electricity.</summary>
    FusionConverter,
    /// <summary>Splits an element from the hold into lighter ones (Conversions, ConverterRules), for a lot of electricity.</summary>
    FissionConverter,
    /// <summary>The Tractor beam: grips a body or a ship and moves it, pushing only the target (TractorRules, TractorGrip). Not called TractorBeam: that is the Towing Tether's old name in saves.</summary>
    TractorProjector,
    /// <summary>Covers every part within its range, on any ship, from the dying sun's flares (ShieldRules, FlareRules).</summary>
    ShieldGenerator,
}

/// <summary>
/// What one kind of part is: its size in cells, Mass, and what it does. The tier 1 catalog (PARTS.md): every cell weighs
/// 10 Mass, so the 5 x 5 x 5 grinder is 1,250, the Mass of the rig before parts. A part is built facing +Z; see Rot24.
/// Every number here is the tier 1 part's. A part of a higher tier (1 to MaxTier) is a bigger box (SizeAt: each tier grows WidthStep
/// cells on every axis, a Flat part only in width), and its cost, Mass, power use and heat scale with its blocks (ScaleAt), its output
/// with its blocks and a small bonus for size (OutputScaleAt); ShipPart has the scaled values.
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
    /// <summary>A tier 1 Warp Drive's draw while it charges, in kW (1 MW). Like the Hyperdrive it grows with the tier only.</summary>
    public const float WarpDrivePowerUse = 1000f;
    /// <summary>The cargo capacity a storage bay adds, in Mass.</summary>
    public const float StorageBayCapacity = 500f;
    /// <summary>The Mass of the grinder (5 x 5 x 5 cells at tier 1).</summary>
    public const float GrinderMass = 5 * 5 * 5 * MassPerCell;
    /// <summary>A solar generator's output at full exposure, facing the star, in kW.</summary>
    public const float SolarOutput = 150f;
    /// <summary>What a battery stores, in kJ.</summary>
    public const float BatteryCapacity = 10000f;
    /// <summary>A tier 1 Coolant pump's electricity, in kW (PARTS.md).</summary>
    public const float PumpPowerUse = 10f;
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
    /// <summary>
    /// An omni-thruster's push each way, and what it draws and heats, as a share of the normal thruster of its kind (the user, 2026-12-22): a rule for
    /// every omni-thruster. In return it needs no clear line to space.
    /// </summary>
    public const float OmniShare = 1f / 6f;
    /// <summary>A Moovium thruster's push: three times a Thruster's, in newtons. Needs no propellant.</summary>
    public const float MooviumThrust = ThrusterForce * 3f;
    /// <summary>What a Moovium thruster draws while pushing, in kW.</summary>
    public const float MooviumPowerUse = 300f;
    /// <summary>A tier 1 cargo bay's width in cells.</summary>
    public const int CargoBayWidth = 9;
    /// <summary>Mass of one block of the cargo bay's shell: half a normal block (PARTS.md).</summary>
    public const float CargoBayMassPerBlock = MassPerCell / 2f;
    /// <summary>How many tiers a part has (the cockpit has one).</summary>
    public const int TierCount = 10;
    /// <summary>How many cells a part grows on every axis with each tier (the cargo bay grows its own width instead).</summary>
    public const int WidthPerTier = 2;
    /// <summary>The bonus to a bigger part's output for each tier above the first: tier 2 gives 1.05 times what its blocks alone would.</summary>
    public const float OutputBonusPerTier = 0.05f;
    /// <summary>What a Builder bay draws for each drone that is out, in kW (a tier 1 bay's 100 kW is for its two).</summary>
    public const float PowerPerDrone = 50f;
    public const float DrillPowerUse = 1f;

    public PartKind Kind { get; }
    public string Name { get; }
    /// <summary>One line on what it does.</summary>
    public string Summary { get; }
    /// <summary>Size in cells before it is turned (x, y, z).</summary>
    public Int3 Size { get; }
    /// <summary>Newtons along the facing (an omni-thruster: along each of the six ways); 0 for anything that isn't a thruster.</summary>
    public float Thrust { get; }
    /// <summary>An omni-thruster: pushes the ship any of the six ways at full Thrust, whatever its facing, and needs no clear line to space.</summary>
    public bool Omni { get; }
    /// <summary>Comes only from the Celestial Engine's site (ENDGAME.md): no station sells it or its blueprint.</summary>
    public bool EngineUnlock => Kind == PartKind.MooviumThruster || Kind == PartKind.MooviumOmniThruster;
    /// <summary>A thruster that pushes on electricity (Photon and Moovium), not Propellant.</summary>
    public bool Electric => Thrust > 0f && PowerUse > 0f;
    /// <summary>Newton metres of turning torque; 0 for anything that isn't a gyroscope.</summary>
    public float Torque { get; }
    /// <summary>Cargo capacity it adds, in Mass.</summary>
    public float Storage { get; }
    /// <summary>Only one of these fits on a ship (the ship has one grinder component and one tractor).</summary>
    public bool Unique { get; }
    /// <summary>Station price at tier 1, in credits, worked out from its recipe and Mass (Economy.PartPrice), never typed in. Stations sell at this and buy back at Economy.StationBuyRate.</summary>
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
    /// <summary>The highest tier it comes in: <see cref="TierCount"/>, or 1 for the cockpit.</summary>
    public int MaxTier { get; }
    /// <summary>Scales in width only: it stays as deep as its tier 1 size (the solar generator: 3x3x1, 5x5x1...).</summary>
    public bool Flat { get; }
    /// <summary>
    /// Only found, never made or bought (a Specialized producer, from a derelict or a Quest job): it has no recipe or blueprint, and a Trade
    /// station's part shop must not list it. Its Price is what it is worth when sold.
    /// </summary>
    public bool Findable { get; }
    /// <summary>Cells it grows on every axis with each tier above the first (a Flat part: on X and Y).</summary>
    public int WidthStep { get; }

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
    public static Int3 Inner(Int3 size) => new Int3(Math.Max(0, size.X - 2), Math.Max(0, size.Y - 2), Math.Max(0, size.Z - 2));

    /// <summary>The blocks the part fills at a tier: its whole box, or only the shell when Hollow.</summary>
    public int CellsAt(int tier)
    {
        Int3 size = SizeAt(tier);
        return Hollow ? size.Volume - Inner(size).Volume : size.Volume;
    }

    /// <summary>The tier clamped to what this part comes in (1 to MaxTier).</summary>
    public int ClampTier(int tier) => tier < 1 ? 1 : tier > MaxTier ? MaxTier : tier;

    /// <summary>
    /// The part's size at a tier, before it is turned: each tier adds WidthStep cells on every axis (a Flat part only on X and Y), so a
    /// 1 x 1 x 1 part is 3 x 3 x 3 at tier 2 and 19 x 19 x 19 at tier 10, the solar generator 5 x 5 x 1 at tier 2, the grinder 7 x 7 x 7, and the
    /// cargo bay 18 x 18 x 18.
    /// </summary>
    public Int3 SizeAt(int tier)
    {
        int grow = WidthStep * (ClampTier(tier) - 1);
        return new Int3(Size.X + grow, Size.Y + grow, Flat ? Size.Z : Size.Z + grow);
    }

    /// <summary>How many times the blocks of a tier 1 part this tier has (k): what its cost, Mass, power use and heat are multiplied by.</summary>
    public float ScaleAt(int tier) => (float)CellsAt(tier) / Cells;

    /// <summary>The bonus a bigger part's output gets: 1 at tier 1, 5% more for each tier above.</summary>
    public static float BonusAt(int tier) => 1f + OutputBonusPerTier * (Math.Max(1, tier) - 1);

    /// <summary>What a tier's output (thrust, torque, capacity, generation, shedding...) is multiplied by: its blocks times the size bonus.</summary>
    public float OutputScaleAt(int tier) => ScaleAt(tier) * BonusAt(ClampTier(tier));

    /// <summary>What a tier's power use and heat are multiplied by: its blocks, except the Hyperdrive and Warp Drive, which grow with the tier only (a big drive must stay possible to power).</summary>
    public float UseScaleAt(int tier) => Kind == PartKind.Hyperdrive || Kind == PartKind.WarpDrive ? ClampTier(tier) : ScaleAt(tier);

    /// <summary>Mass of the part at a tier.</summary>
    public float MassAt(int tier) => CellsAt(tier) * MassPerBlock;

    /// <summary>The price at a station at a tier, in credits before rounding: the tier 1 price times the blocks.</summary>
    public float PriceAt(int tier) => Price * ScaleAt(tier);

    /// <summary>Seconds a Builder drone takes to build it at a tier: the tier 1 time times the tier (not the blocks: a 6,859 block part would take hours).</summary>
    public float BuildSecondsAt(int tier) => BuildSeconds * ClampTier(tier);

    /// <summary>Seconds of work a drone of a tier takes on a part of this kind at a tier: 1 when the drone out-tiers the part, else the tier 1 time times (part tier - drone tier + 1), so a drone of the part's tier works at tier 1 speed.</summary>
    public float BuildSecondsAt(int tier, int droneTier)
    {
        tier = ClampTier(tier);
        return droneTier > tier ? OutTieredSeconds : BuildSeconds * (tier - Math.Max(1, droneTier) + 1);
    }

    /// <summary>What a Builder drone needs to build a part it out-tiers, in seconds.</summary>
    public const float OutTieredSeconds = 1f;

    /// <summary>How much bigger a Builder drone's model is at a tier: 1 + 0.5 for each tier above the first (tier 3: 2x, tier 10: 5.5x).</summary>
    public static float DroneScaleAt(int tier) => 1f + 0.5f * (Math.Max(1, tier) - 1);

    /// <summary>Builder drones it holds at a tier: a Builder bay holds its blocks plus its tier (2 at tier 1, 29 at tier 2); the cockpit holds one.</summary>
    public int DronesAt(int tier) => Kind == PartKind.BuilderBay ? CellsAt(tier) + ClampTier(tier) : Drones;

    PartDef(PartKind kind, string name, string summary, Int3 size, float thrust = 0f, float torque = 0f, float storage = 0f,
        bool unique = false, float buildSeconds = DefaultBuildSeconds, float powerUse = 0f, float powerOutput = 0f, float energyCapacity = 0f, int drones = 0,
        bool hollow = false, float massPerBlock = MassPerCell, int maxTier = TierCount, bool flat = false, int widthStep = WidthPerTier, bool omni = false, bool findable = false)
    {
        Kind = kind; Name = name; Summary = summary; Size = size; Thrust = thrust; Torque = torque; Storage = storage; Unique = unique;
        BuildSeconds = buildSeconds; PowerUse = powerUse; PowerOutput = powerOutput; EnergyCapacity = energyCapacity; Drones = drones;
        Hollow = hollow; MassPerBlock = massPerBlock; MaxTier = maxTier; Flat = flat; WidthStep = widthStep; Omni = omni; Findable = findable;
        Price = Economy.PartPrice(kind, Mass); // last: it goes by the Mass
    }

    static readonly PartDef[] defs =
    {
        new PartDef(PartKind.Hull, "Hull", "Plain structure.", new Int3(1, 1, 1)),
        new PartDef(PartKind.Thruster, "Thruster", "Pushes the ship along its facing. Its nozzle needs a clear line to space.", new Int3(1, 1, 1), thrust: ThrusterForce),
        new PartDef(PartKind.Gyroscope, "Gyroscope", "Turns the ship, on electricity.", new Int3(1, 1, 1), torque: GyroTorque, powerUse: 10f),
        new PartDef(PartKind.StorageBay, "Storage bay", "Adds cargo room. The grinder needs one.", new Int3(1, 1, 1), storage: StorageBayCapacity),
        new PartDef(PartKind.Battery, "Battery", "Stores electricity for the ship.", new Int3(1, 1, 1), energyCapacity: BatteryCapacity),
        new PartDef(PartKind.SolarGenerator, "Solar generator", "Makes electricity from the star. Its face needs a clear view of it.", new Int3(3, 3, 1), buildSeconds: 15f, powerOutput: SolarOutput, flat: true),
        new PartDef(PartKind.Grinder, "Grinder", "Melts the rock in front of its mouth into the cargo. Bigger tiers melt faster.", new Int3(5, 5, 5), unique: true, buildSeconds: 30f, powerUse: 100f),
        new PartDef(PartKind.TowingTether, "Towing tether", "Latches bodies and tows them on a springy line.", new Int3(1, 1, 1), unique: true, powerUse: 100f),
        new PartDef(PartKind.BuilderBay, "Builder bay", "Holds Builder drones that build and remove parts; a bigger bay holds more, of its own tier.", new Int3(1, 1, 1), powerUse: 100f, drones: BuilderBayDrones),
        new PartDef(PartKind.Cockpit, "Cockpit", "The starter block. Holds a Builder drone.", new Int3(1, 1, 1), unique: true, powerUse: CockpitPowerUse, drones: CockpitDrones, maxTier: 1),
        new PartDef(PartKind.PhotonThruster, "Photon thruster", "Pushes with light, on electricity: no propellant, but a twentieth of a Thruster's push. Its back needs a clear line to space.", new Int3(1, 1, 1), thrust: PhotonThrust, powerUse: PhotonPowerUse),
        new PartDef(PartKind.Radiator, "Radiator", "Sheds heat into space through its face. Needs a clear view of space.", new Int3(1, 1, 1)),
        new PartDef(PartKind.HeatSink, "Heat sink", "Holds a lot of heat before it gets dangerous.", new Int3(1, 1, 1)),
        new PartDef(PartKind.Insulation, "Insulation", "Blocks most of the heat passing between its neighbours.", new Int3(1, 1, 1)),
        new PartDef(PartKind.Fabricator, "Fabricator", "Makes step 1 materials from elements.", new Int3(1, 1, 1), powerUse: 100f),
        new PartDef(PartKind.Assembler, "Assembler", "Makes step 2 materials and Builder drones.", new Int3(1, 1, 1), powerUse: 100f),
        new PartDef(PartKind.Refinery, "Refinery", "Breaks regolith and basalt into elements.", new Int3(5, 5, 5), buildSeconds: 30f, powerUse: 100f),
        new PartDef(PartKind.Electrolysis, "Electrolysis", "Splits water ice into hydrogen and oxygen, ammonia into nitrogen and hydrogen.", new Int3(1, 1, 1), powerUse: 100f),
        new PartDef(PartKind.CargoBay, "Cargo bay", "A hollow box that carries a body inside, welded in place. Doors open and close.", new Int3(CargoBayWidth, CargoBayWidth, CargoBayWidth), buildSeconds: 30f, powerUse: 10f, hollow: true, massPerBlock: CargoBayMassPerBlock, widthStep: CargoBayWidth),
        new PartDef(PartKind.MooringClamp, "Mooring clamp", "Holds a touching body steady against the ship.", new Int3(1, 1, 1), powerUse: 10f),
        new PartDef(PartKind.ReinforcedHull, "Reinforced hull", "Hull that collisions can't damage. For ramming and pushing bodies.", new Int3(1, 1, 1)),
        new PartDef(PartKind.MassCannon, "Mass cannon", "Mining tool. Fires slugs that chip pieces off a body, and kicks the ship back. Uses Kinetic ammo, or weaker Regolith slugs.", new Int3(1, 1, 1)),
        new PartDef(PartKind.LaserCutter, "Laser cutter", "Mining tool. Cuts a body in two along a flat plane. A cut keeps its progress if you stop.", new Int3(1, 1, 1), powerUse: LaserCutterPowerUse),
        new PartDef(PartKind.ChargeLauncher, "Charge launcher", "Mining tool. Launches explosive charges that stick to a body and blast a chunk loose after a fuse. Uses Explosive charges.", new Int3(1, 1, 1)),
        new PartDef(PartKind.Hyperdrive, "Hyperdrive", "Press H to spool it up, then the ship flies at kilometres a second along its facing. Mass lock stops it near stations, asteroids, moons and planets.", new Int3(1, 1, 1), powerUse: HyperdrivePowerUse),
        new PartDef(PartKind.Drill, "Drill", "Mining tool. Pressed against a body it drills the nearest rock into the cargo.", new Int3(1, 1, 1), powerUse: DrillPowerUse),
        new PartDef(PartKind.TransportBay, "Transport bay", "Launches a drone with the vessel's cargo to another vessel you own, a Trade station or the Celestial Engine. The launch costs electricity that rises with distance.", new Int3(1, 1, 1)),
        new PartDef(PartKind.SensorArray, "Sensor array", "Reads the Mass and makeup of the body under your reticle.", new Int3(1, 1, 1), powerUse: SensorRules.PowerKW),
        new PartDef(PartKind.DockingArm, "Docking arm", "Links your ship to another ship with a docking arm: face to face, grids lined up, held as one body. Press Y near another arm.", new Int3(1, 1, 1), powerUse: DockRules.ArmPowerKW),
        new PartDef(PartKind.ThermalGenerator, "Thermal generator", "Turns heat into electricity: it takes heat out of its own part, faster the hotter it is, and part of it becomes electricity. Put it against a heater or hot machinery.", new Int3(1, 1, 1), powerOutput: ThermalRules.GenElectricKW, massPerBlock: 20f),
        new PartDef(PartKind.CombustionHeater, "Combustion heater", "Burns Propellant for heat, only while a Thermal generator touches it, and holds itself at a steady temperature. Leaves some Propellant for the thrusters.", new Int3(1, 1, 1), massPerBlock: 40f),
        new PartDef(PartKind.RadioisotopeHeater, "Radioisotope heater", "Steady heat, always on, no fuel. Put a Thermal generator against it for a quiet trickle of power.", new Int3(1, 1, 1), massPerBlock: 40f),
        new PartDef(PartKind.OozeBeam, "Ooze beam", "Mining tool. Click a body: the beam locks on, follows the vein of the element it hit and melts just that element into the cargo, wherever you turn.", new Int3(1, 1, 1), powerUse: OozeRules.PowerPerBlockKW),
        new PartDef(PartKind.Factory, "Factory", "Makes parts from materials, one at a time. Needs the part's blueprint.", new Int3(1, 1, 1), powerUse: 100f),
        new PartDef(PartKind.PropellantOmniThruster, "Propellant omni-thruster", "Pushes the ship in every direction, burning Propellant, at a sixth of a Thruster's push. Needs no clear line to space: for small craft.", new Int3(1, 1, 1), thrust: ThrusterForce * OmniShare, omni: true),
        new PartDef(PartKind.MooviumOmniThruster, "Moovium omni-thruster", "Pushes the ship in every direction, on electricity, at a sixth of a Moovium thruster's push. Needs no clear line to space. Comes from the Celestial Engine.", new Int3(1, 1, 1), thrust: MooviumThrust * OmniShare, powerUse: MooviumPowerUse * OmniShare, omni: true),
        new PartDef(PartKind.FissionGenerator, "Fission generator", "Splits Uranium from the hold for intense heat. It holds itself at a steady temperature, so it makes only the heat that is taken away: put Thermal generators or Coolant pumps against it, and Insulation between it and the rest of the ship.", new Int3(3, 3, 3), buildSeconds: 30f, massPerBlock: 40f),
        new PartDef(PartKind.FusionGenerator, "Fusion generator", "Fuses a little Helium-3 from the hold for very intense heat. Needs a jolt of battery power to ignite, then holds itself at a steady temperature: put Thermal generators or Coolant pumps against it, and Insulation between it and the rest of the ship.", new Int3(3, 3, 3), buildSeconds: 30f, massPerBlock: 30f),
        new PartDef(PartKind.CoolantPump, "Coolant pump", "Moves heat from the part behind it to the part in front, even into a hotter part, on electricity. Pumps in a line pass the heat along. It stops before it overheats the part in front.", new Int3(1, 1, 1), powerUse: PumpPowerUse),
        new PartDef(PartKind.CryoniteCoolantPump, "Cryonite coolant pump", "A Coolant pump filled with Cryonite: moves ten times as much heat.", new Int3(1, 1, 1), powerUse: PumpPowerUse),
        new PartDef(PartKind.Scoop, "Scoop", "Gathers Hydrogen and Helium from space into the hold: a trickle anywhere, a lot near a star, with some Helium-3. The nearer the star, the more it gathers, and the hotter it gets. Its face needs a clear view of space. Needs no power.", new Int3(3, 3, 1), buildSeconds: 15f, flat: true),
        // Specialized producers: worth 100 x their material's price per Mass when sold (Economy.PartPrice).
        new PartDef(PartKind.MooviumProducer, "Moovium producer", "Makes Moovium slowly from its recipe's inputs in the hold, a little electricity a block. Can't be built or bought: found in derelict ships and won from Quest jobs.", new Int3(1, 1, 1), powerUse: ProducerRules.PowerPerBlockKW, findable: true),
        new PartDef(PartKind.GravititeProducer, "Gravitite producer", "Makes Gravitite slowly from its recipe's inputs in the hold, a little electricity a block. Can't be built or bought: found in derelict ships and won from Quest jobs.", new Int3(1, 1, 1), powerUse: ProducerRules.PowerPerBlockKW, findable: true),
        new PartDef(PartKind.Helium3Producer, "Helium-3 producer", "Makes Helium-3 slowly from Helium in the hold, a little electricity a block. Can't be built or bought: found in derelict ships and won from Quest jobs.", new Int3(1, 1, 1), powerUse: ProducerRules.PowerPerBlockKW, findable: true),
        new PartDef(PartKind.CryoniteProducer, "Cryonite producer", "Makes Cryonite slowly from its recipe's inputs in the hold, a little electricity a block. Can't be built or bought: found in derelict ships and won from Quest jobs.", new Int3(1, 1, 1), powerUse: ProducerRules.PowerPerBlockKW, findable: true),
        new PartDef(PartKind.WarpDrive, "Warp Drive", "Folds space to move the ship in an instant. Pick a target on the map and press Warp, or right-click the drive to warp 25, 125 or 625 km straight ahead. Warp 0 km is the Warp Brake: it stops the ship dead. Every warp turns 1% of the cargo in every storage bay into Organic Goo. Range: 25 km at tier 1, five times further each tier.", new Int3(5, 5, 5), buildSeconds: 30f, powerUse: WarpDrivePowerUse),
        new PartDef(PartKind.PhotonOmniThruster, "Photon omni-thruster", "Pushes the ship in every direction with light, on electricity: no propellant, but only a sixth of a Photon thruster's push. Needs no clear line to space: for small craft.", new Int3(1, 1, 1), thrust: PhotonThrust * OmniShare, powerUse: PhotonPowerUse * OmniShare, omni: true),
        new PartDef(PartKind.MooviumThruster, "Moovium thruster", "Pushes with three times a Thruster's push, on electricity: no propellant. Its back needs a clear line to space. Comes from the Celestial Engine.", new Int3(1, 1, 1), thrust: MooviumThrust, powerUse: MooviumPowerUse),
        new PartDef(PartKind.FusionConverter, "Fusion converter", "Fuses lighter elements from the hold into a heavier one. Pick the recipe on its panel. Its speed follows the power you give it: a gigawatt for full speed, a trickle on a small ship. Runs hot when it runs hard.", new Int3(3, 3, 3), buildSeconds: 30f, powerUse: ConverterRules.FullPowerKW),
        new PartDef(PartKind.FissionConverter, "Fission converter", "Splits an element from the hold into lighter ones. Pick the recipe on its panel. Its speed follows the power you give it: a gigawatt for full speed, a trickle on a small ship. Runs hot when it runs hard.", new Int3(3, 3, 3), buildSeconds: 30f, powerUse: ConverterRules.FullPowerKW),
        new PartDef(PartKind.TractorProjector, "Tractor beam", "Grips a body or a ship and holds it in place beside yours: swing it round, push it off, pull it in or steer it with your flight keys. It pushes only the target, never your ship. It can feed what it holds to a grinder, turning it slowly if you like (right-click it).", new Int3(1, 1, 1), unique: true, powerUse: 100f),
        new PartDef(PartKind.ShieldGenerator, "Shield generator", "Covers every part within its range, on this ship and any near it, from solar flares: no heat, no drained batteries. It comes up by itself just before a flare arrives.", new Int3(3, 3, 3), buildSeconds: 30f, powerUse: ShieldRules.PowerKW),
    };

    /// <summary>Every part, in palette order.</summary>
    public static IReadOnlyList<PartDef> All => defs;

    public static PartDef Of(PartKind kind) => defs[(int)kind];

    /// <summary>The name with the tier: "Thruster" at tier 1, "Thruster T3" above.</summary>
    public string NameAt(int tier) => tier > 1 ? Name + " T" + tier : Name;

    public override string ToString() => $"{Name} {Size.X}x{Size.Y}x{Size.Z}";
}

/// <summary>Part kinds by their saved name. A kind renamed later keeps loading under its old name.</summary>
public static class PartKindNames
{
    /// <summary>Parses a saved kind. "TractorBeam" is the old name of the Towing Tether.</summary>
    public static bool TryParse(string name, out PartKind kind)
    {
        if (name == "TractorBeam") { kind = PartKind.TowingTether; return true; }
        return Enum.TryParse(name, out kind) && Enum.IsDefined(typeof(PartKind), kind);
    }
}
