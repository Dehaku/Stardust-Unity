using System;

/// <summary>
/// The Towing tether's forces (TowingTether applies them; pure, tested in EditMode). The pull is equal on the ship and the rock, and it is kept to what the ship can
/// take: a rock of any Mass may drag its tug along or hold it back, but never throws it or spins it faster than its gyroscopes can stop.
/// </summary>
public static class TetherRules
{
    /// <summary>The most the tether may accelerate its own ship, in m/s²: more than its thrusters do (4, or 12 boosting), so it can always tow what it can push.</summary>
    public const float ShipAcceleration = 6f, BoostAcceleration = 14f;
    /// <summary>The most it may accelerate the rock, in m/s² (a chip on a taut cable isn't shot at the ship).</summary>
    public const float RockAcceleration = 20f;
    /// <summary>A rock in tow is brought to its place with this much of the difference in speed made up each second.</summary>
    public const float CarryGain = 4f;
    public const float CarryAcceleration = 8f;
    /// <summary>The fastest a held rock is moved about relative to the ship, in m/s, and the fastest the ship itself may be drawn along by that.</summary>
    public const float CarrySpeed = 12f, ShipDrawnSpeed = 2.5f;
    /// <summary>The share of the ship's gyroscope torque a taut cable may use up by pulling on its nose.</summary>
    public const float TorqueShare = 0.5f;

    /// <summary>The strongest pull, in newtons, for this ship and rock. pull: the tether's own limit.</summary>
    public static float ForceCap(float pull, float shipMass, float rockMass, bool boosting) =>
        Math.Max(0f, Math.Min(pull, Math.Min(shipMass * (boosting ? BoostAcceleration : ShipAcceleration), rockMass * RockAcceleration)));

    /// <summary>
    /// The share of its pull a taut cable gives while the ship and the rock already close on each other at this speed, m/s (reel: what the winch asks for). A turning ship
    /// swings its nose away from the rock over and over; without this each swing would wind the two together until they collide.
    /// </summary>
    public static float Ease(float closing, float reel) => Math.Max(0f, Math.Min(1f, (reel + 3f - closing) / 1.5f));

    /// <summary>
    /// How fast a held rock may be moved relative to the ship. The two move each other in proportion to their Mass, so with a rock much heavier than the ship it is the
    /// ship that would move: turning the ship then leaves the rock where it is instead of slinging the ship round it.
    /// </summary>
    public static float RelativeSpeed(float shipMass, float rockMass) =>
        Math.Min(CarrySpeed, ShipDrawnSpeed * (shipMass + rockMass) / Math.Max(0.01f, rockMass));

    /// <summary>
    /// The force on a rock held in front of the ship (the ship gets the opposite). want and at: where it should be and where it is, from the ship's centre of mass.
    /// spin: the ship's turn, rad/s. speed: the rock's velocity relative to the ship's centre. The turn is taken where the rock should be, not where it is: a rock that
    /// lags outward would otherwise be asked for more speed the further out it gets, and run away.
    /// </summary>
    public static Vec3 Carry(Vec3 want, Vec3 at, Vec3 spin, Vec3 speed, float closeSpeed, float shipMass, float rockMass, float pull, bool boosting)
    {
        float cap = Math.Min(ForceCap(pull, shipMass, rockMass, boosting), CarryAcceleration * rockMass);
        if (!(cap > 0f)) return Vec3.Zero;
        float reduced = shipMass * rockMass / (shipMass + rockMass); // what the two of them together feel like: the gain holds for any pair
        Vec3 to = want - at;
        float left = to.Magnitude;
        Vec3 target = spin.Cross(want);
        if (left > 1e-3f) target += to * (Math.Min(closeSpeed, Math.Min(left * 1.5f, (float)Math.Sqrt(cap / reduced * left))) / left);
        return Clamp((Clamp(target, RelativeSpeed(shipMass, rockMass)) - speed) * (reduced * CarryGain), cap);
    }

    public static Vec3 Clamp(Vec3 v, float most)
    {
        float m = v.Magnitude;
        return m > most && m > 0f ? v * (most / m) : v;
    }
}
