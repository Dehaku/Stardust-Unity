using System;

/// <summary>What a follower is doing about its distance.</summary>
public enum FollowMode { Holding, Closing, BackingOff }

/// <summary>The follower's wish: the velocity it wants (world axes), and what the distance is.</summary>
public readonly struct FollowPlan
{
    public readonly FollowMode Mode;
    public readonly Vec3 DesiredVelocity;
    public readonly float Distance;
    public FollowPlan(FollowMode mode, Vec3 velocity, float distance) { Mode = mode; DesiredVelocity = velocity; Distance = distance; }
}

/// <summary>
/// Follow orders. Distances are between the two vessels' centres of mass, in metres. Further than Max: close in, stopping half way through
/// the band. Nearer than Min: back off to the middle of the band. In between: match the target's velocity and hold. Min is never less than the
/// two ships' radii plus a margin, so a follower can't ram what it follows.
/// </summary>
public static class FollowRules
{
    public const float MinFloor = 5f;
    public const float BandWidthFloor = 5f;
    public const float MaxCeiling = 2000f;
    public const float ClearanceMargin = 8f;

    /// <summary>Min at least MinFloor, Max at least BandWidthFloor more than Min and at most MaxCeiling. A broken number becomes the default.</summary>
    public static void NormalizeBand(ref float min, ref float max)
    {
        if (float.IsNaN(min) || float.IsInfinity(min)) min = VesselOrder.DefaultMin;
        if (float.IsNaN(max) || float.IsInfinity(max)) max = VesselOrder.DefaultMax;
        min = Math.Min(Math.Max(min, MinFloor), MaxCeiling - BandWidthFloor);
        max = Math.Min(Math.Max(max, min + BandWidthFloor), MaxCeiling);
    }

    /// <summary>The Min that is really used: the order's, or more if the two ships' sizes need it.</summary>
    public static float EffectiveMin(float min, float myRadius, float targetRadius) => Math.Max(min, myRadius + targetRadius + ClearanceMargin);
}

/// <summary>Maintain Position: hold still; fly back when more than ReturnDistance away; hold again once settled.</summary>
public enum HoldPhase { Holding, Returning }

public static class HoldRules
{
    public const float ReturnDistance = 10f;
    public const float SettleDistance = 1f;
    public const float SettleSpeed = 0.5f;

    public static HoldPhase Next(HoldPhase phase, float drift, float speed)
    {
        if (phase == HoldPhase.Holding) return drift > ReturnDistance ? HoldPhase.Returning : HoldPhase.Holding;
        return drift < SettleDistance && speed < SettleSpeed ? HoldPhase.Holding : HoldPhase.Returning;
    }
}

/// <summary>Keeping clear of what is on the path.</summary>
public static class Avoidance
{
    public const float Margin = 6f;
    public const float SidestepSpeed = 4f;
    /// <summary>Inside this many clearances of an obstacle the vessel slides sideways as well as slowing.</summary>
    public const float SidestepRange = 3f;

    /// <summary>The wanted speed cut so the ship can stop Clearance short of an obstacle HitDistance away along its path.</summary>
    public static float LimitSpeed(float wanted, float hitDistance, float clearance, float accel) =>
        Math.Min(wanted, AutopilotMath.ApproachSpeed(Math.Max(0f, hitDistance - clearance), accel));

    /// <summary>A unit direction at right angles to the travel direction, away from the obstacle (its surface normal); Up's side when the obstacle is dead ahead.</summary>
    public static Vec3 SidestepDirection(Vec3 travel, Vec3 normal, Vec3 up)
    {
        Vec3 t = travel.Normalized;
        Vec3 side = normal - t * normal.Dot(t);
        if (side.Magnitude < 0.05f) side = up - t * up.Dot(t);
        if (side.Magnitude < 0.05f) side = t.Cross(new Vec3(1f, 0f, 0f));
        return side.Normalized;
    }
}
