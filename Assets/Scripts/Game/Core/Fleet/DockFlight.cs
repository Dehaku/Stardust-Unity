using System;
using System.Collections.Generic;

/// <summary>What a docking ship is doing.</summary>
public enum DockStage
{
    /// <summary>Flying round to the gate, the point straight out from the target's arm.</summary>
    GoingRound,
    /// <summary>At the gate: stopping, turned as it will be docked.</summary>
    LiningUp,
    /// <summary>Sliding straight in, till the arms lock.</summary>
    GoingIn,
}

/// <summary>
/// Flies a Dock order once DockPlanner has picked the arms: round the target's box (and the ships near it) to the gate, stop there turned as it will be
/// docked, then straight in at a speed it can stop from. Everything but the ship's own state is in the target ship's frame, so a target that drifts or
/// turns slowly takes the way with it. One per docking ship. Plain C#: the tests fly the starting ships with it.
/// </summary>
public sealed class DockFlight
{
    /// <summary>Top speeds, m/s: far away (nose first), near the target (turned to dock), the straight way in, and with the arms in reach.</summary>
    public const float FarSpeed = 20f, NearSpeed = 5f, InSpeed = 1.5f, ReachSpeed = 0.4f;
    /// <summary>With more than this many metres to go it flies nose first; nearer it is already turned to dock.</summary>
    public const float FarAway = 60f;
    /// <summary>The gate is reached within the first (metres), and it starts in once within these (metres, degrees, m/s).</summary>
    public const float AtGate = 0.8f, LinedUp = 0.3f, LinedUpDegrees = 3f, LinedUpSpeed = 0.25f;
    /// <summary>On the way in: further off the line than this it waits to get back on it, and past the second ones it goes back out and starts again.</summary>
    public const float OffLine = 0.4f, Lost = 1.5f, LostDegrees = 25f;
    /// <summary>A target turning faster than this (rad/s) is waited for.</summary>
    public const float TurningTarget = 0.15f;

    readonly RouteRound route = new RouteRound();
    readonly List<HullBox> boxes = new List<HullBox>();
    List<HullBox> hull;
    HullBox keepOut;
    Vec3 exit;
    bool exiting, travelling;

    public DockChoice Choice { get; private set; }
    public DockStage Stage { get; private set; }
    /// <summary>It has a pair of arms to go for.</summary>
    public bool Ready { get; private set; }
    /// <summary>Metres still to fly.</summary>
    public float Left { get; private set; }
    /// <summary>The leg flown now is out in the open, with this many metres to its end: only there does the pilot look out for rocks.</summary>
    public float OpenLeg { get; private set; }

    public void Reset() { Ready = false; Stage = DockStage.GoingRound; exiting = travelling = false; }

    /// <summary>Goes for this pair. Hull is the target group's boxes (kept, not copied); around DockPlanner.Around as it was for this choice.</summary>
    public void Take(in DockChoice choice, List<HullBox> targetHull, List<HullBox> around)
    {
        bool same = Ready && Choice.Mine == choice.Mine && Choice.Theirs == choice.Theirs && Choice.Pose.Rotation == choice.Pose.Rotation;
        Choice = choice;
        hull = targetHull;
        SetAround(around);
        if (same) return;
        Ready = true;
        Stage = DockStage.GoingRound;
        exiting = false;
    }

    /// <summary>The ship's centre of mass (its own frame) as it is now: it shifts as propellant burns, and a hand's width matters at the arms.</summary>
    public void SetCentre(Vec3 centre)
    {
        DockChoice c = Choice;
        c.Docked = c.Pose.Apply(centre);
        c.Gate = c.Docked + c.Out * c.RunIn;
        Choice = c;
    }

    /// <summary>The keep-out boxes now (the target's first): the ships near it move.</summary>
    public void SetAround(List<HullBox> around)
    {
        boxes.Clear();
        boxes.AddRange(around);
        keepOut = boxes[0];
    }

