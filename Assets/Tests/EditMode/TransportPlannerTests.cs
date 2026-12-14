using NUnit.Framework;

/// <summary>Milestone 16 A rules: the thresholds, the manual launch check, the weld and charge saves, the harvest order launching at its threshold.</summary>
public class TransportPlannerTests
{
    [Test] public void TheThresholdDefaultsTo100OrTheLoadIfLower()
    {
        Assert.AreEqual(100f, TransportPlanner.Threshold(0f, 100f));
        Assert.AreEqual(60f, TransportPlanner.Threshold(0f, 60f));
        Assert.AreEqual(100f, TransportPlanner.Threshold(0f, 2835f));
    }
    [Test] public void ASavedThresholdIsKeptWithinOneAndTheLoad()
    {
        Assert.AreEqual(5f, TransportPlanner.Threshold(5f, 100f));
        Assert.AreEqual(1f, TransportPlanner.Threshold(0.2f, 100f));
        Assert.AreEqual(100f, TransportPlanner.Threshold(900f, 100f));
        Assert.AreEqual(0f, TransportPlanner.Threshold(50f, 0f), "no bay: no threshold");
    }
    [Test] public void DueAtOrAboveTheThreshold() { Assert.IsTrue(TransportPlanner.Due(100f, 100f)); Assert.IsFalse(TransportPlanner.Due(99.9f, 100f)); Assert.IsFalse(TransportPlanner.Due(500f, 0f)); }
    [Test] public void TheLoadIsTheTotalOfEveryBuiltBay()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Cockpit, Rot24.Identity, new Int3(0, 0, 0));
        d.Place(PartKind.TransportBay, Rot24.Identity, new Int3(1, 0, 0));
        d.Place(PartKind.TransportBay, Rot24.Identity, new Int3(-1, 0, 0));
        Assert.AreEqual(200f, TransportPlanner.TotalLoad(d.Parts), 1e-3f);
    }
    [Test] public void AManualLaunchSaysWhyNotAndUsesTheChargedCost()
    {
        Assert.AreEqual("This ship has no Transport bay", TransportPlanner.Manual(false, true, 100f, 50f, 100.0, 9999f, 10000f, 0f).Why);
        Assert.AreEqual("Choose a vessel or station to send to", TransportPlanner.Manual(true, false, 100f, 50f, 100.0, 9999f, 10000f, 0f).Why);
        Assert.AreEqual("The hold is empty", TransportPlanner.Manual(true, true, 100f, 0f, 100.0, 9999f, 10000f, 0f).Why);
        StringAssert.Contains("Not enough charge", TransportPlanner.Manual(true, true, 100f, 50f, 100.0, 50f, 10000f, 0f).Why);
        StringAssert.Contains("Too far", TransportPlanner.Manual(true, true, 100f, 50f, 3000.0, 50f, 1000f, 0f).Why);
        StringAssert.Contains("cooling", TransportPlanner.Manual(true, true, 100f, 50f, 100.0, 9999f, 10000f, 3f).Why);
        ManualLaunchPlan ok = TransportPlanner.Manual(true, true, 100f, 250f, 600.0, 9999f, 10000f, 0f);
        Assert.IsTrue(ok.CanLaunch);
        Assert.AreEqual(100f, ok.Mass, "up to the load");
        Assert.AreEqual(TransportRules.CostKJ(600.0), ok.CostKJ);
        StringAssert.StartsWith("Sends 100 Mass, 600 m, about 200 kJ", ok.Line);
    }
    // ---- saves

    static VesselRecord Record() => new VesselRecord(7, "Drill 1", StarterFleet.DrillVessel());

    [Test] public void AWeldRoundTripsAndABrokenEntryIsDropped()
    {
        var w = new WeldRecord { BodyKey = "g:1:2:3:4", BayPartId = 5, LocalPosition = new Vec3(1f, -2f, 3.5f), LocalRotation = new Quat4(0f, 0.7071068f, 0f, 0.7071068f) };
        WeldRecord b = WeldSave.FromData(WeldSave.ToData(w));
        Assert.AreEqual("g:1:2:3:4", b.BodyKey);
        Assert.AreEqual(5, b.BayPartId);
        Assert.AreEqual(3.5f, b.LocalPosition.Z, 1e-6f);
        Assert.AreEqual(0.7071068f, b.LocalRotation.Y, 1e-6f);
        Assert.IsNull(WeldSave.FromData(null));
        Assert.IsNull(WeldSave.FromData(new WeldSaveData { body = "", position = new[] { 0f, 0f, 0f } }));
        Assert.IsNull(WeldSave.FromData(new WeldSaveData { body = "x", position = new[] { 0f } }));
        Assert.AreEqual(1f, WeldSave.FromData(new WeldSaveData { body = "x", position = new[] { 0f, 0f, 0f }, rotation = new[] { 0f, 0f, 0f, 0f } }).LocalRotation.W, "a zero rotation is made the identity");
    }

    [Test] public void AShipKeepsItsWeldsAndItsChargeThroughTheFleetSave()
    {
        VesselRecord r = Record();
        ShipPart battery = r.Design.Find(PartKind.Battery);
        Assert.IsNotNull(battery);
        r.Parts.Get(battery).ChargeKJ = 1234.5f;
        r.Welds.Add(new WeldRecord { BodyKey = "a", BayPartId = 2, LocalPosition = new Vec3(0f, 1f, 2f) });
        r.Welds.Add(new WeldRecord { BodyKey = "b", BayPartId = 3, LocalPosition = new Vec3(4f, 5f, 6f) });
        VesselRecord b = ShipsSave.ShipFromData(ShipsSave.ShipToData(r), out _);
        Assert.AreEqual(1234.5f, b.Parts.Get(b.Design.Find(PartKind.Battery)).ChargeKJ);
        Assert.AreEqual(2, b.Welds.Count);
        Assert.AreEqual("b", b.Welds[1].BodyKey);
        Assert.AreEqual(6f, b.Welds[1].LocalPosition.Z);
    }

    [Test] public void ASaveFromBeforeHasNoWeldsAndAnUnknownCharge()
    {
        ShipSaveData d = ShipsSave.ShipToData(Record());
        d.welds = null; d.parts = null; d.transportAbove = 0f; // what a missing field gives
        VesselRecord b = ShipsSave.ShipFromData(d, out _);
        Assert.AreEqual(-1f, b.Parts.Get(b.Design.Find(PartKind.Battery)).ChargeKJ, "unknown: the batteries start full");
        Assert.AreEqual(0, b.Welds.Count);
        Assert.AreEqual(0f, b.Order.TransportAbove);
        Assert.AreEqual(0, new ShipSaveData().welds.Count);
    }

    [Test] public void TransportWhenMassIsAboveIsSavedPerOrder()
    {
        VesselRecord r = Record();
        r.Order.SetHarvest(r.Position, r.Rotation);
        r.Order.SetTransportAbove(40f);
        VesselRecord b = ShipsSave.ShipFromData(ShipsSave.ShipToData(r), out _);
        Assert.AreEqual(40f, b.Order.TransportAbove);
        int revision = r.Order.Revision;
        r.Order.SetTransportAbove(55f);
        Assert.AreEqual(revision, r.Order.Revision, "changing it is not giving the order again");
        r.Order.SetTransportAbove(-3f);
        Assert.AreEqual(0f, r.Order.TransportAbove, "back to the default");
        r.Order.SetTransportAbove(float.NaN);
        Assert.AreEqual(0f, r.Order.TransportAbove);
    }

    // ---- the harvest order launches at the threshold

    static HarvestBrain DrillingBrain(out HarvestInput i)
    {
        var brain = new HarvestBrain();
        i = new HarvestInput
        {
            Dt = 0.1f, HasDrill = true, CargoCapacity = 500f, TargetValid = true, TargetName = "Asteroid 7", TargetGap = 100f,
            Unload = UnloadKind.Vessel, UnloadExists = true, UnloadName = "Nomad", UnloadGap = 300f, UnloadRange = 20f, UnloadHasRoom = true,
            CandidateFound = true, CandidateKey = 1, CandidateName = "Asteroid 7", Touching = true, DrillTookMass = true,
            HasTransportBay = true, Launch = LaunchDecision.Launch, TransportAt = 100f,
        };
        brain.Step(i);
        brain.Step(i);
        return brain;
    }

    [Test] public void ABayVesselLaunchesAtTheThresholdAndKeepsDrilling()
    {
        HarvestBrain brain = DrillingBrain(out HarvestInput i);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
        i.CargoUsed = 99f;
        Assert.AreEqual(HarvestAct.None, brain.Step(i).Act);
        i.CargoUsed = 100f; // at the threshold counts
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestAct.Launch, c.Act);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage, "no stage change: it keeps drilling");
        Assert.AreEqual(HarvestMove.PressAsteroid, c.Move);
    }

    [Test] public void AboveTheThresholdItWaitsForTheBayAndTheChargeAndAsksAgain()
    {
        HarvestBrain brain = DrillingBrain(out HarvestInput i);
        i.CargoUsed = 150f;
        i.Launch = LaunchDecision.BayBusy;
        Assert.AreEqual(HarvestAct.None, brain.Step(i).Act);
        i.Launch = LaunchDecision.WaitForCharge;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestAct.None, c.Act);
        Assert.AreEqual(HarvestMove.PressAsteroid, c.Move, "it keeps drilling meanwhile");
        i.Launch = LaunchDecision.Launch;
        Assert.AreEqual(HarvestAct.Launch, brain.Step(i).Act);
    }

    [Test] public void WithoutABayOrATargetTheThresholdDoesNothingAndAFullHoldStillGoesToUnload()
    {
        HarvestBrain brain = DrillingBrain(out HarvestInput i);
        i.CargoUsed = 300f;
        i.HasTransportBay = false; i.TransportAt = 0f;
        Assert.AreEqual(HarvestAct.None, brain.Step(i).Act);
        i.HasTransportBay = true; i.TransportAt = 100f; i.UnloadExists = false;
        Assert.AreEqual(HarvestAct.None, brain.Step(i).Act, "no vessel to send to");
        i.UnloadExists = true; i.CargoUsed = 500f; i.CargoFull = true;
        brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage, "a full hold is unloaded as before");
    }
}
