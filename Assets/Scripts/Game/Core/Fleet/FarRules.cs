using System;
using System.Collections.Generic;

/// <summary>When a vessel is a live body and when it is only data, and which vessels jump with the player.</summary>
public static class FarRules
{
    /// <summary>A live vessel further than this from the focus is stored as data, in metres.</summary>
    public const double FreezeDistance = 2000.0;
    /// <summary>A stored vessel becomes live again when the focus is nearer than this.</summary>
    public const double ThawDistance = 1500.0;
    /// <summary>
    /// Physics stays inside the bubble (CLAUDE.md): a live vessel further than this from Unity's origin is stored as data too, whatever the
    /// focus distance (the focus itself can be up to about 2.2 km from the origin before a shift), and only comes back nearer than BubbleThaw.
    /// </summary>
    public const double BubbleFreeze = 3000.0, BubbleThaw = 2600.0;
    /// <summary>Vessels following the player and nearer than this come along on a hyperdrive jump.</summary>
    public const double CarryDistance = 1000.0;

    /// <summary>Whether a vessel is (or stays) stored as data, from its distances to the focus and to Unity's origin, with hysteresis on both.</summary>
    public static bool IsFrozen(bool wasFrozen, double distanceToFocus, double distanceToOrigin) => wasFrozen
        ? distanceToFocus >= ThawDistance || distanceToOrigin >= BubbleThaw
        : distanceToFocus > FreezeDistance || distanceToOrigin > BubbleFreeze;

    /// <summary>The ids of the vessels that follow the player's ship (directly or through a chain) and are within CarryDistance of it.</summary>
    public static List<int> CarriedByJump(FleetRoster roster, Func<int, double> distanceToPlayer)
    {
        var ids = new List<int>();
        foreach (VesselRecord v in roster.Vessels)
            if (roster.FollowsPlayer(v.Id) && distanceToPlayer(v.Id) <= CarryDistance) ids.Add(v.Id);
        return ids;
    }
}
