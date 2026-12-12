using System;

/// <summary>
/// The ship's fuel rules (PARTS.md: Thruster burns Propellant, Photon thruster pushes on electricity). A chemical Thruster burns
/// Propellant in proportion to how hard it fires; a Photon thruster burns none and draws 100 kW x throttle instead. Which thrusters
/// can fire right now (no propellant, no power, shut down by heat) is worked out here so the ThrustAllocator never counts on thrust
/// that isn't there. Plain C#, no Unity types, so the rules are tested in EditMode.
/// </summary>
public static class ShipFuel
{
    /// <summary>
    /// Propellant a chemical Thruster burns per second at full throttle (a full 3,000 N push). 1/18 makes the starter ship's twelve
    /// thrusters last 150 seconds with every one flat out (100 Propellant), which is some 4 to 5 minutes of ordinary flying.
    /// </summary>
    public const float FullBurnPerSecond = 1f / 18f;

    /// <summary>Propellant a thruster burns per second at this throttle (0 to 1): in proportion to the force it gives. 0 for a Photon thruster.</summary>
    public static float BurnPerSecond(ThrusterSpec thruster, float throttle) =>
        thruster.Photon ? 0f : FullBurnPerSecond * (thruster.MaxForce / PartDef.ThrusterForce) * Math.Max(0f, throttle);

    /// <summary>Propellant all the chemical thrusters burn per second at these throttles (ShipStats.Thrusters order).</summary>
    public static float BurnPerSecond(ShipStats stats, float[] throttles)
    {
        float sum = 0f;
        for (int i = 0; i < stats.Thrusters.Count; i++) sum += BurnPerSecond(stats.Thrusters[i], throttles[i]);
        return sum;
    }

    /// <summary>What the Photon thrusters draw at these throttles, in kW: each one's full draw (100 kW a block) x its throttle.</summary>
    public static float PhotonDraw(ShipStats stats, float[] throttles)
    {
        float sum = 0f;
        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (stats.Thrusters[i].Photon) sum += stats.Thrusters[i].PowerKW * Math.Max(0f, throttles[i]);
        return sum;
    }

    /// <summary>
    /// Takes the propellant a step of dt seconds burns at these throttles out of the storage. If the tank can't give all of it the
    /// chemical thrusters' throttles are cut to what it did give (so the push is only what was paid for). Returns the amount burned.
    /// </summary>
    public static float Spend(IMatterStore storage, ShipStats stats, float[] throttles, float dt)
    {
        float wanted = BurnPerSecond(stats, throttles) * dt;
        if (!(wanted > 0f)) return 0f;
        float taken = storage.Take(Matter.Propellant, wanted);
        if (taken >= wanted) return taken;
        float share = taken / wanted;
        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (!stats.Thrusters[i].Photon) throttles[i] *= share;
        return taken;
    }

    /// <summary>How long this much propellant lasts at a burn rate, in seconds. Infinity when nothing is burning.</summary>
    public static float SecondsLeft(float propellant, float burnPerSecond) =>
        burnPerSecond > 1e-6f ? Math.Max(0f, propellant) / burnPerSecond : float.PositiveInfinity;

    /// <summary>
    /// Fills Available (one per thruster in ShipStats.Thrusters order) with which thrusters may fire this step for the ThrustAllocator:
    /// a chemical Thruster needs propellant, a Photon thruster needs power, and neither may be shut down by heat (Shutdown, same order; null: none).
    /// </summary>
    public static void Availability(bool[] available, ShipStats stats, bool hasPropellant, bool photonsPowered, bool[] shutdown)
    {
        for (int i = 0; i < stats.Thrusters.Count; i++)
        {
            bool fuelled = stats.Thrusters[i].Photon ? photonsPowered : hasPropellant;
            available[i] = fuelled && (shutdown == null || !shutdown[i]);
        }
    }
}
