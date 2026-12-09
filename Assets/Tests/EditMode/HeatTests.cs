using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Ship heat: spreading, insulation, heat sinks, radiators and their exposure, shutdown and restart, and the starter ship's behaviour.</summary>
public class HeatTests
{
    static readonly Rot24 Id = Rot24.Identity;

    /// <summary>A row of hull blocks along +X from the origin, with the given kind at each index (Hull where not named).</summary>
    static ShipDesign Row(params PartKind[] kinds)
    {
        var d = new ShipDesign();
        for (int i = 0; i < kinds.Length; i++) Assert.IsNotNull(d.Place(kinds[i], Id, new Int3(i, 0, 0)), $"placing {kinds[i]} at {i}");
        return d;
    }

    static ShipThermal Thermal(ShipDesign d)
    {
        var t = new ShipThermal();
        t.Rebuild(d);
        return t;
    }

    static void Run(ShipThermal t, float seconds, Action<float> work = null, float dt = 0.05f)
    {
        for (float time = 0f; time < seconds - 1e-4f; time += dt)
        {
            work?.Invoke(dt);
            t.Step(dt);
        }
    }

    // ------------------------------------------------------------------ the numbers

    [Test]
    public void ShutdownTemperaturesFollowThePartsTable()
    {
        Assert.AreEqual(150f, PartHeat.ShutdownC(PartKind.Battery));
        Assert.AreEqual(150f, PartHeat.ShutdownC(PartKind.PhotonThruster));
        Assert.AreEqual(400f, PartHeat.ShutdownC(PartKind.Grinder));
        Assert.AreEqual(500f, PartHeat.ShutdownC(PartKind.Radiator));
        Assert.AreEqual(500f, PartHeat.ShutdownC(PartKind.Insulation));
        Assert.AreEqual(1000f, PartHeat.ShutdownC(PartKind.Thruster));
        Assert.AreEqual(21f, PartHeat.AmbientC);
    }

    [Test]
    public void ACapacityIsMassTimesSpecificHeat_AndAHeatSinkHoldsTenTimesMore()
    {
        float hull = PartHeat.Capacity(PartDef.Of(PartKind.Hull));
        Assert.AreEqual(PartDef.Of(PartKind.Hull).Mass * PartHeat.SpecificHeat, hull, 1e-4f);
        Assert.AreEqual(hull * PartHeat.HeatSinkFactor, PartHeat.Capacity(PartDef.Of(PartKind.HeatSink)), 1e-4f);
        Assert.Greater(PartHeat.Capacity(PartDef.Of(PartKind.Grinder)), hull * 10f, "the grinder is a big part");
    }

    // ------------------------------------------------------------------ spreading

