/// <summary>
/// The grinder's anchor (the Grinder part's panel; no part of its own). A ship with a working grinder can anchor itself in space when it is
/// all but still: it then gets heavy drag (light bumps from rocks or clamped bodies barely move it, though it doesn't hold its place) and its
/// grinder takes rock twice as fast, but it can't fly, turn or jump until the anchor is released. Free, it flies as normal and grinds at the normal rate.
/// The design wants the grinder parked and fed (clamps, tugs), not flown into rocks; the anchor is the reward for that.
/// </summary>
public static class AnchorRules
{
    /// <summary>The ship must be slower than this to anchor, m/s.</summary>
    public const float MaxSpeed = 1f;
    /// <summary>And turning slower than this, radians a second.</summary>
    public const float MaxSpin = 0.2f;
    /// <summary>How much faster an anchored ship's grinder takes rock.</summary>
    public const float GrindMultiplier = 2f;
    /// <summary>The Rigidbody's linear drag while anchored: a 1-2 m/s bump moves the ship well under a metre.</summary>
    public const float LinearDrag = 3f;
    /// <summary>The Rigidbody's angular drag while anchored: a spin dies within about half a second.</summary>
    public const float AngularDrag = 6f;

    /// <summary>What anchoring does, a short line each (the grinder's panel).</summary>
    public static readonly string[] AnchoredLines = { "2x grind rate", "Heavy drag: bumps barely move it", "Can't fly, turn or jump" };
    /// <summary>What a free (unanchored) grinder ship does.</summary>
    public static readonly string[] FreeLines = { "1x grind rate", "Flies and turns as normal" };

    /// <summary>Why the ship can't anchor now; null when it can.</summary>
    public static string Refusal(bool hasGrinder, bool docked, bool jumping, float speed, float spin)
    {
        if (!hasGrinder) return "No working grinder";
        if (docked) return "Docked to another ship: anchor that one";
        if (jumping) return "Not while jumping or warping";
        if (float.IsNaN(speed) || speed > MaxSpeed) return $"Slow below {MaxSpeed:0} m/s to anchor";
        if (float.IsNaN(spin) || spin > MaxSpin) return "Stop turning to anchor";
        return null;
    }

    /// <summary>The grinder's rate multiplier.</summary>
    public static float RateFactor(bool anchored) => anchored ? GrindMultiplier : 1f;
}
