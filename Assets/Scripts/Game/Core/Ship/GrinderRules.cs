using System;

/// <summary>What a grinder does to a body at the contact point.</summary>
/// <summary>Held: held still (full rate). Loose: not held. Moving: held, but sliding against the face. Jammed: moving too fast.</summary>
public enum GrindState { Held, Loose, Jammed, Moving }

/// <summary>
/// Pure rules for how a grinder harvests (design: bites, a drum that spins up, bodies held still). No UnityEngine.
///
/// - The drum (0..1) spins up over <see cref="SpinUpSeconds"/> while rock is in the zone, and stops in <see cref="SpinDownSeconds"/> otherwise.
/// - The harvest rate is today's per-tier rate times <see cref="FullDrumMultiplier"/> at full drum speed, held still; a body that isn't held
///   is ground at <see cref="LooseFraction"/> of that; a body moving faster than <see cref="JamSpeed"/> against the grinder jams it.
/// - The hold fills in bites, <see cref="BiteInterval"/> apart; a bite carries what the rate gives over that time.
/// </summary>
public static class GrinderRules
{
    /// <summary>Seconds from stopped to full drum speed while grinding.</summary>
    public const float SpinUpSeconds = 15f;
    /// <summary>Seconds from full drum speed to stopped when nothing is in the zone, the part is off or it jams.</summary>
    public const float SpinDownSeconds = 3f;
    /// <summary>The harvest rate at full drum speed, held still, as a multiple of the old (tier x volume) rate.</summary>
    public const float FullDrumMultiplier = 3f;
    /// <summary>Share of the rate a body that no clamp or tractor holds gets.</summary>
    public const float LooseFraction = 0.2f;
    /// <summary>Contact speed (m/s) under which a held body counts as still.</summary>
    public const float StillSpeed = 0.5f;
    /// <summary>Contact speed (m/s) over which the grinder jams and takes nothing.</summary>
    public const float JamSpeed = 1.5f;
    /// <summary>Seconds between bites at full drum speed (slower drum, longer between: up to twice this).</summary>
    public const float BiteSeconds = 0.5f;
    /// <summary>The most seconds-of-rate one bite may carry (a bite that waited on Voxelica doesn't pay out a huge lump).</summary>
    public const float MaxBiteSeconds = 4f;

    public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

    /// <summary>The drum speed after dt seconds: climbs while it grinds, falls when not.</summary>
    public static float DrumStep(float drum, bool spinning, float dt) =>
        spinning ? Math.Min(1f, drum + dt / SpinUpSeconds) : Math.Max(0f, drum - dt / SpinDownSeconds);

    /// <summary>Seconds between bites at this drum speed.</summary>
    public static float BiteInterval(float drum) => BiteSeconds * (2f - Clamp01(drum));

    public static GrindState StateOf(bool held, float contactSpeed)
    {
        if (contactSpeed > JamSpeed) return GrindState.Jammed;
        if (!held) return GrindState.Loose;
        return contactSpeed < StillSpeed ? GrindState.Held : GrindState.Moving;
    }

    /// <summary>The rate as a multiple of the old rate, for one body, at this drum speed.</summary>
    public static float RateFactor(float drum, GrindState state)
    {
        float full = Clamp01(drum) * FullDrumMultiplier;
        return state == GrindState.Held ? full : state == GrindState.Loose || state == GrindState.Moving ? full * LooseFraction : 0f;
    }

    /// <summary>The share of the full rate (held, still) a body gets: 1, <see cref="LooseFraction"/> or 0.</summary>
    public static float ShareOf(GrindState state) => state == GrindState.Held ? 1f : state == GrindState.Loose || state == GrindState.Moving ? LooseFraction : 0f;
}
