using UnityEngine;

/// <summary>
/// Whether a body is held still: welded by any ship's mooring clamps, latched by any ship's tether, or gripped by a Tractor beam. Reads each ship's own
/// components (Ship.All, no scene searches) and keeps the answer per body for the frame it was asked in, so any number of grinders asking
/// about the same body cost one pass. Allocation free.
/// </summary>
public static class BodyHolds
{
    static AsteroidBody cachedBody;
    static bool cachedHeld;
    static int cachedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cachedBody = null; cachedFrame = -1; }

    /// <summary>True while a clamp holds this body, a tether is latched to it or a Tractor beam grips it.</summary>
    public static bool IsHeld(AsteroidBody body)
    {
        if (body == null) return false;
        if (cachedFrame == Time.frameCount && cachedBody == body) return cachedHeld;
        bool held = TractorGrip.Holds(body);
        var ships = Ship.All;
        for (int i = 0; i < ships.Count && !held; i++)
        {
            Ship ship = ships[i];
            if (ship == null) continue;
            MooringClamps clamps = ship.Clamps;
            if (clamps != null && clamps.Holds(body)) { held = true; break; }
            TowingTether tether = ship.Tether;
            if (tether != null && tether.isActiveAndEnabled && tether.LatchedBody == body) held = true;
        }
        cachedBody = body;
        cachedHeld = held;
        cachedFrame = Time.frameCount;
        return held;
    }

    /// <summary>The Rigidbody that really moves a body or ship: its own, or (when kinematic, as a welded or docked one is) the nearest moving one above it. Null when nothing does.</summary>
    public static Rigidbody Mover(Transform t)
    {
        if (t == null) return null;
        Rigidbody rb = t.GetComponentInParent<Rigidbody>();
        while (rb != null && rb.isKinematic)
        {
            Transform up = rb.transform.parent;
            if (up == null) return null;
            rb = up.GetComponentInParent<Rigidbody>();
        }
        return rb;
    }
}
