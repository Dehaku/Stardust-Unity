using System;

/// <summary>
/// The ships the menu's vignettes fly: small designs made by code from the real parts (all +Z forward, built, with a battery for power). Each part
/// must pass the grid's own rules, so a design that doesn't throws when it is made (a test makes every one). Plain C#.
/// </summary>
public static class ShowShips
{
    static void Add(ShipDesign d, string ship, PartKind kind, Rot24 rot, int x, int y, int z)
    {
        if (d.Place(kind, rot, new Int3(x, y, z), out string why) == null) throw new InvalidOperationException($"{ship}: {kind} at ({x}, {y}, {z}): {why}");
    }

    static Rot24 Face(int x, int y, int z) => Rot24.Facing(new Int3(x, y, z));

    /// <summary>A small craft with a docking arm on each side (right arm faces +X, left faces -X). Two of them dock to a Hauler's arms with no turn.</summary>
    public static ShipDesign Skiff()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Skiff";
        Add(d, n, PartKind.Cockpit, id, 0, 0, 2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        Add(d, n, PartKind.Battery, id, 0, 0, 0);
        Add(d, n, PartKind.Gyroscope, id, 0, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 0, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), -1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, -1), 0, 1, 1);
        Add(d, n, PartKind.DockingArm, Face(1, 0, 0), 1, 0, 1);
        Add(d, n, PartKind.DockingArm, Face(-1, 0, 0), -1, 0, 1);
        return d;
    }

    /// <summary>The Hauler: a longer ship with a Hyperdrive on top and a docking arm on each side (cells (-1,0,1) facing -X and (1,0,1) facing +X).</summary>
    public static ShipDesign Hauler()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Hauler";
        Add(d, n, PartKind.Cockpit, id, 0, 0, 3);
        Add(d, n, PartKind.Hull, id, 0, 0, 2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        Add(d, n, PartKind.Battery, id, 0, 0, 0);
        Add(d, n, PartKind.Battery, id, 0, 1, 0);
        Add(d, n, PartKind.StorageBay, id, 0, 0, -1);
        Add(d, n, PartKind.Gyroscope, id, 0, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 0, 0, -3);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), -1, 0, -2);
        Add(d, n, PartKind.Hyperdrive, id, 0, 1, 1);
        Add(d, n, PartKind.Thruster, Face(0, 0, -1), 0, 1, 2);
        Add(d, n, PartKind.DockingArm, Face(-1, 0, 0), -1, 0, 1);
        Add(d, n, PartKind.DockingArm, Face(1, 0, 0), 1, 0, 1);
        return d;
    }

    /// <summary>A craft with three Mooring clamps on its nose.</summary>
    public static ShipDesign Clamper()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Clamper";
        Add(d, n, PartKind.Cockpit, id, 0, 0, 2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        Add(d, n, PartKind.Battery, id, 0, 0, 0);
        Add(d, n, PartKind.Battery, id, 0, 1, 0);
        Add(d, n, PartKind.Gyroscope, id, 0, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 0, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), -1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, -1), 0, 1, 1);
        Add(d, n, PartKind.MooringClamp, Face(0, 0, 1), 1, 0, 2);
        Add(d, n, PartKind.MooringClamp, Face(0, 0, 1), -1, 0, 2);
        Add(d, n, PartKind.MooringClamp, Face(0, 0, 1), 0, -1, 2);
        return d;
    }

    /// <summary>A craft with a Laser cutter on its nose, heat sinks round it, and batteries for the beam.</summary>
    public static ShipDesign Cutter()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Cutter";
        Add(d, n, PartKind.LaserCutter, id, 0, 0, 2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        Add(d, n, PartKind.HeatSink, id, 1, 0, 2);
        Add(d, n, PartKind.HeatSink, id, -1, 0, 2);
        Add(d, n, PartKind.HeatSink, id, 0, -1, 2);
        Add(d, n, PartKind.Cockpit, id, 0, 1, 1);
        Add(d, n, PartKind.Battery, id, 0, 0, 0);
        Add(d, n, PartKind.Battery, id, 0, -1, 0);
        Add(d, n, PartKind.Battery, id, 0, 1, 0);
        Add(d, n, PartKind.Gyroscope, id, 0, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 0, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), -1, 0, -1);
        Add(d, n, PartKind.Radiator, Face(1, 0, 0), 1, 0, 1);
        Add(d, n, PartKind.Radiator, Face(-1, 0, 0), -1, 0, 1);
        return d;
    }

    /// <summary>A grinder ship: the 5 x 5 x 5 Grinder at the front (cells 0 to 4 on each axis, mouth along +Z) and a compact cluster behind it.</summary>
    public static ShipDesign Grinder()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Grinder ship";
        Add(d, n, PartKind.Grinder, id, 0, 0, 0);
        Add(d, n, PartKind.StorageBay, id, 2, 2, -1);
        Add(d, n, PartKind.Gyroscope, id, 2, 2, -2);
        Add(d, n, PartKind.Battery, id, 2, 2, -3);
        Add(d, n, PartKind.Battery, id, 2, 1, -3);
        Add(d, n, PartKind.Cockpit, id, 2, 3, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 2, 2, -4);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 2, -3);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 3, 2, -3);
        return d;
    }

    /// <summary>The ship the Builder scene starts from: a Builder bay, a cockpit (holds a drone too) and power. The scene then places parts on it for the drones to build.</summary>
    public static ShipDesign BuilderCore()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Builder core";
        Add(d, n, PartKind.Cockpit, id, 0, 0, 0);
        Add(d, n, PartKind.BuilderBay, id, 0, 0, -1);
        Add(d, n, PartKind.BuilderBay, id, 0, 1, -1);
        Add(d, n, PartKind.Battery, id, 0, 0, -2);
        Add(d, n, PartKind.Battery, id, 0, 1, -2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        return d;
    }

    /// <summary>What the Builder scene adds to the core, in order: each kind, turn and cell (they all touch what is already there).</summary>
    public static (PartKind kind, Rot24 rot, Int3 cell)[] BuilderJobs() => new[]
    {
        (PartKind.Hull, Rot24.Identity, new Int3(1, 0, 1)),
        (PartKind.Hull, Rot24.Identity, new Int3(-1, 0, 1)),
        (PartKind.Gyroscope, Rot24.Identity, new Int3(0, 0, -3)),
        (PartKind.Thruster, Face(0, 0, 1), new Int3(0, 0, -4)),
        (PartKind.Thruster, Face(0, 0, 1), new Int3(1, 0, -3)),
        (PartKind.Thruster, Face(0, 0, 1), new Int3(-1, 0, -3)),
        (PartKind.SensorArray, Rot24.Identity, new Int3(0, 1, 1)),
        (PartKind.Radiator, Face(1, 0, 0), new Int3(1, 0, 0)),
        (PartKind.Radiator, Face(-1, 0, 0), new Int3(-1, 0, 0)),
    };

    /// <summary>A craft with a Sensor array, for the scan scene.</summary>
    public static ShipDesign Scanner()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        const string n = "Scanner";
        Add(d, n, PartKind.Cockpit, id, 0, 0, 2);
        Add(d, n, PartKind.Hull, id, 0, 0, 1);
        Add(d, n, PartKind.SensorArray, id, 0, 1, 1);
        Add(d, n, PartKind.Battery, id, 0, 0, 0);
        Add(d, n, PartKind.Gyroscope, id, 0, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 0, 0, -2);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), 1, 0, -1);
        Add(d, n, PartKind.Thruster, Face(0, 0, 1), -1, 0, -1);
        Add(d, n, PartKind.Radiator, Face(1, 0, 0), 1, 0, 1);
        Add(d, n, PartKind.Radiator, Face(-1, 0, 0), -1, 0, 1);
        return d;
    }
}
