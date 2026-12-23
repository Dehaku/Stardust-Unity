using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Removing many parts at once (ShipRemoval), and the cockpit that anchors the ship.</summary>
public class RemovalTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipPart Hull(ShipDesign d, int x, int y = 0, int z = 0)
    {
        ShipPart p = d.Place(PartKind.Hull, Id, new Int3(x, y, z), out string why);
        Assert.IsNotNull(p, why);
        return p;
    }

    /// <summary>A cockpit at x 0 and a row of hulls along +X: the chain's index 1 is at x 1, and so on.</summary>
    static ShipDesign Chain(int hulls, out ShipPart cockpit, out List<ShipPart> row)
    {
        var d = new ShipDesign();
        cockpit = d.Place(PartKind.Cockpit, Id, Int3.Zero);
        row = new List<ShipPart>();
        for (int x = 1; x <= hulls; x++) row.Add(Hull(d, x));
        return d;
    }

    // ------------------------------------------------------------------ ordering

    [Test]
    public void ABatchComesOffOutermostFirst()
    {
        ShipDesign d = Chain(4, out _, out List<ShipPart> row);
        // Given in any order, the chain goes from its far end inward.
        RemovalPlan plan = ShipRemoval.ForSelection(d, new[] { row[1], row[3], row[0], row[2] }, null);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreEqual(new[] { row[3], row[2], row[1], row[0] }, new List<ShipPart>(plan.Parts));
    }

    [Test]
    public void DistanceIsCountedFromWhatStaysNotFromTheCockpit()
    {
        // No cockpit: the two hulls at the near end stay, so the far end is outermost.
        var d = new ShipDesign();
        Hull(d, 0);
        Hull(d, 1);
        ShipPart c = Hull(d, 2), e = Hull(d, 3);
        Assert.AreEqual(new[] { e, c }, ShipRemoval.OutermostFirst(d, new[] { c, e }, null));
    }

    // ------------------------------------------------------------------ Shift: the dependents

    [Test]
    public void ShiftTakesTheAimedPartAndEverythingOutboardOfIt()
    {
        ShipDesign d = Chain(5, out ShipPart cockpit, out List<ShipPart> row);
        ShipPart branch = Hull(d, 1, 1); // a side stub off the first hull: stays
        RemovalPlan plan = ShipRemoval.WithDependents(d, row[2], null); // the hull at x 3
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreEqual(3, plan.Count, "the hull at x 3 and the two beyond it");
        Assert.AreEqual(new[] { row[4], row[3], row[2] }, new List<ShipPart>(plan.Parts));
        CollectionAssert.DoesNotContain(plan.Parts, cockpit);
        CollectionAssert.DoesNotContain(plan.Parts, branch);
    }

    [Test]
    public void ShiftOnALeafTakesOnlyThatPart()
    {
        ShipDesign d = Chain(3, out _, out List<ShipPart> row);
        RemovalPlan plan = ShipRemoval.WithDependents(d, row[2], null);
        Assert.AreEqual(new[] { row[2] }, new List<ShipPart>(plan.Parts));
    }

    [Test]
    public void ShiftSkipsPartsAlreadyQueuedAndRefusesAQueuedPart()
    {
        ShipDesign d = Chain(4, out _, out List<ShipPart> row);
        var queued = new List<ShipPart> { row[3] };
        RemovalPlan plan = ShipRemoval.WithDependents(d, row[1], queued);
        Assert.AreEqual(new[] { row[2], row[1] }, new List<ShipPart>(plan.Parts), "the queued one is already going");
        Assert.IsFalse(ShipRemoval.WithDependents(d, row[3], queued).Allowed);
    }

    // ------------------------------------------------------------------ the anchor

    /// <summary>A piece with the cockpit and one hull, a bridge hull, and a heavier piece of three hulls beyond it.</summary>
    static ShipDesign TwoPieces(bool withCockpit, out ShipPart bridge, out ShipPart lightEnd, out ShipPart heavyStart)
    {
        var d = new ShipDesign();
        lightEnd = withCockpit ? d.Place(PartKind.Cockpit, Id, Int3.Zero) : Hull(d, 0);
        Hull(d, 1);
        bridge = Hull(d, 2);
        heavyStart = Hull(d, 3);
        Hull(d, 4);
        Hull(d, 5);
        return d;
    }

    [Test]
    public void TheHeaviestPieceIsTheAnchorEvenWhenTheCockpitIsOnTheOther()
    {
        // A cockpit perched on the end of an arm must not keep the arm and throw away the ship.
        ShipDesign d = TwoPieces(true, out ShipPart bridge, out ShipPart cockpit, out ShipPart heavyStart);
        List<List<ShipPart>> groups = d.ConnectedGroupsWithout(new[] { bridge });
        Assert.AreEqual(2, groups.Count);
        CollectionAssert.Contains(groups[0], heavyStart);
        CollectionAssert.Contains(groups[1], cockpit);

        RemovalPlan plan = ShipRemoval.WithDependents(d, bridge, null);
        Assert.AreEqual(3, plan.Count, "the bridge and the light piece with the cockpit go");
        CollectionAssert.Contains(plan.Parts, cockpit);
        CollectionAssert.DoesNotContain(plan.Parts, heavyStart);
    }

    [Test]
    public void OnATieThePieceWithTheCockpitIsTheAnchor()
    {
        // cockpit, hull | bridge | hull, hull: both ends weigh 20.
        var d = new ShipDesign();
        ShipPart cockpit = d.Place(PartKind.Cockpit, Id, Int3.Zero);
        Hull(d, 1);
        ShipPart bridge = Hull(d, 2);
        ShipPart far = Hull(d, 3);
        Hull(d, 4);
        List<List<ShipPart>> groups = d.ConnectedGroupsWithout(new[] { bridge });
        Assert.AreEqual(ShipDesign.GroupMass(groups[0]), ShipDesign.GroupMass(groups[1]));
        CollectionAssert.Contains(groups[0], cockpit);
        CollectionAssert.Contains(groups[1], far);
    }

    [Test]
    public void WithoutACockpitTheHeaviestPieceIsTheAnchor()
    {
        ShipDesign d = TwoPieces(false, out ShipPart bridge, out ShipPart lightEnd, out ShipPart heavyStart);
        List<List<ShipPart>> groups = d.ConnectedGroupsWithout(new[] { bridge });
        CollectionAssert.Contains(groups[0], heavyStart);
        CollectionAssert.Contains(groups[1], lightEnd);

        RemovalPlan plan = ShipRemoval.WithDependents(d, bridge, null);
        Assert.AreEqual(3, plan.Count, "the bridge and the lighter piece go");
        CollectionAssert.Contains(plan.Parts, lightEnd);
        CollectionAssert.DoesNotContain(plan.Parts, heavyStart);
    }

    [Test]
    public void WhenDamageSplitsTheShipTheHeaviestPieceStaysEvenWithoutTheCockpit()
    {
        ShipDesign d = TwoPieces(true, out ShipPart bridge, out _, out ShipPart heavyStart);
        var b = new ShipBuilder(d);
        List<ShipDesign> pieces = b.Destroy(bridge);
        Assert.AreEqual(1, pieces.Count);
        Assert.AreSame(heavyStart, b.Design.PartAt(heavyStart.Origin), "the heavy piece is still the ship");
        Assert.IsNull(b.Design.Find(PartKind.Cockpit), "the cockpit broke off with the light piece");
        Assert.AreEqual(3, b.Design.Count);
        Assert.AreEqual(2, pieces[0].Count);
    }

    [Test]
    public void WithoutACockpitDamageStillKeepsTheHeaviest()
    {
        ShipDesign d = TwoPieces(false, out ShipPart bridge, out _, out ShipPart heavyStart);
        var b = new ShipBuilder(d);
        b.Destroy(bridge);
        Assert.AreSame(heavyStart, b.Design.PartAt(heavyStart.Origin));
        Assert.AreEqual(3, b.Design.Count);
    }

    [Test]
    public void TheCockpitCanGoWhenTheRestStaysOnePiece()
    {
        ShipDesign d = Chain(3, out ShipPart cockpit, out _);
        RemovalPlan plan = ShipRemoval.WithDependents(d, cockpit, null);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreEqual(new[] { cockpit }, new List<ShipPart>(plan.Parts), "the hulls are one piece, so they stay");
    }

    // ------------------------------------------------------------------ the rules

    [Test]
    public void NoBatchRemovesEveryPart()
    {
        ShipDesign d = Chain(3, out _, out _);
        RemovalPlan all = ShipRemoval.ForSelection(d, d.Parts, null);
        Assert.IsFalse(all.Allowed);
        StringAssert.Contains("every part", all.Reason);
        Assert.AreEqual(0, all.Count);

        var lone = new ShipDesign();
        ShipPart only = lone.Place(PartKind.Cockpit, Id, Int3.Zero);
        Assert.IsFalse(ShipRemoval.WithDependents(lone, only, null).Allowed);
        Assert.IsFalse(ShipRemoval.ForSelection(lone, new[] { only }, null).Allowed);
    }

    [Test]
    public void AllButOneIsFineEvenWhenTheOneIsNotTheCockpit()
    {
        ShipDesign d = Chain(3, out ShipPart cockpit, out List<ShipPart> row);
        // The cockpit may go along with the rest when something else remains.
        RemovalPlan plan = ShipRemoval.ForSelection(d, new[] { cockpit, row[0], row[1] }, null);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreEqual(3, plan.Count);
    }

    [Test]
    public void ASelectionThatWouldLeaveTheShipInPiecesIsRefused()
    {
        ShipDesign d = Chain(4, out _, out List<ShipPart> row);
        RemovalPlan plan = ShipRemoval.ForSelection(d, new[] { row[1] }, null); // the middle of the chain
        Assert.IsFalse(plan.Allowed);
        StringAssert.Contains("split", plan.Reason);
        Assert.IsTrue(ShipRemoval.ForSelection(d, new[] { row[1], row[2], row[3] }, null).Allowed, "the whole arm beyond the first hull");
    }

    [Test]
    public void ASelectionCountsWhatIsAlreadyQueued()
    {
        ShipDesign d = Chain(4, out _, out List<ShipPart> row);
        var queued = new List<ShipPart> { row[3] };
        Assert.IsTrue(ShipRemoval.ForSelection(d, new[] { row[2] }, queued).Allowed, "the end is already going, so this is the new end");
        Assert.IsFalse(ShipRemoval.ForSelection(d, new[] { row[1] }, queued).Allowed, "it would cut off the hull at x 3");
        RemovalPlan again = ShipRemoval.ForSelection(d, new[] { row[3] }, queued);
        Assert.IsFalse(again.Allowed);
        StringAssert.Contains("Already queued", again.Reason);
    }

    [Test]
    public void ABatchNeverSplitsTheShipAtAnyStep()
    {
        // The starter ship: take the grinder and everything cut off with it, one part at a time in the plan's order.
        ShipDesign d = StarterShip.Create();
        int before = d.Count;
        RemovalPlan plan = ShipRemoval.WithDependents(d, d.Find(PartKind.Grinder), null);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.Greater(plan.Count, 8, "the grinder and the thrusters on its flanks");
        CollectionAssert.DoesNotContain(plan.Parts, d.Find(PartKind.Cockpit));
        foreach (ShipPart p in plan.Parts)
        {
            Assert.IsTrue(d.CanRemove(p, out string why), $"{p} came off while it still held something on: {why}");
            Assert.IsTrue(d.Remove(p, out _));
            Assert.IsTrue(d.IsConnected(), $"split after {p}");
        }
        Assert.AreEqual(before - plan.Count, d.Count);
        Assert.IsNotNull(d.Find(PartKind.Cockpit));
    }

    [Test]
    public void ABoxSelectionAlsoComesOffWithoutEverSplittingTheShip()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart a = d.Find(PartKind.Cockpit), b = d.Find(PartKind.SolarGenerator);
        RemovalPlan plan = ShipRemoval.ForSelection(d, SelectionTests.Pick(d, a, b), null);
        Assert.IsTrue(plan.Allowed, plan.Reason);
        foreach (ShipPart p in plan.Parts)
        {
            Assert.IsTrue(d.Remove(p, out string why), why);
            Assert.IsTrue(d.IsConnected());
        }
    }

    // ------------------------------------------------------------------ queueing and drones

    [Test]
    public void TheBatchIsQueuedOutermostFirstAndTheDronesNeverSplitTheShip()
    {
        var supply = new BuildersFakeSupply();
        var b = new ShipBuilder(StarterShip.Create(), supply);
        int before = b.Design.Count;
        RemovalPlan plan = b.PlanRemovalWithDependents(b.Design.Find(PartKind.Grinder));
        Assert.IsTrue(plan.Allowed, plan.Reason);
        Assert.AreEqual(plan.Count, b.Remove(plan, null));
        for (int i = 0; i < plan.Count; i++) Assert.AreSame(plan.Parts[i], b.Queue.Jobs[i].Part, "queued in the plan's order");

        int ticks = 0;
        while (b.Queue.Jobs.Count > 0 && ticks++ < 20000)
        {
            b.Queue.Update(0.05f, true);
            Assert.IsTrue(b.Design.IsConnected(), "split at tick " + ticks);
        }
        Assert.AreEqual(0, b.Queue.Jobs.Count, "all done");
        Assert.AreEqual(before - plan.Count, b.Design.Count);
        int home = 0;
        foreach (PartDef def in PartDef.All) home += supply.Count(def.Kind);
        Assert.AreEqual(plan.Count, home, "every part taken off went back to the supply when its drone docked");
        Assert.AreEqual(1, supply.Count(PartKind.Grinder));
    }

    [Test]
    public void ScaffoldsInABatchAreCancelledAndRefundedAtOnce()
    {
        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, 2);
        ShipDesign d = Chain(1, out _, out _);
        var b = new ShipBuilder(d, supply);
        ShipPart s1 = b.Place(PartKind.Hull, Id, new Int3(2, 0, 0), out _);
        ShipPart s2 = b.Place(PartKind.Hull, Id, new Int3(3, 0, 0), out _);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));

        RemovalPlan plan = b.PlanRemoval(new[] { s1, s2 });
        var cancelled = new List<ShipPart>();
        Assert.AreEqual(0, b.Remove(plan, cancelled), "nothing for a drone to do");
        Assert.AreEqual(new[] { s2, s1 }, cancelled);
        Assert.AreEqual(2, supply.Count(PartKind.Hull));
        Assert.AreEqual(2, d.Count);
        Assert.AreEqual(0, b.Queue.Jobs.Count);
    }

    [Test]
    public void AScaffoldHoldingBatchPartsOnIsTakenOffByADroneNotCancelledAtOnce()
    {
        ShipDesign d = Chain(1, out _, out _);
        ShipPart scaffold = Hull(d, 2);
        scaffold.Built = false;
        ShipPart tip = Hull(d, 3); // built, beyond the scaffold
        var b = new ShipBuilder(d);
        RemovalPlan plan = b.PlanRemoval(new[] { scaffold, tip });
        Assert.IsTrue(plan.Allowed, plan.Reason);
        var cancelled = new List<ShipPart>();
        Assert.AreEqual(2, b.Remove(plan, cancelled), "cancelling the scaffold now would cut the tip off");
        Assert.AreEqual(0, cancelled.Count);

        int ticks = 0;
        while (b.Queue.Jobs.Count > 0 && ticks++ < 4000)
        {
            b.Queue.Update(0.05f, true);
            Assert.IsTrue(d.IsConnected(), "split at tick " + ticks);
        }
        Assert.AreEqual(2, d.Count);
    }

    // ------------------------------------------------------------------ the cockpit

    [Test]
    public void TheCockpitIsOneUniqueCellThatHoldsADrone()
    {
        PartDef def = PartDef.Of(PartKind.Cockpit);
        Assert.AreEqual(1, def.Cells);
        Assert.IsTrue(def.Unique);
        Assert.AreEqual(37.5f, def.Price, 0.1f);
        Assert.AreEqual(10f, def.BuildSeconds);
        Assert.AreEqual(1, def.Drones);
        Assert.AreEqual(PartDef.Of(PartKind.BuilderBay).PowerUse / PartDef.Of(PartKind.BuilderBay).Drones * def.Drones, def.PowerUse, "pro rata with a bay's 100 kW for two drones");

        ShipDesign d = Chain(1, out _, out _);
        Assert.IsFalse(d.CanPlace(PartKind.Cockpit, Id, new Int3(2, 0, 0), out string why));
        StringAssert.Contains("Only one", why);
    }

    [Test]
    public void TheCockpitCountsAsADroneDock()
    {
        ShipDesign d = Chain(1, out _, out _);
        var q = new BuilderQueue(d);
        Assert.IsTrue(q.HasBay);
        Assert.AreEqual(1, q.DroneCount);
        d.Place(PartKind.BuilderBay, Id, new Int3(2, 0, 0));
        Assert.AreEqual(3, q.DroneCount);
        Assert.AreEqual(3, PartDef.Of(PartKind.Cockpit).Drones + PartDef.Of(PartKind.BuilderBay).Drones);
    }

    [Test]
    public void ACockpitOnItsOwnBuildsAndDrawsHalfABaysPower()
    {
        ShipDesign d = Chain(1, out ShipPart cockpit, out _);
        ShipPart scaffold = Hull(d, 2);
        scaffold.Built = false;
        var q = new BuilderQueue(d);
        q.QueueBuild(scaffold);
        q.Update(0.05f, true);
        Assert.AreEqual(cockpit.Id, q.Jobs[0].BayId, "the cockpit's drone took the job");
        Assert.AreEqual(1, q.DronesBusy);
        Assert.AreEqual(50f, q.PowerDraw, 1e-3f);

        // Each drone out draws 50 kW (tiers: it was 100 kW a bay however many were out, until a bay could hold many more drones).
        ShipDesign e = new ShipDesign();
        e.Place(PartKind.Hull, Id, Int3.Zero);
        e.Place(PartKind.BuilderBay, Id, new Int3(1, 0, 0));
        ShipPart s = e.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        s.Built = false;
        var q2 = new BuilderQueue(e);
        q2.QueueBuild(s);
        q2.Update(0.05f, true);
        Assert.AreEqual(50f, q2.PowerDraw, 1e-3f);
        ShipPart s2 = e.Place(PartKind.Hull, Id, new Int3(3, 0, 0));
        s2.Built = false;
        q2.QueueBuild(s2);
        q2.Update(0.05f, true);
        Assert.AreEqual(100f, q2.PowerDraw, 1e-3f, "two drones out");
    }

    [Test]
    public void TheStarterShipHasACockpit()
    {
        ShipDesign d = StarterShip.Create();
        Assert.AreEqual(1, d.CountOf(PartKind.Cockpit));
        Assert.IsTrue(d.IsConnected());
        Assert.AreEqual(3, new BuilderQueue(d).DroneCount);
        Assert.AreEqual(0, ShipStats.Compute(d).BlockedThrusters);
    }

    [Test]
    public void ACockpitIsNotRequiredToFlyOrBuild()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, Int3.Zero);
        d.Place(PartKind.Gyroscope, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Thruster, Rot24.Facing(new Int3(0, 0, 1)), new Int3(0, 0, -1));
        d.Place(PartKind.BuilderBay, Id, new Int3(0, 1, 0));
        ShipStats s = ShipStats.Compute(d);
        Assert.Greater(s.ThrustCapacity[ShipDirs.Index(new Int3(0, 0, 1))], 0f);
        Assert.Greater(s.GyroTorque, 0f);
        Assert.IsTrue(new BuilderQueue(d).HasBay);
    }

    [Test]
    public void AnOlderInventoryArrayWithoutTheCockpitLoads()
    {
        var inventory = new PartInventory();
        inventory.Load(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }); // the nine kinds there were
        Assert.AreEqual(1, inventory.Count(PartKind.Hull));
        Assert.AreEqual(9, inventory.Count(PartKind.BuilderBay));
        Assert.AreEqual(0, inventory.Count(PartKind.Cockpit));
        Assert.AreEqual(PartDef.All.Count, inventory.ToArray().Length);
    }

    [Test]
    public void ACockpitSavesAndLoadsByName()
    {
        ShipDesign d = StarterShip.Create();
        ShipDesign loaded = ShipDesign.FromData(d.ToData(), out string error);
        Assert.IsNull(error);
        Assert.AreEqual(1, loaded.CountOf(PartKind.Cockpit));
    }
}
