using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Milestone 18: the Fission and Fusion generators, the Coolant pumps, Helium-3 and Cryonite (ReactorRules).</summary>
public class ReactorTests
{
    static readonly Rot24 Up = Rot24.Identity; // faces +Z

    [Test] public void TheNewPartsAreHotPartsWithTheirSizesAndRecipes()
    {
        foreach (PartKind k in new[] { PartKind.FissionGenerator, PartKind.FusionGenerator, PartKind.CoolantPump, PartKind.CryoniteCoolantPump })
        {
            Assert.AreEqual(HeatGroup.HotParts, PartHeat.Group(k), k.ToString());
            Assert.AreEqual(1000f, PartHeat.ShutdownC(k), k.ToString());
            Assert.IsTrue(PartRecipes.CanMake(k), k + " has a recipe");
            Assert.IsTrue(PartSwitches.IsSwitchable(k), k + " has an On switch");
            Assert.IsTrue(PalettePagesHas(k), k + " is on a palette page");
        }
        Assert.AreEqual(new Int3(3, 3, 3), PartDef.Of(PartKind.FissionGenerator).Size);
        Assert.AreEqual(new Int3(3, 3, 3), PartDef.Of(PartKind.FusionGenerator).Size);
        Assert.AreEqual(new Int3(1, 1, 1), PartDef.Of(PartKind.CoolantPump).Size);
        Assert.AreEqual(10f, PartDef.Of(PartKind.CoolantPump).PowerUse);
        Assert.AreEqual(0f, PartDef.Of(PartKind.FissionGenerator).PowerUse, "reactors make heat only");
    }

    static bool PalettePagesHas(PartKind k)
    {
        for (int i = 0; i < PalettePages.Count; i++)
            foreach (PartKind p in PalettePages.Get(i).Kinds) if (p == k) return true;
        return false;
    }

    [Test] public void HeliumThreeAndCryoniteAreRareFabricatorMaterialsAtTheDesignPrices()
    {
        Assert.IsTrue(MatterInfo.IsRare(Matter.Helium3));
        Assert.IsTrue(MatterInfo.IsRare(Matter.Cryonite));
        Assert.AreEqual(MatterGroup.Material, MatterInfo.Group(Matter.Helium3));
        Assert.AreEqual(-1, MatterInfo.BodySlice(Matter.Helium3), "never in a body");
        Assert.AreEqual(-1, MatterInfo.BodySlice(Matter.Cryonite));
        Assert.AreEqual("Helium-3", MatterInfo.DisplayName(Matter.Helium3));
        Assert.AreEqual(12f, Economy.BasePrice(Matter.Helium3), 0.01f);   // ECONOMY.md
        Assert.AreEqual(20f, Economy.BasePrice(Matter.Cryonite), 0.01f);
        Assert.AreEqual(CraftMachine.Fabricator, Recipes.For(Matter.Helium3).Machine);
        Assert.AreEqual(CraftMachine.Fabricator, Recipes.For(Matter.Cryonite).Machine);
        Assert.IsTrue(MatterShop.IsForSale(Matter.Helium3), "stations sell fusion fuel");
        Assert.IsFalse(MatterShop.IsForSale(Matter.Cryonite));
    }

    [Test] public void AReactorHoldsItsBandAndFollowsItsMaxPower()
    {
        Assert.AreEqual(1f, ReactorRules.Throttle(100f, 1f, true, true, false));
        Assert.AreEqual(0.5f, ReactorRules.Throttle(100f, 0.5f, true, true, false), 1e-5f);
        Assert.AreEqual(0f, ReactorRules.Throttle(ThermalRules.HoldHighC, 1f, true, true, false), "holds: makes nothing at the top of the band");
        Assert.AreEqual(0f, ReactorRules.Throttle(100f, 1f, false, true, false), "no fuel");
        Assert.AreEqual(0f, ReactorRules.Throttle(100f, 1f, true, false, false), "not lit");
        Assert.AreEqual(0f, ReactorRules.Throttle(100f, 1f, true, true, true), "shut down");
        Assert.AreEqual(1f, ReactorRules.ClampMaxPower(float.NaN));
        Assert.AreEqual(1, ReactorRules.MaxPowerStep(0.5f));
        Assert.AreEqual(3, ReactorRules.MaxPowerStep(2f));
    }

