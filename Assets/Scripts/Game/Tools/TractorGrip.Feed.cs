using UnityEngine;

/// <summary>
/// Feeding what the beam holds to a grinder of this ship, or of a ship docked to it. It takes the body round the ship to in front of the mouth, brings it
/// in fast until it is near, then at the pace the grinder eats, backing off when it touches or when the hold is full. The gap is measured on the rock
/// itself (rays out of the mouth). With the lathe on, the rock turns slowly all the while, each lap moved over (TractorRules.LatheTilt), and comes in fast
/// only until the ball it sweeps reaches the mouth. That ball is measured by rays from outside, spread over the rock and taken again all the time, so it
/// shrinks as the rock melts.
/// </summary>
public partial class TractorGrip
{
    const int BallRays = 64;
    const float RoomToResume = 0.03f; // the share of the hold that has to be free again

    static Vector3[] ballDirections;
    readonly float[] ballReach = new float[BallRays];
    int ballNext, ballKnown;
    float ball, gap, nextGap;
    Grinder mill;
    Ship millShip;
    bool waiting, linedUp;
    Vector3 tiltAxis; // in the rock's own space
    float tilted;
    string feedStatus = "";

    /// <summary>What the feeding is doing, in a few words.</summary>
    public string FeedStatus => feedStatus;
    /// <summary>The ball the target's rock fits in, metres from its middle, as measured while feeding.</summary>
    public float Ball => ball;
    /// <summary>The room between the grinder's face and the rock, in metres, as last measured.</summary>
    public float Gap => gap;

    /// <summary>Why what it holds can't be fed now, or null.</summary>
    public string FeedRefusal()
    {
        if (!Holding) return "Nothing gripped to feed";
        if (heldBody == null) return "Only asteroids go in the grinder";
        return FindGrinder(out _) == null ? "No working grinder on this ship or one docked to it" : null;
    }

    /// <summary>The nearest working grinder of this ship and the ships docked to it.</summary>
    Grinder FindGrinder(out Ship owner)
    {
        owner = null;
        Grinder best = null;
        float nearest = float.MaxValue;
        Ship root = HeldLayers.RootOf(ship);
        foreach (Ship s in Ship.All)
        {
            if (s == null || HeldLayers.RootOf(s) != root || s.Grinder == null || !s.Grinder.isActiveAndEnabled || s.Grinder.HarvestZone == null) continue;
            float d = (s.Grinder.HarvestZone.position - EmitterPosition).sqrMagnitude;
            if (d < nearest) { nearest = d; best = s.Grinder; owner = s; }
        }
        return best;
    }

    public void StartFeeding()
    {
        string why = FeedRefusal();
        if (why != null) { Say(why); return; }
        StopSteering();
        mill = FindGrinder(out millShip);
        mode = BeamMode.Feed;
        waiting = linedUp = false;
        ballNext = ballKnown = 0;
        ball = radius * 1.5f;
        gap = float.PositiveInfinity;
        nextGap = tilted = 0f;
        tiltAxis = Vector3.zero;
        TurnHere(held.rotation);
        feedStatus = "Lining up";
    }

    /// <summary>Stops feeding; the beam goes on holding the body where it is.</summary>
    public void StopFeeding(string why)
    {
        if (mode != BeamMode.Feed) return;
        mode = BeamMode.Hold;
        moving = turning = true;
        if (why != null) Say(why);
    }

