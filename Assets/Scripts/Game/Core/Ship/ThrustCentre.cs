using System.Collections.Generic;

/// <summary>
/// Where a set of thrusters pushes the ship from: the centre of thrust (the force-weighted middle of the nozzles), the way the resultant
/// pushes, and how far the line of that push passes from the centre of mass (an off-centre push turns the ship). Pure maths, for the build
/// mode's markers.
/// </summary>
public readonly struct ThrustCentre
{
    /// <summary>The force-weighted middle of the thrusters, in the ship's frame (metres).</summary>
    public readonly Vec3 Centre;
    /// <summary>The way the combined force pushes the ship (a unit vector).</summary>
    public readonly Vec3 Direction;
    /// <summary>The size of the combined force (newtons, or whatever the caller used).</summary>
    public readonly float Force;
    /// <summary>A point on the line of the combined force (closest to the origin).</summary>
    public readonly Vec3 LinePoint;

    ThrustCentre(Vec3 centre, Vec3 direction, float force, Vec3 linePoint) { Centre = centre; Direction = direction; Force = force; LinePoint = linePoint; }

    /// <summary>
    /// The centre of thrust of forces[i] applied at positions[i]. False when there is no force (nothing pushes, or the pushes cancel).
    /// </summary>
    public static bool TryCompute(IReadOnlyList<Vec3> positions, IReadOnlyList<Vec3> forces, out ThrustCentre result)
    {
        result = default;
        int n = positions.Count < forces.Count ? positions.Count : forces.Count;
        Vec3 total = Vec3.Zero, torque = Vec3.Zero, weighted = Vec3.Zero;
        float weight = 0f;
        for (int i = 0; i < n; i++)
        {
            float m = forces[i].Magnitude;
            if (m <= 1e-9f) continue;
            total = total + forces[i];
            torque = torque + positions[i].Cross(forces[i]);
            weighted = weighted + positions[i] * m;
            weight += m;
        }
        float sq = total.SqrMagnitude;
        if (weight <= 1e-9f || sq <= weight * weight * 1e-8f) return false;
        Vec3 line = total.Cross(torque) * (1f / sq); // the point of the line of action nearest the origin
        result = new ThrustCentre(weighted * (1f / weight), total.Normalized, total.Magnitude, line);
        return true;
    }

    /// <summary>How far a point is from the line through a point along a direction (a unit vector).</summary>
    public static float DistanceToLine(Vec3 point, Vec3 linePoint, Vec3 direction)
    {
        Vec3 d = point - linePoint;
        return (d - direction * d.Dot(direction)).Magnitude;
    }

    /// <summary>How far the centre of mass is from the line of the push: 0 when the thrust goes straight through it (no turning).</summary>
    public float OffsetFrom(Vec3 centreOfMass) => DistanceToLine(centreOfMass, LinePoint, Direction);
}