    [Test] public void FuelIsBurnedInStepWithTheHeat()
    {
        float wanted = ReactorRules.FuelWanted(PartKind.FissionGenerator, 1f, 1f, 3600f);
        Assert.AreEqual(36f, wanted, 1e-3f, "36 Uranium an hour at full heat");
        Assert.AreEqual(2000f * 3600f, ReactorRules.HeatKJ(PartKind.FissionGenerator, 1f, 1f, 3600f, wanted, wanted), 1f);
        Assert.AreEqual(1000f * 3600f, ReactorRules.HeatKJ(PartKind.FissionGenerator, 1f, 1f, 3600f, wanted, wanted / 2f), 1f, "half the fuel, half the heat");
        float fusion = ReactorRules.FuelWanted(PartKind.FusionGenerator, 1f, 1f, 3600f);
        Assert.AreEqual(7.2f, fusion, 1e-3f);
        Assert.AreEqual(8000f, ReactorRules.HeatKJ(PartKind.FusionGenerator, 1f, 1f, 1f, fusion, fusion), 1e-2f);
        Assert.AreEqual(Matter.Uranium, ReactorRules.Fuel(PartKind.FissionGenerator));
        Assert.AreEqual(Matter.Helium3, ReactorRules.Fuel(PartKind.FusionGenerator));
        Assert.AreEqual(10000f, ReactorRules.IgnitionKJFor(PartKind.FusionGenerator, 1f));
        Assert.AreEqual(0f, ReactorRules.IgnitionKJFor(PartKind.FissionGenerator, 1f));
    }

    [Test] public void APumpSlowsAndStopsBeforeItsOutletsLimit()
    {
        Assert.AreEqual(1f, ReactorRules.OutletFactor(100f, 400f));
        Assert.AreEqual(0f, ReactorRules.OutletFactor(375f, 400f));
        Assert.AreEqual(0.5f, ReactorRules.OutletFactor(350f, 400f), 1e-5f);
        Assert.AreEqual(200f, ReactorRules.PumpKJ(200f, 1f, 1e6f, 21f, 400f), 1e-3f);
        Assert.AreEqual(50f, ReactorRules.PumpKJ(200f, 1f, 50f, 21f, 400f), 1e-3f, "no more than the intake holds above ambient");
        Assert.AreEqual(0f, ReactorRules.PumpKJ(200f, 1f, 1e6f, 380f, 400f));
    }

    static ShipDesign PumpRig(out ShipPart reactor, out ShipPart p1, out ShipPart p2, out ShipPart sink)
    {
        var d = new ShipDesign();
        reactor = d.Place(PartKind.FissionGenerator, Up, new Int3(0, 0, 0), out string w0); Assert.IsNotNull(reactor, w0);
        p1 = d.Place(PartKind.CoolantPump, Up, new Int3(1, 1, 3), out string w1); Assert.IsNotNull(p1, w1);
        p2 = d.Place(PartKind.CryoniteCoolantPump, Up, new Int3(1, 1, 4), out string w2); Assert.IsNotNull(p2, w2);
        sink = d.Place(PartKind.HeatSink, Up, new Int3(1, 1, 5), out string w3); Assert.IsNotNull(sink, w3);
        return d;
    }

    [Test] public void PumpsInALineAreOnePipeAtTheWeakestPumpsRate()
    {
        ShipDesign d = PumpRig(out ShipPart reactor, out ShipPart p1, out ShipPart p2, out ShipPart sink);
        Assert.AreEqual(new Int3(1, 1, 2), ReactorRules.IntakeCell(p1));
        Assert.AreEqual(new Int3(1, 1, 5), ReactorRules.OutletCell(p2));
        List<ReactorRules.PumpLine> lines = ReactorRules.Lines(d);
        Assert.AreEqual(1, lines.Count);
        Assert.AreEqual(2, lines[0].Pumps.Count);
        Assert.AreSame(reactor, lines[0].Intake);
        Assert.AreSame(sink, lines[0].Outlet);
        Assert.IsTrue(lines[0].Connected);
        Assert.AreEqual(ReactorRules.PumpKW, lines[0].CapKW, 1e-3f, "the plain pump is the weakest");

        var turned = d.Place(PartKind.CoolantPump, Rot24.Facing(new Int3(1, 0, 0)), new Int3(3, 1, 1), out string w); // on the reactor's side, facing away
        Assert.IsNotNull(turned, w);
        lines = ReactorRules.Lines(d);
        Assert.AreEqual(2, lines.Count);
        ReactorRules.PumpLine side = lines.Find(l => l.Pumps.Contains(turned));
        Assert.AreSame(reactor, side.Intake);
        Assert.IsNull(side.Outlet);
        Assert.IsFalse(side.Connected, "nothing in front: it moves nothing");
    }

