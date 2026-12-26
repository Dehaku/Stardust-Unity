using UnityEngine;

/// <summary>What an autopilot is asked to do. Built by Ship from the order, or set by the Harvest behaviour (Ship.HarvestGoal).</summary>
public enum GoalKind { None, Hold, FlyTo, Follow, Approach, Dock }

/// <summary>
/// A goal for FleetPilot. Points are galactic (a shift of the floating origin can't move them); a body or a followed vessel is read afresh
/// every physics step.
/// </summary>
public sealed class AutopilotGoal
{
    public GoalKind Kind;
    public GalacticPosition Point;
    public bool HasFacing;
    public Quaternion Facing = Quaternion.identity;
    public int TargetId;
    public float Min = VesselOrder.DefaultMin, Max = VesselOrder.DefaultMax;
    public Rigidbody Body;
    public float StandOff;
    /// <summary>Approach: the tool (a drill) that should touch the body, as a point on the ship in its own space; the ship turns to point +Z of it at the body.</summary>
    public bool HasAim;
    public Vector3 AimLocal;
    /// <summary>Dock: the way to the target's arm (DockFlight), the target ship whose frame it is in, and how far the arms reach. Body is what moves that ship.</summary>
    public DockFlight Docking;
    public Transform Frame;
    public float ArmsReach;
    /// <summary>Dock: it has to wait (no arm is clear yet), so the ship only matches the target's speed.</summary>
    public bool Settle;
    /// <summary>FlyTo: a top speed for this goal in m/s (0: the autopilot's own limit).</summary>
    public float SpeedCap;
    /// <summary>FlyTo: what share of the ship's own acceleration it may plan its braking with (a ship towing a heavy body: its mass over the pair's). 0 or 1: all of it.</summary>
    public float AccelScale;
    /// <summary>FlyTo: how fast the point itself moves, m/s (the ship it is beside may be drifting): added to the way there.</summary>
    public Vector3 Velocity;
    /// <summary>FlyTo: bodies that aren't obstacles (the body being towed, the ship it is being towed to).</summary>
    public Rigidbody Ignore, Ignore2;

    /// <summary>Stay at this point (flight assist), face this way if given; fly back if pushed more than 10 m off.</summary>
    public static AutopilotGoal Hold(GalacticPosition at, Quaternion? facing = null) =>
        new AutopilotGoal { Kind = GoalKind.Hold, Point = at, HasFacing = facing.HasValue, Facing = facing ?? Quaternion.identity };
    /// <summary>Fly to this point and stop on it.</summary>
    public static AutopilotGoal FlyTo(GalacticPosition at) => new AutopilotGoal { Kind = GoalKind.FlyTo, Point = at };
    /// <summary>Keep between Min and Max metres of an owned vessel (FleetRoster.PlayerId for the player's ship).</summary>
    public static AutopilotGoal Follow(int targetId, float min, float max) => new AutopilotGoal { Kind = GoalKind.Follow, TargetId = targetId, Min = min, Max = max };
    /// <summary>Fly up to a body and stop StandOff metres off its surface (0: until touching, at a gentle speed).</summary>
    public static AutopilotGoal Approach(Rigidbody body, float standOff = 0f) => new AutopilotGoal { Kind = GoalKind.Approach, Body = body, StandOff = standOff };
}

/// <summary>What the pilot is doing, for the status line.</summary>
public enum PilotPhase { Idle, Holding, Returning, Closing, BackingOff, Flying, Arrived, Approaching, Touching, LostTarget }

/// <summary>
/// The autopilot of one vessel: turns an AutopilotGoal into an acceleration and a turn rate for ShipFlight, using the thrust and torque the
/// ship really has (never more, so it doesn't overshoot). Plain C# owned by Ship. The rules and arithmetic are in Stardust.Core
/// (FollowFlight, DockFlight, TravelBrake, HoldRules, Avoidance, AutopilotMath). Positions are read each step from galactic doubles, so a floating-origin shift
/// changes nothing here.
/// </summary>
public sealed class FleetPilot
{
    const float ApproachContactSpeed = 0.6f, ApproachMaxSpeed = 6f, ArrivedDistance = 1f;
    static readonly RaycastHit[] hits = new RaycastHit[16];

    public AutopilotGoal Goal;
    public PilotPhase Phase { get; private set; }
    /// <summary>Metres to the goal (the point, the followed vessel's centre, or the body's surface).</summary>
    public float Distance { get; private set; }
    /// <summary>The ship has reached a FlyTo point.</summary>
    public bool Arrived => Phase == PilotPhase.Arrived;
    /// <summary>An Approach goal has touched its body.</summary>
    public bool Touching => Phase == PilotPhase.Touching;

