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
    /// <summary>Dock: the arms are pulling the ships together, so the ship only matches the target's speed and keeps its facing.</summary>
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
    /// <summary>Fly to a stand-off point in front of another ship's docking arm (re-read every step), turned to Facing; Settle: the arms are pulling, so just match the target's speed.</summary>
    public static AutopilotGoal Dock(GalacticPosition at, Quaternion facing, Rigidbody target, bool settle) =>
        new AutopilotGoal { Kind = GoalKind.Dock, Point = at, HasFacing = true, Facing = facing, Body = target, Settle = settle };
}

/// <summary>What the pilot is doing, for the status line.</summary>
public enum PilotPhase { Idle, Holding, Returning, Closing, BackingOff, Flying, Arrived, Approaching, Touching, LostTarget }

/// <summary>
/// The autopilot of one vessel: turns an AutopilotGoal into an acceleration and a turn rate for ShipFlight, using the thrust and torque the
/// ship really has (never more, so it doesn't overshoot). Plain C# owned by Ship. The rules and arithmetic are in Stardust.Core
/// (FollowRules, HoldRules, Avoidance, AutopilotMath). Positions are read each step from galactic doubles, so a floating-origin shift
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
    int lastRevision = -1;

    /// <summary>Starts over (a new order was given, or the vessel came back to life): holding, no memory of earlier drift.</summary>
    public void Reset() { hold = HoldPhase.Holding; Phase = PilotPhase.Idle; }

    /// <summary>The body this vessel is pressed against right now (call from OnCollisionStay).</summary>
    public void NoteContact(Rigidbody other)
    {
        if (Goal != null && Goal.Kind == GoalKind.Approach && other == Goal.Body) contactUntil = Time.time + 0.25f;
    }

    public FlightCommand Step(Rigidbody rb, ShipFlight flight, ShipAssembly assembly, FleetManager fleet, float radius)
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

        AutopilotGoal goal = Goal;
        if (goal == null || goal.Kind == GoalKind.None) Phase = PilotPhase.Idle;
        else switch (goal.Kind)
        {
            case GoalKind.Hold:
            {
                Vector3 to = ToPoint(goal.Point, here);
                Distance = to.magnitude;
                hold = HoldRules.Next(hold, Distance, velocity.magnitude);
                float accel = AccelToward(to, pos, neg, inverse);
                desired = HoldRules.DesiredVelocity(hold, to.ToVec3(), accel).ToVector3();
                Phase = hold == HoldPhase.Holding ? PilotPhase.Holding : PilotPhase.Returning;
                moving = hold == HoldPhase.Returning;
                if (goal.HasFacing && !moving) faceRotation = goal.Facing;
                break;
            }
            case GoalKind.FlyTo:
            {
                Vector3 to = ToPoint(goal.Point, here);
                Distance = to.magnitude;
                float accel = AccelToward(to, pos, neg, inverse) * (goal.AccelScale > 0f ? goal.AccelScale : 1f);
                float top = goal.SpeedCap > 0f ? Mathf.Min(AutopilotMath.MaxSpeed, goal.SpeedCap) : AutopilotMath.MaxSpeed;
                desired = Distance > 1e-3f ? to * (Mathf.Min(AutopilotMath.ApproachSpeed(Distance, accel), top) / Distance) : Vector3.zero;
                desired += goal.Velocity;
                Phase = Distance < ArrivedDistance && (velocity - goal.Velocity).magnitude < 0.5f ? PilotPhase.Arrived : PilotPhase.Flying;
                ignore = goal.Ignore; ignore2 = goal.Ignore2;
                moving = true;
                if (goal.HasFacing) { faceRotation = goal.Facing; facingFixed = true; } // e.g. a tug keeping its tractor (and the rock) toward the grinder
                break;
            }
            case GoalKind.Follow:
            {
                FleetTarget t = fleet != null ? fleet.Sample(goal.TargetId, here) : default;
                if (!t.Valid) { Phase = PilotPhase.LostTarget; desired = Vector3.zero; break; }
                ignore = t.Body;
                Vector3 to = t.ToTarget;
                float min = FollowRules.EffectiveMin(goal.Min, radius, t.Radius);
                float closing = AccelToward(to, pos, neg, inverse), backing = AccelToward(-to, pos, neg, inverse);
                FollowPlan plan = FollowRules.Plan(to.ToVec3(), t.Velocity.ToVec3(), min, Mathf.Max(goal.Max, min + FollowRules.BandWidthFloor), closing, backing);
                desired = plan.DesiredVelocity.ToVector3();
                Distance = plan.Distance;
                Phase = plan.Mode == FollowMode.Closing ? PilotPhase.Closing : plan.Mode == FollowMode.BackingOff ? PilotPhase.BackingOff : PilotPhase.Holding;
                moving = plan.Mode != FollowMode.Holding;
                desired = Vector3.ClampMagnitude(desired, AutopilotMath.MaxSpeed);
                break;
            }
            case GoalKind.Dock:
            {
                Vector3 to = ToPoint(goal.Point, here);
                Distance = to.magnitude;
                ignore = goal.Body;
                Vector3 targetVelocity = goal.Body != null ? goal.Body.linearVelocity : Vector3.zero;
                if (goal.Settle) { desired = targetVelocity; Phase = PilotPhase.Approaching; }
                else
                {
                    float accel = AccelToward(to, pos, neg, inverse);
                    float speed = Mathf.Min(AutopilotMath.ApproachSpeed(Distance, accel), 4f);
                    desired = targetVelocity + (Distance > 1e-3f ? to * (speed / Distance) : Vector3.zero);
                    Phase = PilotPhase.Flying;
                }
                if (goal.HasFacing) faceRotation = goal.Facing;
                facingFixed = true;
                moving = Distance > 12f; // near the other ship the way is the goal's own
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
                float accel = AccelToward(to, pos, neg, inverse);
                float speed = Mathf.Clamp(AutopilotMath.ApproachSpeed(gap - goal.StandOff, accel), goal.StandOff <= 0f ? ApproachContactSpeed : 0f, ApproachMaxSpeed);
                Vector3 bodyVelocity = goal.Body.linearVelocity;
                desired = touching ? bodyVelocity : bodyVelocity + (to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.zero) * speed;
                moving = !touching;
                break;
            }
        }

        // Keep clear of what is on the way (the followed vessel or the approached body is the goal, not an obstacle).
        if (moving && desired.sqrMagnitude > 1f) desired = AvoidObstacles(rb, here, desired, radius, ignore, ignore2, pos, neg, inverse);
        desired = Vector3.ClampMagnitude(desired, AutopilotMath.MaxSpeed);

        Vec3 accelLocal = AutopilotMath.VelocityAccel((inverse * desired).ToVec3(), (inverse * velocity).ToVec3(), AutopilotMath.VelocityTau, pos, neg);

        // Facing: toward the travel when it is moving at speed, else the remembered facing, else as it is.
        Quaternion target = rotation;
        if (!facingFixed && moving && desired.magnitude > AutopilotMath.FaceSpeed) target = Quaternion.LookRotation(desired.normalized, rotation * Vector3.up);
        else if (faceRotation.HasValue) target = faceRotation.Value;
        Quaternion error = inverse * target;
        error.ToAngleAxis(out float degrees, out Vector3 axis);
        if (degrees > 180f) degrees -= 360f;
        Vec3 errorVector = axis.sqrMagnitude > 0f ? (axis.normalized * (degrees * Mathf.Deg2Rad)).ToVec3() : Vec3.Zero;
        var alpha = new Vec3(stats.MaxAngularAcceleration(0), stats.MaxAngularAcceleration(1), stats.MaxAngularAcceleration(2));
        Vec3 turn = AutopilotMath.TurnRates(errorVector, alpha, 60f * Mathf.Deg2Rad);

        return new FlightCommand { LocalAcceleration = accelLocal.ToVector3(), LocalTurnRate = turn.ToVector3() };
    }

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

    /// <summary>A sphere cast along the way: slow down to stop short of what is there, and slide aside when close.</summary>
    static Vector3 AvoidObstacles(Rigidbody self, Vector3 here, Vector3 desired, float radius, Rigidbody ignore, Rigidbody ignore2, Vec3 pos, Vec3 neg, Quaternion inverse)
    {
        float speed = desired.magnitude;
        Vector3 dir = desired / speed;
        float accel = AccelToward(dir, pos, neg, inverse);
        float reach = Mathf.Min(40f + speed * speed / (2f * Mathf.Max(0.1f, accel * AutopilotMath.Safety)), 250f);
        float clearance = radius + Avoidance.Margin;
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
