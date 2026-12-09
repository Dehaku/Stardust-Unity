using NUnit.Framework;

public class DroneTierTests
{
    static readonly Rot24 Id = Rot24.Identity;

    [Test]
    public void BuildTimeFollowsTheDroneAndPartTiers()
    {
        PartDef battery = PartDef.Of(PartKind.Battery);
        float b = battery.BuildSeconds;
        Assert.AreEqual(b, battery.BuildSecondsAt(1, 1), 1e-4f);
        Assert.AreEqual(b * 3f, battery.BuildSecondsAt(3, 1), 1e-4f, "tier 1 drone: x tier");
        Assert.AreEqual(b, battery.BuildSecondsAt(3, 3), 1e-4f, "tier 3 drone on tier 3: tier 1 speed");
        Assert.AreEqual(b * 2f, battery.BuildSecondsAt(4, 3), 1e-4f, "tier 3 drone on tier 4: tier 2 speed");
        Assert.AreEqual(1f, battery.BuildSecondsAt(2, 3), 1e-4f, "out-tiered: one second");
        Assert.AreEqual(1f, battery.BuildSecondsAt(1, 3), 1e-4f);
    }

    [Test]
    public void DroneModelsGrowHalfAMoreEachTier()
    {
        Assert.AreEqual(1f, PartDef.DroneScaleAt(1), 1e-5f);
        Assert.AreEqual(1.5f, PartDef.DroneScaleAt(2), 1e-5f);
        Assert.AreEqual(2f, PartDef.DroneScaleAt(3), 1e-5f);
        Assert.AreEqual(5.5f, PartDef.DroneScaleAt(10), 1e-5f);
    }

    static ShipDesign WithBay(int bayTier, out ShipPart bay)
    {
        var d = new ShipDesign();
        d.Place(PartKind.Cockpit, Id, Int3.Zero);
        bay = d.Place(PartKind.BuilderBay, bayTier, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(bay, why);
        return d;
    }

    static float RunUntilBuilt(BuilderQueue q, ShipPart scaffold)
    {
        float t = 0f;
        while (!scaffold.Built && t < 1000f) { q.Update(0.05f, true); t += 0.05f; }
        return t;
    }

    [Test]
    public void ATierThreeBayBuildsATierOnePartInOneSecondOfWork()
    {
        ShipDesign d = WithBay(3, out ShipPart bay);
        ShipPart s = d.Place(PartKind.Hull, 1, Id, new Int3(0, 5, 0), out _) ?? d.Place(PartKind.Hull, Id, new Int3(0, 1, 0));
        s.Built = false;
        var q = new BuilderQueue(d);
        BuildJob job = q.QueueBuild(s);
        q.Update(0.05f, true);
        Assert.AreEqual(bay.Id, job.BayId, "the tier 3 bay's drone went, not the cockpit's");
        Assert.AreEqual(3, job.DroneTier);
        float flight = job.FlightSeconds;
        float t = RunUntilBuilt(q, s);
        Assert.AreEqual(flight + 1f, t, 0.2f);
    }

    [Test]
    public void ADispatchedJobTakesTheHighestTierIdleDroneAndNeverRecallsAWorkingOne()
    {
        var d = new ShipDesign();
        ShipPart cockpit = d.Place(PartKind.Cockpit, Id, Int3.Zero);
        ShipPart bay2 = d.Place(PartKind.BuilderBay, 2, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(bay2, why);
        ShipPart h1 = d.Place(PartKind.Hull, Id, new Int3(0, 1, 0)); h1.Built = false;
        ShipPart h2 = d.Place(PartKind.Hull, Id, new Int3(0, 0, 1)); h2.Built = false;
        var q = new BuilderQueue(d);
        BuildJob a = q.QueueBuild(h1);
        q.Update(0.05f, true);
        Assert.AreEqual(bay2.Id, a.BayId, "tier 2 before the tier 1 cockpit, though the cockpit is nearer");
        BuildJob b = q.QueueBuild(h2);
        q.Update(0.05f, true);
        Assert.AreEqual(bay2.Id, b.BayId, "the bay still has idle drones: it goes first again");
        Assert.AreEqual(bay2.Id, a.BayId, "the working drone is not swapped");
    }

    [Test]
    public void ACockpitDroneIsTierOne()
    {
        var d = new ShipDesign();
        ShipPart cockpit = d.Place(PartKind.Cockpit, Id, Int3.Zero);
        Assert.AreEqual(1, cockpit.DroneTier);
        Assert.AreEqual(0, d.Place(PartKind.Hull, Id, new Int3(1, 0, 0)).DroneTier);
    }
}
