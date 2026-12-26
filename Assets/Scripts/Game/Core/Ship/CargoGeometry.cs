using System;
using System.Collections.Generic;

/// <summary>
/// Where the inside, the door and the reach of cargo parts are, on the ship's grid (metres, the cell (0,0,0) fills 0 to 1). A cargo bay
/// is a hollow box: its inside is the box one cell in from every face, and its door is the face it points at (+Z turned by its
/// rotation). The door fills the face's cells inside the rim, so it is as wide as the inside. A mooring clamp reaches a short way out
/// of its facing face. Plain C#, tested in EditMode.
/// </summary>
public static class CargoGeometry
{
    /// <summary>How far in front of its face a mooring clamp reaches for a body, in metres.</summary>
    public const float ClampReach = 0.75f;

    /// <summary>The part is hollow and big enough to have an inside (at least 3 cells across each way).</summary>
    public static bool HasInside(ShipPart bay) =>
        bay.Def.Hollow && bay.Footprint.X > 2 && bay.Footprint.Y > 2 && bay.Footprint.Z > 2;

    /// <summary>The lowest corner of the inside, in metres.</summary>
    public static Vec3 InnerMin(ShipPart bay) => new Vec3(bay.Origin) + new Vec3(1f, 1f, 1f);

    /// <summary>One past the highest corner of the inside, in metres.</summary>
    public static Vec3 InnerMax(ShipPart bay) => new Vec3(bay.End) - new Vec3(1f, 1f, 1f);

    /// <summary>The size of the inside, in metres.</summary>
    public static Vec3 InnerSize(ShipPart bay) => InnerMax(bay) - InnerMin(bay);

    /// <summary>The middle of the inside, in metres (the middle of the bay).</summary>
    public static Vec3 InnerCentre(ShipPart bay) => bay.Center;

    /// <summary>Whether a point (the centre of a body, in the ship's frame) is inside the bay's inner box. Always false for a part with no inside.</summary>
    public static bool InInner(ShipPart bay, Vec3 point)
    {
        if (!HasInside(bay)) return false;
        Vec3 min = InnerMin(bay), max = InnerMax(bay);
        return point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y && point.Z >= min.Z && point.Z <= max.Z;
    }

    /// <summary>How far a clamp's facing face is from its middle, in metres: half its depth along the way it faces (half a metre at tier 1).</summary>
    public static float FaceDistance(ShipPart clamp)
    {
        Int3 f = clamp.Facing;
        return (Math.Abs(f.X) * clamp.Footprint.X + Math.Abs(f.Y) * clamp.Footprint.Y + Math.Abs(f.Z) * clamp.Footprint.Z) * 0.5f;
    }

    /// <summary>The ship axis (0 X, 1 Y, 2 Z) the door's face is square to.</summary>
    public static int DoorAxis(ShipPart bay)
    {
        Int3 f = bay.Facing;
        return f.X != 0 ? 0 : f.Y != 0 ? 1 : 2;
    }

    /// <summary>+1 when the door is on the high side of the bay along its axis, -1 on the low side.</summary>
    public static int DoorSign(ShipPart bay) => bay.Facing[DoorAxis(bay)] > 0 ? 1 : -1;

    /// <summary>The grid layer (a cell coordinate along the door's axis) that the door's face lies in.</summary>
    public static int DoorLayer(ShipPart bay)
    {
        int axis = DoorAxis(bay);
        return DoorSign(bay) > 0 ? bay.End[axis] - 1 : bay.Origin[axis];
    }

    /// <summary>The cells of the door: the face's cells inside its rim, as wide as the bay's inside. Every one is a cell of the bay's shell.</summary>
    public static IEnumerable<Int3> DoorCells(ShipPart bay)
    {
        if (!HasInside(bay)) yield break;
        int axis = DoorAxis(bay), layer = DoorLayer(bay);
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        for (int a = bay.Origin[u] + 1; a < bay.End[u] - 1; a++)
        for (int b = bay.Origin[v] + 1; b < bay.End[v] - 1; b++)
            yield return Int3.Zero.With(axis, layer).With(u, a).With(v, b);
    }

    /// <summary>The cell is one of the door's (see DoorCells).</summary>
    public static bool IsDoorCell(ShipPart bay, Int3 cell)
    {
        if (!HasInside(bay)) return false;
        int axis = DoorAxis(bay), u = (axis + 1) % 3, v = (axis + 2) % 3;
        return cell[axis] == DoorLayer(bay) && cell[u] > bay.Origin[u] && cell[u] < bay.End[u] - 1 && cell[v] > bay.Origin[v] && cell[v] < bay.End[v] - 1;
    }

    /// <summary>The middle of the door panel, in metres.</summary>
    public static Vec3 DoorCentre(ShipPart bay)
    {
        int axis = DoorAxis(bay);
        Vec3 c = bay.Center;
        float along = DoorLayer(bay) + 0.5f;
        return axis == 0 ? new Vec3(along, c.Y, c.Z) : axis == 1 ? new Vec3(c.X, along, c.Z) : new Vec3(c.X, c.Y, along);
    }

    /// <summary>The size of the door panel on the ship's axes, in metres: the inside's width and height, one thick.</summary>
    public static Vec3 DoorSize(ShipPart bay)
    {
        Vec3 inner = InnerSize(bay);
        int axis = DoorAxis(bay);
        return axis == 0 ? new Vec3(1f, inner.Y, inner.Z) : axis == 1 ? new Vec3(inner.X, 1f, inner.Z) : new Vec3(inner.X, inner.Y, 1f);
    }

    /// <summary>
    /// The box a mooring clamp checks for a body, in the ship's frame: the clamp's own width, from its facing face out ClampReach.
    /// Centre is its middle and Half the half size along each ship axis.
    /// </summary>
    public static void ClampProbe(ShipPart clamp, out Vec3 centre, out Vec3 half)
    {
        Int3 f = clamp.Facing;
        centre = clamp.Center + new Vec3(f) * (FaceDistance(clamp) + ClampReach * 0.5f);
        Vec3 side = new Vec3(clamp.Footprint) * 0.5f;
        half = new Vec3(f.X != 0 ? ClampReach * 0.5f : side.X, f.Y != 0 ? ClampReach * 0.5f : side.Y, f.Z != 0 ? ClampReach * 0.5f : side.Z);
    }
}
