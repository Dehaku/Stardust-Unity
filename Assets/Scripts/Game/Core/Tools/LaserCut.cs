using System;
using System.Collections.Generic;

/// <summary>
/// One laser cut on one body: a flat plane through the body, and how much of its cross-section the beam has burned through so far. It is kept
/// on the body itself, in the body's own space (CLAUDE.md, Floating origin: a body-local position survives a shift and a spin for free), and
/// is saved with the body, so pulling away, running out of power or overheating loses nothing. Plain data that JsonUtility can write.
/// </summary>
[Serializable]
public sealed class LaserCut
{
    /// <summary>The point on the plane the cut began at (where the beam first hit), in the body's space. The scar grows outward from it.</summary>
    public float px, py, pz;
    /// <summary>The plane's unit normal, in the body's space.</summary>
    public float nx, ny, nz;
    /// <summary>Area of the cross-section burned through so far, in square metres.</summary>
    public float done;
    /// <summary>The body's cross-section on the plane when it was last measured, in square metres (0: not measured yet).</summary>
    public float needed;

    public LaserCut() { }

    public LaserCut(Vec3 point, Vec3 normal)
    {
        px = point.X; py = point.Y; pz = point.Z;
        Vec3 n = normal.Normalized;
        nx = n.X; ny = n.Y; nz = n.Z;
    }

    public Vec3 Point => new Vec3(px, py, pz);
    public Vec3 Normal => new Vec3(nx, ny, nz);

    /// <summary>How much of the cut is done, 0 to 1 (0 until the cross-section has been measured).</summary>
    public float Fraction => needed > 0f ? Math.Min(1f, Math.Max(0f, done / needed)) : 0f;

    /// <summary>The beam has burned through the whole cross-section: the body is ready to split.</summary>
    public bool IsThrough => needed > 0f && done >= needed - LaserCutting.DoneSlack;

    public LaserCut Clone() => (LaserCut)MemberwiseClone();
}

/// <summary>
/// The laser cutter's rules, apart from Unity: how fast it cuts, what plane a beam makes, and how an old cut is found again. Tested in EditMode.
/// </summary>
public static class LaserCutting
{
    /// <summary>Area a tier 1 laser (one block) burns through in a second, in square metres (BODIES.md).</summary>
    public const float AreaPerBlockSecond = 5f;
    /// <summary>The cut counts as through when it is this close to the whole cross-section, in square metres (float rounding).</summary>
    public const float DoneSlack = 0.001f;
    /// <summary>A cut with less cross-section than this has nothing to cut: the plane only grazes the body, or misses it.</summary>
    public const float MinArea = 0.5f;
    /// <summary>Cuts a body remembers at once; starting one more drops the one with the least progress.</summary>
    public const int MaxCutsPerBody = 8;

    /// <summary>
    /// A new aim snaps to an old cut when its plane is within this angle of the old plane (degrees). Generous on purpose: a clearly bigger
    /// angle than a careful player would hold, because the ship drifts and rolls while it cuts.
    /// </summary>
    public const float MatchAngleDegrees = 25f;
    /// <summary>
    /// A new aim snaps to an old cut when the hit point is within this distance of the old plane: this share of the body's radius, at least
    /// MatchOffsetMin and at most MatchOffsetMax metres.
    /// </summary>
    public const float MatchOffsetFraction = 0.25f, MatchOffsetMin = 2f, MatchOffsetMax = 8f;
    /// <summary>A cut the beam is already on keeps it until the aim is this many times further off than a new snap would allow.</summary>
    public const float StickFactor = 1.35f;

    /// <summary>Square metres a laser of this many blocks burns through per second (a tier 2 part is 27 blocks, a tier 3 part 125).</summary>
    public static float AreaRate(int blocks, float areaPerBlockSecond = AreaPerBlockSecond) => Math.Max(0, blocks) * areaPerBlockSecond;