    [Test]
    public void PartsStartAtAmbientAndStayThereWithNothingMakingHeat()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull);
        ShipThermal t = Thermal(d);
        Run(t, 30f);
        foreach (ShipPart p in d.Parts) Assert.AreEqual(PartHeat.AmbientC, t.Temperature(p), 1e-3f);
        Assert.AreEqual(0, t.ShutdownCount);
    }

    [Test]
    public void HeatSpreadsToANeighbourAndOnDownTheRow()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull, PartKind.Hull);
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        Run(t, 20f, dt => t.AddHeat(d.Parts[0], 10f * dt));
        float a = t.Temperature(d.Parts[0]), b = t.Temperature(d.Parts[1]), c = t.Temperature(d.Parts[2]);
        Assert.Greater(a, b, "the heated end is hottest");
        Assert.Greater(b, c, "heat falls off along the row");
        Assert.Greater(c, PartHeat.AmbientC + 0.1f, "it reached the far end");
    }

    [Test]
    public void TheHeatAMakesIsKeptWhenNothingLosesIt()
    {
        // A closed lump: the energy added shows up as capacity-weighted temperature rise, less the tiny loss to space.
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull);
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        t.AddHeat(d.Parts[0], 20f);
        t.Step(0.05f);
        float stored = 0f;
        foreach (ShipPart p in d.Parts) stored += t.Capacity(p) * (t.Temperature(p) - PartHeat.AmbientC);
        Assert.AreEqual(20f, stored, 0.1f);
    }

    [Test]
    public void TenthSecondStepsGiveAboutTheSameAnswerAsFineOnes()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull, PartKind.Hull, PartKind.Hull);
        ShipThermal fine = Thermal(d), coarse = Thermal(d);
        for (int i = 0; i < 1000; i++) { fine.AddHeat(d.Parts[0], 20f * 0.01f); fine.Step(0.01f); }  // 20 kW for 10 s
        for (int i = 0; i < 100; i++) { coarse.AddHeat(d.Parts[0], 20f * 0.1f); coarse.Step(0.1f); }
        for (int i = 0; i < 4; i++) Assert.AreEqual(fine.Temperature(d.Parts[i]), coarse.Temperature(d.Parts[i]), 2f);
    }

    [Test]
    public void TheStepStaysStableForAHugeStep()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull, PartKind.Hull);
        ShipThermal t = Thermal(d);
        t.AddHeat(d.Parts[1], 500f);
        t.Step(30f);
        foreach (ShipPart p in d.Parts)
        {
            Assert.IsFalse(float.IsNaN(t.Temperature(p)));
            Assert.GreaterOrEqual(t.Temperature(p), PartHeat.AmbientC);
            Assert.Less(t.Temperature(p), 500f);
        }
    }

    // ------------------------------------------------------------------ insulation and heat sinks

    [Test]
    public void InsulationPassesOnlyAFractionOfTheHeat()
    {
        ShipDesign open = Row(PartKind.Hull, PartKind.Hull, PartKind.Hull);
        ShipDesign wrapped = Row(PartKind.Hull, PartKind.Insulation, PartKind.Hull);
        ShipThermal a = Thermal(open), b = Thermal(wrapped);
        a.RadiatorsOn = b.RadiatorsOn = false;
        Run(a, 10f, dt => a.AddHeat(open.Parts[0], 10f * dt));
        Run(b, 10f, dt => b.AddHeat(wrapped.Parts[0], 10f * dt));
        float openRise = a.Temperature(open.Parts[2]) - PartHeat.AmbientC;
        float wrappedRise = b.Temperature(wrapped.Parts[2]) - PartHeat.AmbientC;
        Assert.Greater(openRise, 5f);
        Assert.Less(wrappedRise, openRise * 0.1f, "the far side of the insulation stays much cooler");
        Assert.Greater(b.Temperature(wrapped.Parts[0]), a.Temperature(open.Parts[0]), "and the heated side, with nowhere to send it, runs hotter");
    }

    [Test]
    public void AHeatSinkTakesTheSameHeatWithAFractionOfTheRise()
    {
        ShipDesign hullOnly = Row(PartKind.Hull);
        ShipDesign sink = Row(PartKind.HeatSink);
        ShipThermal a = Thermal(hullOnly), b = Thermal(sink);
        a.AddHeat(hullOnly.Parts[0], 50f);
        b.AddHeat(sink.Parts[0], 50f);
        a.Step(0.05f);
        b.Step(0.05f);
        float hullRise = a.Temperature(hullOnly.Parts[0]) - PartHeat.AmbientC;
        float sinkRise = b.Temperature(sink.Parts[0]) - PartHeat.AmbientC;
        Assert.AreEqual(hullRise / PartHeat.HeatSinkFactor, sinkRise, hullRise * 0.01f);
    }

    [Test]
    public void AHeatSinkDrawsHeatOutOfItsNeighbourFasterThanHull()
    {
        ShipDesign hullOnly = Row(PartKind.Hull, PartKind.Hull);
        ShipDesign sink = Row(PartKind.Hull, PartKind.HeatSink);
        ShipThermal a = Thermal(hullOnly), b = Thermal(sink);
        a.SetTemperature(hullOnly.Parts[0], 200f);
        b.SetTemperature(sink.Parts[0], 200f);
        a.Step(0.02f);
        b.Step(0.02f);
        float hullDrop = 200f - a.Temperature(hullOnly.Parts[0]);
        float sinkDrop = 200f - b.Temperature(sink.Parts[0]);
        Assert.Greater(sinkDrop, hullDrop * (ShipThermal.HeatSinkConductFactor - 0.5f), "the hot part cools about four times as fast against a sink");
        b.Contacts(sink.Parts[0], out float g, out float plain, out _, out float blocked);
        Assert.AreEqual(plain * ShipThermal.HeatSinkConductFactor, g, 1e-4f);
        Assert.AreEqual(0f, blocked, "a sink blocks nothing");
    }

    // ------------------------------------------------------------------ radiators

    [Test]
    public void ARadiatorWithAClearFaceCoolsTheShip_AndOffItShedsNothing()
    {
        // Hull, then a radiator at the end facing +X (out of the ship).
        var d = new ShipDesign();
        ShipPart hull = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart radiator = d.Place(PartKind.Radiator, Rot24.Facing(new Int3(1, 0, 0)), new Int3(1, 0, 0));
        ShipThermal on = Thermal(d), off = Thermal(d);
        on.RadiatorsOn = true;
        off.RadiatorsOn = false;
        Assert.AreEqual(1, on.RadiatorCount);
        foreach (ShipThermal t in new[] { on, off }) { t.SetTemperature(hull, 200f); t.SetTemperature(radiator, 200f); }
        on.Step(0.05f);
        off.Step(0.05f);
        Assert.Greater(on.RadiatedKW, 100f, "a 180 degree radiator sheds hundreds of kW");
        Assert.AreEqual(0f, off.RadiatedKW, 1e-4f);
        Run(on, 20f);
        Run(off, 20f);
        Assert.Less(on.Temperature(hull), 100f, "with the radiator on, the ship has cooled a lot");
        Assert.Greater(off.Temperature(hull), 195f, "off, only the tiny loss to space remains");
    }

    [Test]
    public void ARadiatorsFaceMustHaveAClearViewOfSpace()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart radiator = d.Place(PartKind.Radiator, Rot24.Facing(new Int3(1, 0, 0)), new Int3(1, 0, 0));
        Assert.AreEqual(1f, ShipExposure.Radiator(d, radiator));
        Assert.AreEqual(1, Thermal(d).RadiatorCount);
        d.Place(PartKind.Hull, Id, new Int3(2, 0, 0)); // something in front of the fins
        Assert.AreEqual(0f, ShipExposure.Radiator(d, radiator));
        ShipThermal t = Thermal(d);
        Assert.AreEqual(0, t.RadiatorCount);
        Assert.AreEqual(0f, t.RadiatorKWPerC);
    }

    [Test]
    public void SpaceLossAloneIsSmall_SoRadiatorsMatter()
    {
        var d = new ShipDesign();
        ShipPart hull = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        t.SetTemperature(hull, 121f);
        Run(t, 60f);
        Assert.Greater(t.Temperature(hull), 110f, "a minute of loose heat loss barely moves a 100 degree part");
    }

    // ------------------------------------------------------------------ shutdown

    [Test]
    public void APartShutsDownAtItsLimit_AndRestartsOnlyNearAmbient()
    {
        var d = new ShipDesign();
        ShipPart battery = d.Place(PartKind.Battery, Id, new Int3(0, 0, 0));
        ShipThermal t = Thermal(d);
        t.SetTemperature(battery, 149f);
        Assert.IsFalse(t.IsShutdown(battery));
        t.SetTemperature(battery, 150f);
        Assert.IsTrue(t.IsShutdown(battery));
        Assert.AreEqual(1, t.ShutdownCount);

        t.SetTemperature(battery, 100f);
        Assert.IsTrue(t.IsShutdown(battery), "cooler than its limit is not enough");
        t.SetTemperature(battery, PartHeat.AmbientC + ShipThermal.HysteresisC + 1f);
        Assert.IsTrue(t.IsShutdown(battery));
        t.SetTemperature(battery, PartHeat.AmbientC + ShipThermal.HysteresisC);
        Assert.IsFalse(t.IsShutdown(battery), "near ambient it starts again");
        Assert.AreEqual(0, t.ShutdownCount);
    }

    [Test]
    public void TheHottestPartIsTheOneNearestItsOwnLimit()
    {
        var d = new ShipDesign();
        ShipPart hull = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));            // limit 500
        ShipPart battery = d.Place(PartKind.Battery, Id, new Int3(1, 0, 0));      // limit 150
        ShipThermal t = Thermal(d);
        t.SetTemperature(hull, 200f);
        t.SetTemperature(battery, 120f);
        Assert.AreSame(battery, t.Hottest, "120 of 150 is closer to shutdown than 200 of 500");
        Assert.AreEqual(120f, t.HottestC, 1e-3f);
    }

    [Test]
    public void GlowRunsFromOneHundredDegreesToTheShutdownTemperature()
    {
        var d = new ShipDesign();
        ShipPart battery = d.Place(PartKind.Battery, Id, new Int3(0, 0, 0));
        ShipThermal t = Thermal(d);
        t.SetTemperature(battery, 90f);
        Assert.AreEqual(0f, t.Glow(battery));
        t.SetTemperature(battery, 125f);
        Assert.AreEqual(0.5f, t.Glow(battery), 1e-3f);
        t.SetTemperature(battery, 149f);
        Assert.Greater(t.Glow(battery), 0.95f);
    }

    // ------------------------------------------------------------------ the design changes

    [Test]
    public void RebuildKeepsHeatAndShutdownByPartId_AndForgetsWhatIsGone()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Battery, Id, new Int3(0, 0, 0));
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        ShipThermal t = Thermal(d);
        t.SetTemperature(a, 160f);
        t.SetTemperature(b, 90f);
        Assert.IsTrue(t.IsShutdown(a));

        ShipPart extra = d.Place(PartKind.Hull, Id, new Int3(3, 0, 0));
        t.Rebuild(d);
        Assert.AreEqual(160f, t.Temperature(a), 1e-3f);
        Assert.IsTrue(t.IsShutdown(a));
        Assert.AreEqual(90f, t.Temperature(b), 1e-3f);
        Assert.AreEqual(PartHeat.AmbientC, t.Temperature(extra), 1e-3f, "a new part starts at ambient");

        Assert.IsTrue(d.Remove(extra, out _));
        t.Rebuild(d);
        Assert.IsFalse(t.Tracks(extra));
        Assert.AreEqual(PartHeat.AmbientC, t.Temperature(extra), "an untracked part reads as ambient");
        Assert.AreEqual(160f, t.Temperature(a), 1e-3f);
    }

    [Test]
    public void AScaffoldHoldsNoHeatAndPassesNone()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart scaffold = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        scaffold.Built = false;
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        Assert.IsFalse(t.Tracks(scaffold));
        Run(t, 20f, dt => t.AddHeat(a, 10f * dt));
        Assert.AreEqual(PartHeat.AmbientC, t.Temperature(c), 1e-3f, "heat doesn't cross the unbuilt part");

        scaffold.Built = true;
        t.Rebuild(d);
        Run(t, 20f, dt => t.AddHeat(a, 10f * dt));
        Assert.Greater(t.Temperature(c), PartHeat.AmbientC + 0.1f, "once it is built the heat gets through");
    }

    [Test]
    public void ClearForgetsEverything()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Battery, Id, new Int3(0, 0, 0));
        ShipThermal t = Thermal(d);
        t.SetTemperature(a, 200f);
        t.Clear();
        Assert.IsFalse(t.Tracks(a));
        Assert.IsNull(t.Hottest);
        Assert.AreEqual(0, t.ShutdownCount);
        t.Rebuild(d);
        Assert.AreEqual(PartHeat.AmbientC, t.Temperature(a), 1e-3f);
    }

    [Test]
    public void ABigShipStaysStable()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        for (int x = 0; x < 8; x++)
        for (int y = 0; y < 8; y++)
        for (int z = 0; z < 8; z++) d.Place(PartKind.Hull, Id, new Int3(x, y, z));
        Assert.AreEqual(512, d.Count);
        ShipThermal t = Thermal(d);
        for (int i = 0; i < 300; i++)
        {
            t.AddHeat(d.Parts[0], 100f * 0.1f);
            t.Step(0.1f);
        }
        Assert.IsFalse(float.IsNaN(t.HottestC));
        Assert.Greater(t.HottestC, PartHeat.AmbientC);
        Assert.Less(t.HottestC, 500f);
    }

    // ------------------------------------------------------------------ the starter ship

    /// <summary>The heat the starter ship's parts make while grinding and towing, or flying flat out forward, per second.</summary>
    static void Work(ShipThermal t, ShipDesign d, bool grind, bool thrust, float dt)
    {
        foreach (ShipPart p in d.Parts)
        {
            if (t.IsShutdown(p)) continue; // a part that is down works no more
            float kw = 0f;
            switch (p.Kind)
            {
                case PartKind.Grinder: case PartKind.TowingTether: if (grind) kw = PartHeat.WorkKW(p.Kind); break;
                case PartKind.Thruster: if (thrust && p.Facing.Z == 1) kw = PartHeat.WorkKW(p.Kind); break;      // the two main thrusters push forward
                case PartKind.PhotonThruster: if (thrust) kw = PartHeat.WorkKW(p.Kind); break;
                case PartKind.Gyroscope: if (thrust) kw = PartHeat.WorkKW(p.Kind) * 0.5f; break;
                case PartKind.Battery: kw = PartHeat.WorkKW(p.Kind) * (grind && thrust ? 0.8f : 0.4f); break;     // by how hard the ship draws
                case PartKind.SolarGenerator: kw = PartHeat.WorkKW(p.Kind) * 0.5f; break;
            }
            if (kw > 0f) t.AddHeat(p, kw * dt);
        }
    }

    /// <summary>Runs the starter ship; returns the time of the first shutdown, or -1 if nothing shut down.</summary>
    static float RunStarter(ShipThermal t, ShipDesign d, bool grind, bool thrust, float seconds)
    {
        const float dt = 0.1f;
        for (float time = 0f; time < seconds; time += dt)
        {
            Work(t, d, grind, thrust, dt);
            t.Step(dt);
            if (t.ShutdownCount > 0) return time;
        }
        return -1f;
    }

    [Test]
    public void TheStarterShipHasTwoRadiatorsWithAClearView()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        Assert.AreEqual(2, t.RadiatorCount);
        Assert.AreEqual(2f * ShipThermal.RadiatorFullKWPerC, t.RadiatorKWPerC, 1e-4f);
    }

    [Test]
    public void TheStarterShipIsSafeGrindingAndTowingForAWhile_RadiatorsOn()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = true;
        Assert.AreEqual(-1f, RunStarter(t, d, true, false, 20f * 60f), "no part shuts down in twenty minutes of grinding and towing");
        Assert.Less(t.Fraction(t.Hottest), 0.8f, "and it keeps a margin");
    }

    [Test]
    public void TheStarterShipIsSafeFlyingFlatOutForward_RadiatorsOn()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = true;
        Assert.AreEqual(-1f, RunStarter(t, d, false, true, 20f * 60f), "no part shuts down in twenty minutes of full thrust");
        Assert.Less(t.Fraction(t.Hottest), 0.8f);
    }

    [Test]
    public void TheStarterShipSettlesWithRadiatorsOn()
    {
        // Sustained everything at once is the hard case: it settles (the radiators balance it) instead of climbing forever.
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        RunStarter(t, d, true, true, 10f * 60f);
        float tenMinutes = t.HottestC;
        RunStarter(t, d, true, true, 5f * 60f);
        Assert.AreEqual(tenMinutes, t.HottestC, 5f, "five more minutes change little");
    }

    [Test]
    public void GrindingWithRadiatorsOffClimbsToAShutdownInMinutes()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        float when = RunStarter(t, d, true, false, 10f * 60f);
        Assert.Greater(when, 60f, "not at once");
        Assert.Less(when, 3f * 60f, "but within a couple of minutes");
    }

    [Test]
    public void FlyingFlatOutWithRadiatorsOffClimbsToAShutdownInAboutAMinute()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        float when = RunStarter(t, d, false, true, 10f * 60f);
        Assert.Greater(when, 30f);
        Assert.Less(when, 2f * 60f);
        bool anyDown = false;
        foreach (ShipPart p in d.Parts) if (t.IsShutdown(p)) { anyDown = true; Assert.AreEqual(PartKind.PhotonThruster, p.Kind, "the photon thrusters, the most delicate, go first"); }
        Assert.IsTrue(anyDown);
    }

    [Test]
    public void TurningTheRadiatorsOnBringsAShutDownShipBackWithinMinutes()
    {
        ShipDesign d = StarterShip.Create();
        ShipThermal t = Thermal(d);
        t.RadiatorsOn = false;
        Assert.GreaterOrEqual(RunStarter(t, d, false, true, 10f * 60f), 0f);
        Run(t, 60f, null, 0.1f);
        Assert.Greater(t.ShutdownCount, 0, "left alone with the radiators off it stays down");

        t.RadiatorsOn = true;
        float back = -1f;
        for (float time = 0f; time < 15f * 60f; time += 0.1f)
        {
            t.Step(0.1f);
            if (t.ShutdownCount == 0) { back = time; break; }
        }
        Assert.GreaterOrEqual(back, 0f, "everything restarts");
        Assert.Less(back, 6f * 60f);
    }

    // ------------------------------------------------------------------ the overlay: colours and readouts

    static float Dist(Vec3 a, Vec3 b) => (a - b).Magnitude;

    [Test]
    public void TheOverlayRampRunsBlueGreenYellowRed()
    {
        Vec3 cold = HeatPalette.Rgb(0f), mid = HeatPalette.Rgb(0.4f), warm = HeatPalette.Rgb(0.6f), hot = HeatPalette.Rgb(1f);
        Assert.Greater(cold.Z, cold.X + 0.5f, "ambient is blue");
        Assert.Greater(mid.Y, mid.X + 0.4f, "a third of the way is green");
        Assert.Greater(mid.Y, mid.Z + 0.4f);
        Assert.Greater(warm.X, 0.9f, "yellow: red and green both high");
        Assert.Greater(warm.Y, 0.8f);
        Assert.Greater(hot.X, hot.Y + 0.6f, "shutdown is red");
        Assert.Greater(hot.X, hot.Z + 0.6f);
    }

    [Test]
    public void TheOverlayRampIsClampedAndContinuous()
    {
        Assert.AreEqual(HeatPalette.Rgb(0f), HeatPalette.Rgb(-3f));
        Assert.AreEqual(HeatPalette.Rgb(1f), HeatPalette.Rgb(7f));
        Assert.AreEqual(HeatPalette.Rgb(0f), HeatPalette.Rgb(float.NaN));
        Vec3 last = HeatPalette.Rgb(0f);
        for (int i = 1; i <= 100; i++)
        {
            Vec3 now = HeatPalette.Rgb(i / 100f);
            Assert.Less(Dist(last, now), 0.12f, $"no jump at {i}%");
            last = now;
        }
    }

    [Test]
    public void AShutDownPartIsMagentaAndNothingOnTheRampIs()
    {
        foreach (float pulse in new[] { 0f, 0.5f, 1f })
        {
            Vec3 dead = HeatPalette.ShutdownRgb(pulse);
            Assert.Greater(dead.X, dead.Y + 0.3f, "magenta: red and blue over green");
            Assert.Greater(dead.Z, dead.Y + 0.3f);
            for (int i = 0; i <= 100; i++) Assert.Greater(Dist(dead, HeatPalette.Rgb(i / 100f)), 0.3f, $"pulse {pulse} apart from ramp {i}%");
        }
        Assert.Greater(HeatPalette.ShutdownRgb(1f).Magnitude, HeatPalette.ShutdownRgb(0f).Magnitude, "it pulses");
    }

    [Test]
    public void StoredHeatIsCapacityTimesRiseAboveAmbient()
    {
        ShipDesign d = Row(PartKind.Hull);
        ShipThermal t = Thermal(d);
        ShipPart p = d.Parts[0];
        Assert.AreEqual(0f, t.StoredKJ(p), 1e-4f);
        t.SetTemperature(p, PartHeat.AmbientC + 50f);
        Assert.AreEqual(t.Capacity(p) * 50f, t.StoredKJ(p), 1e-3f);
        Assert.AreEqual(0f, t.StoredKJ(null));
    }

    [Test]
    public void TheRestartTemperatureIsAmbientPlusTheHysteresis()
    {
        Assert.AreEqual(51f, ShipThermal.RestartC, 1e-4f);
        ShipDesign d = Row(PartKind.Battery);
        ShipThermal t = Thermal(d);
        ShipPart p = d.Parts[0];
        t.SetTemperature(p, 200f);
        Assert.IsTrue(t.IsShutdown(p));
        t.SetTemperature(p, ShipThermal.RestartC + 1f);
        Assert.IsTrue(t.IsShutdown(p), "still down just above the restart temperature");
        t.RadiatorsOn = false;
        t.Step(0.1f);
        t.SetTemperature(p, ShipThermal.RestartC);
        t.Step(0.1f);
        Assert.IsFalse(t.IsShutdown(p));
    }

    [Test]
    public void MadeKWFollowsWhatAPartAddsAndFadesWhenItStops()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull);
        ShipThermal t = Thermal(d);
        ShipPart p = d.Parts[0];
        Assert.AreEqual(0f, t.MadeKW(p));
        t.AddHeat(p, 0.5f); // 5 kW over a tenth of a second
        t.Step(0.1f);
        Assert.Greater(t.MadeKW(p), 0f);
        Assert.Less(t.MadeKW(p), 5f, "smoothed, not the raw rate");
        Run(t, 10f, dt => t.AddHeat(p, 5f * dt), 0.1f);
        Assert.AreEqual(5f, t.MadeKW(p), 0.05f);
        Assert.AreEqual(0f, t.MadeKW(d.Parts[1]), 1e-4f, "its neighbour makes none");
        Run(t, 10f, null, 0.1f);
        Assert.Less(t.MadeKW(p), 0.01f);
        Assert.AreEqual(0f, t.MadeKW(null));
    }

    [Test]
    public void SpaceAndRadiatorSheddingAreReadOffTheTemperature()
    {
        ShipDesign d = Row(PartKind.Radiator, PartKind.Hull);
        ShipThermal t = Thermal(d);
        ShipPart radiator = d.Parts[0], hull = d.Parts[1];
        Assert.AreEqual(0f, t.SpaceKW(radiator), 1e-6f, "nothing at ambient");
        t.SetTemperature(radiator, PartHeat.AmbientC + 100f);
        t.SetTemperature(hull, PartHeat.AmbientC + 100f);
        Assert.Greater(t.SpaceKW(hull), 0f);
        Assert.Less(t.SpaceKW(hull), 1f, "space alone sheds little");
        Assert.AreEqual(0f, t.RadiatorKW(hull), "a hull block is no radiator");
        Assert.AreEqual(0f, t.Exposure(hull));
        float exposure = t.Exposure(radiator);
        Assert.Greater(exposure, 0f);
        Assert.LessOrEqual(exposure, 1f);
        Assert.AreEqual(ShipThermal.RadiatorFullKWPerC * exposure * 100f, t.RadiatorKW(radiator), 1e-2f);
        t.RadiatorsOn = false;
        Assert.AreEqual(0f, t.RadiatorKW(radiator), "off it sheds nothing");
        Assert.AreEqual(exposure, t.Exposure(radiator), 1e-6f, "its view of space doesn't change");
    }

    [Test]
    public void TheReadoutsAreZeroForAPartThatIsNotTracked()
    {
        var t = new ShipThermal();
        ShipDesign d = Row(PartKind.Hull);
        Assert.AreEqual(0f, t.StoredKJ(d.Parts[0]));
        Assert.AreEqual(0f, t.MadeKW(d.Parts[0]));
        Assert.AreEqual(0f, t.SpaceKW(d.Parts[0]));
        Assert.AreEqual(0f, t.RadiatorKW(d.Parts[0]));
        Assert.AreEqual(0f, t.Exposure(d.Parts[0]));
    }

    [Test]
    public void RebuildKeepsTheMadeReadout()
    {
        ShipDesign d = Row(PartKind.Hull);
        ShipThermal t = Thermal(d);
        t.AddHeat(d.Parts[0], 1f);
        t.Step(0.1f);
        float before = t.MadeKW(d.Parts[0]);
        t.Rebuild(d);
        Assert.AreEqual(before, t.MadeKW(d.Parts[0]), 1e-5f);
    }
}
