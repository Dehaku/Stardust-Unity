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
    /// <summary>The fastest an autopilot turns its ship, in rad/s.</summary>
    public const float MaxTurnRate = 60f * (float)Math.PI / 180f;
    /// <summary>Seconds a ship is taken to need before its brakes bite (the controller's lag and the thrusters' share-out).</summary>
    public const float Response = 0.8f;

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
    /// The speed from which a ship that brakes at Accel stops within Distance when its brakes bite only Delay seconds from now (it is still turning
    /// round, or the controller lags). Never more than Gain x the distance, so it eases in.
    /// </summary>
    public static float StoppingSpeed(float distance, float accel, float delay)
    {
        if (!(distance > 0f) || !(accel > 0f)) return 0f;
        float a = accel * Safety, wait = Math.Max(0f, delay);
        float v = a * ((float)Math.Sqrt(wait * wait + 2f * distance / a) - wait);
        return Math.Min(v, distance * Gain);
    }

    /// <summary>How far a ship goes before it has stopped, from this speed, with these brakes and this delay.</summary>
    public static float StoppingDistance(float speed, float accel, float delay) =>
        speed <= 0f ? 0f : accel > 0f ? speed * Math.Max(0f, delay) + speed * speed / (2f * accel * Safety) : float.PositiveInfinity;

    /// <summary>Seconds to turn through an angle (radians) and settle, with this angular acceleration (rad/s2). Infinity when it can't turn.</summary>
    public static float TurnSeconds(float angle, float alpha, float maxRate = MaxTurnRate)
    {
        if (angle <= 0f) return 0f;
        if (!(alpha > 1e-3f)) return float.PositiveInfinity;
        float a = alpha * Safety, top = maxRate * maxRate / a; // the angle spent speeding up to the top rate and slowing from it
        float seconds = angle <= top ? 2f * (float)Math.Sqrt(angle / a) : angle / maxRate + maxRate / a;
        return seconds + 0.5f * Math.Min(1f, angle); // the controller eases into the new facing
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

    /// <summary>An axis whose thrusters give less than this, m/s2, has none to speak of.</summary>
    public const float NoThrust = 0.005f;

    /// <summary>
    /// The wanted acceleration scaled down (keeping its direction) so no axis asks for more than the thrusters give that way. An axis with no thrust that
    /// way is left out: counting it would leave a ship with no side thrust (its propellant gone) unable to brake or go forward at all.
    /// </summary>
    public static Vec3 FitAccel(Vec3 wanted, Vec3 positive, Vec3 negative)
    {
        float scale = 1f;
        for (int i = 0; i < 3; i++)
        {
            float w = wanted[i];
            if (w == 0f) continue;
            float limit = w > 0f ? positive[i] : negative[i];
            if (limit < NoThrust) continue;
            float s = limit / Math.Abs(w);
            if (s < scale) scale = s;
        }
        Vec3 a = wanted * Math.Max(0f, scale);
        return new Vec3(Give(a.X, positive.X, negative.X), Give(a.Y, positive.Y, negative.Y), Give(a.Z, positive.Z, negative.Z));
    }

    static float Give(float wanted, float positive, float negative) => wanted > 0f ? (positive < NoThrust ? 0f : wanted) : negative < NoThrust ? 0f : wanted;

    /// <summary>As VelocityAccel, but every axis gives all it has, whatever the others can: for getting out of the way, where a weak axis must not hold a strong one back.</summary>
    public static Vec3 VelocityAccelEachAxis(Vec3 desired, Vec3 current, float tau, Vec3 positive, Vec3 negative)
    {
        Vec3 a = (desired - current) * (1f / Math.Max(0.05f, tau));
        return new Vec3(Math.Max(-negative.X, Math.Min(positive.X, a.X)), Math.Max(-negative.Y, Math.Min(positive.Y, a.Y)), Math.Max(-negative.Z, Math.Min(positive.Z, a.Z)));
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
