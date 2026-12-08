/// <summary>
/// The floating origin's rules (see CLAUDE.md, Floating origin). Unity positions are metres from the origin, which is always the centre of a
/// sector. When the focus (the player's ship, or the camera when there is none) gets more than ShiftDistance from the origin along any axis,
/// the origin moves to the centre of the focus's sector, and everything in Unity moves by the same amount in one frame. The focus is then within
/// half a sector of the origin on each axis, so it must travel at least ShiftDistance - HalfSector further before the next shift: no shifting
/// back and forth at a sector's edge. The furthest anything near the focus gets from the origin is about ShiftDistance x sqrt 3 (about 2.2 km),
/// where Unity's float positions are still precise to a quarter of a millimetre.
/// Plain C#: WorldOrigin does the moving.
/// </summary>
public static class FloatingOrigin
{
    /// <summary>How far the focus may get from the origin along any axis before the origin moves, in metres.</summary>
    public const double ShiftDistance = 1250.0;

    /// <summary>Whether the focus, at this offset from the origin, is far enough out that the origin should move.</summary>
    public static bool ShouldShift(Double3 focusFromOrigin) => focusFromOrigin.MaxAbs > ShiftDistance;

    /// <summary>Where the origin moves to for a focus at this galactic position: the centre of its sector.</summary>
    public static GalacticPosition NewOrigin(GalacticPosition focus) => GalacticPosition.CentreOf(focus.Sector);

    /// <summary>What to add to every Unity position when the origin moves from one place to another.</summary>
    public static Double3 Delta(GalacticPosition oldOrigin, GalacticPosition newOrigin) => oldOrigin - newOrigin;
}
