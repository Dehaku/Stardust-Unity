using System;
using System.Collections.Generic;

/// <summary>
/// Picking parts with a box (build mode's copy): two clicked parts give the smallest box that holds both, and every part lying entirely
/// inside that box is selected. Plain C#, tested in EditMode.
/// </summary>
public static class ShipSelection
{
    /// <summary>The smallest box of cells that holds both parts: Min is its lowest corner, Max one past its highest.</summary>
    public static void BoxAround(ShipPart a, ShipPart b, out Int3 min, out Int3 max)
    {
        min = Int3.Min(a.Origin, b.Origin);
        max = Int3.Max(a.End, b.End);
    }

    /// <summary>Whether every cell of a part is inside the box (Min inclusive, Max exclusive).</summary>
    public static bool Inside(ShipPart part, Int3 min, Int3 max) =>
        part.Origin.X >= min.X && part.Origin.Y >= min.Y && part.Origin.Z >= min.Z && part.End.X <= max.X && part.End.Y <= max.Y && part.End.Z <= max.Z;

    /// <summary>The parts of the design that lie entirely inside the box, in the design's order.</summary>
    public static List<ShipPart> PartsInside(ShipDesign design, Int3 min, Int3 max)
    {
        var inside = new List<ShipPart>();
        foreach (ShipPart p in design.Parts) if (Inside(p, min, max)) inside.Add(p);
        return inside;
    }

    /// <summary>The parts picked by clicking two parts: everything inside the smallest box that holds both.</summary>
    public static List<ShipPart> Select(ShipDesign design, ShipPart first, ShipPart second)
    {
        BoxAround(first, second, out Int3 min, out Int3 max);
        return PartsInside(design, min, max);
    }
}
