using System;

/// <summary>
/// The ship axes the paste keys move along, picked from where the camera looks: Right is the ship axis closest to the camera's right,
/// Forward the one closest to its forward and Up the one closest to its up, each pointing the way the camera's does. They are three
/// different axes, so the arrow keys and Page Up / Page Down reach every direction and feel screen-relative from any side.
/// </summary>
public readonly struct PasteAxes
{
    public readonly Int3 Right, Forward, Up;

    public PasteAxes(Int3 right, Int3 forward, Int3 up) { Right = right; Forward = forward; Up = up; }

    /// <summary>The ship's own axes: +X, +Z, +Y.</summary>
    public static PasteAxes Identity => new PasteAxes(Int3.Right, Int3.Forward, Int3.Up);

    static readonly int[][] Assignments = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };

    /// <summary>The axes for a camera whose right, forward and up are given in the ship's frame (the three needn't be exact).</summary>
    public static PasteAxes From(Vec3 right, Vec3 forward, Vec3 up)
    {
        int[] best = Assignments[0];
        float bestScore = -1f;
        foreach (int[] a in Assignments)
        {
            float score = Math.Abs(right[a[0]]) + Math.Abs(forward[a[1]]) + Math.Abs(up[a[2]]);
            if (score <= bestScore) continue;
            bestScore = score;
            best = a;
        }
        return new PasteAxes(Along(best[0], right), Along(best[1], forward), Along(best[2], up));
    }

    static Int3 Along(int axis, Vec3 v) => Int3.Zero.With(axis, v[axis] >= 0f ? 1 : -1);
}

/// <summary>Where a pasted group goes before the player moves it, and how the keys move it. Plain C#, tested in EditMode.</summary>
public static class PasteLayout
{
    /// <summary>
    /// Where the paste ghost starts: on the parts it was copied from (SourceOrigin is their lowest corner), shifted along the camera's right
    /// by the group's own width so it sits beside them; failing that to the left, then up. The first place Fits says yes to. When none
    /// does, the ghost stays on the original parts (where it will show as not fitting).
    /// </summary>
    public static Int3 InPlaceOrigin(Int3 sourceOrigin, Int3 groupSize, PasteAxes axes, Func<Int3, bool> fits)
    {
        Int3[] shifts = { axes.Right * Extent(groupSize, axes.Right), -axes.Right * Extent(groupSize, axes.Right), axes.Up * Extent(groupSize, axes.Up) };
        foreach (Int3 shift in shifts)
            if (fits(sourceOrigin + shift)) return sourceOrigin + shift;
        return sourceOrigin;
    }

    /// <summary>The paste origin moved cells along the camera's right, forward and up axes (negative to go the other way).</summary>
    public static Int3 Nudge(Int3 origin, PasteAxes axes, int right, int forward, int up) =>
        origin + axes.Right * right + axes.Forward * forward + axes.Up * up;

    /// <summary>The origin of a box that changed size (turned, another tier or part) so that its middle stays on the same spot (cells, rounded toward the old origin).</summary>
    public static Int3 OriginKeepingCentre(Int3 origin, Int3 oldSize, Int3 newSize) =>
        new Int3(origin.X + (oldSize.X - newSize.X) / 2, origin.Y + (oldSize.Y - newSize.Y) / 2, origin.Z + (oldSize.Z - newSize.Z) / 2);

    /// <summary>The ship's extent along X in cells: Min is its lowest cell, Max one past its highest (both 0 for an empty design).</summary>
    public static void RangeX(ShipDesign design, out int min, out int max)
    {
        min = int.MaxValue;
        max = int.MinValue;
        foreach (ShipPart p in design.Parts)
        {
            min = Math.Min(min, p.Origin.X);
            max = Math.Max(max, p.End.X);
        }
        if (design.Count == 0) min = max = 0;
    }

    /// <summary>How many cells the group spans along a unit axis (either sign).</summary>
    static int Extent(Int3 size, Int3 axis) => size.Dot(axis.Abs());
}
