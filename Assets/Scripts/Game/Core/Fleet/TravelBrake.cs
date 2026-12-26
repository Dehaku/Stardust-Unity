using System;

/// <summary>
/// How fast a ship may go toward something it must stop short of, from the brakes it will really have. A ship travels nose first, so what stops it is its
/// reverse thrust, not the thrust that sped it up (Tug 1 goes forward at 32 m/s2 and brakes at 7; with the ships it tows, 2). When its main engines
/// would stop it much sooner, the time to turn round counted, it turns its tail to where it goes and brakes with them. One per ship: it remembers that
/// it has turned round.
/// </summary>
public sealed class TravelBrake
{
    /// <summary>Turning round must allow this much more speed than the reverse thrust before it is worth it.</summary>
    public const float WorthTurning = 1.25f;
    /// <summary>It turns round only from a real speed, and is done braking tail first below the second one, m/s. (A ship with no reverse thrust: a tenth of these.)</summary>
    public const float TurnFrom = 4f, TurnedDone = 1.5f;

    /// <summary>The ship is turned round, its main engines toward where it is going (or is turning so).</summary>
    public bool TailFirst { get; private set; }

    /// <summary>The speed given last counts on turning round for it.</summary>
    bool counting;

    public void Reset() => TailFirst = counting = false;

    /// <summary>
    /// The speed at which to fly to a point that stands still. FacesTravel: the ship turns its nose the way it goes (else it keeps the facing it has, and
    /// only the thrust it has along the way both ways counts). MayTurn: it may turn round to brake. Scale: the share of its thrust it may count on.
    /// </summary>
    public float Toward(in FlightState s, Vec3 to, float distance, bool facesTravel, bool mayTurn, float scale = 1f)
    {
        Vec3 dir = to.Normalized;
        float now = Math.Min(s.Along(dir), s.Along(-dir)) * scale;
        if (!facesTravel || dir == Vec3.Zero) { Reset(); return AutopilotMath.ApproachSpeed(distance, now); }
        if (mayTurn)
        {
            float limit = Limit(distance, s.Velocity.Dot(dir), s.Negative.Z * scale, s.Positive.Z * scale, s.Swing, s.Axes.Z.Dot(dir));
            if (TailFirst || counting) return limit;
        }
        else Reset();
        float speed = AutopilotMath.ApproachSpeed(distance, Math.Min(s.Positive.Z, s.Negative.Z) * scale);
        // Below FaceSpeed it doesn't turn, so there the thrust it has as it is now is what counts.
        return now > AutopilotMath.NoThrust ? Math.Min(speed, Math.Max(AutopilotMath.FaceSpeed, AutopilotMath.ApproachSpeed(distance, now))) : speed;
    }

    /// <summary>
    /// The closing speed to fly at now. Distance is what is left to the point it must stop at; Closing its speed toward it; NoseBrake and TailBrake the
    /// acceleration that slows it nose first and tail first (m/s2); Alpha how hard it can turn (rad/s2); NoseAlong the cosine of the angle between its nose
    /// and the way it goes.
    /// </summary>
    public float Limit(float distance, float closing, float noseBrake, float tailBrake, float alpha, float noseAlong)
    {
        const float half = (float)Math.PI;
        float byNose = AutopilotMath.StoppingSpeed(distance, noseBrake, AutopilotMath.Response);
        float weak = noseBrake > 0.05f ? 1f : 0.1f;
        if (!TailFirst)
        {
            counting = false;
            float round = AutopilotMath.TurnSeconds(half, alpha);
            float byTail = float.IsInfinity(round) ? 0f : AutopilotMath.StoppingSpeed(distance, tailBrake, AutopilotMath.Response + round);
            if (byTail < byNose * WorthTurning) return byNose;
            counting = true;
            if (closing < byTail * 0.97f || closing < TurnFrom * weak) return byTail;
            TailFirst = true;
        }
        if (closing < TurnedDone * weak) { Reset(); return byNose; }
        float left = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, -noseAlong)));
        // It coasts till the curve is met, then the main engines hold it on the curve.
        return Math.Min(closing, AutopilotMath.StoppingSpeed(distance, tailBrake, AutopilotMath.Response * 0.5f + AutopilotMath.TurnSeconds(left, alpha)));
    }
}
