/// <summary>
/// Where placed parts come from and removed parts go: the player's part inventory. ShipAssembly takes a part when it is placed
/// (or pasted), gives it back when a scaffold is cancelled, and gives it back when a drone brings a removed part home. With no
/// supply set (null) parts are free and unlimited (creative).
/// </summary>
public interface IPartSupply
{
    /// <summary>How many of this kind and tier are held (each tier is its own stock).</summary>
    int Count(PartKind kind, int tier = 1);
    /// <summary>Takes count of this kind and tier if that many are held; otherwise takes none and returns false.</summary>
    bool TryTake(PartKind kind, int count = 1, int tier = 1);
    /// <summary>Adds count of this kind and tier.</summary>
    void Give(PartKind kind, int count = 1, int tier = 1);
    /// <summary>Whose storage it is, for the refusal when there is none ("Nomad's hold (crossfeed with Clamp 1 is off)"), when it isn't the ship's own. Null: its own.</summary>
    string Source => null;
}

/// <summary>The ship's electricity users, highest priority first: when power runs short the lowest go off first.</summary>
public enum PowerUser
{
    Gyroscopes,
    /// <summary>Coolant pumps: high, so the heat keeps moving away from the reactors.</summary>
    CoolantPumps,
    /// <summary>Shield generators while a flare is on its way or blowing: only then, and before anything that can wait.</summary>
    Shields,
    TowingTether,
    /// <summary>Mooring clamps holding a body.</summary>
    Clamps,
    /// <summary>Cargo bays: their doors and the weld on a body inside.</summary>
    CargoBays,
    PhotonThrusters,
    Grinder,
    Drill,
    /// <summary>Sensor arrays while they read a body.</summary>
    Sensor,
    BuilderBays,
    /// <summary>Refinery, Electrolysis, Fabricator and Assembler while they work.</summary>
    Machines,
    /// <summary>Ooze beams while melting.</summary>
    OozeBeam,
    /// <summary>Laser cutters while cutting: last, so the ship's other systems never go dark for a cut.</summary>
    LaserCutter,
    /// <summary>The hyperdrive while it is on: after everything else, so the ship's other systems never go dark for a jump.</summary>
    Hyperdrive,
}

/// <summary>
/// The ship's electricity, for the parts that use it. A user calls Draw once per physics step (FixedUpdate) while it wants to run,
/// with what it draws in kW; true means it is powered this step and may run, false means it must stop (or wait) this step.
/// With no power source set (null) everything runs.
/// </summary>
public interface IPowerSource
{
    bool Draw(PowerUser user, float kW);
}

/// <summary>
/// The ship's heat (IDEAS.md Heat): parts that work make heat, which spreads to their neighbours and leaves through radiators.
/// A part that makes heat calls Produce every physics step it works, with the heat it makes in kW; IsShutdown says the part is too
/// hot to work and must stop until it cools. With no heat set (null) nothing heats up.
/// </summary>
public interface IShipHeat
{
    /// <summary>The part makes this much heat this step, in kW (kJ per second).</summary>
    void Produce(ShipPart part, float kW);
    /// <summary>The part is past its safe temperature and has shut down.</summary>
    bool IsShutdown(ShipPart part);
    /// <summary>The part's temperature, in °C.</summary>
    float Temperature(ShipPart part);
    /// <summary>Takes heat out of the part at once (a Thermal generator), in kJ; returns what it took. Nothing by default.</summary>
    float Extract(ShipPart part, float kJ) => 0f;
}
