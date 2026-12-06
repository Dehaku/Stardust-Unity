using System.Collections.Generic;

/// <summary>The kinds of ship part. The order is the build palette's (keys 1 to 8).</summary>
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

    public int Cells => Size.Volume;
    public float Mass => Cells * MassPerCell;

    PartDef(PartKind kind, string name, string summary, Int3 size, float thrust = 0f, float torque = 0f, float storage = 0f, bool unique = false)
    {
        Kind = kind; Name = name; Summary = summary; Size = size; Thrust = thrust; Torque = torque; Storage = storage; Unique = unique;
    }

    static readonly PartDef[] defs =
    {
        new PartDef(PartKind.Hull, "Hull", "Plain structure.", new Int3(1, 1, 1)),
        new PartDef(PartKind.Thruster, "Thruster", "Pushes the ship along its facing. Needs the cell behind its nozzle clear.", new Int3(1, 1, 1), thrust: ThrusterForce),
        new PartDef(PartKind.Gyroscope, "Gyroscope", "Turns the ship.", new Int3(1, 1, 1), torque: GyroTorque),
        new PartDef(PartKind.StorageBay, "Storage bay", "Adds cargo capacity. The grinder needs one.", new Int3(1, 1, 1), storage: StorageBayCapacity),
        new PartDef(PartKind.Battery, "Battery", "Does nothing yet.", new Int3(1, 1, 1)),
        new PartDef(PartKind.SolarGenerator, "Solar generator", "Does nothing yet.", new Int3(3, 3, 1)),
        new PartDef(PartKind.Grinder, "Grinder", "Melts the rock in front of it. One per ship.", new Int3(5, 5, 5), unique: true),
        new PartDef(PartKind.TractorBeam, "Tractor beam", "Latches bodies and tows them. One per ship.", new Int3(1, 1, 1), unique: true),
    };

    /// <summary>Every part, in palette order.</summary>
    public static IReadOnlyList<PartDef> All => defs;

    public static PartDef Of(PartKind kind) => defs[(int)kind];

    public override string ToString() => $"{Name} {Size.X}x{Size.Y}x{Size.Z}";
}