    /// <summary>One physics step of feeding. False when it stopped instead.</summary>
    bool Feed(Vector3 at, Vector3 relative, Vector3 spin, float most, float mostTurn, float dt, out Vector3 push, out Vector3 twist)
    {
        push = twist = Vector3.zero;
        if (mill == null || !mill.isActiveAndEnabled || mill.HarvestZone == null || HeldLayers.RootOf(millShip) != HeldLayers.RootOf(ship)) { StopFeeding("The grinder is gone"); return false; }

        // The mouth, on the frame's physics pose (the transforms are drawn a little behind it).
        Transform zone = mill.HarvestZone, drawn = frame.transform;
        Quaternion facing = frame.rotation * (Quaternion.Inverse(drawn.rotation) * zone.rotation);
        Vector3 forward = facing * Vector3.forward, up = facing * Vector3.up, right = facing * Vector3.right;
        float width = zone.lossyScale.x, depth = zone.lossyScale.z;
        Vector3 face = frame.position + frame.rotation * (Quaternion.Inverse(drawn.rotation) * (zone.position - drawn.position)) - forward * (depth * 0.5f);

        MeasureBall(at);
        Vector3 offset = at - face;
        float ahead = Vector3.Dot(offset, forward);
        Vector3 aside = offset - forward * ahead;
        IMatterStore hold = millShip.Storage;
        if (hold != null)
        {
            if (hold.IsFull || hold.Free < Mathf.Max(1f, hold.Capacity * 0.005f)) waiting = true; // the last few Mass would take minutes: the grinder slows as the room runs out
            else if (waiting && hold.Free > Mathf.Max(20f, hold.Capacity * RoomToResume)) waiting = false;
        }
        // Lined up once it is squarely in front, and until it is well off again.
        linedUp = ahead > 0f && aside.magnitude < width * (linedUp ? 0.5f : 0.15f) && (linedUp || ahead > ball * 0.7f);

        if (waiting || !linedUp)
        {
            feedStatus = waiting ? "Hold full: waiting for room" : "Lining up with the grinder";
            Vector3 centre = frame.worldCenterOfMass, spot = face + forward * (ball + TractorRules.StandOff);
            Vector3 from = at - centre, to = spot - centre;
            const float step = 0.35f;
            Vector3 next = TractorRules.Detour(from.ToVec3(), to.ToVec3(), step).ToVector3();
            if (Vector3.Angle(from, to) * Mathf.Deg2Rad > step) spot = centre + next * Mathf.Max(to.magnitude, GroupRadius(centre) + ball + TractorRules.StandOff);
            push = TractorRules.Toward((spot - at).ToVec3(), relative.ToVec3(), most, TractorRules.CloseSpeed, dt).ToVector3();
        }
        else
        {
            if (Time.time >= nextGap) { nextGap = Time.time + 0.1f; MeasureGap(face, forward, right, up, width); }
            bool turningIt = Lathe;
            float clear = turningIt ? ahead - ball : float.PositiveInfinity;
            float room = float.IsPositiveInfinity(gap) ? Mathf.Max(TractorRules.KeepGap, ahead - ball) : gap; // nothing in front of the mouth: a hollow, or not there yet
            float inward = TractorRules.FeedRate(room, clear, mill.Tier, most, Time.time < touchUntil);
            Vector3 want = -forward * inward - Vector3.ClampMagnitude(aside * 0.5f, 0.2f);
            push = TractorRules.ToVelocity(want.ToVec3(), relative.ToVec3(), most, dt).ToVector3();
            feedStatus = room > TractorRules.FeedGap && inward > TractorRules.MaxFeed ? "Bringing it in" : turningIt ? "Feeding, turning it" : "Feeding";
        }

        if (!Lathe) { if (tiltAxis != Vector3.zero) { tiltAxis = Vector3.zero; TurnHere(held.rotation); } twist = KeepAngle(spin, mostTurn, dt); return true; }

        // The lathe: a steady turn about the mouth's up, and a slow tilt about an axis fixed in the rock. Once round, the next pass tilts about another.
        if (tiltAxis == Vector3.zero) { tiltAxis = Quaternion.Inverse(held.rotation) * right; tilted = 0f; }
        else if (tilted >= Mathf.PI) { tiltAxis = Quaternion.Inverse(held.rotation) * forward; tilted = 0f; }
        Vector3 across = Vector3.ProjectOnPlane(held.rotation * tiltAxis, up).normalized;
        // The grinder judges sliding at the middle of its zone, which can be further out than the rock reaches. The tilt's share of the speed comes off too.
        float tilt = TractorRules.LatheTilt(ball, width), away = Mathf.Max(ball, (offset - forward * (depth * 0.5f)).magnitude);
        float rate = TractorRules.LatheSpin(away) / Mathf.Sqrt(1f + tilt * tilt);
        tilted += Mathf.Max(0f, Vector3.Dot(spin, across)) * dt;
        twist = TractorRules.ToVelocity((rate * (up + across * tilt)).ToVec3(), spin.ToVec3(), mostTurn, dt).ToVector3();
        return true;
    }

    /// <summary>How far this ship, with everything docked to it, reaches from its middle.</summary>
    float GroupRadius(Vector3 centre)
    {
        float r = 1f;
        Ship root = HeldLayers.RootOf(ship);
        foreach (Ship s in Ship.All)
            if (s != null && s.Body != null && HeldLayers.RootOf(s) == root) r = Mathf.Max(r, Vector3.Distance(s.Body.worldCenterOfMass, centre) + s.Radius);
        return r;
    }

    /// <summary>The nearest rock in front of the mouth: rays from just behind the grinder's face, in the middle and towards its edges.</summary>
    void MeasureGap(Vector3 face, Vector3 forward, Vector3 right, Vector3 up, float width)
    {
        const float back = 0.5f;
        float reach = ball * 2f + TractorRules.StandOff + 10f, best = float.PositiveInfinity, w = width * 0.35f;
        for (int i = 0; i < 5; i++)
        {
            Vector3 from = face - forward * back + (i == 1 ? right : i == 2 ? -right : i == 3 ? up : i == 4 ? -up : Vector3.zero) * w;
            if (BodyRaycast.RaycastBody(heldBody, new Ray(from, forward), reach, out float d)) best = Mathf.Min(best, d - back);
        }
        gap = best;
    }

    /// <summary>Measures the ball the rock fits in, a few rays a step: all of them soon after it starts, then one every other step.</summary>
    void MeasureBall(Vector3 at)
    {
        if (ballDirections == null)
        {
            ballDirections = new Vector3[BallRays];
            for (int i = 0; i < BallRays; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / BallRays, a = Mathf.PI * (1f + Mathf.Sqrt(5f)) * i, r = Mathf.Sqrt(1f - y * y);
                ballDirections[i] = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
            }
        }
        bool first = ballKnown < BallRays;
        int rays = first ? 4 : Time.frameCount % 2 == 0 ? 1 : 0;
        float outside = radius * 3f + 5f;
        for (int i = 0; i < rays; i++)
        {
            Vector3 d = held.rotation * ballDirections[ballNext];
            ballReach[ballNext] = BodyRaycast.RaycastBody(heldBody, new Ray(at + d * outside, -d), outside, out float hit) ? outside - hit : 0f;
            ballNext = (ballNext + 1) % BallRays;
            if (first) ballKnown++;
        }
        if (ballKnown < BallRays) return;
        float most = 0.5f;
        for (int i = 0; i < BallRays; i++) most = Mathf.Max(most, ballReach[i]);
        ball = most;
    }
}
