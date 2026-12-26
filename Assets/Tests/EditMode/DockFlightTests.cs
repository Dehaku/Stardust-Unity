using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>A Dock order flown by the starting ships to Grinder 1's arms, from all round it, with real thrust, Mass and hulls: planner, flight and the arms' pull as the game runs them.</summary>
public class DockFlightTests
{
    const float Dt = SimShip.Dt;

    /// <summary>The ship docked to, with whatever is already docked to it.</summary>
    public sealed class Target
    {
        public SimShip Ship;
        public readonly List<HullBox> Hull = new List<HullBox>();
        public readonly List<ShipPart> Free = new List<ShipPart>();
    }

    public static Target Grinder(bool tug, bool clampOne, bool clampTwo)
    {
        ShipDesign g = StarterFleet.GrinderVessel(), t = StarterFleet.TugVessel(), one = StarterFleet.ClampVessel(), two = StarterFleet.SecondClampVessel();
        StarterFleet.DockedArrangement(g, one, t, out DockLinkData tugLink, out DockLinkData oneLink);
        DockLinkData twoLink = StarterFleet.SecondClampLink(g, two);
        var target = new Target { Ship = new SimShip(g, 300f, 0f) };
        target.Hull.AddRange(target.Ship.Hull);
        foreach (ShipPart p in g.Parts) if (p.Kind == PartKind.DockingArm) target.Free.Add(p);
        void Taken(bool there, ShipDesign d, DockLinkData l, Int3 arm)
        {
            if (!there) return;
            DockHull.Add(d, new DockPose(Rot24.FromIndex(l.rot), new Vec3(l.tx, l.ty, l.tz)), target.Hull);
            target.Free.RemoveAll(p => p.Origin == arm);
        }
        Taken(tug, t, tugLink, StarterFleet.GrinderRearArm);
        Taken(clampOne, one, oneLink, StarterFleet.GrinderFlankArm);
        Taken(clampTwo, two, twoLink, StarterFleet.GrinderLeftArm);
        target.Ship.Hull.Clear(); target.Ship.Hull.AddRange(target.Hull);
        return target;
    }

    struct Result { public bool Docked, Chosen; public float Seconds, Deepest; public string Why; public DockChoice Choice; }

    static Result Dock(ShipDesign design, float cargo, float propellant, Vec3 from, Axes facing, Target target, Vec3 drift = default, Vec3 spin = default, List<DockObstacle> others = null, float limit = 240f, bool print = false)
    {
        var ship = new SimShip(design, cargo, propellant) { Axes = facing, Centre = target.Ship.Centre + from };
        target.Ship.Velocity = drift; target.Ship.Spin = spin;
        var arms = new List<ShipPart>();
        foreach (ShipPart p in design.Parts) if (p.Kind == PartKind.DockingArm) arms.Add(p);
        var planner = new DockPlanner();
        var flight = new DockFlight();
        var result = new Result();
        Vec3 Here() => target.Ship.Axes.In(ship.Centre - target.Ship.Origin);
        result.Chosen = planner.Choose(ship.Hull, ship.Stats.Com, arms, Here(), target.Hull, target.Free, others, null, out DockChoice choice, out result.Why);
        result.Choice = choice;
        if (!result.Chosen) return result;
        flight.Take(choice, target.Hull, planner.Around);
        float reach = Math.Max(DockRules.Reach(choice.Mine.Tier), DockRules.Reach(choice.Theirs.Tier));
        for (float t = 0f; t < limit; t += Dt)
        {
            Axes o = target.Ship.Axes;
            var s = new FlightState { Velocity = ship.Velocity, Axes = ship.Axes, Positive = ship.Positive, Negative = ship.Negative, Alpha = ship.Alpha };
            flight.Step(s, ship.Centre - target.Ship.Origin, o, target.Ship.VelocityAt(ship.Centre), reach, out FlightWish wish);

            // The arms, as DockGroups.PullAndLock.
            Vec3 pull = Vec3.Zero, twist = Vec3.Zero;
            Vec3 mine = ship.Point(DockRules.FaceCentre(choice.Mine)), theirs = target.Ship.Point(DockRules.FaceCentre(choice.Theirs));
            Axes wanted = Axes.Join(o, Axes.Of(choice.Pose.Rotation));
            Vec3 error = theirs - mine, turn = ship.Axes.Out(ship.Axes.TurnTo(wanted));
            if (flight.Stage == DockStage.GoingIn && error.Magnitude <= reach)
            {
                Vec3 speed = ship.VelocityAt(mine) - target.Ship.VelocityAt(mine), turning = ship.Spin - target.Ship.Spin;
                if (DockRules.CanLock(error.Magnitude, turn.Magnitude * 57.29578f, speed.Magnitude) && turning.Magnitude < DockRules.LockSpin) { result.Docked = true; result.Seconds = t; return result; }
                pull = DockRules.Pull(error, speed); twist = DockRules.Twist(turn, turning);
            }
            float deep = ship.Contact(target.Ship, out Vec3 force, out Vec3 torque);
            result.Deepest = Math.Max(result.Deepest, deep);
            ship.Fly(wish.Velocity, wish.EachAxis, wish.HasFacing, wish.Facing, pull, twist, force, torque);
            target.Ship.Centre += target.Ship.Velocity * Dt;
            target.Ship.Turn(target.Ship.Spin * Dt);
            if (print && ((int)(t / Dt)) % 100 == 0) Console.WriteLine($"  t {t:0} {flight.Stage} left {flight.Left:0.0} at {Here()} v {ship.Velocity.Magnitude:0.0} angle {turn.Magnitude * 57.3f:0} deep {deep:0.00}");
        }
        result.Seconds = limit;
        return result;
    }

