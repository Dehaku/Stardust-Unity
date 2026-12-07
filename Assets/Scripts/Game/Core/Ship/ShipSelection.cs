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

    /// <summary>The part with the lowest origin (smallest X, then Y, then Z), or null for none.</summary>
    public static ShipPart Lowest(IReadOnlyList<ShipPart> parts)
    {
        ShipPart best = null;
        foreach (ShipPart p in parts)
            if (best == null || Before(p.Origin, best.Origin)) best = p;
        return best;
    }

    static bool Before(Int3 a, Int3 b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;

    /// <summary>
    /// The part a copy would be held by: the one under the cursor when it is selected, else the selected part nearest the point the cursor
    /// hit (<paramref name="point"/>, in ship units), else, when the cursor hit nothing, the one with the lowest origin. Null for an empty
    /// selection.
    /// </summary>
    public static ShipPart AnchorCandidate(IReadOnlyList<ShipPart> selected, ShipPart underCursor, bool hasPoint, Vec3 point)
    {
        if (selected.Count == 0) return null;
        if (underCursor != null && IndexOf(selected, underCursor) >= 0) return underCursor;
        if (!hasPoint) return Lowest(selected);
        ShipPart best = null;
        float bestDistance = float.MaxValue;
        foreach (ShipPart p in selected)
        {
            float d = SqrDistance(p, point);
            if (d < bestDistance) { bestDistance = d; best = p; }
        }
        return best;
    }

    static int IndexOf(IReadOnlyList<ShipPart> parts, ShipPart part)
    {
        for (int i = 0; i < parts.Count; i++) if (parts[i] == part) return i;
        return -1;
    }

    /// <summary>Squared distance from a point to the part's box (zero inside it).</summary>
    static float SqrDistance(ShipPart part, Vec3 point)
    {
        float sum = 0f;
        for (int axis = 0; axis < 3; axis++)
        {
            float gap = Math.Max(Math.Max(part.Origin[axis] - point[axis], point[axis] - part.End[axis]), 0f);
            sum += gap * gap;
        }
        return sum;
    }
}