    [Test] public void APumpMovesHeatFromAColderPartToAHotterOne()
    {
        ShipDesign d = PumpRig(out ShipPart reactor, out _, out _, out ShipPart sink);
        var thermal = new ShipThermal();
        thermal.Rebuild(d);
        thermal.SetTemperature(reactor, 100f);
        thermal.SetTemperature(sink, 300f);
        ReactorRules.PumpLine line = ReactorRules.Lines(d)[0];
        float sinkBefore = thermal.StoredKJ(sink), reactorBefore = thermal.StoredKJ(reactor);
        float kJ = ReactorRules.PumpKJ(line.CapKW, 1f, thermal.StoredKJ(reactor), thermal.Temperature(sink), PartHeat.ShutdownC(sink.Kind));
        float got = thermal.Extract(reactor, kJ);
        thermal.AddHeat(sink, got);
        thermal.Step(0.001f);
        Assert.AreEqual(200f, got, 1e-2f);
        Assert.Less(thermal.StoredKJ(reactor), reactorBefore);
        Assert.Greater(thermal.StoredKJ(sink), sinkBefore + 150f, "into the hotter part");
    }

    /// <summary>The goal of the step: a tier 1 Fission generator with two tier 2 Thermal generators against it makes about a megawatt.</summary>
    [Test] public void AFissionGeneratorWithTwoBigThermalGeneratorsMakesAboutAMegawatt()
    {
        var d = new ShipDesign();
        ShipPart reactor = d.Place(PartKind.FissionGenerator, Up, new Int3(0, 0, 0), out string w0); Assert.IsNotNull(reactor, w0);
        ShipPart g1 = d.Place(PartKind.ThermalGenerator, 2, Up, new Int3(3, 0, 0), out string w1); Assert.IsNotNull(g1, w1);
        ShipPart g2 = d.Place(PartKind.ThermalGenerator, 2, Up, new Int3(-3, 0, 0), out string w2); Assert.IsNotNull(g2, w2);
        var thermal = new ShipThermal();
        thermal.Rebuild(d);
        const float dt = 0.05f;
        float electric = 0f, heat = 0f;
        for (float t = 0f; t < 900f; t += dt)
        {
            float throttle = ReactorRules.Throttle(thermal.Temperature(reactor), 1f, true, true, thermal.IsShutdown(reactor));
            float fuel = ReactorRules.FuelWanted(reactor.Kind, throttle, reactor.OutputScale, dt);
            float made = ReactorRules.HeatKJ(reactor.Kind, throttle, reactor.OutputScale, dt, fuel, fuel);
            thermal.AddHeat(reactor, made);
            float e = 0f;
            foreach (ShipPart g in new[] { g1, g2 })
            {
                ThermalRules.Convert(thermal.Temperature(g), ThermalRules.GenCapKW * g.OutputScale, dt, thermal.StoredKJ(g), out float take, out _, out _);
                e += thermal.Extract(g, take) * ThermalRules.ConversionEfficiency;
            }
            thermal.Step(dt);
            if (t >= 890f) { electric += e; heat += made; }
        }
        electric /= 10f; heat /= 10f; // kW over the last 10 s
        Assert.Greater(electric, 800f, "about a megawatt of electricity (" + electric + " kW from " + heat + " kW of heat)");
        Assert.Less(thermal.Temperature(reactor), ThermalRules.HoldHighC + 1f);
        Assert.IsFalse(thermal.IsShutdown(g1), "the generators stay under their 400 C");
    }

    [Test] public void MaxPowerIsSavedWithTheShip()
    {
        var states = new PartStates();
        var key = new PartKey(new Int3(1, 2, 3), PartKind.FusionGenerator);
        states.Get(key).MaxPower = 0.25f;
        var back = new PartStates();
        back.FromData(states.ToData());
        Assert.AreEqual(0.25f, back.Get(key).MaxPower, 1e-6f);
        Assert.AreEqual(1f, new PartState().MaxPower, "full by default");
    }

