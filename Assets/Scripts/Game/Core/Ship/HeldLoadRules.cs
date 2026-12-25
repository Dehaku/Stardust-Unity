using System;

/// <summary>
/// When a ship counts a body it holds (clamped on, or in a cargo bay) anew. The body gets lighter as it is ground up, drilled or cut, and the ship's Mass,
/// centre of mass and inertia follow it, but working those out costs a pass over every part, so only a change that matters does it.
/// </summary>
public static class HeldLoadRules
{
    /// <summary>The body's Mass must have moved by this share of what the ship counts for it, and by at least LeastMass.</summary>
    public const float Share = 0.01f, LeastMass = 0.5f;
    /// <summary>Or its centre by this many metres (a recount after a big bite).</summary>
    public const float Metres = 0.25f;

    /// <summary>Whether the load the ship counts for a held body is out of date.</summary>
    public static bool OutOfDate(in CarriedLoad counted, float mass, Vec3 centre)
    {
        if (float.IsNaN(mass)) return false;
        if (Math.Abs(mass - counted.Mass) > Math.Max(LeastMass, Share * counted.Mass)) return true;
        return (centre - counted.Centre).SqrMagnitude > Metres * Metres;
    }

    /// <summary>A body's size (a ball's radius) once only this Mass is left of what it had: its volume goes with its Mass.</summary>
    public static float Radius(float radiusThen, float massThen, float massNow)
    {
        if (!(massThen > 0f)) return radiusThen;
        return Math.Max(0.5f, radiusThen * (float)Math.Pow(Math.Max(0f, massNow) / massThen, 1.0 / 3.0));
    }
}