    /// <summary>Seconds to finish a cut at a rate (infinity when the rate is zero, 0 when it is done).</summary>
    public static float SecondsLeft(float done, float needed, float rate)
    {
        float left = needed - done;
        if (left <= DoneSlack) return 0f;
        return rate > 1e-6f ? left / rate : float.PositiveInfinity;
    }

    /// <summary>The cut plane's normal for a beam that leaves along Beam and a part whose local X axis is PartX: the plane holds both.</summary>
    public static Vec3 PlaneNormal(Vec3 beam, Vec3 partX) => beam.Cross(partX).Normalized;

    /// <summary>How far the offset snap reaches for a body of this radius, in metres.</summary>
    public static float MatchOffset(float bodyRadius,
        float fraction = MatchOffsetFraction, float min = MatchOffsetMin, float max = MatchOffsetMax)
        => Math.Min(max, Math.Max(min, bodyRadius * fraction));

    /// <summary>The angle between two planes, in degrees, 0 to 90 (which way each normal points makes no difference).</summary>
    public static float AngleDegrees(Vec3 a, Vec3 b)
    {
        float dot = Math.Abs(a.Normalized.Dot(b.Normalized));
        return (float)(Math.Acos(Math.Min(1f, dot)) * 180.0 / Math.PI);
    }

    /// <summary>How far a point is from a cut's plane, in metres.</summary>
    public static float Offset(LaserCut cut, Vec3 point) => Math.Abs((point - cut.Point).Dot(cut.Normal.Normalized));

    /// <summary>
    /// The old cut a new aim (a hit Point and the plane's Normal) should snap to, or -1 for none. Both the angle and the offset must be
    /// inside their tolerance; of the cuts that are, the closest wins. A cut the beam is already on (Current) is kept while the aim stays
    /// within StickFactor times the tolerance, so a wobble never flips between two close cuts.
    /// </summary>
    public static int Match(IReadOnlyList<LaserCut> cuts, Vec3 point, Vec3 normal, float angleDegrees, float offset, int current = -1)
    {
        if (cuts == null) return -1;
        if (current >= 0 && current < cuts.Count && Far(cuts[current], point, normal, angleDegrees, offset, out _) <= StickFactor) return current;
        int best = -1;
        float bestRank = float.MaxValue;
        for (int i = 0; i < cuts.Count; i++)
        {
            if (Far(cuts[i], point, normal, angleDegrees, offset, out float rank) > 1f || rank >= bestRank) continue;
            best = i;
            bestRank = rank;
        }
        return best;
    }

    /// <summary>
    /// How far an aim is from a cut: 0 is exact, 1 is the edge of the tolerance, over 1 is too far (the worse of the angle and the offset).
    /// Rank is that plus a little of both, so two cuts equally far on their worse side are told apart by the other.
    /// </summary>
    static float Far(LaserCut cut, Vec3 point, Vec3 normal, float angleDegrees, float offset, out float rank)
    {
        float a = AngleDegrees(cut.Normal, normal) / Math.Max(1e-3f, angleDegrees);
        float o = Offset(cut, point) / Math.Max(1e-3f, offset);
        float far = Math.Max(a, o);
        rank = far + 0.01f * (a + o);
        return far;
    }

    /// <summary>The index of the cut with the least progress (the one to drop to make room), or -1 with none.</summary>
    public static int LeastDone(IReadOnlyList<LaserCut> cuts)
    {
        int least = -1;
        for (int i = 0; i < cuts.Count; i++)
            if (least < 0 || cuts[i].done < cuts[least].done) least = i;
        return least;
    }

    /// <summary>A time as plain text: "12 s", "3 min 05 s", "1 h 20 min".</summary>
    public static string FormatSeconds(float seconds)
    {
        if (float.IsInfinity(seconds) || float.IsNaN(seconds)) return "a very long time";
        int s = (int)Math.Ceiling(Math.Max(0f, seconds));
        if (s < 60) return s + " s";
        if (s < 3600) return (s / 60) + " min " + (s % 60).ToString("00") + " s";
        return (s / 3600) + " h " + (s % 3600 / 60).ToString("00") + " min";
    }
}
