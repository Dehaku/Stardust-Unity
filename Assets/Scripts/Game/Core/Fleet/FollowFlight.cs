using System;

/// <summary>What the autopilot knows of its own ship for one step: how it moves and points (world axes), and what its thrusters and gyroscopes can do right now (its own axes).</summary>
public struct FlightState
{
    public Vec3 Velocity;
    public Axes Axes;
    /// <summary>The acceleration it has toward plus and minus X, Y and Z, m/s2.</summary>
    public Vec3 Positive, Negative;
    /// <summary>How hard it can turn about each axis, rad/s2.</summary>
    public Vec3 Alpha;

    /// <summary>What it can give along a world direction as it is turned now, m/s2.</summary>
    public float Along(Vec3 direction) => AutopilotMath.AccelAlong(Axes.In(direction.Normalized), Positive, Negative);
    /// <summary>The weaker of its two ways to swing its nose round (pitch and yaw).</summary>
    public float Swing => Math.Min(Alpha.X, Alpha.Y);
}

/// <summary>What the autopilot wants for one step (world axes): a velocity, and a facing when it cares.</summary>
public struct FlightWish
{
    public Vec3 Velocity;
    public bool HasFacing;
    public Axes Facing;
    /// <summary>Every thruster at all it has, whatever the others can (AutopilotMath.VelocityAccelEachAxis): the ship is getting out of the way.</summary>
    public bool EachAxis;

    public void Face(in Axes facing) { HasFacing = true; Facing = facing; }
}

/// <summary>
/// Flies a Follow order: keeps between Min and Max metres of a ship, never closing faster than it can stop short of Min with the brakes it has
/// (TravelBrake), and gets out of the way when what it follows stops dead or comes at it. One per ship. FollowRules has the distances.
/// </summary>
public sealed class FollowFlight
{
    readonly TravelBrake brake = new TravelBrake();
    bool closing, backing;
    /// <summary>It is dodging what it follows right now.</summary>
    public bool Dodging { get; private set; }
    Vec3 dodge;

    /// <summary>How fast it slides aside out of the way, m/s.</summary>
    public const float DodgeSpeed = 20f;
    /// <summary>Metres past the two hulls it keeps while dodging.</summary>
    public const float DodgeMargin = 4f;
    /// <summary>How hard the followed ship is taken to be able to brake, m/s2.</summary>
    public const float TargetStop = 14f;

    public void Reset() { brake.Reset(); closing = backing = Dodging = false; }

    /// <summary>
    /// One step. ToTarget is from the follower's centre of mass to the target's; Hulls is the two ships' radii together (nearer than that they may touch).
    /// Min and Max are the band to keep (FollowRules.EffectiveMin is applied by the caller).
    /// </summary>
    public FollowPlan Step(in FlightState s, Vec3 toTarget, Vec3 targetVelocity, float min, float max, float hulls, out FlightWish wish)
    {
        FollowRules.NormalizeBand(ref min, ref max);
        wish = default;
        float d = toTarget.Magnitude;
        Vec3 dir = d > 1e-3f ? toTarget * (1f / d) : s.Axes.Z;
        Vec3 relative = s.Velocity - targetVelocity;
        float speedIn = relative.Dot(dir), mid = (min + max) * 0.5f;

        // Closing in carries on to near the middle of the band, and backing off likewise, so it doesn't hunt at the band's edge.
        float ease = (max - min) * 0.1f;
        if (d > max) closing = true; else if (d < mid + ease) closing = false;
        if (d < min) backing = true; else if (d > mid - ease) backing = false;

        if (GetsOutOfTheWay(s, dir, d, relative, speedIn, hulls, out Vec3 aside))
        {
            wish.Velocity = targetVelocity + aside * DodgeSpeed;
            wish.EachAxis = true;
            brake.Reset();
            return new FollowPlan(FollowMode.BackingOff, wish.Velocity, d);
        }

        if (closing)
        {
            float most = brake.Limit(d - mid, speedIn, s.Negative.Z, s.Positive.Z, s.Swing, s.Axes.Z.Dot(dir));
            // Until its nose is round, it brakes with what faces the target now.
            float now = s.Along(-dir);
            if (!brake.TailFirst && now > AutopilotMath.NoThrust) most = Math.Min(most, Math.Max(AutopilotMath.FaceSpeed, AutopilotMath.StoppingSpeed(d - min, now, AutopilotMath.Response)));
            wish.Velocity = HeldBack(AutopilotMath.CapSpeed(targetVelocity + dir * Math.Min(most, AutopilotMath.MaxSpeed), AutopilotMath.MaxSpeed), s, dir, d, targetVelocity, hulls);
            if (brake.TailFirst) wish.Face(Axes.Look(-dir, s.Axes.Y));
            else if (most > AutopilotMath.FaceSpeed) wish.Face(Axes.Look(dir, s.Axes.Y));
            return new FollowPlan(FollowMode.Closing, wish.Velocity, d);
        }

        brake.Reset();
        if (backing)
        {
            float away = s.Along(-dir);
            bool turnAway = away < 0.5f && s.Positive.Z > away * 2f; // too weak this way round: turn and go
            float stop = turnAway ? s.Negative.Z : s.Along(dir);
            wish.Velocity = AutopilotMath.CapSpeed(targetVelocity - dir * Math.Min(AutopilotMath.StoppingSpeed(mid - d, Math.Max(stop, 0.05f), AutopilotMath.Response), AutopilotMath.MaxSpeed), AutopilotMath.MaxSpeed);
            if (turnAway) wish.Face(Axes.Look(-dir, s.Axes.Y));
            return new FollowPlan(FollowMode.BackingOff, wish.Velocity, d);
        }

        wish.Velocity = HeldBack(AutopilotMath.CapSpeed(targetVelocity, AutopilotMath.MaxSpeed), s, dir, d, targetVelocity, hulls);
        // Flying along with it: nose the way they go, so its engines and its brakes are in line with what the target does next.
        if (targetVelocity.Magnitude > AutopilotMath.FaceSpeed) wish.Face(Axes.Look(targetVelocity, s.Axes.Y));
        return new FollowPlan(FollowMode.Holding, wish.Velocity, d);
    }