    public static readonly (string name, Vec3 from)[] Starts =
    {
        ("behind", new Vec3(0f, 0f, -45f)), ("in front", new Vec3(2f, 1f, 45f)), ("above", new Vec3(1f, 45f, 0f)), ("below", new Vec3(-2f, -40f, 3f)),
        ("right", new Vec3(45f, 3f, 5f)), ("left", new Vec3(-45f, -3f, 5f)), ("a corner", new Vec3(-25f, 25f, 25f)), ("near, behind", new Vec3(4f, 3f, -17f)), ("far", new Vec3(300f, 40f, -250f)),
    };

    public static IEnumerable<(string, Axes)> Facings()
    {
        yield return ("level", Axes.Identity);
        yield return ("backward", Axes.Look(new Vec3(0f, 0f, -1f), new Vec3(0f, 1f, 0f)));
        yield return ("rolled", Axes.Look(new Vec3(0.6f, 0.5f, 0.4f), new Vec3(0.8f, -0.3f, 0.2f)));
    }

    static void All(string who, Func<ShipDesign> design, Func<Target> target, Int3? arm)
    {
        float slowest = 0f, deepest = 0f; string bad = "";
        var cases = new List<(float cargo, string place, Vec3 from, string way, Axes facing)>();
        foreach (float cargo in new[] { 60f, 480f })
            foreach ((string place, Vec3 from) in Starts)
                foreach ((string way, Axes facing) in Facings()) cases.Add((cargo, place, from, way, facing));
        int runs = cases.Count;
        var results = new Result[runs];
        // Each flight has its own ship, target, planner and pilot, so they can fly on all the cores at once.
        System.Threading.Tasks.Parallel.For(0, runs, i => results[i] = Dock(design(), cases[i].cargo, cases[i].cargo, cases[i].from, cases[i].facing, target()));
        for (int i = 0; i < runs; i++)
        {
            Result r = results[i];
            string flown = cases[i].place + " " + cases[i].way;
            slowest = Math.Max(slowest, r.Seconds); deepest = Math.Max(deepest, r.Deepest);
            if (!r.Docked || r.Deepest > 0.05f) bad += $"\n  {who} cargo {cases[i].cargo:0} from {flown}: docked {r.Docked} in {r.Seconds:0} s, hulls {r.Deepest:0.00} m into each other {r.Why}";
            else if (arm.HasValue && r.Choice.Theirs.Origin != arm.Value) bad += $"\n  {who} from {flown}: went to the arm at {r.Choice.Theirs.Origin}";
        }
        Console.WriteLine($"{who}: {runs} runs, slowest {slowest:0} s, deepest touch {deepest:0.000} m{bad}");
        Assert.AreEqual("", bad);
    }

