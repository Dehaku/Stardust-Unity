using System;
using System.Globalization;

/// <summary>
/// The Tractor beam's arithmetic (TractorGrip runs it; pure, tested in EditMode). It pushes the target only, never the ship it is on. The force is
/// capped, not the Mass: a heavy body just answers slowly. Feeding a grinder has its own speeds here, and the lathe's: a rock that turns against the
/// grinder has to pass it slower than GrinderRules.StillSpeed, or it counts as sliding and is ground at a fifth of the rate.
/// </summary>
public static class TractorRules
{
    /// <summary>The push of a tier 1 beam, in newtons (a part's OutputScale multiplies it).</summary>
    public const float BaseForce = 20000f;
    /// <summary>How far off a surface it can grip, in metres, at tier 1, and what each tier above adds.</summary>
    public const float BaseRange = 100f, RangePerTier = 25f;
    /// <summary>It lets go of what gets this many times its range away.</summary>
    public const float LoseFactor = 1.5f;
    /// <summary>The hardest it pushes anything light, in m/s², so a pebble isn't fired off.</summary>
    public const float MaxAcceleration = 20f;
    /// <summary>The fastest it brings a target back to its place, relative to the ship, in m/s.</summary>
    public const float MaxSpeed = 25f;
    /// <summary>The speed the keys move the target at, m/s, and turn it at, radians a second (boost: BoostFactor times).</summary>
    public const float KeySpeed = 8f, KeyTurn = 0.5f, BoostFactor = 3f;
    /// <summary>R stops bringing a target nearer with this much room left between it and the beam, in metres.</summary>
    public const float NearGap = 2f;
    /// <summary>Seconds without power before it lets go.</summary>
    public const float UnpoweredSeconds = 3f;
    /// <summary>The share of its push a plan counts on, so there is room to brake.</summary>
    const float Plan = 0.8f;
    /// <summary>The furthest a target may drift on while it is braked after a key is let go, in metres and radians.</summary>
    const float MaxStop = 60f, MaxStopAngle = 1.5f;

    public static float Force(float outputScale) => BaseForce * Math.Max(0f, outputScale);
    public static float Range(int tier) => BaseRange + RangePerTier * (Math.Max(1, tier) - 1);

    /// <summary>What a force does to a Mass, in m/s².</summary>
    public static float Acceleration(float force, float mass) => mass > 0f ? Math.Min(MaxAcceleration, force / mass) : 0f;

    /// <summary>The angular acceleration it can give, rad/s²: the force at half the target's radius, against its inertia.</summary>
    public static float AngularAcceleration(float force, float radius, float inertia) =>
        inertia > 0f ? Math.Min(4f, force * 0.5f * Math.Max(0.5f, radius) / inertia) : 0f;

    /// <summary>
    /// The acceleration that takes a target to a spot and stops it there. Error: from the target to the spot; relative: its velocity less the spot's.
    /// Also right for turning, with the error as an axis times an angle.
    /// </summary>
    public static Vec3 Toward(Vec3 error, Vec3 relative, float most, float maxSpeed, float dt)
    {
        float distance = error.Magnitude;
        Vec3 want = distance > 1e-6f ? error * (Math.Min(maxSpeed, AutopilotMath.ApproachSpeed(distance, most)) / distance) : Vec3.Zero;
        return ToVelocity(want, relative, most, dt);
    }

    /// <summary>The acceleration that gives a target a velocity (both relative to the ship's frame), no more than Most.</summary>
    public static Vec3 ToVelocity(Vec3 want, Vec3 relative, float most, float dt) => Clamp((want - relative) * (1f / Math.Max(1e-4f, dt)), most);

    public static Vec3 Clamp(Vec3 v, float most)
    {
        float m = v.Magnitude;
        return m > most && m > 0f ? v * (Math.Max(0f, most) / m) : v;
    }

    /// <summary>How far a target moving at this velocity goes before the beam has stopped it: where its place is when a key is let go.</summary>
    public static Vec3 StopOffset(Vec3 relative, float most) => Stop(relative, most, MaxStop);
    public static Vec3 StopTurn(Vec3 relative, float most) => Stop(relative, most, MaxStopAngle);

    static Vec3 Stop(Vec3 v, float most, float cap)
    {
        float speed = v.Magnitude;
        if (!(speed > 1e-6f) || !(most > 0f)) return Vec3.Zero;
        return v * (Math.Min(cap, speed * speed / (2f * most * Plan) + speed * 0.5f) / speed);
    }

    // ------------------------------------------------------------------ the readout

    /// <summary>A speed that never rounds a real movement away: "12 m/s", "1.4 m/s", "4.2 cm/s", "0.31 mm/s"; "not moving" below a thousandth of a millimetre.</summary>
    public static string SpeedText(float metresPerSecond)
    {
        float v = Math.Abs(metresPerSecond);
        if (!(v >= 1e-6f)) return "not moving";
        if (v >= 9.95f) return Digits(v, "0") + " m/s";
        if (v >= 0.995f) return Digits(v, "0.0") + " m/s";
        if (v >= 0.00995f) return Digits(v * 100f, v >= 0.0995f ? "0" : "0.0") + " cm/s";
        return Digits(v * 1000f, v >= 0.000995f ? "0.0" : "0.00#") + " mm/s";
    }

    /// <summary>What the beam adds each second, in the same units: "+4.2 cm/s each second".</summary>
    public static string GainText(float acceleration) => acceleration < 1e-6f ? "holding" : "+" + SpeedText(acceleration) + " each second";