    /// <summary>
    /// One step. Offset is from the target ship's origin to my centre of mass, Target its axes and TargetVelocity its velocity at my centre (world axes);
    /// ArmsReach how far the arms reach for each other.
    /// </summary>
    public void Step(in FlightState s, Vec3 offset, in Axes target, Vec3 targetVelocity, float armsReach, out FlightWish wish)
    {
        wish = default;
        Vec3 at = target.In(offset), way = target.In(s.Velocity - targetVelocity);
        Axes docked = Axes.Join(target, Axes.Of(Choice.Pose.Rotation));
        float angle = Axes.Degrees(s.Axes, docked);
        Vec3 off = at - Choice.Docked;
        float along = off.Dot(Choice.Out);
        Vec3 side = off - Choice.Out * along;
        Vec3 want = Vec3.Zero;
        OpenLeg = 0f;

        // Already on the straight way in and turned right (it has just undocked, or was stopped on the way): straight back in.
        if (Stage == DockStage.GoingRound && side.Magnitude < OffLine && angle < 8f && along > -0.3f && along < Choice.RunIn) Stage = DockStage.GoingIn;
        if (Stage == DockStage.GoingIn && (side.Magnitude > Lost || angle > LostDegrees || along > Choice.RunIn + 3f)) { Stage = DockStage.GoingRound; exiting = false; }
        if (Stage == DockStage.LiningUp && (at - Choice.Gate).Magnitude > 4f) Stage = DockStage.GoingRound;

        if (Stage == DockStage.GoingRound)
        {
            travelling = travelling && Left > FarAway * 0.8f;
            if (keepOut.Holds(at)) want = Leave(s, target, at);
            else
            {
                exiting = false;
                for (int i = boxes.Count - 1; i > 0; i--) if (boxes[i].Holds(at) || boxes[i].Holds(Choice.Gate)) boxes.RemoveAt(i); // too near that ship to go round it: the pilot keeps clear of it
                if (!route.Next(at, Choice.Gate, boxes, out Vec3 point, out bool last)) { point = Choice.Gate; last = true; }
                Left = route.Length + Choice.RunIn;
                if (float.IsInfinity(Left)) Left = (Choice.Gate - at).Magnitude + Choice.RunIn;
                travelling |= Left > FarAway;
                Vec3 to = point - at;
                float leg = to.Magnitude;
                Vec3 dir = leg > 1e-3f ? to * (1f / leg) : Vec3.Zero;
                OpenLeg = leg;
                float brakes = Brakes(s, docked, target.Out(-dir));
                float corner = last ? 0f : Math.Min(3f, (float)Math.Sqrt(1.5f * brakes)); // the drift past a corner stays inside the margin
                float speed = Math.Min(travelling ? FarSpeed : NearSpeed, corner + AutopilotMath.StoppingSpeed(leg, brakes, AutopilotMath.Response));
                want = dir * speed;
                if (travelling && speed > AutopilotMath.FaceSpeed) wish.Face(Axes.Look(target.Out(dir), s.Axes.Y));
                else wish.Face(docked);
                if (last && leg < AtGate) Stage = DockStage.LiningUp;
            }
        }
        if (Stage == DockStage.LiningUp)
        {
            Vec3 to = Choice.Gate - at;
            Left = Choice.RunIn;
            want = Toward(to, Brakes(s, docked, target.Out(-to)), 1f);
            wish.Face(docked);
            if (to.Magnitude < LinedUp && angle < LinedUpDegrees && way.Magnitude < LinedUpSpeed) Stage = DockStage.GoingIn;
        }
        if (Stage == DockStage.GoingIn)
        {
            Left = Math.Max(0f, along);
            float brakes = Brakes(s, docked, target.Out(Choice.Out));
            float speed = Math.Min(along > armsReach + 0.5f ? InSpeed : ReachSpeed, AutopilotMath.StoppingSpeed(along, brakes, AutopilotMath.Response * 0.5f));
            if (along > 0.03f) speed = Math.Max(speed, 0.06f);
            // Off the line or turned wrong it waits there for that first.
            float sure = Math.Max(0f, Math.Min(1f, (OffLine - side.Magnitude) / (OffLine * 0.5f))) * Math.Max(0f, Math.Min(1f, (10f - angle) / 5f));
            want = -Choice.Out * (speed * sure) + Toward(-side, Brakes(s, docked, target.Out(side)), 0.5f);
            wish.Face(docked);
        }
        wish.Velocity = targetVelocity + target.Out(want);
    }

    static Vec3 Toward(Vec3 to, float brakes, float most)
    {
        float d = to.Magnitude;
        return d < 1e-4f ? Vec3.Zero : to * (Math.Min(most, AutopilotMath.StoppingSpeed(d, brakes, AutopilotMath.Response * 0.5f)) / d);
    }

    /// <summary>What slows it along this way (world, the way it pushes): the worse of turned as it is now and turned to dock, and of its reverse thrust while it flies nose first.</summary>
    float Brakes(in FlightState s, in Axes docked, Vec3 push)
    {
        if (push.SqrMagnitude < 1e-8f) return 0.05f;
        Vec3 p = push.Normalized;
        float a = AutopilotMath.AccelAlong(docked.In(p), s.Positive, s.Negative);
        if (travelling) a = Math.Min(a, Math.Max(s.Negative.Z, 0.05f)); else a = Math.Min(a, Math.Max(s.Along(p), 0.05f));
        return Math.Max(a, 0.05f);
    }

    /// <summary>Inside the target's box (it has just undocked, or came too near): slowly out by the nearest side that is clear, turned as it is.</summary>
    Vec3 Leave(in FlightState s, in Axes target, Vec3 at)
    {
        if (!exiting)
        {
            exiting = true;
            float best = float.PositiveInfinity;
            for (int i = 0; i < ShipDirs.Count; i++)
            {
                var way = new Vec3(ShipDirs.Vector(i));
                float metres = Math.Max(keepOut.Max.Dot(way), keepOut.Min.Dot(way)) - at.Dot(way) + 1f;
                Vec3 end = at + way * metres;
                int parts = 0;
                for (int k = 0; k < hull.Count; k++) if (hull[k].Grown(1.5f).Cuts(at + way * 0.5f, end)) parts++;
                float cost = metres + (parts > 0 ? 100f + parts : 0f);
                if (cost < best) { best = cost; exit = way; }
            }
        }
        Left = (Choice.Gate - at).Magnitude + Choice.RunIn;
        float most = Math.Min(2f, (float)Math.Sqrt(3f * Math.Max(0.05f, s.Along(target.Out(-exit)))));
        return exit * most;
    }
}