    [Test] public void ClampTwoDocksWithTheGrinder() => All("Clamp 2", StarterFleet.SecondClampVessel, () => Grinder(true, true, false), StarterFleet.GrinderLeftArm);
    [Test] public void ClampOneDocksWithTheGrinder() => All("Clamp 1", StarterFleet.ClampVessel, () => Grinder(true, false, true), StarterFleet.GrinderFlankArm);
    [Test] public void TheTugDocksWithTheGrinder() => All("Tug 1", StarterFleet.TugVessel, () => Grinder(false, true, true), StarterFleet.GrinderRearArm);
    [Test] public void AClampShipDocksWithTheGrinderAlone() => All("Clamp 2, all arms free", StarterFleet.SecondClampVessel, () => Grinder(false, false, false), null);

    [Test] public void DocksWithAGrinderThatDriftsAndTurnsSlowly()
    {
        foreach ((string place, Vec3 from) in Starts)
        {
            Result r = Dock(StarterFleet.SecondClampVessel(), 360f, 360f, from, Axes.Identity, Grinder(true, true, false), new Vec3(3f, -1f, 2f), new Vec3(0.01f, 0.03f, 0f));
            Assert.IsTrue(r.Docked, place); Assert.Less(r.Deepest, 0.05f, place + ": hulls touch");
        }
    }

    [Test] public void AShipInTheWayOfAnArmIsNamedAndAnotherArmIsUsed()
    {
        // Something parked right off the left arm.
        var parked = new List<DockObstacle> { new DockObstacle(new Vec3(-7f, 2.5f, 3.5f), 3.5f, "Clamp 1") };
        Result only = Dock(StarterFleet.SecondClampVessel(), 60f, 60f, new Vec3(-40f, 0f, 0f), Axes.Identity, Grinder(true, true, false), others: parked);
        Assert.IsFalse(only.Chosen); Assert.AreEqual("Clamp 1", only.Why);
        Result other = Dock(StarterFleet.SecondClampVessel(), 60f, 60f, new Vec3(-40f, 0f, 0f), Axes.Identity, Grinder(true, false, false), others: parked);
        Assert.IsTrue(other.Docked); Assert.AreEqual(StarterFleet.GrinderFlankArm, other.Choice.Theirs.Origin); Assert.Less(other.Deepest, 0.05f);
    }

    [Test] public void APairOfArmsWhoseHullsWouldOverlapIsNeverPicked()
    {
        ShipDesign g = StarterFleet.GrinderVessel(), t = StarterFleet.TugVessel();
        var mine = new List<HullBox>(); DockHull.Add(t, DockPose.Identity, mine);
        ShipPart arm = g.PartAt(StarterFleet.GrinderRearArm), own = t.PartAt(StarterFleet.TugArmCell);
        // A wall round the arm: nothing fits.
        var theirs = new List<HullBox>(); DockHull.Add(g, DockPose.Identity, theirs);
        theirs.Add(new HullBox(new Vec3(-3f, -3f, -9f), new Vec3(8f, 1f, -5f)));
        Assert.IsFalse(new DockPlanner().Choose(mine, ShipStats.Compute(t).Com, new List<ShipPart> { own }, new Vec3(0f, 0f, -60f), theirs, new List<ShipPart> { arm }, null, null, out _, out string why));
        Assert.IsNull(why, "no room, nothing in the way");
    }

    [Test] public void TheWayRoundABoxGoesByItsCornersAndNeverThroughIt()
    {
        var boxes = new List<HullBox> { new HullBox(new Vec3(-10f, -10f, -10f), new Vec3(10f, 10f, 10f)) };
        var route = new RouteRound();
        Vec3 at = new Vec3(0f, 0f, -30f), to = new Vec3(0f, 0f, 30f);
        float flown = 0f;
        for (int i = 0; i < 10; i++)
        {
            Assert.IsTrue(route.Next(at, to, boxes, out Vec3 next, out bool last));
            Assert.IsFalse(boxes[0].Cuts(at, next));
            flown += (next - at).Magnitude; at = next;
            if (last) break;
        }
        Assert.AreEqual(to, at); Assert.Less(flown, 90f);
        Assert.IsFalse(route.Next(new Vec3(0f, 0f, -30f), Vec3.Zero, boxes, out _, out _), "no way to a place inside it");
    }
}
