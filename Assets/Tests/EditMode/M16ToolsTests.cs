using NUnit.Framework;

public class M16ToolsTests
{
    [Test] public void OldTractorBeamSavesLoadAsTowingTether()
    {
        // A saved design (and a fleet.json) names kinds by string. "TractorBeam" must still load, as the Towing Tether, with the same number.
        Assert.AreEqual(7, (int)PartKind.TowingTether);
        var d = new ShipDesignData(); d.parts.Add(new ShipPartData { kind = "TractorBeam", x = 0, y = 0, z = 0, rot = 0, tier = 1 });
        ShipDesign design = ShipDesign.FromData(d, out string error);   // phase 2: use the real loader's name
        Assert.IsNotNull(design, error);
        Assert.AreEqual(1, design.CountOf(PartKind.TowingTether));
        Assert.AreEqual("TowingTether", design.ToData().parts[0].kind);
    }
    [Test] public void TowingTetherNamesNoLongerSayTractor()
    {
        PartDef def = PartDef.Of(PartKind.TowingTether);
        Assert.AreEqual("Towing tether", def.Name);
        StringAssert.DoesNotContain("ractor", def.Summary);
    }
    [Test] public void SensorArrayIsAppendedLastAndSized()
    {
        PartKind[] all = (PartKind[])System.Enum.GetValues(typeof(PartKind));
        Assert.AreEqual((int)PartKind.SensorArray + 1, (int)PartKind.DockingArm, "new kinds go last: the Docking arm came after it");
        Assert.AreEqual(all.Length - 1, System.Array.IndexOf(all, all[all.Length - 1]));
        PartDef def = PartDef.Of(PartKind.SensorArray);
        Assert.AreEqual(new Int3(1, 1, 1), def.Size);
        Assert.AreEqual(10f, def.PowerUse);
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(def.Kind));
    }
    [Test] public void SensorRangeIsFlat()
    {
        Assert.AreEqual(60f, SensorRules.Range, 0.01f);    // the old tractor's aim range, the same at every tier
    }
    [Test] public void SensorReadsOnlyWhenFittedPoweredCoolAndInRange()
    {
        Assert.IsTrue(SensorRules.CanRead(true, true, false, 59f));
        Assert.IsFalse(SensorRules.CanRead(false, true, false, 10f));
        Assert.IsFalse(SensorRules.CanRead(true, false, false, 10f));
        Assert.IsFalse(SensorRules.CanRead(true, true, true, 10f));
        Assert.IsFalse(SensorRules.CanRead(true, true, false, 61f));
        Assert.AreEqual(SensorRules.Unknown, SensorRules.WhyNot(false, true, false, 1f));
        Assert.AreEqual(SensorRules.Unpowered, SensorRules.WhyNot(true, false, false, 1f));
        Assert.AreEqual(SensorRules.OutOfRange, SensorRules.WhyNot(true, true, false, 99f));
        Assert.IsNull(SensorRules.WhyNot(true, true, false, 5f));
    }
    [Test] public void SensorArrayIsOnTheStructurePage()
    {
        bool found = false;
        for (int i = 0; i < PalettePages.Count; i++) for (int s = 0; s < PalettePages.PageSize; s++)
            if (PalettePages.TryKindAt(i, s, out PartKind k) && k == PartKind.SensorArray) { found = true; Assert.AreEqual("Structure", PalettePages.Get(i).Name); }
        Assert.IsTrue(found);
    }

    // ---- dampener
    [Test] public void DampenerPullsTowardZeroAndNeverPastIt()
    {
        Vec3 f = DampenerRules.Pull(new Vec3(1, 0, 0), 10f, 100f, 1f);
        Assert.Less(f.X, 0f); Assert.AreEqual(0f, f.Y); Assert.AreEqual(-20f, f.X, 0.01f);   // m v / tau, under the cap
    }
    [Test] public void DampenerForceIsCappedSoABigBodyBarelyNotices()
    {
        float a100 = DampenerRules.Pull(new Vec3(5, 0, 0), 100f, 100f, 1f).Magnitude / 100f;
        float a100k = DampenerRules.Pull(new Vec3(5, 0, 0), 100000f, 100f, 1f).Magnitude / 100000f;
        Assert.AreEqual(1f, a100, 0.001f);
        Assert.AreEqual(0.001f, a100k, 0.00001f);
        Assert.AreEqual(100f, DampenerRules.Pull(new Vec3(0, 30, 0), 1e6f, 100f, 1f).Magnitude, 0.01f);
    }
    [Test] public void DampenerFadesWithDepthAndIgnoresSettledBodies()
    {
        Assert.AreEqual(1f, DampenerRules.Falloff(0f, 3f), 1e-5f);
        Assert.AreEqual(0.5f, DampenerRules.Falloff(1.5f, 3f), 1e-5f);
        Assert.AreEqual(0f, DampenerRules.Falloff(3f, 3f));
        Assert.AreEqual(0f, DampenerRules.Falloff(-0.1f, 3f));
        Assert.AreEqual(Vec3.Zero, DampenerRules.Pull(new Vec3(0.01f, 0, 0), 10f, 100f, 1f));
        Assert.AreEqual(Vec3.Zero, DampenerRules.Twist(new Vec3(0, 0.01f, 0), 10f, 60f, 1f));
    }
    [Test] public void DampenerTwistIsCappedToo()
    {
        Assert.AreEqual(60f, DampenerRules.Twist(new Vec3(0, 3, 0), 1e6f, 60f, 1f).Magnitude, 0.01f);
        Assert.AreEqual(-3f, DampenerRules.Twist(new Vec3(0, 0.5f, 0), 3f, 60f, 1f).Y, 0.01f);
    }
    [Test] public void DampenerScalesWithDrillSize()
    {
        Assert.AreEqual(3f, DampenerRules.Reach(1), 1e-5f);
        Assert.AreEqual(12f, DampenerRules.Reach(4), 1e-5f);
        Assert.AreEqual(1f, DampenerRules.StrengthScale(1, 1), 1e-5f);
        Assert.Greater(DampenerRules.StrengthScale(2, 2), 4f);
    }
    [Test] public void DampenerNeedsNoPositionsSoAnOriginShiftCannotChangeIt()
    {
        // The rule takes relative velocity only: the same inputs give the same output wherever Unity's origin is.
        Vec3 a = DampenerRules.Pull(new Vec3(0.3f, -0.2f, 0.9f), 400f, 100f, 0.7f);
        Vec3 b = DampenerRules.Pull(new Vec3(0.3f, -0.2f, 0.9f), 400f, 100f, 0.7f);
        Assert.AreEqual(a, b);
    }

    [Test] public void StarterShipHasASensorArray()
    {
        Assert.AreEqual(1, StarterShip.Create().CountOf(PartKind.SensorArray));
    }
    [Test] public void EverySaveGetsOneSensorArrayOnce()
    {
        var old = new PlayerState();
        old.Apply(new PlayerSaveData { credits = 5, cargo = new float[ShipStorage.MatterCount], parts = new int[26] });   // a save from before the Sensor Array: no flag, short array
        Assert.AreEqual(1, old.Parts.Count(PartKind.SensorArray));
        Assert.IsTrue(old.SensorGiven);
        PlayerSaveData saved = old.ToData();
        Assert.IsTrue(saved.sensorGiven);
        var again = new PlayerState();
        again.Apply(saved);
        Assert.AreEqual(1, again.Parts.Count(PartKind.SensorArray), "loading the saved game adds no second one");
        Assert.IsFalse(again.GiveStarterSensor());
    }
    [Test] public void TheFieldMeasuresFromABodysNearSide()
    {
        Assert.AreEqual(0.62f, DampenerRules.BodyRadius(10f), 0.01f);
        Assert.AreEqual(2.88f, DampenerRules.BodyRadius(1000f), 0.02f);
        Assert.AreEqual(0f, DampenerRules.BodyRadius(0f));
    }
}
