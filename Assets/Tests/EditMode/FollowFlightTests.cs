using System;
using NUnit.Framework;

/// <summary>A Follow order flown by the starting ships (their real Mass, thrust and gyroscopes) behind a ship that speeds off, stops, turns or comes at them.</summary>
public class FollowFlightTests
{
    const float Dt = SimShip.Dt;

    public struct Run { public float Nearest, Furthest, FastestIn, Last, LastSpeed, Settled; public bool Turned; }

    /// <summary>Flies a follower for some seconds. Path gives the target's velocity at a time; the target can change it by at most TargetAccel.</summary>
    static Run Follow(SimShip ship, Vec3 from, Func<float, Vec3> path, float targetAccel, float targetRadius, float seconds, float min = 30f, float max = 80f, bool print = false, bool alongside = true)
    {
        var flight = new FollowFlight();
        ship.Centre = from;
        Vec3 target = Vec3.Zero, targetVelocity = path(0f);
        ship.Velocity = alongside ? targetVelocity : Vec3.Zero;
        float hulls = ship.LongestHalf + targetRadius;
        float low = FollowRules.EffectiveMin(min, ship.LongestHalf, targetRadius), high = Math.Max(max, low + FollowRules.BandWidthFloor);
        var run = new Run { Nearest = float.MaxValue, Settled = -1f };
        for (float t = 0f; t < seconds; t += Dt)
        {
            targetVelocity += AutopilotMath.CapSpeed(path(t) - targetVelocity, targetAccel * Dt);
            target += targetVelocity * Dt;
            var s = new FlightState { Velocity = ship.Velocity, Axes = ship.Axes, Positive = ship.Positive, Negative = ship.Negative, Alpha = ship.Alpha };
            Vec3 to = target - ship.Centre;
            FollowPlan plan = flight.Step(s, to, targetVelocity, low, high, hulls, out FlightWish wish);
            ship.Fly(wish.Velocity, wish.EachAxis, wish.HasFacing, wish.Facing);
            float d = (target - ship.Centre).Magnitude;
            run.Nearest = Math.Min(run.Nearest, d - hulls);
            run.Furthest = Math.Max(run.Furthest, d);
            run.FastestIn = Math.Max(run.FastestIn, (ship.Velocity - targetVelocity).Dot(to.Normalized));
            if (wish.HasFacing && wish.Facing.Z.Dot(to.Normalized) < -0.9f && plan.Mode == FollowMode.Closing) run.Turned = true;
            bool calm = d > low - 2f && d < high + 2f && (ship.Velocity - targetVelocity).Magnitude < 0.5f;
            if (!calm) run.Settled = -1f; else if (run.Settled < 0f) run.Settled = t;
            if (print && ((int)(t / Dt)) % 50 == 0) Console.WriteLine($"  t {t:0} d {d:0} in {(ship.Velocity - targetVelocity).Dot(to.Normalized):0.0} {plan.Mode}{(flight.Dodging ? " dodge" : "")}");
        }
        run.Last = (target - ship.Centre).Magnitude;
        run.LastSpeed = (ship.Velocity - targetVelocity).Magnitude;
        return run;
    }

    static SimShip Make(string which, bool full)
    {
        ShipDesign d = which == "Tug" ? StarterFleet.TugVessel() : which == "Clamp" ? StarterFleet.ClampVessel() : which == "Drill" ? StarterFleet.DrillVessel() : StarterFleet.TestVessel();
        if (which != "TugTowing") return new SimShip(d, full ? 480f : 100f, full ? 480f : 100f);
        return null;
    }

    /// <summary>The Tug with the Grinder and both Clamp ships on its arm: its forward engines are strong, its reverse thrusters weak for that Mass.</summary>
    static SimShip TugWithTheGrinder() => new SimShip(StarterFleet.TugVessel(), 400f, 400f, new[] { new CarriedLoad(2600f, new Vec3(2.5f, 2.5f, 3.5f), 4f), new CarriedLoad(1400f, new Vec3(2.5f, 2.5f, 3.5f), 6f) });

    static void Check(string what, Run r, float nearest = 0f)
    {
        Console.WriteLine($"{what}: nearest hulls {r.Nearest:0.0} m, furthest {r.Furthest:0} m, fastest in {r.FastestIn:0.0} m/s, settled at {r.Settled:0} s, ends {r.Last:0} m{(r.Turned ? ", turned to brake" : "")}");
        Assert.Greater(r.Nearest, nearest, what + ": it never touches what it follows");
    }

    static readonly string[] Ships = { "Tug", "Clamp", "Drill", "Tender" };

    [Test] public void ComesUpToAStandingShipAndStopsShort()
    {
        foreach (string n in Ships) foreach (bool full in new[] { false, true }) foreach (float far in new[] { 100f, 200f, 500f })
        {
            Run r = Follow(Make(n, full), new Vec3(far, 10f, -far * 0.3f), t => Vec3.Zero, 10f, 5f, 200f);
            Check($"{n}{(full ? " full" : "")} from {far:0}", r, 12f);
            Assert.GreaterOrEqual(r.Settled, 0f, "and settles in its band");
        }
    }