    static string Digits(float v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ feeding a grinder

    /// <summary>Metres between the grinder's face and the rock: farther than Feed it is brought in fast, nearer than Close it is backed off, and between Close and Keep it stays.</summary>
    public const float FeedGap = 3f, KeepGap = 0.8f, CloseGap = 0.35f;
    /// <summary>How fast rock is fed per grinder tier, and at most, in m/s. With the lathe's turning speed it stays under GrinderRules.StillSpeed.</summary>
    public const float FeedPerTier = 0.1f, MaxFeed = 0.22f;
    /// <summary>The fastest it is brought to the grinder, and backed away from it, in m/s.</summary>
    public const float CloseSpeed = 6f, BackSpeed = 0.25f;
    /// <summary>The room it leaves in front of the mouth while it lines a body up, or waits for room in the hold, in metres.</summary>
    public const float StandOff = 4f;
    /// <summary>A second R this soon after the first starts feeding, in seconds.</summary>
    public const float DoubleTap = 0.35f;

    public static float FeedSpeed(int grinderTier) => Math.Min(MaxFeed, FeedPerTier * Math.Max(1, grinderTier));

    /// <summary>
    /// How fast to bring a lined-up body in (below 0: back it off), in m/s, by the gap in front of the grinder's face. Clear: the room outside the ball
    /// the turning rock sweeps; until that is used up it may close fast, past it only at the feeding speed, so no high spot is swung into the ship.
    /// </summary>
    public static float FeedRate(float gap, float clear, int grinderTier, float most, bool touching)
    {
        if (touching || gap < CloseGap) return -BackSpeed;
        if (gap < KeepGap) return 0f;
        float feed = FeedSpeed(grinderTier), free = Math.Min(gap - FeedGap, clear);
        return free > 0f ? Math.Max(feed, Math.Min(CloseSpeed, AutopilotMath.ApproachSpeed(free, most))) : feed;
    }

    /// <summary>
    /// The way round the ship to the mouth: the direction (from the ship) to head for next. Straight to the goal when it is within Step of where the
    /// target is, else a step along the arc, so nothing is ever pulled through the ship.
    /// </summary>
    public static Vec3 Detour(Vec3 from, Vec3 to, float step)
    {
        Vec3 a = from.Normalized, b = to.Normalized;
        float dot = Math.Max(-1f, Math.Min(1f, a.Dot(b)));
        if (Math.Acos(dot) <= step) return b;
        Vec3 side = b - a * dot;
        if (side.SqrMagnitude < 1e-6f) { side = Math.Abs(a.Y) < 0.9f ? new Vec3(0f, 1f, 0f) : new Vec3(1f, 0f, 0f); side = side - a * side.Dot(a); }
        return a * (float)Math.Cos(step) + side.Normalized * (float)Math.Sin(step);
    }

    // ------------------------------------------------------------------ the lathe

    /// <summary>How fast the rock's surface passes the grinder, in m/s.</summary>
    public const float LatheSurfaceSpeed = 0.4f;
    /// <summary>The fastest a small rock is turned, in rad/s.</summary>
    public const float LatheMaxSpin = 0.25f;
    /// <summary>How much of the grinder's width each lap moves over.</summary>
    const float LapShare = 0.8f;

    /// <summary>The spin for a rock whose surface is this far from its middle at the grinder, rad/s: big rocks turn slower.</summary>
    public static float LatheSpin(float radius) => Math.Min(LatheMaxSpin, LatheSurfaceSpeed / Math.Max(0.5f, radius));

    /// <summary>
    /// The slow tilt that goes with the spin, as a share of it: each lap is moved over by most of the grinder's width. Turning about two steady axes
    /// isn't enough: the grinder then follows the same few tracks for ever and leaves most of the rock (simulated: 12 to 55% of it reached).
    /// </summary>
    public static float LatheTilt(float radius, float grinderWidth) =>
        Math.Min(0.35f, LapShare * Math.Max(0.5f, grinderWidth) / Math.Max(0.5f, radius) / (2f * (float)Math.PI));
}

/// <summary>What a press of the tractor key turned out to be.</summary>
public enum BeamPress { None, Tap, Hold }

/// <summary>Tells a tap of one key from a hold: a tap is told when the key comes up, a hold once, as soon as it is one.</summary>
public struct TapHold
{
    /// <summary>A key down for this long is a hold, in seconds.</summary>
    public const float HoldSeconds = 0.35f;
    float held;
    bool down, spent;

    public BeamPress Step(bool isDown, float dt)
    {
        if (isDown)
        {
            if (!down) { down = true; held = 0f; } else held += dt;
            if (spent || held < HoldSeconds) return BeamPress.None;
            spent = true;
            return BeamPress.Hold;
        }
        bool tap = down && !spent;
        down = spent = false;
        return tap ? BeamPress.Tap : BeamPress.None;
    }

    /// <summary>The press going on is used up: nothing more comes of it.</summary>
    public void Spend() { down = true; spent = true; }
    public void Clear() { down = spent = false; held = 0f; }
}

/// <summary>Spots a key pressed twice quickly.</summary>
public struct DoublePress
{
    float since;
    bool was, waiting;

    public bool Step(bool isDown, float dt)
    {
        since += dt;
        bool edge = isDown && !was;
        was = isDown;
        if (!edge) return false;
        bool twice = waiting && since <= TractorRules.DoubleTap;
        waiting = !twice;
        since = 0f;
        return twice;
    }
}
