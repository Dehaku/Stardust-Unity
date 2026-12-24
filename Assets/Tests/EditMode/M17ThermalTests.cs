using NUnit.Framework;

public class M17ThermalTests
{
    static ShipDesign Pair(PartKind a, PartKind b, out ShipPart pa, out ShipPart pb)
    {
        var d = new ShipDesign();
        pa = d.Place(a, Rot24.Identity, new Int3(0, 0, 0), out string w1); Assert.IsNotNull(pa, w1);
        pb = d.Place(b, Rot24.Identity, new Int3(1, 0, 0), out string w2); Assert.IsNotNull(pb, w2);
        return d;
    }

    [Test] public void TheCurveIsZeroBelow60AndFullFrom300()
    {
        Assert.AreEqual(0f, ThermalRules.TakeKW(21f, 50f));
        Assert.AreEqual(0f, ThermalRules.TakeKW(60f, 50f));
        Assert.AreEqual(50f, ThermalRules.TakeKW(300f, 50f), 1e-4f);
        Assert.AreEqual(50f, ThermalRules.TakeKW(900f, 50f), 1e-4f);
        Assert.AreEqual(25f, ThermalRules.TakeKW(180f, 50f), 1e-3f);          // halfway up the band: half the cap
    }
    [Test] public void TheCurveOnlyRises()
    {
        float last = -1f;
        for (float t = 0f; t <= 400f; t += 5f) { float p = ThermalRules.TakeKW(t, 50f); Assert.GreaterOrEqual(p, last); last = p; }
    }
    [Test] public void TheCapScalesWithTheTier()
    {
        PartDef def = PartDef.Of(PartKind.ThermalGenerator);
        Assert.AreEqual(50f, ThermalRules.GenCapKW * def.OutputScaleAt(1), 1e-3f);
        Assert.AreEqual(25f, ThermalRules.GenElectricKW, 1e-3f);
        Assert.Greater(ThermalRules.GenCapKW * def.OutputScaleAt(2), 50f * 27f);   // 27 blocks and the size bonus
    }
    [Test] public void HeatTakenIsElectricityPlusRejectedAndNeverMoreThanTheHeldHeat()
    {
        ThermalRules.Convert(300f, 50f, 1f, 1000f, out float heat, out float electric, out float rejected);
        Assert.AreEqual(heat, electric + rejected, 1e-4f);
        Assert.AreEqual(50f, heat, 1e-3f);                     // the cap is on the heat taken
        Assert.AreEqual(25f, electric, 1e-3f);                 // half of it is electricity
        Assert.AreEqual(25f, rejected, 1e-3f);
        ThermalRules.Convert(300f, 50f, 1f, 10f, out heat, out electric, out rejected);   // the part holds only 10 kJ above ambient
        Assert.AreEqual(10f, heat, 1e-4f);
        Assert.AreEqual(heat, electric + rejected, 1e-4f);
        ThermalRules.Convert(40f, 50f, 1f, 1000f, out heat, out electric, out rejected);
        Assert.AreEqual(0f, heat); Assert.AreEqual(0f, electric);
    }
    [Test] public void TheHeaterHoldsItselfNear350AndStopsWithoutFuelOrAGeneratorOrWhenDown()
    {
        Assert.AreEqual(1f, ThermalRules.Throttle(200f));
        Assert.AreEqual(0.5f, ThermalRules.Throttle(355f), 1e-4f);
        Assert.AreEqual(0f, ThermalRules.Throttle(380f));
        Assert.AreEqual(0f, ThermalRules.HeaterThrottle(100f, false, false, true), "no propellant");
        Assert.AreEqual(0f, ThermalRules.HeaterThrottle(100f, true, true, true), "shut down");
        Assert.AreEqual(0f, ThermalRules.HeaterThrottle(100f, true, false, false), "no generator touching");
        Assert.AreEqual(1f, ThermalRules.HeaterThrottle(100f, true, false, true));
    }
    [Test] public void TheHeaterBurnsPropellantInProportionToItsHeat()
    {
        float burn = ThermalRules.Burn(1f, 1f, 10f);                 // 10 s at full burn
        Assert.AreEqual(1f, burn, 1e-4f);                            // 0.1 a second
        Assert.AreEqual(1500f, ThermalRules.HeaterHeatKJ(1f, 1f, 10f, burn, burn), 1e-2f);   // 150 kW for 10 s
        Assert.AreEqual(750f, ThermalRules.HeaterHeatKJ(1f, 1f, 10f, burn, burn * 0.5f), 1e-2f); // only half the fuel: half the heat
        Assert.AreEqual(0f, ThermalRules.HeaterHeatKJ(0f, 1f, 10f, 0f, 0f));
        Assert.AreEqual(0f, ThermalRules.Burnable(10f)); Assert.AreEqual(0f, ThermalRules.Burnable(4f)); Assert.AreEqual(5f, ThermalRules.Burnable(15f));
        Assert.Less(ThermalRules.HeaterBurnPerSecond, 2f * ShipFuel.FullBurnPerSecond, "a heater burns about what two thrusters do at full push");
    }
    [Test] public void ThePartsTouchDetectionSeesAGeneratorOnAFace()
    {
        ShipDesign d = Pair(PartKind.CombustionHeater, PartKind.ThermalGenerator, out ShipPart heater, out _);
        Assert.IsTrue(ThermalRules.TouchesGenerator(d, heater));
        ShipDesign far = new ShipDesign();
        ShipPart h2 = far.Place(PartKind.CombustionHeater, Rot24.Identity, new Int3(0, 0, 0), out _);
        far.Place(PartKind.Hull, Rot24.Identity, new Int3(1, 0, 0), out _);
        Assert.IsFalse(ThermalRules.TouchesGenerator(far, h2));
    }
    [Test] public void AHeaterWithTwoGeneratorsHoldsItsTemperatureAndTheElectricityMatchesTheHeat()
    {
        var d = new ShipDesign();
        ShipPart heater = d.Place(PartKind.CombustionHeater, Rot24.Identity, new Int3(0, 0, 0), out _);
        ShipPart g1 = d.Place(PartKind.ThermalGenerator, Rot24.Identity, new Int3(1, 0, 0), out _);
        ShipPart g2 = d.Place(PartKind.ThermalGenerator, Rot24.Identity, new Int3(-1, 0, 0), out _);
        var th = new ShipThermal(); th.Rebuild(d);
        float dt = 0.05f, heatMade = 0f, electric = 0f;
        for (int i = 0; i < 20 * 600; i++)   // ten minutes
        {
            float throttle = ThermalRules.HeaterThrottle(th.Temperature(heater), true, th.IsShutdown(heater), ThermalRules.TouchesGenerator(d, heater));
            float kj = ThermalRules.HeaterKW * heater.OutputScale * throttle * dt;
            th.AddHeat(heater, kj); heatMade += kj;
            foreach (ShipPart g in new[] { g1, g2 })
            {
                ThermalRules.Convert(th.Temperature(g), ThermalRules.GenCapKW * g.OutputScale, dt, th.StoredKJ(g), out float take, out float e, out _);
                th.Extract(g, take); electric += e;
            }
            th.Step(dt);
        }
        Assert.That(th.Temperature(heater), Is.InRange(300f, 385f), "the heater holds its temperature");
        Assert.AreEqual(electric / 600f, 50f, 8f, "two generators at their 25 kW electric caps (50 kW of heat each)");
        Assert.Less(electric, heatMade * ThermalRules.ConversionEfficiency + 1f, "no more electricity than half the heat made (conservation)");
        Assert.IsFalse(th.IsShutdown(heater)); Assert.IsFalse(th.IsShutdown(g1));
    }
    [Test] public void AGeneratorBesideAGrinderTakesWhatTheGrinderMakes()
    {
        var d = new ShipDesign();
        ShipPart grinder = d.Place(PartKind.Grinder, Rot24.Identity, new Int3(0, 0, 0), out _);
        ShipPart gen = d.Place(PartKind.ThermalGenerator, Rot24.Identity, new Int3(5, 2, 2), out _);
        var th = new ShipThermal(); th.Rebuild(d);
        float dt = 0.05f, electric = 0f;
        for (int i = 0; i < 20 * 300; i++)
        {
            th.AddHeat(grinder, PartHeat.GrinderKW * dt);
            ThermalRules.Convert(th.Temperature(gen), ThermalRules.GenCapKW, dt, th.StoredKJ(gen), out float take, out float e, out _);
            th.Extract(gen, take); electric += e;
            th.Step(dt);
        }
        Assert.Greater(electric / 300f, 10f, "a generator on the grinder's side makes real power");
        Assert.LessOrEqual(electric / 300f, 25.01f);
    }
    [Test] public void TheNewPartsAreAppendedLastWithTheirHeatClasses()
    {
        Assert.AreEqual(HeatGroup.HotParts, PartHeat.Group(PartKind.ThermalGenerator)); // 1000 C since milestone 18
        Assert.AreEqual(HeatGroup.HotParts, PartHeat.Group(PartKind.CombustionHeater));
        Assert.AreEqual(HeatGroup.Machinery, PartHeat.Group(PartKind.RadioisotopeHeater));
        Assert.Greater((int)PartKind.ThermalGenerator, (int)PartKind.DockingArm);
        Assert.AreEqual((int)PartKind.ThermalGenerator + 1, (int)PartKind.CombustionHeater);
        Assert.AreEqual((int)PartKind.CombustionHeater + 1, (int)PartKind.RadioisotopeHeater);
        Assert.AreEqual((int)PartKind.RadioisotopeHeater + 1, (int)PartKind.OozeBeam); // the Ooze beam came after
        Assert.AreEqual((int)PartKind.OozeBeam + 1, (int)PartKind.Factory); // then the Factory
        Assert.AreEqual((int)PartKind.Factory + 1, (int)PartKind.PropellantOmniThruster); // then the omni-thrusters
        Assert.AreEqual((int)PartKind.PropellantOmniThruster + 1, (int)PartKind.MooviumOmniThruster);
        Assert.AreEqual((int)PartKind.MooviumOmniThruster + 1, (int)PartKind.FissionGenerator); // then the reactors and pumps
        Assert.AreEqual((int)PartKind.Scoop + 1, (int)PartKind.MooviumProducer); // then the Specialized producers
        Assert.AreEqual((int)PartKind.CryoniteProducer + 1, (int)PartKind.WarpDrive); // then the Warp Drive
        Assert.AreEqual((int)PartKind.WarpDrive + 1, (int)PartKind.PhotonOmniThruster); // then the last two thrusters
        Assert.AreEqual((int)PartKind.PhotonOmniThruster + 1, (int)PartKind.MooviumThruster);
        Assert.AreEqual((int)PartKind.MooviumThruster + 1, (int)PartKind.FusionConverter); // then the converters
        Assert.AreEqual(PartDef.All.Count - 2, (int)PartKind.TractorProjector);
        Assert.AreEqual(PartDef.All.Count - 1, (int)PartKind.ShieldGenerator);
        Assert.AreEqual(HeatGroup.HotParts, PartHeat.Group(PartKind.PropellantOmniThruster));
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(PartKind.MooviumOmniThruster));
    }
}