    HoldPhase hold = HoldPhase.Holding;
    float contactUntil;
    readonly FollowFlight follow = new FollowFlight();
    readonly TravelBrake brake = new TravelBrake();
    GoalKind lastKind;

    /// <summary>Starts over (a new order was given, or the vessel came back to life): holding, no memory of earlier drift.</summary>
    public void Reset() { hold = HoldPhase.Holding; Phase = PilotPhase.Idle; follow.Reset(); brake.Reset(); }

    /// <summary>The body this vessel is pressed against right now (call from OnCollisionStay).</summary>
    public void NoteContact(Rigidbody other)
    {
        if (Goal != null && Goal.Kind == GoalKind.Approach && other == Goal.Body) contactUntil = Time.time + 0.25f;
    }

    /// <summary>One physics step. Radius is the ship's; GroupRadius counts the ships docked to it too (Follow keeps the whole group clear).</summary>
    public FlightCommand Step(Rigidbody rb, ShipFlight flight, ShipAssembly assembly, FleetManager fleet, float radius, float groupRadius)
    {
        ShipStats stats = assembly.Stats;
        Vector3 here = rb.worldCenterOfMass;
        Quaternion rotation = rb.rotation, inverse = Quaternion.Inverse(rotation);
        Vector3 velocity = rb.linearVelocity;
        var pos = new Vec3(flight.UsableAcceleration(0), flight.UsableAcceleration(2), flight.UsableAcceleration(4));
        var neg = new Vec3(flight.UsableAcceleration(1), flight.UsableAcceleration(3), flight.UsableAcceleration(5));
        Vector3 desired = Vector3.zero;
        Rigidbody ignore = null, ignore2 = null;
        Quaternion? faceRotation = null;
        bool moving = false; // the goal wants the ship to travel (so it faces its travel)
        bool facingFixed = false;
        bool eachAxis = false; // getting out of the way: every thruster at all it has
        float clearance = radius + Avoidance.Margin, look = float.PositiveInfinity; // for AvoidObstacles
        var state = new FlightState
        {
            Velocity = velocity.ToVec3(), Axes = AxesOf(rotation), Positive = pos, Negative = neg,
            Alpha = new Vec3(stats.MaxAngularAcceleration(0), stats.MaxAngularAcceleration(1), stats.MaxAngularAcceleration(2)),
        };

        AutopilotGoal goal = Goal;
        GoalKind kind = goal != null ? goal.Kind : GoalKind.None;
        if (kind != lastKind) { lastKind = kind; follow.Reset(); brake.Reset(); }
        if (goal == null || goal.Kind == GoalKind.None) Phase = PilotPhase.Idle;
        else switch (goal.Kind)
        {
            case GoalKind.Hold:
            {
                Vector3 to = ToPoint(goal.Point, here);
                Distance = to.magnitude;
                hold = HoldRules.Next(hold, Distance, velocity.magnitude);
                Phase = hold == HoldPhase.Holding ? PilotPhase.Holding : PilotPhase.Returning;
                moving = hold == HoldPhase.Returning;
                if (moving) desired = to.normalized * Mathf.Min(brake.Toward(state, to.ToVec3(), Distance, true, true), AutopilotMath.MaxSpeed);
                else brake.Reset();
                if (brake.TailFirst) { faceRotation = Quaternion.LookRotation(-to.normalized, rotation * Vector3.up); facingFixed = true; }
                if (goal.HasFacing && !moving) faceRotation = goal.Facing;
                break;
            }
            case GoalKind.FlyTo:
            {
                Vector3 to = ToPoint(goal.Point, here);
                Distance = to.magnitude;
                state.Velocity = (velocity - goal.Velocity).ToVec3();
                float approach = brake.Toward(state, to.ToVec3(), Distance, !goal.HasFacing, !(goal.AccelScale > 0f), goal.AccelScale > 0f ? goal.AccelScale : 1f); // with a rock in tow it never turns round
                float top = goal.SpeedCap > 0f ? Mathf.Min(AutopilotMath.MaxSpeed, goal.SpeedCap) : AutopilotMath.MaxSpeed;
                desired = Distance > 1e-3f ? to * (Mathf.Min(approach, top) / Distance) : Vector3.zero;
                desired += goal.Velocity;
                Phase = Distance < ArrivedDistance && (velocity - goal.Velocity).magnitude < 0.5f ? PilotPhase.Arrived : PilotPhase.Flying;
                ignore = goal.Ignore; ignore2 = goal.Ignore2;
                moving = true;
                if (brake.TailFirst) { faceRotation = Quaternion.LookRotation(-to.normalized, rotation * Vector3.up); facingFixed = true; }
                if (goal.HasFacing) { faceRotation = goal.Facing; facingFixed = true; } // e.g. a tug keeping its tractor (and the rock) toward the grinder
                break;
            }
            case GoalKind.Follow:
            {
                FleetTarget t = fleet != null ? fleet.Sample(goal.TargetId, here) : default;
                if (!t.Valid) { Phase = PilotPhase.LostTarget; desired = Vector3.zero; break; }
                ignore = t.Body;
                Vector3 to = t.ToTarget;
                float min = FollowRules.EffectiveMin(goal.Min, groupRadius, t.Radius);
                FollowPlan plan = follow.Step(state, to.ToVec3(), t.Velocity.ToVec3(), min, Mathf.Max(goal.Max, min + FollowRules.BandWidthFloor), groupRadius + t.Radius, out FlightWish wish);
                desired = wish.Velocity.ToVector3();
                eachAxis = wish.EachAxis;
                if (wish.HasFacing) faceRotation = RotationOf(wish.Facing);
                facingFixed = true;
                Distance = plan.Distance;
                Phase = plan.Mode == FollowMode.Closing ? PilotPhase.Closing : plan.Mode == FollowMode.BackingOff ? PilotPhase.BackingOff : PilotPhase.Holding;
                moving = plan.Mode != FollowMode.Holding && !follow.Dodging;
                break;
            }
            case GoalKind.Dock:
            {
                if (goal.Frame == null || goal.Body == null) { Phase = PilotPhase.LostTarget; break; }
                ignore = goal.Body;
                Vector3 beside = goal.Body.GetPointVelocity(here); // a target that turns carries the way to its arm round with it
                facingFixed = true;
                if (goal.Settle || goal.Docking == null || !goal.Docking.Ready)
                {
                    desired = goal.Body.linearVelocity;
                    Distance = (goal.Frame.position - here).magnitude;
                    Phase = PilotPhase.Approaching;
                    break;
                }
                goal.Docking.SetCentre(rb.centerOfMass.ToVec3());
                goal.Docking.Step(state, (here - goal.Frame.position).ToVec3(), AxesOf(goal.Frame.rotation), beside.ToVec3(), goal.ArmsReach, out FlightWish wish);
                desired = wish.Velocity.ToVector3();
                if (wish.HasFacing) faceRotation = RotationOf(wish.Facing);
                Distance = goal.Docking.Left;
                Phase = goal.Docking.Stage == DockStage.GoingRound ? PilotPhase.Flying : PilotPhase.Approaching;
                // Out in the open it looks out for rocks, as far as this leg goes; the ships near the target are in the way round already.
                moving = goal.Docking.OpenLeg > 6f;
                clearance = radius + DockPlanner.RoundMargin;
                look = goal.Docking.OpenLeg;
                break;
            }
            case GoalKind.Approach:
            {
                if (goal.Body == null) { Phase = PilotPhase.LostTarget; break; }
                ignore = goal.Body;
                Vector3 closest = ClosestOn(goal.Body, here);
                Vector3 to = closest - here;
                float gap = Mathf.Max(0f, to.magnitude - radius);
                Distance = gap;
                bool touching = Time.time < contactUntil;
                Phase = touching ? PilotPhase.Touching : PilotPhase.Approaching;
                if (goal.HasAim)
                {
                    // Turn so the tool's own +Z points at the nearest bit of the body, not the ship's middle.
                    Vector3 toolAt = rb.position + rotation * goal.AimLocal;
                    Vector3 aim = ClosestOn(goal.Body, toolAt) - toolAt;
                    if (aim.sqrMagnitude > 1e-6f) faceRotation = Quaternion.LookRotation(aim.normalized, rotation * Vector3.up);
                }
                float accel = Mathf.Min(AccelToward(to, pos, neg, inverse), AccelToward(-to, pos, neg, inverse)); // what will brake it, too
                float speed = Mathf.Clamp(AutopilotMath.ApproachSpeed(gap - goal.StandOff, accel), goal.StandOff <= 0f ? ApproachContactSpeed : 0f, ApproachMaxSpeed);
                Vector3 bodyVelocity = goal.Body.linearVelocity;
                desired = touching ? bodyVelocity : bodyVelocity + (to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.zero) * speed;
                moving = !touching;
                break;
            }
        }

        // Keep clear of what is on the way (the followed vessel or the approached body is the goal, not an obstacle).
        if (moving && desired.sqrMagnitude > 1f) desired = AvoidObstacles(rb, here, desired, radius, clearance, look, ignore, ignore2, pos, neg, inverse);
        desired = Vector3.ClampMagnitude(desired, AutopilotMath.MaxSpeed);

        Vec3 want = (inverse * desired).ToVec3(), now = (inverse * velocity).ToVec3();
        Vec3 accelLocal = eachAxis ? AutopilotMath.VelocityAccelEachAxis(want, now, AutopilotMath.VelocityTau, pos, neg) : AutopilotMath.VelocityAccel(want, now, AutopilotMath.VelocityTau, pos, neg);

        // Facing: toward the travel when it is moving at speed, else the remembered facing, else as it is.
        Quaternion target = rotation;
        if (!facingFixed && moving && desired.magnitude > AutopilotMath.FaceSpeed) target = Quaternion.LookRotation(desired.normalized, rotation * Vector3.up);
        else if (faceRotation.HasValue) target = faceRotation.Value;
        Quaternion error = inverse * target;
        error.ToAngleAxis(out float degrees, out Vector3 axis);
        if (degrees > 180f) degrees -= 360f;
        Vec3 errorVector = axis.sqrMagnitude > 0f ? (axis.normalized * (degrees * Mathf.Deg2Rad)).ToVec3() : Vec3.Zero;
        Vec3 turn = AutopilotMath.TurnRates(errorVector, state.Alpha, AutopilotMath.MaxTurnRate);

        return new FlightCommand { LocalAcceleration = accelLocal.ToVector3(), LocalTurnRate = turn.ToVector3() };
    }

