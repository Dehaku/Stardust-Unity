using System;

/// <summary>
/// The fine-tune lock of a single-part placement (build mode): the first nudge key held over a spot freezes the ghost at its cell, and
/// then the keys move it a cell at a time along the camera's axes (PasteLayout.Nudge, as a paste does), until it is placed or unlocked.
/// The origin is a cell of the ship's grid, so a floating-origin shift cannot touch it. Plain C#, tested in EditMode.
/// </summary>
public sealed class PlacementLock
{
    public bool Locked { get; private set; }
    /// <summary>The lowest corner cell of the locked ghost's box.</summary>
    public Int3 Origin { get; private set; }

    public void Lock(Int3 origin) { Locked = true; Origin = origin; }
    public void Unlock() { Locked = false; }

    /// <summary>Moves the locked ghost cells along the camera's right, forward and up. Nothing happens when not locked.</summary>
    public void Nudge(PasteAxes axes, int right, int forward, int up)
    {
        if (Locked) Origin = PasteLayout.Nudge(Origin, axes, right, forward, up);
    }

    /// <summary>The ghost's box changed (turned, tier or part changed): keeps its middle where it was.</summary>
    public void Resize(Int3 oldFootprint, Int3 newFootprint)
    {
        if (Locked) Origin = PasteLayout.OriginKeepingCentre(Origin, oldFootprint, newFootprint);
    }

    /// <summary>A click on a part's face moves the locked ghost there (it stays locked).</summary>
    public void MoveTo(Int3 origin) { if (Locked) Origin = origin; }

    /// <summary>
    /// Whether a ray (in the ship's grid frame, one unit a cell) hits the box of a ghost at Origin of this Size, and how far along it
    /// (T, in units of the direction). Used to tell a click on the ghost (place) from a click on a face behind it (move).
    /// </summary>
    public static bool RayHitsBox(Vec3 rayOrigin, Vec3 direction, Int3 origin, Int3 size, out float t)
    {
        float near = 0f, far = float.MaxValue;
        t = 0f;
        for (int a = 0; a < 3; a++)
        {
            float lo = origin[a], hi = origin[a] + size[a];
            if (Math.Abs(direction[a]) < 1e-8f)
            {
                if (rayOrigin[a] < lo || rayOrigin[a] > hi) return false;
                continue;
            }
            float t0 = (lo - rayOrigin[a]) / direction[a], t1 = (hi - rayOrigin[a]) / direction[a];
            if (t0 > t1) { float s = t0; t0 = t1; t1 = s; }
            near = Math.Max(near, t0);
            far = Math.Min(far, t1);
            if (near > far) return false;
        }
        t = near;
        return true;
    }
}
