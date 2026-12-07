using System;
using System.Collections.Generic;

/// <summary>
/// A box of cells for picking parts (build mode's selection): Min is its lowest cell, Max one past its highest, so a part's whole
/// footprint is the box from its Origin to its End. Ctrl+click grows it round each clicked part. An empty box holds nothing.
/// </summary>
public readonly struct SelectionBox
{
    readonly bool set;
    public readonly Int3 Min, Max;

    SelectionBox(Int3 min, Int3 max) { set = true; Min = min; Max = max; }

    /// <summary>Whether there is no box yet.</summary>
    public bool IsEmpty => !set;

    /// <summary>No box yet.</summary>
    public static SelectionBox None => default;

    /// <summary>The cells along each axis (zero for an empty box).</summary>
    public Int3 Size => IsEmpty ? Int3.Zero : Max - Min;

    /// <summary>Whether every cell of the part is inside the box.</summary>
    public bool Holds(ShipPart part) =>
        !IsEmpty && part.Origin.X >= Min.X && part.Origin.Y >= Min.Y && part.Origin.Z >= Min.Z && part.End.X <= Max.X && part.End.Y <= Max.Y && part.End.Z <= Max.Z;

    /// <summary>The smallest box that holds this one and the part's whole footprint (the part's own footprint when this one is empty).</summary>
    public SelectionBox Including(ShipPart part) =>
        IsEmpty ? new SelectionBox(part.Origin, part.End) : new SelectionBox(Int3.Min(Min, part.Origin), Int3.Max(Max, part.End));
}

/// <summary>Picking parts with a <see cref="SelectionBox"/>: every part lying entirely inside it is selected. Plain C#, tested in EditMode.</summary>
public static class ShipSelection
{
    /// <summary>The parts of the design that lie entirely inside the box, in the design's order.</summary>
    public static List<ShipPart> PartsInside(ShipDesign design, SelectionBox box)
    {
        var inside = new List<ShipPart>();
        PartsInside(design, box, inside);
        return inside;
    }

    /// <summary>Fills <paramref name="inside"/> (cleared first) with the parts that lie entirely inside the box.</summary>
    public static void PartsInside(ShipDesign design, SelectionBox box, List<ShipPart> inside)
    {
        inside.Clear();
        foreach (ShipPart p in design.Parts) if (box.Holds(p)) inside.Add(p);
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
