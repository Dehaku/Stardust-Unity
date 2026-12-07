/// <summary>What a mooring clamp's guide beam is touching, which sets its colour.</summary>
public enum ClampBeamTint
{
    /// <summary>Nothing: the beam runs its full length.</summary>
    Clear,
    /// <summary>Something that isn't a body the clamp could grab (a station, a part, a body another hold has).</summary>
    Other,
    /// <summary>A body the clamp could grab, inside its grab reach: the clamp will take it.</summary>
    BodyNear,
    /// <summary>A body the clamp could grab, farther along the beam: line up and move closer.</summary>
    BodyFar,
}

/// <summary>
/// The guide beam of a mooring clamp: a thin ray out of the clamp's facing face that shows where it is pointing, for lining up on a body.
/// Where it starts, how long it is and what colour it shows for what it touches. Plain C#, tested in EditMode; MooringClamps draws it.
/// </summary>
public static class ClampBeam
{
    /// <summary>How far the beam reaches from the clamp's face, in metres.</summary>
    public const float MaxLength = 8f;

    /// <summary>How far the face is from the clamp's middle, in metres (the clamp is one cell).</summary>
    public const float FaceOffset = 0.5f;

    /// <summary>Where the beam starts, on the ship's grid in metres: the middle of the clamp's facing face.</summary>
    public static Vec3 Origin(ShipPart clamp) => clamp.Center + new Vec3(clamp.Facing) * FaceOffset;

    /// <summary>The direction the beam points, a unit vector on the ship's axes.</summary>
    public static Vec3 Direction(ShipPart clamp) => new Vec3(clamp.Facing);

    /// <summary>How long the drawn beam is: up to the hit, or the full length when it hit nothing (or hit past the end).</summary>
    public static float Length(bool hit, float hitDistance)
    {
        if (!hit || float.IsNaN(hitDistance)) return MaxLength;
        return hitDistance < 0f ? 0f : hitDistance > MaxLength ? MaxLength : hitDistance;
    }

    /// <summary>Whether a hit this far from the face is inside the clamp's grab reach (the same reach CargoGeometry gives the clamp).</summary>
    public static bool InGrabReach(float hitDistance) => hitDistance <= CargoGeometry.ClampReach;

    /// <summary>What colour class the beam shows: Clear for no hit, Other for a hit that isn't a body the clamp could grab, and for a body it could, BodyNear inside grab reach and BodyFar beyond it.</summary>
    public static ClampBeamTint Tint(bool hit, bool grabbableBody, float hitDistance)
    {
        if (!hit) return ClampBeamTint.Clear;
        if (!grabbableBody) return ClampBeamTint.Other;
        return InGrabReach(hitDistance) ? ClampBeamTint.BodyNear : ClampBeamTint.BodyFar;
    }
}
