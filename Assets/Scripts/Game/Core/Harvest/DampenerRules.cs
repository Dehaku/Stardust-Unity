using System;

/// <summary>
/// The drill dampener (milestone 16): a faint field in front of a built drill's face that pulls a body's velocity and spin, both through space (not relative to the ship),
/// toward zero with a CAPPED force and torque. a = F / m, so chips and small pieces settle at once and a big body barely notices. The reaction goes to the ship.
/// Pure numbers: positions never come in (CLAUDE.md rules 3 and 4); the caller feeds Rigidbody velocities.
/// </summary>
public static class DampenerRules
{
    /// <summary>Reach of the field ahead of the drill's face, in metres per cell of the drill's width (3 m for a tier 1 drill).</summary>
    public const float ReachPerCell = 3f;
    /// <summary>Half the field's width, in cells of the drill's width: 1.5, so it is three times as wide as the drill, to catch a chip drifting past.</summary>
    public const float HalfWidthPerCell = 1.5f;
    /// <summary>Strongest linear pull of a tier 1 drill's field, in newtons (1 m/s^2 on 100 Mass).</summary>
    public const float ForceN = 100f;
    /// <summary>Strongest turning pull of a tier 1 drill's field, in newton metres.</summary>
    public const float TorqueNm = 60f;
    /// <summary>Time constant of the pull while it is not capped, in seconds: the speed halves every 0.35 s.</summary>
    public const float Tau = 0.5f;
    /// <summary>Under this relative speed (m/s) or spin (rad/s) the field leaves the body alone, so a settled body is not jittered.</summary>
    public const float Deadband = 0.02f;
    /// <summary>Extra draw while the field acts, in kW per drill block (the drill itself draws 1).</summary>
    public const float ExtraKwPerBlock = 0.5f;

    /// <summary>How far the field reaches ahead of the face, for a drill that is widthCells wide.</summary>
    public static float Reach(float widthCells) => ReachPerCell * Math.Max(1f, widthCells);

    /// <summary>What a drill's tier multiplies the caps by: its face area (width squared) times the size bonus. Tier 1 is 1.</summary>
    public static float StrengthScale(float widthCells, int tier) => Math.Max(1f, widthCells) * Math.Max(1f, widthCells) * PartDef.BonusAt(tier);

    /// <summary>The radius of a body of this Mass if it were a ball of rock (10 Mass a cubic metre), in metres. The field measures from a body's near side, not its centre.</summary>
    public static float BodyRadius(float mass) => mass <= 0f ? 0f : (float)Math.Pow(3.0 * mass / (4.0 * Math.PI * DrillRules.MassPerCubicMetre), 1.0 / 3.0);

    /// <summary>1 at the drill's face, fading to 0 at the far end of the reach, so the field has no edge to feel.</summary>
    public static float Falloff(float depth, float reach)
    {
        if (reach <= 0f || depth < 0f) return 0f;
        float t = depth / reach;
        return t >= 1f ? 0f : 1f - t;
    }

    /// <summary>The force on a body of this Mass moving at this velocity through space: toward zero, at most maxForce times the weight, never above what Tau asks for.</summary>
    public static Vec3 Pull(Vec3 relativeVelocity, float mass, float maxForce, float weight)
    {
        float speed = relativeVelocity.Magnitude;
        if (speed < Deadband || mass <= 0f || weight <= 0f) return Vec3.Zero;
        float want = mass * speed / Tau;
        float cap = maxForce * weight;
        float f = Math.Min(want * weight, cap);
        return relativeVelocity * (-f / speed);
    }

    /// <summary>The same for spin: the torque on a body with this inertia (one number, the mean of the principal moments) and relative angular velocity.</summary>
    public static Vec3 Twist(Vec3 relativeSpin, float inertia, float maxTorque, float weight)
    {
        float spin = relativeSpin.Magnitude;
        if (spin < Deadband || inertia <= 0f || weight <= 0f) return Vec3.Zero;
        float want = inertia * spin / Tau;
        float cap = maxTorque * weight;
        float t = Math.Min(want * weight, cap);
        return relativeSpin * (-t / spin);
    }

    /// <summary>Acceleration the field can give a body of this Mass at the face (the table in the plan): cap / m.</summary>
    public static float MaxAcceleration(float mass, float maxForce) => mass <= 0f ? 0f : maxForce / mass;

    /// <summary>Seconds to take relativeSpeed down to the deadband with the capped force, at full weight (a planning number, not used at run time).</summary>
    public static float SettleSeconds(float relativeSpeed, float mass, float maxForce)
    {
        if (relativeSpeed <= Deadband) return 0f;
        float knee = maxForce * Tau / mass;              // under this speed the pull is not capped: exponential
        float t = 0f, v = relativeSpeed;
        if (v > knee) { t += (v - knee) * mass / maxForce; v = knee; }
        return t + Tau * (float)Math.Log(v / Deadband);
    }
}