    static Axes AxesOf(Quaternion q) => new Axes((q * Vector3.right).ToVec3(), (q * Vector3.up).ToVec3(), (q * Vector3.forward).ToVec3());
    static Quaternion RotationOf(in Axes a) => Quaternion.LookRotation(a.Z.ToVector3(), a.Y.ToVector3());

    /// <summary>The vector from here to a galactic point, from doubles (exact however far).</summary>
    static Vector3 ToPoint(GalacticPosition p, Vector3 here) => WorldOrigin.ToVector3(p - WorldOrigin.ToGalactic(here));

    /// <summary>What the thrusters give along a direction given in the world.</summary>
    static float AccelToward(Vector3 worldDirection, Vec3 pos, Vec3 neg, Quaternion inverse)
    {
        if (worldDirection.sqrMagnitude < 1e-8f) return Mathf.Max(pos.X, pos.Y, pos.Z);
        return AutopilotMath.AccelAlong((inverse * worldDirection.normalized).ToVec3(), pos, neg);
    }

    static Vector3 ClosestOn(Rigidbody body, Vector3 from)
    {
        Vector3 best = body.worldCenterOfMass;
        float bestSqr = float.PositiveInfinity;
        foreach (Collider c in body.GetComponentsInChildren<Collider>())
        {
            if (c == null || !c.enabled || c.isTrigger) continue;
            Vector3 p = c.ClosestPoint(from);
            float d = (p - from).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = p; }
        }
        return best;
    }

    /// <summary>A sphere cast along the way, no further than Look: slow down to stop Clearance short of what is there, and slide aside when close.</summary>
    static Vector3 AvoidObstacles(Rigidbody self, Vector3 here, Vector3 desired, float radius, float clearance, float look, Rigidbody ignore, Rigidbody ignore2, Vec3 pos, Vec3 neg, Quaternion inverse)
    {
        float speed = desired.magnitude;
        Vector3 dir = desired / speed;
        float accel = Mathf.Min(AccelToward(dir, pos, neg, inverse), AccelToward(-dir, pos, neg, inverse)); // it is the brakes that count
        float reach = Mathf.Min(40f + speed * speed / (2f * Mathf.Max(0.1f, accel * AutopilotMath.Safety)), 250f, look);
        int count = Physics.SphereCastNonAlloc(here, radius + 1f, dir, hits, reach, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hits[i];
            Collider c = h.collider;
            if (c == null || h.distance <= 0f) continue;
            Rigidbody other = c.attachedRigidbody;
            if (other == self || (ignore != null && other == ignore) || (ignore2 != null && other == ignore2)) continue;
            if (other != null && other.isKinematic && (ignore != null || ignore2 != null))
            {
                // a ship docked to an ignored one (the Clamp ship on the Grinder) is part of it: ignored too
                Rigidbody mover = BodyHolds.Mover(other.transform);
                if (mover != null && (mover == ignore || mover == ignore2)) continue;
            }
            if (other != null && other.mass < 5f) continue; // chips and slugs
            if (h.distance < nearest) { nearest = h.distance; normal = h.normal; }
        }
        if (float.IsInfinity(nearest)) return desired;
        float limited = Avoidance.LimitSpeed(speed, nearest, clearance, accel);
        Vector3 result = dir * limited;
        if (nearest < clearance * Avoidance.SidestepRange)
            result += Avoidance.SidestepDirection(dir.ToVec3(), normal.ToVec3(), new Vec3(0f, 1f, 0f)).ToVector3() * Avoidance.SidestepSpeed;
        return result;
    }
}
