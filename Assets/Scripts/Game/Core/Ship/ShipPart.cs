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

    /// <summary>The cell is one the part fills (for a hollow part, one of its shell).</summary>
    public bool Contains(Int3 cell) => InBox(cell) && !InHollow(cell);

    /// <summary>The cell is inside the part's box, shell or not.</summary>
    public bool InBox(Int3 cell) =>
        cell.X >= Origin.X && cell.Y >= Origin.Y && cell.Z >= Origin.Z && cell.X < End.X && cell.Y < End.Y && cell.Z < End.Z;

    /// <summary>The cell is in the empty inside of a hollow part (false for parts that aren't hollow).</summary>
    public bool InHollow(Int3 cell) => Def.Hollow && PartDef.InHollow(cell, Origin, Footprint);

    /// <summary>The cells the part fills: its box, or only the shell of a hollow part.</summary>
    public IEnumerable<Int3> Cells()
    {
        bool hollow = Def.Hollow;
        for (int x = Origin.X; x < Origin.X + Footprint.X; x++)
        for (int y = Origin.Y; y < Origin.Y + Footprint.Y; y++)
        for (int z = Origin.Z; z < Origin.Z + Footprint.Z; z++)
        {
            var c = new Int3(x, y, z);
            if (hollow && InHollow(c)) continue;
            yield return c;
        }
    }

    public override string ToString() => $"{Def.Name} at {Origin} facing {Facing}";
}
