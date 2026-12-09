using System.Collections.Generic;

/// <summary>
/// One part placed on the ship's grid: its kind, its tier (1 to the kind's MaxTier), the lowest corner of the box it fills (Origin, in
/// cells) and how it is turned. The box's size is the part's size at its tier turned by Rotation (the Footprint). A part that is still
/// a scaffold (Built false) fills its cells but adds nothing to the ship's Mass or abilities yet. The numbers of a part at its tier
/// (Mass, Thrust, PowerUse...) are the tier 1 catalog's (PartDef) scaled by its blocks, and its output by a size bonus (PartDef.OutputScaleAt).
/// </summary>
public sealed class ShipPart
{
    public int Id { get; }
    public PartKind Kind { get; }
    /// <summary>1 to the kind's MaxTier: the bigger the tier, the bigger the part and the more it does.</summary>
    public int Tier { get; }
    public PartDef Def => PartDef.Of(Kind);
    public Int3 Origin { get; }
    public Rot24 Rotation { get; }
    /// <summary>False while the part is a scaffold waiting out its build timer.</summary>
    public bool Built { get; set; } = true;

    public Int3 Footprint { get; }
    /// <summary>One past the highest cell on each axis.</summary>
    public Int3 End => Origin + Footprint;
    /// <summary>The middle of the box, in metres (cells are 1 m, the cell (0,0,0) fills 0 to 1).</summary>
    public Vec3 Center => new Vec3(Origin) + new Vec3(Footprint) * 0.5f;
    /// <summary>The way the part faces on the ship: +Z turned by Rotation.</summary>
    public Int3 Facing => Rotation.Rotate(Int3.Forward);

    public ShipPart(int id, PartKind kind, Int3 origin, Rot24 rotation, int tier = 1)
    {
        Id = id; Kind = kind; Origin = origin; Rotation = rotation;
        Tier = PartDef.Of(kind).ClampTier(tier);
        Footprint = rotation.Footprint(PartDef.Of(kind).SizeAt(Tier));
    }

    /// <summary>The blocks it fills (the shell, for a hollow part).</summary>
    public int CellCount => Def.CellsAt(Tier);
    public float Mass => Def.MassAt(Tier);
    /// <summary>How many times the blocks of a tier 1 part it has (k).</summary>
    public float Scale => Def.ScaleAt(Tier);
    /// <summary>What its output is multiplied by: its blocks times the size bonus.</summary>
    public float OutputScale => Def.OutputScaleAt(Tier);
    /// <summary>What its power use and heat are multiplied by: its blocks (the Hyperdrive: its tier).</summary>
    public float UseScale => Def.UseScaleAt(Tier);
    /// <summary>Newtons along the facing at full exposure; 0 for anything that isn't a thruster.</summary>
    public float Thrust => Def.Thrust * OutputScale;
    /// <summary>Newton metres of turning torque; 0 for anything that isn't a gyroscope.</summary>
    public float Torque => Def.Torque * OutputScale;
    /// <summary>Cargo capacity it adds, in Mass.</summary>
    public float Storage => Def.Storage * OutputScale;
    /// <summary>Electricity it makes at best, in kW (solar generators).</summary>
    public float PowerOutput => Def.PowerOutput * OutputScale;
    /// <summary>Electricity it stores, in kJ (batteries).</summary>
    public float EnergyCapacity => Def.EnergyCapacity * OutputScale;
    /// <summary>Electricity it draws while running at full, in kW. A Builder bay or the cockpit: with all its drones out.</summary>
    public float PowerUse => Def.HoldsDrones ? PartDef.PowerPerDrone * Drones : Def.PowerUse * UseScale;
    /// <summary>The heat it makes at full work, in kW (PartHeat.WorkKW scaled by its blocks).</summary>
    public float HeatKW => PartHeat.WorkKW(Kind) * UseScale;
    /// <summary>Builder drones it holds.</summary>
    public int Drones => Def.DronesAt(Tier);
    /// <summary>Seconds a drone takes to build it: the tier 1 time times its tier.</summary>
    public float BuildSeconds => Def.BuildSecondsAt(Tier);
    /// <summary>The tier of the Builder drones this part holds (its own tier; the cockpit's is 1), 0 for a part that holds none.</summary>
    public int DroneTier => Def.HoldsDrones ? Tier : 0;
    /// <summary>Seconds a drone of this tier takes to build this part.</summary>
    public float BuildSecondsBy(int droneTier) => Def.BuildSecondsAt(Tier, droneTier);
    /// <summary>The name with its tier ("Thruster T3"; just the name at tier 1).</summary>
    public string Label => Def.NameAt(Tier);

    /// <summary>The cell is one the part fills (for a hollow part, one of its shell).</summary>
    public bool Contains(Int3 cell) => InBox(cell) && !InHollow(cell);

    /// <summary>The cell is inside the part's box, shell or not.</summary>
    public bool InBox(Int3 cell) =>
        cell.X >= Origin.X && cell.Y >= Origin.Y && cell.Z >= Origin.Z && cell.X < End.X && cell.Y < End.Y && cell.Z < End.Z;

    /// <summary>The cell is in the empty inside of a hollow part (false for parts that aren't hollow).</summary>
    public bool InHollow(Int3 cell) => Def.Hollow && PartDef.InHollow(cell, Origin, Footprint);

    /// <summary>The cells the part fills: its box, or only the shell of a hollow part.</summary>
    public IEnumerable<Int3> Cells() => ShellCells(Origin, Footprint, Def.Hollow);

    /// <summary>The cells of a box at Origin: all of them, or (Hollow) only the outer shell, found without visiting the inside.</summary>
    public static IEnumerable<Int3> ShellCells(Int3 origin, Int3 footprint, bool hollow)
    {
        Int3 end = origin + footprint;
        for (int x = origin.X; x < end.X; x++)
        for (int y = origin.Y; y < end.Y; y++)
        {
            bool edge = x == origin.X || x == end.X - 1 || y == origin.Y || y == end.Y - 1;
            if (!hollow || edge || footprint.Z <= 2)
            {
                for (int z = origin.Z; z < end.Z; z++) yield return new Int3(x, y, z);
            }
            else
            {
                yield return new Int3(x, y, origin.Z);
                yield return new Int3(x, y, end.Z - 1);
            }
        }
    }

    public override string ToString() => $"{Label} at {Origin} facing {Facing}";
}