    [Test] public void OverrideRunsFlatOutWhateverTheTemperature()
    {
        Assert.AreEqual(0f, ReactorRules.Throttle(ThermalRules.HoldHighC + 100f, 1f, true, true, false), "held: nothing above the band");
        Assert.AreEqual(1f, ReactorRules.Throttle(ThermalRules.HoldHighC + 100f, 1f, true, true, false, overrideHold: true));
        Assert.AreEqual(0.5f, ReactorRules.Throttle(900f, 0.5f, true, true, false, overrideHold: true), 1e-5f, "still capped by Max power");
        Assert.AreEqual(0f, ReactorRules.Throttle(900f, 1f, true, true, true, overrideHold: true), "not while shut down");
        Assert.AreEqual(1f, ThermalRules.HeaterThrottle(ThermalRules.HoldHighC + 50f, true, false, true, overrideHold: true));
        Assert.AreEqual(0f, ThermalRules.HeaterThrottle(ThermalRules.HoldHighC + 50f, true, false, true));
        var states = new PartStates();
        var key = new PartKey(new Int3(0, 0, 0), PartKind.CombustionHeater);
        states.Get(key).Override = true;
        var back = new PartStates();
        back.FromData(states.ToData());
        Assert.IsTrue(back.Get(key).Override, "saved with the ship");
    }

    [Test] public void TheHeatViewStepsOffHotGlowDetailed()
    {
        Assert.AreEqual(HeatView.HotGlow, HeatViews.Default);
        Assert.AreEqual(HeatView.Detailed, HeatViews.Next(HeatView.HotGlow));
        Assert.AreEqual(HeatView.Specific, HeatViews.Next(HeatView.Detailed));
        Assert.AreEqual(HeatView.Off, HeatViews.Next(HeatView.Specific));
        Assert.AreEqual(HeatView.HotGlow, HeatViews.Next(HeatView.Off));
        Assert.AreEqual(HeatView.Specific, HeatViews.FromSaved(3));
        Assert.AreEqual(HeatView.Detailed, HeatViews.FromSaved(2));
        Assert.AreEqual(HeatViews.Default, HeatViews.FromSaved(7), "a bad saved number falls back");
    }

    [Test] public void HeatSpecificMapsActualTemperatureToTheRamp()
    {
        Assert.AreEqual(0f, HeatPalette.SpecificFraction(21f), 1e-5f);
        Assert.AreEqual(0f, HeatPalette.SpecificFraction(-50f), 1e-5f, "below the coldest stop is the coldest colour");
        Assert.AreEqual(1f / 3f, HeatPalette.SpecificFraction(150f), 1e-5f);
        Assert.AreEqual(2f / 3f, HeatPalette.SpecificFraction(400f), 1e-5f);
        Assert.AreEqual(1f, HeatPalette.SpecificFraction(1000f), 1e-5f);
        Assert.AreEqual(1f, HeatPalette.SpecificFraction(5000f), 1e-5f, "above the hottest stop is the hottest colour");
        Assert.AreEqual(0.5f, HeatPalette.SpecificFraction(275f), 1e-5f, "halfway between 150 and 400");
        Vec3 cold = HeatPalette.Rgb(HeatPalette.SpecificFraction(21f)), same = HeatPalette.Rgb(0f);
        Assert.AreEqual(same.X, cold.X, 1e-5f);
        Assert.AreEqual(HeatPalette.Rgb(1f).X, HeatPalette.Rgb(HeatPalette.SpecificFraction(1200f)).X, 1e-5f);
    }

    [Test] public void HeatPartsAreOnTheHeatAndPowerPageAndTheThermalGeneratorTakes1000C()
    {
        foreach (PartKind k in new[] { PartKind.Radiator, PartKind.HeatSink, PartKind.Insulation, PartKind.ThermalGenerator, PartKind.FissionGenerator })
            Assert.AreEqual("Heat and power", PalettePages.Get(PalettePages.PageOf(k)).Name, k.ToString());
        Assert.AreEqual(1000f, PartHeat.ShutdownC(PartKind.ThermalGenerator));
    }
}
