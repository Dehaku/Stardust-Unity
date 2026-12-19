using System.Collections.Generic;
using NUnit.Framework;

/// <summary>A part inventory for the builders' tests: counts per kind.</summary>
class BuildersFakeSupply : IPartSupply
{
    readonly int[] held = new int[PartDef.All.Count * PartDef.TierCount];
    static int Slot(PartKind kind, int tier) => (int)kind * PartDef.TierCount + tier - 1;
    public int Count(PartKind kind, int tier = 1) => held[Slot(kind, tier)];
    public bool TryTake(PartKind kind, int count = 1, int tier = 1) { if (held[Slot(kind, tier)] < count) return false; held[Slot(kind, tier)] -= count; return true; }
    public void Give(PartKind kind, int count = 1, int tier = 1) => held[Slot(kind, tier)] += count;
}

public class BuilderQueueTests
{
    static readonly Rot24 Id = Rot24.Identity;

    /// <summary>A hull with a Builder bay beside it.</summary>
    static ShipDesign WithBay(out ShipPart bay)
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        bay = d.Place(PartKind.BuilderBay, Id, new Int3(1, 0, 0));
        return d;
    }

    static ShipPart Scaffold(ShipDesign d, PartKind kind, Int3 origin)
    {
        ShipPart p = d.Place(kind, Id, origin);
        Assert.IsNotNull(p);
        p.Built = false;
        return p;
    }

    /// <summary>Runs the queue in 0.05 s steps until done returns true or maxSeconds pass. Returns the seconds run.</summary>
    static float Run(BuilderQueue q, float maxSeconds, System.Func<bool> done, bool powered = true)
    {
        float t = 0f;
        while (t < maxSeconds && !done()) { q.Update(0.05f, powered); t += 0.05f; }
        return t;
    }

    [Test]
    public void AScaffoldIsBuiltAfterItsBuildTimeOnceTheDroneHasFlownOut()
    {
        ShipDesign d = WithBay(out _);
        ShipPart scaffold = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        ShipPart built = null;
        q.Built += p => built = p;
        q.QueueBuild(scaffold);

        float t = Run(q, 60f, () => built != null);
        Assert.AreSame(scaffold, built);
        Assert.IsTrue(scaffold.Built);
        Assert.Greater(t, PartDef.Of(PartKind.Hull).BuildSeconds + BuilderQueue.MinFlightSeconds - 0.1f, "the flight out comes before the work");
        Assert.Less(t, PartDef.Of(PartKind.Hull).BuildSeconds + 5f);
        Assert.AreEqual(1, q.DronesBusy, "the drone is still flying home");
        Run(q, 30f, () => q.Jobs.Count == 0);
        Assert.AreEqual(0, q.DronesBusy);
    }

    [Test]
    public void SolarAndGrinderTakeLongerToBuild()
    {
        Assert.AreEqual(10f, PartDef.Of(PartKind.Hull).BuildSeconds);
        Assert.AreEqual(15f, PartDef.Of(PartKind.SolarGenerator).BuildSeconds);
        Assert.AreEqual(30f, PartDef.Of(PartKind.Grinder).BuildSeconds);

        ShipDesign d = WithBay(out _);
        ShipPart solar = Scaffold(d, PartKind.SolarGenerator, new Int3(-1, -1, 1));
        var q = new BuilderQueue(d);
        bool done = false;
        q.Built += _ => done = true;
        q.QueueBuild(solar);
        float t = Run(q, 60f, () => done);
        Assert.Greater(t, 15f);
        Assert.Less(t, 15f + 6f);
    }

    [Test]
    public void ABayHoldsTwoDronesAndJobsGoFirstInFirstOut()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        Assert.AreEqual(2, bay.Def.Drones);
        ShipPart a = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        ShipPart b = Scaffold(d, PartKind.Hull, new Int3(0, 1, 0));
        ShipPart c = Scaffold(d, PartKind.Hull, new Int3(0, -1, 0));
        var q = new BuilderQueue(d);
        var order = new List<ShipPart>();
        q.Built += order.Add;
        q.QueueBuild(a); q.QueueBuild(b); q.QueueBuild(c);

        q.Update(0.05f, true);
        Assert.AreEqual(2, q.DroneCount);
        Assert.AreEqual(2, q.DronesBusy, "two drones out");
        Assert.AreEqual(1, q.Waiting, "the third job waits for a drone");
        Assert.AreEqual(BuildJobPhase.Waiting, q.Jobs[2].Phase);
        Assert.AreSame(c, q.Jobs[2].Part);
        Assert.AreEqual(1, q.BaysWithDronesOut);

        Run(q, 120f, () => order.Count == 3);
        Assert.AreEqual(3, order.Count);
        Assert.AreSame(c, order[2], "the third job only starts once a drone is back, so it finishes last");
    }

    [Test]
    public void WithoutABayJobsJustWait()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, Int3.Zero);
        ShipPart scaffold = Scaffold(d, PartKind.Hull, new Int3(1, 0, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(scaffold);
        Run(q, 100f, () => false);
        Assert.IsFalse(q.HasBay);
        Assert.AreEqual(0, q.DroneCount);
        Assert.IsFalse(scaffold.Built);
        Assert.AreEqual(1, q.Waiting);
        Assert.AreEqual(0, q.DronesBusy);
    }

    [Test]
    public void ABayStillBeingBuiltDoesNotCount()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, Int3.Zero);
        ShipPart bay = Scaffold(d, PartKind.BuilderBay, new Int3(1, 0, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(bay);
        q.Update(1f, true);
        Assert.IsFalse(q.HasBay, "a scaffold bay has no drones");
        Assert.AreEqual(1, q.Waiting);
    }

    [Test]
    public void WithoutPowerTheDronesLaunchButHoldStill()
    {
        ShipDesign d = WithBay(out _);
        ShipPart scaffold = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(scaffold);
        for (int i = 0; i < 400; i++) q.Update(0.05f, false); // 20 s without power
        Assert.IsFalse(scaffold.Built);
        Assert.AreEqual(1, q.DronesBusy);
        Assert.AreEqual(BuildJobPhase.Outbound, q.Jobs[0].Phase);
        Assert.AreEqual(0f, q.Jobs[0].Elapsed);
        Run(q, 60f, () => scaffold.Built);
        Assert.IsTrue(scaffold.Built, "it carries on when the power is back");
    }

    [Test]
    public void ARemovalTakesHalfTheBuildTimeKeepsThePartMeanwhileAndHandsItOverWhenTheDroneDocks()
    {
        ShipDesign d = WithBay(out _);
        ShipPart hull = d.Place(PartKind.Hull, Id, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        bool takenOff = false, delivered = false;
        q.TakenOff += _ => takenOff = true;
        q.Delivered += _ => delivered = true;
        BuildJob job = q.QueueRemoval(hull);
        Assert.IsNotNull(job);
        Assert.IsTrue(q.IsRemovalQueued(hull));
        Assert.IsNull(q.QueueRemoval(hull), "one job per part");
        CollectionAssert.AreEqual(new[] { hull }, q.QueuedRemovals());

        float t = Run(q, 60f, () => takenOff);
        Assert.Greater(t, 5f);
        Assert.Less(t, 5f + 5f);
        Assert.IsNull(d.PartAt(new Int3(-1, 0, 0)), "off the ship");
        Assert.IsTrue(job.Carrying);
        Assert.IsFalse(delivered, "still on its way home");
        Run(q, 30f, () => delivered);
        Assert.IsTrue(delivered);
        Assert.AreEqual(0, q.DronesBusy);
    }

    [Test]
    public void ARemovalWaitsInPlaceUntilTheDroneHasDoneItsWork()
    {
        ShipDesign d = WithBay(out _);
        ShipPart hull = d.Place(PartKind.Hull, Id, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        q.QueueRemoval(hull);
        for (int i = 0; i < 20; i++) q.Update(0.05f, true); // 1 s: the drone is still on its way
        Assert.AreSame(hull, d.PartAt(new Int3(-1, 0, 0)));
        Assert.IsTrue(hull.Built, "it keeps working");
    }

    [Test]
    public void DroppingAWaitingJobRemovesItAndDroppingAWorkingOneSendsTheDroneHome()
    {
        ShipDesign d = WithBay(out _);
        ShipPart a = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        ShipPart b = Scaffold(d, PartKind.Hull, new Int3(0, 1, 0));
        ShipPart c = Scaffold(d, PartKind.Hull, new Int3(0, -1, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(a); q.QueueBuild(b); q.QueueBuild(c);
        q.Update(0.05f, true);
        q.Drop(c);
        Assert.AreEqual(2, q.Jobs.Count, "the waiting job is simply gone");
        Assert.AreEqual(0, q.Waiting);

        Run(q, 5f, () => q.Jobs[0].Phase == BuildJobPhase.Working);
        q.Drop(a);
        Assert.AreEqual(BuildJobPhase.Returning, q.Jobs[0].Phase);
        Assert.IsTrue(q.Jobs[0].Cancelled);
        for (int i = 0; i < 400; i++) q.Update(0.05f, true);
        Assert.IsFalse(a.Built, "a cancelled scaffold is never built");
        Assert.IsTrue(b.Built, "the other drone carried on");
        Assert.AreEqual(0, q.Jobs.Count);
        Assert.AreEqual(0, q.DronesBusy);
    }

    [Test]
    public void TheNearestBayWithADroneAtHomeTakesTheJob()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(3, 0, 0));
        ShipPart near = d.Place(PartKind.BuilderBay, Id, new Int3(0, 1, 0));
        ShipPart far = d.Place(PartKind.BuilderBay, Id, new Int3(3, 1, 0));
        ShipPart s1 = Scaffold(d, PartKind.Hull, new Int3(0, 2, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(s1);
        q.Update(0.05f, true);
        Assert.AreEqual(near.Id, q.Jobs[0].BayId);
        Assert.AreEqual(4, q.DroneCount);
        Assert.AreEqual(near.Center, q.Jobs[0].Launch);
        Assert.AreNotEqual(far.Id, q.Jobs[0].BayId);
    }

    [Test]
    public void ADroneFliesAnArcFromItsBayToHoverBesideThePart()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        ShipPart scaffold = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        BuildJob job = q.QueueBuild(scaffold);
        q.Update(0.05f, true);
        Assert.AreEqual(bay.Center, job.PathPoint(0f));
        Assert.AreEqual(job.Hover, job.PathPoint(1f));
        Assert.Greater((job.Hover - scaffold.Center).Magnitude, 1f, "it hovers clear of the part");
        Assert.IsFalse(d.IsOccupied(new Int3((int)System.Math.Floor(job.Hover.X), (int)System.Math.Floor(job.Hover.Y), (int)System.Math.Floor(job.Hover.Z))));
    }

    [Test]
    public void ABayThatGoesTakesItsDronesUnfinishedWorkBackToTheQueue()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart bay1 = d.Place(PartKind.BuilderBay, Id, new Int3(1, 0, 0));
        ShipPart bay2 = d.Place(PartKind.BuilderBay, Id, new Int3(0, 1, 0));
        ShipPart scaffold = Scaffold(d, PartKind.Hull, new Int3(-1, 0, 0));
        var q = new BuilderQueue(d);
        q.QueueBuild(scaffold);
        q.Update(0.05f, true);
        int first = q.Jobs[0].BayId;
        d.RemoveParts(new[] { first == bay1.Id ? bay1 : bay2 }); // destroyed
        q.Update(0.05f, true);
        Assert.AreNotEqual(first, q.Jobs[0].BayId, "the other bay's drone takes over");
        Run(q, 60f, () => scaffold.Built);
        Assert.IsTrue(scaffold.Built);
    }

    [Test]
    public void ARemovalThatWouldSplitTheShipIsCaughtAtQueueTimeWithEverythingAlreadyQueued()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        ShipPart e = d.Place(PartKind.Hull, Id, new Int3(3, 0, 0));
        Assert.IsTrue(d.CanRemove(e, out _));
        Assert.IsFalse(d.CanRemove(c, out _));
        Assert.IsTrue(d.CanRemove(c, new List<ShipPart> { e }, out _), "once e is queued, c is a leaf");
        Assert.IsFalse(d.CanRemove(b, new List<ShipPart> { e }, out string why));
        StringAssert.Contains("split", why);
        Assert.IsFalse(d.CanRemove(a, new List<ShipPart> { b, c, e }, out string last));
        StringAssert.Contains("last", last);
    }

    [Test]
    public void ARemovalQueuedBehindAnotherOneWaitsForItsTurnWhenItFinishesFirst()
    {
        // The thruster hangs off c: both removals are fine together, but c cannot go while the thruster is still there.
        var d = new ShipDesign();
        d.Place(PartKind.BuilderBay, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        ShipPart e = d.Place(PartKind.Thruster, Id, new Int3(3, 0, 0));
        var q = new BuilderQueue(d);
        var gone = new List<ShipPart>();
        q.TakenOff += j => gone.Add(j.Part);
        q.QueueRemoval(e);
        q.QueueRemoval(c);
        Run(q, 120f, () => gone.Count == 2);
        CollectionAssert.AreEqual(new[] { e, c }, gone, "the leaf first");
        Assert.AreEqual(2, d.Count);
    }
}

public class ShipBuilderTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipBuilder Starter(IPartSupply supply) => new ShipBuilder(StarterShip.Create(), supply);

    static ShipPart MainThruster(ShipDesign d)
    {
        foreach (ShipPart p in d.Parts) if (p.Kind == PartKind.Thruster && p.Origin.Z == -3) return p;
        return null;
    }

    [Test]
    public void PlacingTakesAPartFromTheSupplyAndNeedsOneOwned()
    {
        var supply = new BuildersFakeSupply();
        ShipBuilder b = Starter(supply);
        var spot = new Int3(5, 3, 0);
        Assert.IsFalse(b.CanPlace(PartKind.Hull, Id, spot, out string why));
        StringAssert.Contains("None owned", why);
        Assert.IsNull(b.Place(PartKind.Hull, Id, spot, out _));

        supply.Give(PartKind.Hull, 1);
        ShipPart part = b.Place(PartKind.Hull, Id, spot, out why);
        Assert.IsNotNull(part, why);
        Assert.IsFalse(part.Built, "a scaffold until a drone builds it");
        Assert.AreEqual(0, supply.Count(PartKind.Hull));
        Assert.IsNotNull(b.Queue.JobFor(part));
    }

    [Test]
    public void AGridRefusalTakesNothingFromTheSupply()
    {
        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, 3);
        ShipBuilder b = Starter(supply);
        Assert.IsNull(b.Place(PartKind.Hull, Id, new Int3(0, 0, 0), out string why)); // overlaps the grinder
        StringAssert.Contains("Overlaps", why);
        Assert.AreEqual(3, supply.Count(PartKind.Hull));
    }

    [Test]
    public void WithNoSupplyPartsAreFree()
    {
        ShipBuilder b = Starter(null);
        Assert.IsNotNull(b.Place(PartKind.Hull, Id, new Int3(5, 3, 0), out _));
    }

    [Test]
    public void CancellingAScaffoldRefundsItWhetherWaitingOrInProgress()
    {
        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, 5);
        ShipBuilder b = Starter(supply);
        ShipPart first = b.Place(PartKind.Hull, Id, new Int3(5, 3, 0), out _);
        ShipPart second = b.Place(PartKind.Hull, Id, new Int3(5, 3, 1), out _);
        b.Place(PartKind.Hull, Id, new Int3(5, 3, 2), out _);
        ShipPart third = b.Place(PartKind.Hull, Id, new Int3(5, 3, 3), out _);
        Assert.AreEqual(1, supply.Count(PartKind.Hull));
        for (int i = 0; i < 100; i++) b.Queue.Update(0.05f, true); // 5 s: three drones (the bay's two and the cockpit's) are out and working, the fourth job waits
        Assert.AreEqual(1, b.Queue.Waiting);
        Assert.IsTrue(b.Queue.Jobs[0].HasDrone);

        Assert.AreEqual(RemoveOutcome.Cancelled, b.Remove(third, out _), "a waiting scaffold");
        Assert.AreEqual(2, supply.Count(PartKind.Hull));
        Assert.AreEqual(RemoveOutcome.Cancelled, b.Remove(second, out _), "one a drone is working on");
        Assert.AreEqual(3, supply.Count(PartKind.Hull));
        Assert.IsNull(b.Design.PartAt(new Int3(5, 3, 1)));
        Assert.AreEqual(0, b.Queue.Waiting);
        Assert.IsFalse(first.Built);
    }

    [Test]
    public void RemovingABuiltPartQueuesADroneAndTheSupplyGetsItBackOnlyWhenTheDroneDocks()
    {
        var supply = new BuildersFakeSupply();
        ShipBuilder b = Starter(supply);
        ShipPart thruster = MainThruster(b.Design);
        Assert.AreEqual(RemoveOutcome.Queued, b.Remove(thruster, out _));
        Assert.AreSame(thruster, b.Design.PartAt(thruster.Origin), "stays in place until a drone has taken it off");
        Assert.AreEqual(RemoveOutcome.Refused, b.Remove(thruster, out string why));
        StringAssert.Contains("Already", why);
        Assert.AreEqual(0, supply.Count(PartKind.Thruster));

        bool off = false;
        b.Queue.TakenOff += _ => off = true;
        for (int i = 0; i < 2000 && !off; i++) b.Queue.Update(0.05f, true);
        Assert.IsTrue(off);
        Assert.IsNull(b.Design.PartAt(thruster.Origin));
        Assert.AreEqual(0, supply.Count(PartKind.Thruster), "the drone is still carrying it");
        for (int i = 0; i < 2000 && supply.Count(PartKind.Thruster) == 0; i++) b.Queue.Update(0.05f, true);
        Assert.AreEqual(1, supply.Count(PartKind.Thruster));
    }

    [Test]
    public void TheNoSplitAndNotLastChecksApplyWhenYouQueueARemoval()
    {
        ShipBuilder b = Starter(null);
        Assert.AreEqual(RemoveOutcome.Refused, b.Remove(b.Design.Find(PartKind.Grinder), out string why));
        StringAssert.Contains("split", why);

        var one = new ShipDesign();
        one.Place(PartKind.Hull, Id, Int3.Zero);
        var alone = new ShipBuilder(one, null);
        Assert.AreEqual(RemoveOutcome.Refused, alone.Remove(one.Parts[0], out why));
        StringAssert.Contains("last", why);
    }

    [Test]
    public void ADestroyedPartIsLostWithNoRefund()
    {
        var supply = new BuildersFakeSupply();
        ShipBuilder b = Starter(supply);
        ShipPart thruster = MainThruster(b.Design);
        List<ShipDesign> pieces = b.Destroy(thruster);
        Assert.IsNotNull(pieces);
        Assert.AreEqual(0, pieces.Count, "a leaf breaks nothing off");
        Assert.AreEqual(0, supply.Count(PartKind.Thruster));
        Assert.IsNull(b.Design.PartAt(thruster.Origin));
    }

    [Test]
    public void TheLastPartIsNeverDestroyed()
    {
        var d = new ShipDesign();
        ShipPart only = d.Place(PartKind.Hull, Id, Int3.Zero);
        var b = new ShipBuilder(d, null);
        Assert.IsNull(b.Destroy(only));
        Assert.AreEqual(1, d.Count);
    }

    [Test]
    public void DestroyingTheLinkSplitsTheShipAndTheSmallPieceBreaksOff()
    {
        var d = new ShipDesign();
        ShipPart grinder = d.Place(PartKind.Grinder, Id, new Int3(0, 0, 0));
        ShipPart h1 = d.Place(PartKind.Hull, Id, new Int3(5, 2, 2));
        ShipPart h2 = d.Place(PartKind.Hull, Id, new Int3(6, 2, 2));
        d.Place(PartKind.Hull, Id, new Int3(7, 2, 2));
        var b = new ShipBuilder(d, null);
        List<ShipDesign> pieces = b.Destroy(h1);
        Assert.AreEqual(1, pieces.Count);
        Assert.AreEqual(2, pieces[0].Count);
        Assert.AreSame(h2, pieces[0].PartAt(new Int3(6, 2, 2)));
        Assert.AreEqual(1, d.Count);
        Assert.AreSame(grinder, d.Parts[0]);
        Assert.IsNull(d.PartAt(new Int3(6, 2, 2)), "its cells are free again");
        Assert.AreEqual(20f, ShipStats.Compute(pieces[0]).Mass, 1e-3f);
    }

    [Test]
    public void ThePieceWithTheMostMassKeepsTheShipEvenIfItHasFewerParts()
    {
        // The grinder and a hull (1,260) on one side of the link; three hulls (30) on the other.
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(5, 2, 2));
        d.Place(PartKind.Grinder, Id, new Int3(0, 0, 0));
        ShipPart link = d.Place(PartKind.Hull, Id, new Int3(6, 2, 2));
        d.Place(PartKind.Hull, Id, new Int3(7, 2, 2));
        d.Place(PartKind.Hull, Id, new Int3(8, 2, 2));
        d.Place(PartKind.Hull, Id, new Int3(9, 2, 2));
        var b = new ShipBuilder(d, null);
        List<ShipDesign> pieces = b.Destroy(link);
        Assert.AreEqual(1, pieces.Count);
        Assert.AreEqual(3, pieces[0].Count);
        Assert.AreEqual(2, d.Count);
        Assert.IsNotNull(d.Find(PartKind.Grinder), "the heavy end is still the ship");
    }

    [Test]
    public void ConnectedGroupsAreListedHeaviestFirstAndScaffoldsWeighNothing()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart storage = d.Place(PartKind.StorageBay, Id, new Int3(1, 1, 0));
        d.Place(PartKind.Thruster, Id, new Int3(1, 2, 0));
        d.RemoveParts(new[] { d.PartAt(new Int3(1, 0, 0)) });
        List<List<ShipPart>> groups = d.ConnectedGroups();
        Assert.AreEqual(2, groups.Count);
        Assert.AreEqual(2, groups[0].Count, "storage bay and thruster: 20 Mass against 10");
        Assert.AreSame(storage, groups[0][0]);
        Assert.AreEqual(20f, ShipDesign.GroupMass(groups[0]), 1e-4f);
        groups[0][1].Built = false;
        Assert.AreEqual(10f, ShipDesign.GroupMass(groups[0]), 1e-4f);
    }

    [Test]
    public void SplittingKeepsEveryOtherPartAndTheShipHasNoGrinder()
    {
        ShipBuilder b = Starter(null);
        int before = b.Design.Count;
        List<ShipDesign> pieces = b.Destroy(b.Design.Find(PartKind.Grinder));
        Assert.IsNotNull(pieces);
        int total = b.Design.Count;
        foreach (ShipDesign piece in pieces) { total += piece.Count; Assert.IsTrue(piece.IsConnected()); }
        Assert.AreEqual(before - 1, total, "nothing lost but the grinder");
        Assert.AreEqual(1, b.Design.ConnectedGroups().Count);
        Assert.IsTrue(b.Design.IsConnected());
        Assert.IsNull(b.Design.Find(PartKind.Grinder), "if the grinder is lost, the ship just has no grinder");
    }

    [Test]
    public void ALoadedScaffoldGetsItsDroneJobBack()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart scaffold = d.Place(PartKind.Hull, Id, new Int3(5, 3, 0));
        scaffold.Built = false;
        ShipDesign loaded = ShipDesign.FromData(d.ToData(), out string error);
        Assert.IsNull(error);
        var b = new ShipBuilder(loaded, null);
        b.QueueScaffolds();
        Assert.AreEqual(1, b.Queue.Jobs.Count);
        Assert.IsFalse(b.Queue.Jobs[0].Part.Built);
        b.QueueScaffolds();
        Assert.AreEqual(1, b.Queue.Jobs.Count, "not queued twice");
    }

    [Test]
    public void AnOlderShipWithoutABayGetsOne()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Grinder, Id, Int3.Zero);
        StarterShip.EnsureBay(d);
        Assert.AreEqual(1, d.CountOf(PartKind.BuilderBay));
        StarterShip.EnsureBay(d);
        Assert.AreEqual(1, d.CountOf(PartKind.BuilderBay));
        Assert.IsTrue(d.IsConnected());
    }

    [Test]
    public void TheStarterShipHasABuilderBayAndACockpitWithThreeDrones()
    {
        ShipDesign d = StarterShip.Create();
        var q = new BuilderQueue(d);
        Assert.IsTrue(q.HasBay);
        Assert.AreEqual(3, q.DroneCount, "the bay's two and the cockpit's one");
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1620f, s.Mass, 1e-2f); // two batteries
        Assert.AreEqual(0, s.BlockedThrusters);
    }
}

