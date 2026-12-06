using System;

/// <summary>
/// Works out how hard each thruster fires for a wanted force. Each thruster's throttle is max(0, dot(its direction, wanted force)),
/// scaled by what the thrusters pointing that way can give together, so the force asked for along a direction is shared out evenly
/// among the working thrusters facing it, up to full throttle. A direction nothing faces gives nothing: there is no baseline thrust.
/// </summary>
public static class ThrustAllocator
{
    /// <summary>
    /// Fills Throttles (0 to 1, one per thruster in ShipStats.Thrusters order; at least that long) for a wanted force in the ship's frame, in newtons.
    /// A thruster that can't fire (its exhaust is blocked) gets 0.
    /// </summary>
    public static void Allocate(ShipStats stats, Vec3 wantedForce, float[] throttles)
    {
        var thrusters = stats.Thrusters;
        for (int i = 0; i < thrusters.Count; i++)
        {
            ThrusterSpec t = thrusters[i];
            if (!t.Active || t.DirIndex < 0) { throttles[i] = 0f; continue; }
            float wanted = Math.Max(0f, new Vec3(t.Direction).Dot(wantedForce));
            float capacity = stats.ThrustCapacity[t.DirIndex];
            throttles[i] = capacity > 0f ? Math.Min(1f, wanted / capacity) : 0f;
        }
    }

    /// <summary>The net force of the thrusters at these throttles, in newtons, in the ship's frame.</summary>
    public static Vec3 Force(ShipStats stats, float[] throttles)
    {
        Vec3 sum = Vec3.Zero;
        for (int i = 0; i < stats.Thrusters.Count; i++)
        {
            ThrusterSpec t = stats.Thrusters[i];
            if (t.Active) sum += new Vec3(t.Direction) * (t.MaxForce * throttles[i]);
        }
        return sum;
    }

    /// <summary>The torque about the centre of mass of the thrusters at these throttles, in newton metres, in the ship's frame (off-centre thrust spins the ship).</summary>
    public static Vec3 Torque(ShipStats stats, float[] throttles)
    {
        Vec3 sum = Vec3.Zero;
        for (int i = 0; i < stats.Thrusters.Count; i++)
        {
            ThrusterSpec t = stats.Thrusters[i];
            if (!t.Active) continue;
            sum += (t.Position - stats.Com).Cross(new Vec3(t.Direction) * (t.MaxForce * throttles[i]));
        }
        return sum;
    }
}
