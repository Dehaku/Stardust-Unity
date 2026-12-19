using NUnit.Framework;

/// <summary>Ship exposure (rays from a face, blocked by the ship's own cells), the solar output and the power grid.</summary>
public class ShipPowerTests
{
    static readonly Rot24 Id = Rot24.Identity;
    // The Stardust scene's sun: the direction toward the directional light (behind and above the ship, to its right).
    static readonly Vec3 Sun = new Vec3(0.527f, 0.574f, -0.628f).Normalized;

    // ------------------------------------------------------------------ exposure

    [Test]
    public void AOneBlockFaceHasOneRay_ClearOrBlocked()
    {
        var d = new ShipDesign();
        ShipPart t = d.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, 0)); // pushes forward; nozzle looks back
        Assert.AreEqual(1f, ShipExposure.Thruster(d, t));
        d.Place(PartKind.Hull, Id, new Int3(0, 0, -1));
        Assert.AreEqual(0f, ShipExposure.Thruster(d, t));
    }

    [Test]
    public void AThrusterIsBlockedByAHullFarBehindIt()
    {
        var d = new ShipDesign();
        ShipPart t = d.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, 0));
        // A hull wall that reaches around to sit five cells behind the nozzle, joined to the ship by a side column.
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        for (int z = -1; z >= -5; z--) Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(1, 0, z)));
        Assert.AreEqual(1f, ShipExposure.Thruster(d, t), "nothing is in the line yet");
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(0, 0, -5)));
        Assert.AreEqual(0f, ShipExposure.Thruster(d, t), "the hull five cells back blocks the nozzle");

        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1, s.BlockedThrusters);
        Assert.IsFalse(s.Thrusters[0].Active);
        Assert.AreEqual(0f, s.ThrustCapacity[ShipDirs.Index(Int3.Forward)], "no thrust at all");
    }

    [Test]
    public void TheThreeByThreeFaceCountsFiveRaysAndABlockedCornerCostsAFifth()
    {
        var d = new ShipDesign();
        ShipPart panel = d.Place(PartKind.SolarGenerator, Id, new Int3(0, 0, 0)); // 3 x 3 x 1, face +Z
        Vec3 ahead = new Vec3(0, 0, 1);
        Assert.AreEqual(1f, ShipExposure.Star(d, panel, ahead));

        d.Place(PartKind.Hull, Id, new Int3(1, 0, 1)); // an edge block in front: not one of the five rays
        Assert.AreEqual(1f, ShipExposure.Star(d, panel, ahead), 1e-6f);
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 1)); // a corner block
        Assert.AreEqual(0.8f, ShipExposure.Star(d, panel, ahead), 1e-6f);
        d.Place(PartKind.Hull, Id, new Int3(1, 1, 1)); // the centre block
        Assert.AreEqual(0.6f, ShipExposure.Star(d, panel, ahead), 1e-6f);
    }

    [Test]
    public void AFaceTurnedAwayFromTheStarHasNoExposure()
    {
        var d = new ShipDesign();
        ShipPart panel = d.Place(PartKind.SolarGenerator, Id, new Int3(0, 0, 0));
        Assert.AreEqual(0f, ShipExposure.Star(d, panel, new Vec3(0, 0, -1)));
        Assert.AreEqual(0f, ShipExposure.Star(d, panel, new Vec3(1, 0, 0)), "edge on");
    }

    [Test]
    public void ANeighbourShadesTheRaysThatPassThroughIt()
    {
        var d = new ShipDesign();
        ShipPart panel = d.Place(PartKind.SolarGenerator, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(2, 0, 1)); // in front of the corner block (2,0)
        // Sun 60 degrees off the face's normal, toward +X: the rays from (2,0) and (0,0) cross that hull, the other three get out.
        Vec3 slant = new Vec3(0.866f, 0f, 0.5f);
        Assert.AreEqual(0.6f, ShipExposure.Star(d, panel, slant), 1e-6f);
    }

    // ------------------------------------------------------------------ solar output

    [Test]
    public void SolarOutputFollowsTheAngleToTheStar()
    {
        var d = new ShipDesign();
        ShipPart panel = d.Place(PartKind.SolarGenerator, Id, new Int3(0, 0, 0));
        Assert.AreEqual(150f, ShipExposure.SolarOutput(d, panel, new Vec3(0, 0, 1)), 1e-3f, "facing the star");
        Assert.AreEqual(75f, ShipExposure.SolarOutput(d, panel, new Vec3(0.866025f, 0f, 0.5f)), 0.1f, "60 degrees off: cos 0.5");
        Assert.AreEqual(150f * 0.7071f, ShipExposure.SolarOutput(d, panel, new Vec3(1, 0, 1)), 0.1f, "45 degrees off");
        Assert.AreEqual(0f, ShipExposure.SolarOutput(d, panel, new Vec3(1, 0, 0)), 1e-3f, "edge on");
        Assert.AreEqual(0f, ShipExposure.SolarOutput(d, panel, new Vec3(0, 0, -1)), "back to the star");
    }

    [Test]
    public void ThePanelsFaceIsItsFacingTurnedByItsOrientation()
    {
        var d = new ShipDesign();
        // Turned to face up: it lies flat (3 x 1 x 3) and takes sun from above.
        ShipPart roof = d.Place(PartKind.SolarGenerator, Rot24.Facing(Int3.Up), new Int3(0, 0, 0));
        Assert.AreEqual(Int3.Up, roof.Facing);
        Assert.AreEqual(150f, ShipExposure.SolarOutput(d, roof, new Vec3(0, 1, 0)), 1e-3f);
        Assert.AreEqual(0f, ShipExposure.SolarOutput(d, roof, new Vec3(0, -1, 0)));
    }

    // ------------------------------------------------------------------ the grid

    static void RunSteps(PowerGrid grid, int steps, float dt, params (PowerUser user, float kW)[] draws)
    {
        for (int i = 0; i < steps; i++)
        {
            foreach (var (user, kW) in draws) grid.Draw(user, kW);
            grid.Step(dt);
        }
    }

    [Test]
    public void ABatteryChargesFromTheGenerationAndStopsWhenFull()
    {
        var grid = new PowerGrid();
        grid.SetSources(1000f, 100f);
        Assert.AreEqual(1000f, grid.Stored, "a new ship starts full");
        grid.Stored = 0f;
        RunSteps(grid, 5, 1f);
        Assert.AreEqual(500f, grid.Stored, 1e-3f);
        RunSteps(grid, 20, 1f);
        Assert.AreEqual(1000f, grid.Stored, 1e-3f, "clamped at the capacity");
    }

    [Test]
    public void TheBatteryDrainsByTheDrawLessTheGenerationAndRunsOut()
    {
        var grid = new PowerGrid();
        grid.SetSources(1000f, 20f);
        RunSteps(grid, 5, 1f, (PowerUser.TowingTether, 100f));
        Assert.AreEqual(1000f - 5 * 80f, grid.Stored, 1e-2f);

        var dry = new PowerGrid();
        dry.SetSources(1000f, 0f);
        int steps = 0;
        bool powered = true;
        while (powered && steps < 1000)
        {
            powered = dry.Draw(PowerUser.TowingTether, 100f);
            dry.Step(0.1f);
            if (powered) steps++;
        }
        Assert.AreEqual(100, steps, 2, "1,000 kJ at 100 kW lasts 10 s");
        Assert.AreEqual(0f, dry.Stored, 1e-2f);
        Assert.IsFalse(dry.Draw(PowerUser.TowingTether, 100f));
        Assert.AreEqual(PowerState.Short, dry.StateOf(PowerUser.TowingTether));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WhenPowerIsShortTheLowerPrioritiesGoOffFirst_WhateverTheCallOrder(bool lowestFirst)
    {
        var grid = new PowerGrid();
        grid.SetSources(0f, 120f); // no batteries: only the generation
        PowerUser[] order = lowestFirst
            ? new[] { PowerUser.BuilderBays, PowerUser.Grinder, PowerUser.TowingTether, PowerUser.Gyroscopes }
            : new[] { PowerUser.Gyroscopes, PowerUser.TowingTether, PowerUser.Grinder, PowerUser.BuilderBays };
        float Kw(PowerUser u) => u == PowerUser.Gyroscopes ? 10f : 100f;
        var result = new System.Collections.Generic.Dictionary<PowerUser, bool>();
        for (int step = 0; step < 4; step++)
        {
            foreach (PowerUser u in order) result[u] = grid.Draw(u, Kw(u));
            grid.Step(0.02f);
        }
        Assert.IsTrue(result[PowerUser.Gyroscopes]);
        Assert.IsTrue(result[PowerUser.TowingTether], "10 + 100 fits in 120 kW");
        Assert.IsFalse(result[PowerUser.Grinder]);
        Assert.IsFalse(result[PowerUser.BuilderBays]);
        Assert.AreEqual(PowerState.On, grid.StateOf(PowerUser.TowingTether));
        Assert.AreEqual(PowerState.Short, grid.StateOf(PowerUser.Grinder));
        Assert.AreEqual(310f, grid.Demand, 1e-3f);
        Assert.AreEqual(110f, grid.Consumption, 1e-3f);
    }

    [Test]
    public void AUserThatAsksForNothingIsIdleAndStoredEnergyCoversAShortfall()
    {
        var grid = new PowerGrid();
        grid.SetSources(10000f, 50f);
        Assert.IsTrue(grid.Draw(PowerUser.Grinder, 100f));
        Assert.IsTrue(grid.Draw(PowerUser.TowingTether, 100f), "the battery covers what the generation can't");
        grid.Step(0.02f);
        Assert.AreEqual(PowerState.Idle, grid.StateOf(PowerUser.Gyroscopes));
        Assert.AreEqual(PowerState.On, grid.StateOf(PowerUser.Grinder));
        Assert.AreEqual(10000f - 150f * 0.02f, grid.Stored, 1e-3f);
    }

    // ------------------------------------------------------------------ the starter ship

    [Test]
    public void TheStarterShipHasABatteryAndASolarPanel()
    {
        ShipDesign d = StarterShip.Create();
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(20000f, s.EnergyCapacity); // two batteries
        Assert.AreEqual(150f, s.SolarOutput);
        float use = 0f;
        foreach (ShipPart p in d.Parts) use += p.Def.PowerUse;
        Assert.AreEqual(use, s.PeakPowerUse, 1e-3f, "every user running at once");
        Assert.GreaterOrEqual(s.PeakPowerUse, 210f, "gyroscope 10 + tractor 100 + grinder 100, and the builder bay");
        Assert.AreEqual(0, s.BlockedThrusters, "the exposure rays leave every starter thruster clear");
        foreach (ThrusterSpec t in s.Thrusters) Assert.AreEqual(1f, t.Exposure);
    }

    [Test]
    public void TheStarterShipMakesPositivePowerIdleInTheSunAtItsStartOrientation()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart roof = d.Find(PartKind.SolarGenerator);
        Assert.AreEqual(Int3.Up, roof.Facing, "the roof panel faces up");
        float generation = ShipExposure.SolarOutput(d, roof, Sun);
        Assert.Greater(generation, 40f, "good sun on the roof");

        var grid = new PowerGrid();
        grid.SetSources(ShipStats.Compute(d).EnergyCapacity, generation);
        grid.Stored = 5000f;
        RunSteps(grid, 100, 0.1f); // idle: the gyroscope asks for nothing
        Assert.Greater(grid.Stored, 5000f, "the battery charges");
        Assert.Greater(grid.Generation - grid.Consumption, 0f);
    }

    [Test]
    public void TheStarterBatteryRunsTheGrinderAndTheTractorForAtLeastAMinute()
    {
        ShipDesign d = StarterShip.Create();
        ShipStats s = ShipStats.Compute(d);
        var grid = new PowerGrid();
        grid.SetSources(s.EnergyCapacity, ShipExposure.SolarOutput(d, d.Find(PartKind.SolarGenerator), Sun));
        Assert.AreEqual(s.EnergyCapacity, grid.Stored, "starts full");
        const float dt = 0.02f;
        for (int i = 0; i < 3000; i++) // 60 s
        {
            Assert.IsTrue(grid.Draw(PowerUser.TowingTether, 100f), "tractor at " + i * dt + " s");
            Assert.IsTrue(grid.Draw(PowerUser.Grinder, 100f), "grinder at " + i * dt + " s");
            grid.Step(dt);
        }
        Assert.Greater(grid.Stored, 0f);
    }
}