public class CopyPasteTests
{
    static readonly Rot24 Id = Rot24.Identity;

    /// <summary>A row of hulls along x with a thruster on top of the second and a gyroscope in the middle of the row.</summary>
    static ShipDesign Row()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Thruster, Rot24.Facing(Int3.Up), new Int3(1, 1, 0));
        d.Place(PartKind.Gyroscope, Id, new Int3(2, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(3, 0, 0));
        return d;
    }

    /// <summary>The group in the box from the thruster to the last hull: a hull, the thruster above it, the gyroscope, a hull.</summary>
    static PartGroup RowGroup(ShipDesign d) => PartGroup.FromParts(SelectionTests.Pick(d, d.PartAt(new Int3(1, 1, 0)), d.PartAt(new Int3(3, 0, 0))));

    [Test]
    public void TwoClickedPartsSelectEveryPartEntirelyInsideTheBoxAroundThem()
    {
        ShipDesign d = Row();
        List<ShipPart> picked = SelectionTests.Pick(d, d.PartAt(new Int3(0, 0, 0)), d.PartAt(new Int3(2, 0, 0)));
        Assert.AreEqual(3, picked.Count, "the box is one cell tall: the thruster above sticks out of it and the hull at x 3 is outside");
        Assert.IsFalse(picked.Contains(d.PartAt(new Int3(1, 1, 0))));
        Assert.IsFalse(picked.Contains(d.PartAt(new Int3(3, 0, 0))));

        picked = SelectionTests.Pick(d, d.PartAt(new Int3(1, 1, 0)), d.PartAt(new Int3(3, 0, 0)));
        Assert.AreEqual(4, picked.Count);
        Assert.IsTrue(picked.Contains(d.PartAt(new Int3(1, 1, 0))));
        Assert.IsFalse(picked.Contains(d.PartAt(new Int3(0, 0, 0))));
    }

    [Test]
    public void ABoxDoesNotTakeAPartThatSticksOutOfIt()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart solar = d.Place(PartKind.SolarGenerator, Id, new Int3(-1, -1, 1)); // 3 x 3 x 1 over the hull's +Z face
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(0, 0, -1));
        List<ShipPart> picked = SelectionTests.Pick(d, a, b);
        Assert.AreEqual(2, picked.Count);
        Assert.IsFalse(picked.Contains(solar));
        Assert.AreEqual(3, SelectionTests.Pick(d, b, solar).Count, "the box round the lower hull and the panel holds the hull between them too");
    }

    [Test]
    public void AGroupKeepsRelativePlacesAndTurnsAsAWhole()
    {
        ShipDesign d = Row();
        PartGroup g = RowGroup(d);
        Assert.AreEqual(new Int3(3, 2, 1), g.Size);
        Assert.AreEqual(4, g.Count);

        // A quarter turn about +Z: x becomes y, so the row stands up, and the thruster that pointed up now points left.
        PartGroup turned = g.Turned(Rot24.About(Int3.Forward, 1));
        Assert.AreEqual(new Int3(2, 3, 1), turned.Size);
        bool found = false;
        foreach (GroupPart p in turned.Parts)
            if (p.Kind == PartKind.Thruster)
            {
                found = true;
                Assert.AreEqual(new Int3(-1, 0, 0), p.Rotation.Rotate(Int3.Forward));
                Assert.AreEqual(Int3.Zero, p.Origin, "it hangs off the left of the standing row, at the bottom");
            }
        Assert.IsTrue(found);

        // Four quarter turns bring it home.
        PartGroup full = g;
        for (int i = 0; i < 4; i++) full = full.Turned(Rot24.About(Int3.Up, 1));
        Assert.AreEqual(g.Size, full.Size);
        for (int i = 0; i < g.Count; i++)
        {
            Assert.AreEqual(g.Parts[i].Origin, full.Parts[i].Origin);
            Assert.AreEqual(g.Parts[i].Rotation, full.Parts[i].Rotation);
        }
    }

    [Test]
    public void ATurnedGroupStaysInsideItsBoxWithNoOverlap()
    {
        PartGroup g = RowGroup(Row());
        foreach (Rot24 turn in new[] { Rot24.About(Int3.Right, 1), Rot24.About(Int3.Up, 3), Rot24.About(Int3.Forward, 2) })
        {
            PartGroup t = g.Turned(turn);
            var cells = new HashSet<Int3>();
            foreach (GroupPart p in t.Parts) foreach (Int3 c in p.Cells()) Assert.IsTrue(cells.Add(c), "no overlap after turning");
            Assert.AreEqual(4, cells.Count);
            foreach (Int3 c in cells) Assert.IsTrue(c.X >= 0 && c.Y >= 0 && c.Z >= 0 && c.X < t.Size.X && c.Y < t.Size.Y && c.Z < t.Size.Z);
        }
    }

    static PartGroup Pair() // two hulls side by side in x
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        return PartGroup.FromParts(SelectionTests.Pick(d, a, b));
    }

    [Test]
    public void APasteMustHaveFreeCellsAndTouchTheShipFaceToFace()
    {
        var ship = new ShipDesign();
        ship.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        PartGroup g = Pair();

        Assert.IsTrue(g.CanPlace(ship, null, new Int3(1, 0, 0), out string why), why);
        Assert.IsFalse(g.CanPlace(ship, null, new Int3(0, 0, 0), out why));
        StringAssert.Contains("Overlaps", why);
        Assert.IsFalse(g.CanPlace(ship, null, new Int3(3, 0, 0), out why));
        StringAssert.Contains("face", why);
        Assert.IsFalse(g.CanPlace(ship, null, new Int3(1, 1, 0), out why), "an edge is not a face");
        Assert.IsTrue(g.CanPlace(ship, null, new Int3(0, 1, 0), out why), "one cell touching is enough");
    }

    [Test]
    public void EveryPartOfAPastedGroupMustConnectToTheShip()
    {
        // Two hulls with a gap between them: pasted so that only one touches the ship, the other would float.
        var src = new ShipDesign();
        ShipPart a = src.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        src.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = src.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        src.RemoveParts(new[] { src.PartAt(new Int3(1, 0, 0)) });
        PartGroup split = PartGroup.FromParts(new[] { a, c });
        var ship = new ShipDesign();
        ship.Place(PartKind.Hull, Id, new Int3(0, 1, 0));
        Assert.IsFalse(split.CanPlace(ship, null, new Int3(0, 0, 0), out string why));
        StringAssert.Contains("float", why);
    }

    [Test]
    public void UniquePartsStayUnique()
    {
        var src = new ShipDesign();
        ShipPart tractor = src.Place(PartKind.TowingTether, Id, Int3.Zero);
        ShipPart hull = src.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        PartGroup g = PartGroup.FromParts(new[] { tractor, hull });

        var ship = new ShipDesign();
        ship.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        Assert.IsTrue(g.CanPlace(ship, null, new Int3(0, 1, 0), out string why), why);
        ship.Place(PartKind.TowingTether, Id, new Int3(0, 0, 1));
        Assert.IsFalse(g.CanPlace(ship, null, new Int3(0, 1, 0), out why));
        StringAssert.Contains("Only one", why);
    }

    [Test]
    public void ThePasteIsRedWhenTheSupplyLacksAnyPart()
    {
        var src = new ShipDesign();
        ShipPart a = src.Place(PartKind.Thruster, Id, Int3.Zero);
        ShipPart b = src.Place(PartKind.Thruster, Id, new Int3(1, 0, 0));
        ShipPart c = src.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        PartGroup g = PartGroup.FromParts(new[] { a, b, c });
        var ship = new ShipDesign();
        ship.Place(PartKind.Hull, Id, new Int3(0, 0, 0));

        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, 1);
        Assert.IsFalse(g.CanPlace(ship, supply, new Int3(0, 1, 0), out string why));
        Assert.AreEqual("Need 2 Thruster", why);
        supply.Give(PartKind.Thruster, 1);
        Assert.IsFalse(g.CanPlace(ship, supply, new Int3(0, 1, 0), out why));
        StringAssert.Contains("Need 2 Thruster", why);
        supply.Give(PartKind.Thruster, 1);
        Assert.IsTrue(g.CanPlace(ship, supply, new Int3(0, 1, 0), out why), why);
    }

    [Test]
    public void PastingTakesEveryPartFromTheSupplyAndLeavesScaffoldsWithDroneJobs()
    {
        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, 2);
        var b = new ShipBuilder(StarterShip.Create(), supply);
        PartGroup g = Pair();
        List<ShipPart> placed = b.Paste(g, new Int3(5, 3, 0), out string why);
        Assert.IsNotNull(placed, why);
        Assert.AreEqual(2, placed.Count);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));
        foreach (ShipPart p in placed) { Assert.IsFalse(p.Built); Assert.IsNotNull(b.Queue.JobFor(p)); }
        Assert.IsTrue(b.Design.IsConnected());

        Assert.IsNull(b.Paste(g, new Int3(7, 3, 0), out why), "no more hulls owned");
        Assert.AreEqual("Need 2 Hull", why);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));
    }

    [Test]
    public void ACopiedPartKeepsItsOwnTurnWhenTheGroupIsTurned()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart thruster = null;
        foreach (ShipPart p in d.Parts) if (p.Kind == PartKind.Thruster && p.Facing == Int3.Up) { thruster = p; break; }
        PartGroup g = PartGroup.FromParts(new[] { thruster });
        Assert.AreEqual(Int3.One, g.Size);
        Assert.AreEqual(Int3.Up, g.Parts[0].Rotation.Rotate(Int3.Forward));
        PartGroup turned = g.Turned(Rot24.About(Int3.Forward, 1));
        Assert.AreEqual(new Int3(-1, 0, 0), turned.Parts[0].Rotation.Rotate(Int3.Forward));
        Assert.AreEqual(Int3.Zero, turned.Parts[0].Origin);
    }
}
