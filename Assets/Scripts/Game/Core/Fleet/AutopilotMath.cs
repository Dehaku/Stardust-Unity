using System;

/// <summary>
/// The autopilot's arithmetic (Stardust.Core, no Unity types): how fast a ship may approach a point and still stop on it with the
/// thrust it really has, the acceleration to ask for, and the turn rates. Directions are in the ship's own axes unless said otherwise.
/// </summary>
public static class AutopilotMath
{
    /// <summary>The fastest a vessel flies, in m/s (far under the hyperdrive's 1 km/s rule for the physics engine).</summary>
    public const float MaxSpeed = 40f;
    /// <summary>The share of the thrust a plan counts on, so there is always room to brake.</summary>
    public const float Safety = 0.8f;
    /// <summary>Linear gain near the target, per second: below a distance of accel/gain squared the speed is gain x distance.</summary>
    public const float Gain = 1f;
    /// <summary>Above this wanted speed (relative to the goal) the vessel turns to face where it goes, in m/s.</summary>
    public const float FaceSpeed = 2f;
    /// <summary>Seconds the velocity controller takes to close a velocity error (before the thrust limit).</summary>
    public const float VelocityTau = 0.5f;

    /// <summary>
    /// The speed from which a ship that can decelerate at Accel stops exactly on a point Distance away (a square-root controller: it
    /// follows the braking curve, then eases in linearly so it doesn't chatter). 0 for no distance or no thrust.
    /// </summary>
    public static float ApproachSpeed(float distance, float accel, float gain = Gain)
    {
        if (!(distance > 0f) || !(accel > 0f)) return 0f;
        float a = accel * Safety;
        float linear = a / (gain * gain);
        if (distance <= linear) return distance * gain;
        return (float)Math.Sqrt(2f * a * (distance - linear * 0.5f));
    }

    /// <summary>
    /// The acceleration the ship can give along a unit direction (ship axes), given what it can give along each axis' plus and minus
    /// side (6 thrusters' worth): the direction is cut short by whichever axis runs out first.
    /// </summary>
    public static float AccelAlong(Vec3 direction, Vec3 positive, Vec3 negative)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            float d = direction[i];
            if (Math.Abs(d) < 1e-4f) continue;
            float limit = (d > 0f ? positive[i] : negative[i]) / Math.Abs(d);
            if (limit < best) best = limit;
        }
        return float.IsInfinity(best) ? 0f : best;
    }

    /// <summary>The wanted acceleration scaled down (keeping its direction) so no axis asks for more than the thrusters give that way.</summary>
    public static Vec3 FitAccel(Vec3 wanted, Vec3 positive, Vec3 negative)
    {
        float scale = 1f;
        for (int i = 0; i < 3; i++)
        {
            float w = wanted[i];
            if (w == 0f) continue;
            float limit = w > 0f ? positive[i] : negative[i];
            float s = limit / Math.Abs(w);
            if (s < scale) scale = s;
        }
        return wanted * Math.Max(0f, scale);
    }

    /// <summary>The acceleration (ship axes) that closes the gap between the current and the wanted velocity in Tau seconds, within the thrust.</summary>
    public static Vec3 VelocityAccel(Vec3 desired, Vec3 current, float tau, Vec3 positive, Vec3 negative) =>
        FitAccel((desired - current) * (1f / Math.Max(0.05f, tau)), positive, negative);

    /// <summary>The velocity cut to at most this speed (keeping its direction).</summary>
    public static Vec3 CapSpeed(Vec3 v, float max)
    {
        float m = v.Magnitude;
        return m > max && m > 1e-6f ? v * (max / m) : v;
    }

    /// <summary>
    /// The turn rates (ship axes, rad/s) that bring a rotation error (a rotation vector in ship axes, radians) to nothing with the angular
    /// acceleration each axis has (rad/s2), no faster than MaxRate: the same braking curve as ApproachSpeed, per axis.
    /// </summary>
    public static Vec3 TurnRates(Vec3 error, Vec3 alpha, float maxRate, float gain = 2f)
    {
        float[] r = new float[3];
        for (int i = 0; i < 3; i++)
        {
            float rate = Math.Min(maxRate, ApproachSpeed(Math.Abs(error[i]), alpha[i], gain));
            r[i] = error[i] < 0f ? -rate : rate;
        }
        return new Vec3(r[0], r[1], r[2]);
    }
}
