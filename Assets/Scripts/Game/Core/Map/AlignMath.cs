using System;

/// <summary>Align: the turn that brings a ship's nose (+Z, in ship axes) onto a direction. Roll is left alone.</summary>
public static class AlignMath
{
    /// <summary>Within this many degrees the ship counts as aligned (and keeps holding).</summary>
    public const float DoneDegrees = 0.5f;
    /// <summary>The turn is capped at this many radians a second.</summary>
    public const float MaxRate = 0.6f;

    /// <summary>
    /// The rotation vector (ship axes, radians; direction = axis, length = angle) that takes +Z onto dirLocal, which is the target direction
    /// in ship axes (any length). It turns about Cross(+Z, dir), so it has no Z part: no roll. Straight behind (-Z) has no single axis, so
    /// it turns half a circle about +Y. Zero for a zero direction or one already on +Z.
    /// </summary>
    public static Vec3 FaceError(Vec3 dirLocal)
    {
        Vec3 d = dirLocal.Normalized;
        if (d.SqrMagnitude < 0.5f) return Vec3.Zero;
        var axis = new Vec3(-d.Y, d.X, 0f);
        float sin = axis.Magnitude;
        if (sin < 1e-6f)
            return d.Z > 0f ? Vec3.Zero : new Vec3(0f, (float)Math.PI, 0f);
        float angle = (float)Math.Atan2(sin, d.Z);
        return axis * (angle / sin);
    }

    /// <summary>The angle in degrees between +Z and a direction (0 for a zero direction).</summary>
    public static float AngleDegrees(Vec3 dirLocal)
    {
        Vec3 d = dirLocal.Normalized;
        if (d.SqrMagnitude < 0.5f) return 0f;
        float c = Math.Max(-1f, Math.Min(1f, d.Z));
        return (float)(Math.Acos(c) * 180.0 / Math.PI);
    }
}
