using System.Collections.Generic;

/// <summary>
/// One part placed on the ship's grid: its kind, the lowest corner of the box it fills (Origin, in cells) and how it is turned.
/// The box's size is the part's size turned by Rotation (the Footprint). A part that is still a scaffold (Built false) fills its
/// cells but adds nothing to the ship's Mass or abilities yet.
/// </summary>
public sealed class ShipPart
{
    public int Id { get; }
    public PartKind Kind { get; }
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

    public ShipPart(int id, PartKind kind, Int3 origin, Rot24 rotation)
    {
        Id = id; Kind = kind; Origin = origin; Rotation = rotation;
        Footprint = rotation.Footprint(PartDef.Of(kind).Size);
    }

    public bool Contains(Int3 cell) =>
        cell.X >= Origin.X && cell.Y >= Origin.Y && cell.Z >= Origin.Z && cell.X < End.X && cell.Y < End.Y && cell.Z < End.Z;

    /// <summary>The cells the part fills.</summary>
    public IEnumerable<Int3> Cells()
    {
        for (int x = Origin.X; x < Origin.X + Footprint.X; x++)
        for (int y = Origin.Y; y < Origin.Y + Footprint.Y; y++)
        for (int z = Origin.Z; z < Origin.Z + Footprint.Z; z++)
            yield return new Int3(x, y, z);
    }

    public override string ToString() => $"{Def.Name} at {Origin} facing {Facing}";
}