    [Test] public void KeepsClearOfAShipThatFliesOffAndStopsDead()
    {
        foreach (string n in Ships) foreach (bool full in new[] { false, true }) foreach (float speed in new[] { 15f, 35f })
        {
            Run r = Follow(Make(n, full), new Vec3(0f, 0f, -50f), t => t < 25f ? new Vec3(0f, 0f, speed) : Vec3.Zero, 14f, 5f, 200f, alongside: n == "Tug" || n == "Clamp"); // a weak ship starts at rest: it could never have been going that fast so near
            Check($"{n}{(full ? " full" : "")} behind {speed:0} m/s that stops", r, 2f);
        }
    }

    [Test] public void KeepsClearOfAShipThatTurnsBack()
    {
        foreach (string n in Ships) foreach (bool full in new[] { false, true })
        {
            Run r = Follow(Make(n, full), new Vec3(0f, 0f, -50f), t => t < 20f ? new Vec3(0f, 0f, 20f) : t < 26f ? new Vec3(18f, 0f, 0f) : t < 34f ? new Vec3(-4f, 0f, -12f) : Vec3.Zero, 10f, 5f, 200f);
            Check($"{n}{(full ? " full" : "")} behind one that turns back", r);
        }
    }

    [Test] public void TheTugGetsOutOfTheWayOfAShipComingAtIt()
    {
        foreach (string n in new[] { "Tug", "Clamp" }) foreach (bool full in new[] { false, true }) foreach (float speed in new[] { 5f, 15f, 25f })
        {
            Run r = Follow(Make(n, full), new Vec3(0f, 0f, -55f), t => t < 8f ? new Vec3(0f, 0f, -speed) : Vec3.Zero, 14f, 5f, 100f, alongside: false);
            Check($"{n}{(full ? " full" : "")} with {speed:0} m/s coming at it", r);
        }
    }

    [Test] public void TheTugWithTheGrinderInTowStopsShort()
    {
        foreach (float far in new[] { 150f, 600f })
        {
            Run r = Follow(TugWithTheGrinder(), new Vec3(0f, 0f, -far), t => Vec3.Zero, 10f, 5f, 200f);
            Check($"Tug with the grinder from {far:0}", r, 12f);
            Assert.GreaterOrEqual(r.Settled, 0f);
        }
    }

    [Test] public void AShipWithNoReverseThrustersTurnsRoundToBrake()
    {
        var bare = new ShipDesign();
        foreach (ShipPart p in StarterFleet.TugVessel().Parts)
            if (p.Kind != PartKind.Thruster || p.Facing != new Int3(0, 0, -1)) bare.Place(p.Kind, p.Tier, p.Rotation, p.Origin, out _);
        foreach (float far in new[] { 120f, 500f })
        {
            Run r = Follow(new SimShip(bare, 400f, 400f), new Vec3(0f, 0f, -far), t => Vec3.Zero, 10f, 5f, 200f);
            Check($"Tug without reverse thrusters from {far:0}", r, 12f);
            Assert.IsTrue(r.Turned);
            Assert.GreaterOrEqual(r.Settled, 0f);
        }
    }

    [Test] public void AClampShipWithNoPropellantStillFollowsAndStops()
    {
        Run r = Follow(new SimShip(StarterFleet.ClampVessel(), 100f, 0f), new Vec3(40f, 0f, -200f), t => Vec3.Zero, 10f, 5f, 300f); // photon thrusters ahead and back, nothing sideways
        Check("Clamp on photon thrusters alone", r, 5f);
        Assert.Less(r.Last, 90f);
    }

    [Test] public void MaintainPositionComesBackWithoutFlyingPast()
    {
        foreach (string n in Ships) foreach (bool full in new[] { false, true }) foreach (float far in new[] { 12f, 60f, 400f })
        {
            SimShip ship = Make(n, full);
            var brake = new TravelBrake();
            Vec3 way = new Vec3(0.5f, 0.2f, -0.8f).Normalized;
            ship.Centre = way * far;
            HoldPhase phase = HoldPhase.Holding;
            float past = 0f, t = 0f;
            for (; t < 240f; t += Dt)
            {
                Vec3 to = -ship.Centre;
                phase = HoldRules.Next(phase, to.Magnitude, ship.Velocity.Magnitude);
                if (t > 1f && phase == HoldPhase.Holding) break;
                var s = new FlightState { Velocity = ship.Velocity, Axes = ship.Axes, Positive = ship.Positive, Negative = ship.Negative, Alpha = ship.Alpha };
                Vec3 want = to.Normalized * Math.Min(brake.Toward(s, to, to.Magnitude, true, true), AutopilotMath.MaxSpeed);
                bool face = brake.TailFirst || want.Magnitude > AutopilotMath.FaceSpeed;
                ship.Fly(want, false, face, face ? Axes.Look(brake.TailFirst ? -to : want, ship.Axes.Y) : ship.Axes);
                past = Math.Max(past, -ship.Centre.Dot(way));
            }
            Assert.AreEqual(HoldPhase.Holding, phase, $"{n} from {far:0} m settles");
            Assert.Less(past, 3f, $"{n}{(full ? " full" : "")} from {far:0} m flies past its place");
        }
    }
}
