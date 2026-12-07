using System;

/// <summary>
/// Works out how hard each thruster fires for a wanted force. The force wanted along each of the six directions is met first by the
/// Photon thrusters facing it (they cost electricity, not propellant), shared evenly up to full throttle; whatever is left over goes
/// to the chemical Thrusters facing it, again shared evenly. Only thrusters that can fire count: one with its exhaust blocked, or that
/// the caller marks unavailable (no propellant, no power, shut down by heat) gets 0 and adds nothing to what the others can give,
/// so the force asked for is never counted on a thruster that isn't there. A direction nothing available faces gives nothing: there
/// is no baseline thrust.
/// </summary>
public static class ThrustAllocator
{
    /// <summary>
    /// Fills Throttles (0 to 1, one per thruster in ShipStats.Thrusters order; at least that long) for a wanted force in the ship's frame, in newtons.
    /// Available says which thrusters may fire (same order; null: all of them); a thruster that is blocked (Exposure 0) or unavailable gets 0.
    /// </summary>
    public static void Allocate(ShipStats stats, Vec3 wantedForce, float[] throttles, bool[] available = null)
    {
        var thrusters = stats.Thrusters;
        Span<float> photonCapacity = stackalloc float[ShipDirs.Count];
        Span<float> chemicalCapacity = stackalloc float[ShipDirs.Count];
        for (int i = 0; i < thrusters.Count; i++)
        {
            ThrusterSpec t = thrusters[i];
            if (!CanFire(t, available, i)) continue;
            if (t.Photon) photonCapacity[t.DirIndex] += t.MaxForce;
            else chemicalCapacity[t.DirIndex] += t.MaxForce;
        }

        for (int i = 0; i < thrusters.Count; i++)
        {
            ThrusterSpec t = thrusters[i];
            if (!CanFire(t, available, i)) { throttles[i] = 0f; continue; }
            float wanted = Math.Max(0f, new Vec3(t.Direction).Dot(wantedForce));
            float byPhotons = Math.Min(wanted, photonCapacity[t.DirIndex]);
            if (t.Photon)
            {
                throttles[i] = byPhotons / photonCapacity[t.DirIndex]; // this thruster contributes, so the capacity is above 0
                continue;
            }
            float capacity = chemicalCapacity[t.DirIndex];
            throttles[i] = capacity > 0f ? Math.Min(1f, (wanted - byPhotons) / capacity) : 0f;
        }
    }

    /// <summary>Whether a thruster takes part: it has a clear nozzle, a direction on the grid, and the caller hasn't ruled it out.</summary>
    static bool CanFire(ThrusterSpec t, bool[] available, int index) =>
        t.Active && t.DirIndex >= 0 && (available == null || available[index]);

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