    /// <summary>
    /// The velocity with its share toward the target cut to what the ship could still stop from if the target stopped dead (at TargetStop m/s2): a ship
    /// with weak brakes trails further behind a fast one, past Max if it must, and is back in the band once that slows down.
    /// </summary>
    static Vec3 HeldBack(Vec3 velocity, in FlightState s, Vec3 dir, float d, Vec3 targetVelocity, float hulls)
    {
        float toward = velocity.Dot(dir), theirs = Math.Max(0f, targetVelocity.Dot(dir));
        if (toward <= 0f) return velocity;
        float brakes = Math.Max(s.Negative.Z, s.Along(-dir));
        if (brakes < 0.05f) brakes = Math.Max(0.05f, s.Positive.Z * 0.5f); // no reverse thrust: it has to turn round for it
        float room = d - hulls - DodgeMargin + theirs * theirs / (2f * TargetStop);
        float most = room > 0f ? AutopilotMath.StoppingSpeed(room, brakes, AutopilotMath.Response) : 0f;
        return toward > most ? velocity - dir * (toward - most) : velocity;
    }

    /// <summary>Whether braking alone would let the two hulls meet, and if so which way to slide aside (a unit direction).</summary>
    bool GetsOutOfTheWay(in FlightState s, Vec3 dir, float d, Vec3 relative, float speedIn, float hulls, out Vec3 aside)
    {
        aside = Vec3.Zero;
        float keep = hulls + DodgeMargin;
        if (speedIn < (Dodging ? 0.5f : 1.5f)) { Dodging = false; return false; }
        float speed = relative.Magnitude;
        Vec3 way = relative * (1f / speed);
        Vec3 toTarget = dir * d;
        Vec3 pass = toTarget - way * toTarget.Dot(way); // where the target is when they are nearest, seen from this ship
        float miss = pass.Magnitude;
        if (miss > keep) { Dodging = false; return false; }
        float brakes = Math.Max(s.Along(-dir), 0.01f);
        float room = d - keep;
        if (!Dodging && AutopilotMath.StoppingDistance(speedIn, brakes, AutopilotMath.Response * 0.5f) < room) return false;
        if (!Dodging || dodge.Dot(way) > 0.7f)
        {
            // Away from the side it would pass on; dead ahead, whichever way its side thrusters are strongest.
            dodge = Vec3.Zero;
            float best = -1f;
            for (int i = 0; i < 6; i++)
            {
                Vec3 axis = s.Axes.Out(new Vec3(ShipDirs.Vector(i)));
                float push = i % 2 == 0 ? s.Positive[i / 2] : s.Negative[i / 2];
                Vec3 across = axis - way * axis.Dot(way);
                float worth = push * across.Magnitude * (miss > 0.5f ? 1f - 0.8f * axis.Dot(pass * (1f / miss)) : 1f);
                if (worth > best) { best = worth; dodge = across.Normalized; }
            }
        }
        Dodging = true;
        aside = dodge;
        return aside != Vec3.Zero;
    }
}
