using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Milestone 15 part C: the Mining Drill, the Transport bay and the Harvest Nearest Asteroids order.</summary>
public class HarvestTests
{
    static readonly Rot24 Id = Rot24.Identity;

    [Test]
    public void ABigVoxelIsPaidOutAsItIsDrilled()
    {
        // A planet: voxels of 25 m, so one density unit is about 1,230 Mass, more than a 500 Mass hold.
        float unit = DrillRules.UnitMass(25f);
        Assert.Greater(unit, 1000f);
        Assert.IsTrue(DrillRules.PaidInParts(unit, 1f));
        Assert.IsFalse(DrillRules.PaidInParts(DrillRules.UnitMass(0.5f), 1f), "an asteroid is drilled as before");
        var advance = new DrillAdvance();
        double paid = 0.0; int taken = 0, visible = DrillRules.MaxDensity - DrillRules.SurfaceLevel;
        for (int i = 0; i < 40000; i++) { advance.Pay(0.25f); paid += 0.25; int u = advance.Settle(unit, visible); taken += u; visible -= u; }
        Assert.AreEqual((int)(paid / unit), taken, "the rock loses what was paid, a unit at a time");
        Assert.Less(advance.Paid, unit);
        advance.Pay(unit * 3f);
        Assert.AreEqual(1, advance.Settle(unit, 1), "never more than the voxel has");
        Assert.AreEqual(0, advance.Settle(unit, 0));
        Assert.Greater(advance.Paid, unit, "the rest waits for the next voxel");
    }

    [Test]
    public void AWholePlanetsWorthOfCreditsDoesNotWrapRound() => Assert.AreEqual(int.MaxValue, Economy.Credits(5e9f));

    // ------------------------------------------------------------------ the drill part

    [Test]
    public void TheDrillAndTheTransportBayAreAppendedLastAndOnThePalette()
    {
        Assert.AreEqual((int)PartKind.Hyperdrive + 1, (int)PartKind.Drill, "saves store part counts by index: new kinds go last");
        Assert.AreEqual((int)PartKind.Drill + 1, (int)PartKind.TransportBay);
        Assert.AreEqual((int)PartKind.TransportBay + 1, (int)PartKind.SensorArray);
        Assert.AreEqual(new Int3(1, 1, 1), PartDef.Of(PartKind.Drill).Size);
        Assert.AreEqual(new Int3(1, 1, 1), PartDef.Of(PartKind.TransportBay).Size);
        Assert.AreEqual(2, PalettePages.PageOf(PartKind.Drill));
        Assert.AreEqual(0, PalettePages.PageOf(PartKind.TransportBay));
    }

    [Test]
    public void TheDrillIsMachineryWithMediumHeatAndItsOwnPowerUser()
    {
        Assert.AreEqual(HeatGroup.Machinery, PartHeat.Group(PartKind.Drill));
        Assert.AreEqual(400f, PartHeat.ShutdownC(PartKind.Drill));
        Assert.AreEqual(PartHeat.MediumKW, PartHeat.WorkKW(PartKind.Drill));
        Assert.AreEqual(1f, PartDef.Of(PartKind.Drill).PowerUse);
        Assert.Greater((int)PowerUser.Drill, (int)PowerUser.Grinder);
        Assert.Less((int)PowerUser.Drill, (int)PowerUser.BuilderBays);
        Assert.AreEqual(PowerUser.Hyperdrive, (PowerUser)(Enum.GetValues(typeof(PowerUser)).Length - 1));
    }

    [Test]
    public void TheDrillTakesOneMassASecondAtTier1AndMoreWithItsTier()
    {
        PartDef def = PartDef.Of(PartKind.Drill);
        Assert.AreEqual(1f, DrillRules.Rate(def, 1), 1e-5f);
        Assert.AreEqual(27f * 1.05f, DrillRules.Rate(def, 2), 1e-3f, "27 blocks times the 5% size bonus");
        Assert.AreEqual(125f * 1.10f, DrillRules.Rate(def, 3), 1e-3f);
        var d = new ShipDesign();
        ShipPart p = d.Place(PartKind.Drill, 2, Id, new Int3(0, 0, 0), out string why);
        Assert.IsNotNull(p, why);
        Assert.AreEqual(DrillRules.Rate(def, 2), DrillRules.Rate(p), 1e-5f);
        Assert.AreEqual(27f, p.PowerUse, 1e-4f, "1 kW per block");
        Assert.AreEqual(27f * PartHeat.MediumKW, p.HeatKW, 1e-3f);
    }

    [Test]
    public void ADensityUnitOfAVoxelHoldsItsShareOfTenMassPerCubicMetre()
    {
        float half = 0.5f; // the home asteroids' voxels
        Assert.AreEqual(1.25f, DrillRules.VoxelMass(255, half), 1e-4f);
        Assert.AreEqual(1.25f / 127f, DrillRules.UnitMass(half), 1e-6f);
        Assert.AreEqual(0f, DrillRules.VoxelMass(128, half), "at the surface level there is no rock");
        Assert.AreEqual(0f, DrillRules.VoxelMass(40, half));
        Assert.IsTrue(DrillRules.IsSolid(129));
        Assert.IsFalse(DrillRules.IsSolid(128));
    }

    [Test]
    public void TheDrillTakesWholeUnitsAndKeepsTheRestOfItsBudget()
    {
        float unit = DrillRules.UnitMass(0.5f); // 0.00984
        int n = DrillRules.Take(0.05f, unit, 127, 100f, out float taken);
        Assert.AreEqual(5, n);
        Assert.AreEqual(5 * unit, taken, 1e-6f);

        Assert.AreEqual(0, DrillRules.Take(unit * 0.9f, unit, 127, 100f, out taken), "less than a unit waits");
        Assert.AreEqual(0f, taken);
        Assert.AreEqual(3, DrillRules.Take(10f, unit, 3, 100f, out _), "no more than the voxel has visible");
        Assert.AreEqual(2, DrillRules.Take(10f, unit, 127, unit * 2.5f, out _), "no more than the cargo has room for");
        Assert.AreEqual(0, DrillRules.Take(10f, unit, 127, 0f, out _), "a full cargo takes nothing");
        Assert.AreEqual(0, DrillRules.Take(10f, unit, 0, 100f, out _));
    }

    [Test]
    public void AVoxelWithNoRockLeftIsClearedRightDown()
    {
        Assert.AreEqual(10, DrillRules.RemoveFor(10, 255), "partly taken: just what was taken");
        Assert.AreEqual(255, DrillRules.RemoveFor(127, 255), "all the visible rock: the whole density, so no ghost voxel is left");
        Assert.AreEqual(140, DrillRules.RemoveFor(12, 140));
    }

    [Test]
    public void ABudgetFillsAtTheRateAndNeverBanksMoreThanItsLimit()
    {
        var b = new DrillBudget();
        float limit = DrillRules.BankLimit(1f, 0.01f);
        Assert.AreEqual(1f, limit, 1e-5f);
        b.Add(0.2f, 1f, limit);
        b.Add(0.2f, 1f, limit);
        Assert.AreEqual(0.4f, b.Mass, 1e-5f);
        b.Add(10f, 1f, limit);
        Assert.AreEqual(limit, b.Mass, 1e-5f, "a long wait makes up one second, no more");
        b.Spend(0.25f);
        Assert.AreEqual(limit - 0.25f, b.Mass, 1e-5f);
        b.Spend(100f);
        Assert.AreEqual(0f, b.Mass);
        Assert.Greater(DrillRules.BankLimit(1f, 79f), 79f, "a ten metre voxel's unit is 79 Mass: the budget must be able to hold one");
    }

    [Test]
    public void DrillingAVoxelAtTheRateTakesItsMassInTheRightTime()
    {
        // A full 0.5 m voxel holds 1.25 Mass: a tier 1 drill, stepping every 0.2 s, empties it in 1.25 s and every unit is accounted for.
        float unit = DrillRules.UnitMass(0.5f), rate = 1f, sunk = 0f;
        int density = 255, steps = 0;
        var budget = new DrillBudget();
        while (DrillRules.IsSolid(density) && steps < 100)
        {
            steps++;
            budget.Add(DrillRules.StepSeconds, rate, DrillRules.BankLimit(rate, unit));
            int units = DrillRules.Take(budget.Mass, unit, density - DrillRules.SurfaceLevel, 100f, out float mass);
            budget.Spend(mass);
            sunk += mass;
            density -= DrillRules.RemoveFor(units, density);
            if (density <= DrillRules.SurfaceLevel) break;
        }
        Assert.AreEqual(1.25f, sunk, 1e-3f);
        Assert.AreEqual(0, Math.Max(0, density - DrillRules.SurfaceLevel));
        Assert.AreEqual(7, steps, "1.25 s of 0.2 s steps");
    }

    [Test]
    public void TheNearestSolidVoxelIsFoundFromTheBoxNotTheCentre()
    {
        Assert.AreEqual(0f, DrillRules.DistanceToBox(0.2f, -0.3f, 0.4f, 0.5f, 0.5f, 0.5f), "inside the box");
        Assert.AreEqual(0.5f, DrillRules.DistanceToBox(0f, 0f, 1f, 0.5f, 0.5f, 0.5f), 1e-5f, "past a face");
        Assert.AreEqual(Math.Sqrt(0.5), DrillRules.DistanceToBox(1f, 1f, 0f, 0.5f, 0.5f, 0.5f), 1e-5f, "past an edge");
        Assert.AreEqual(Math.Sqrt(0.75), DrillRules.DistanceToBox(-1f, -1f, -1f, 0.5f, 0.5f, 0.5f), 1e-5f, "past a corner");
        Assert.Greater(DrillRules.Reach(0.5f), DrillRules.TouchMargin);
        Assert.Greater(DrillRules.Reach(5f), DrillRules.Reach(0.5f), "a coarse body's voxel centres lie deeper in");
    }

    [Test]
    public void TheNearestSetKeepsTheNearestInOrder()
    {
        var set = new NearestSet(3);
        Assert.IsTrue(float.IsPositiveInfinity(set.Worst));
        foreach (float d in new[] { 5f, 1f, 4f, 2f, 9f, 3f }) set.Offer(d, (int)d * 10);
        Assert.AreEqual(3, set.Count);
        Assert.AreEqual(1f, set.DistanceAt(0)); Assert.AreEqual(10, set.IdAt(0));
        Assert.AreEqual(2f, set.DistanceAt(1)); Assert.AreEqual(20, set.IdAt(1));
        Assert.AreEqual(3f, set.DistanceAt(2)); Assert.AreEqual(30, set.IdAt(2));
        Assert.AreEqual(3f, set.Worst);
        Assert.IsFalse(set.Offer(3f, 99), "a tie with the worst is refused: the first offered stays");
        Assert.IsFalse(set.Offer(7f, 98));
        set.Clear();
        Assert.AreEqual(0, set.Count);
    }

    // ------------------------------------------------------------------ the transport bay

    [Test]
    public void ALaunchCostsTheBaseUpToThreeHundredMetresThenDoublesEveryThreeHundred()
    {
        Assert.AreEqual(100f, TransportRules.CostKJ(0));
        Assert.AreEqual(100f, TransportRules.CostKJ(300));
        Assert.AreEqual(200f, TransportRules.CostKJ(600), 1e-3f);
        Assert.AreEqual(400f, TransportRules.CostKJ(900), 1e-2f);
        Assert.AreEqual(3200f, TransportRules.CostKJ(1800), 1e-1f);
        Assert.AreEqual(141.42f, TransportRules.CostKJ(450), 0.05f, "continuous: half a doubling is the square root of two");
        for (int d = 0; d < 3000; d += 50) Assert.LessOrEqual(TransportRules.CostKJ(d), TransportRules.CostKJ(d + 50));
        Assert.Greater(TransportRules.CostKJ(2400), PartDef.BatteryCapacity, "past about 2.3 km one battery can't pay");
        Assert.Less(TransportRules.CostKJ(2200), PartDef.BatteryCapacity);
    }

    [Test]
    public void ABayCarriesMoreWithItsTier()
    {
        PartDef bay = PartDef.Of(PartKind.TransportBay);
        Assert.AreEqual(100f, TransportRules.LoadAt(bay, 1), 1e-3f);
        Assert.AreEqual(100f * 27f * 1.05f, TransportRules.LoadAt(bay, 2), 1e-2f);
        var d = new ShipDesign();
        ShipPart p = d.Place(PartKind.TransportBay, 3, Id, new Int3(0, 0, 0), out string why);
        Assert.IsNotNull(p, why);
        Assert.AreEqual(100f * 125f * 1.10f, TransportRules.LoadOf(p), 1e-1f);
    }

    [Test]
    public void ALaunchWaitsForChargeBusyBaysAndFliesWhenNoBatteryCouldPay()
    {
        Assert.AreEqual(LaunchDecision.Launch, TransportRules.Decide(200, 500f, 10000f, true));
        Assert.AreEqual(LaunchDecision.WaitForCharge, TransportRules.Decide(900, 399f, 10000f, true), "400 kJ needed");
        Assert.AreEqual(LaunchDecision.Launch, TransportRules.Decide(900, 401f, 10000f, true));
        Assert.AreEqual(LaunchDecision.BayBusy, TransportRules.Decide(200, 9000f, 10000f, false));
        Assert.AreEqual(LaunchDecision.FlyInstead, TransportRules.Decide(2500, 10000f, 10000f, true), "12.8 MJ is more than the batteries hold");
        Assert.AreEqual(LaunchDecision.FlyInstead, TransportRules.Decide(100, 0f, 0f, true), "no batteries at all");
    }

    [Test]
    public void ADroneTakesAShareOfEveryKindUpToItsLoad()
    {
        var hold = new ShipStorage(1000f);
        hold.Add(Matter.Iron, 300f);
        hold.Add(Matter.Gold, 100f);
        var drone = new TransportDrone();
        float loaded = drone.Load(hold, 100f);
        Assert.AreEqual(100f, loaded, 1e-3f);
        Assert.AreEqual(75f, drone.Cargo[(int)Matter.Iron], 1e-3f);
        Assert.AreEqual(25f, drone.Cargo[(int)Matter.Gold], 1e-3f);
        Assert.AreEqual(300f, hold.Used, 1e-3f);
        Assert.AreEqual(100f, drone.Mass, 1e-3f);
        Assert.AreEqual(300f, drone.Load(hold, 1000f), 1e-2f, "the rest, when the load allows");
        Assert.IsTrue(hold.IsEmpty);
        Assert.AreEqual(0f, drone.Load(hold, 50f), "nothing left to load");
    }

    [Test]
    public void ADroneDepositsWhatFitsAndKeepsTheRest()
    {
        var drone = new TransportDrone();
        drone.Cargo[(int)Matter.Iron] = 80f;
        drone.Cargo[(int)Matter.Gold] = 20f;
        var target = new ShipStorage(60f);
        float left = drone.Unload(target);
        Assert.AreEqual(60f, target.Used, 1e-3f);
        Assert.AreEqual(40f, left, 1e-3f);
        Assert.AreEqual(40f, drone.Mass, 1e-3f);
        Assert.AreEqual(0f, new TransportDrone().Unload(target));
    }

    [Test]
    public void ADroneFliesAtItsSpeedAndArrivesAtTheDestination()
    {
        var drone = new TransportDrone { Position = GalacticPosition.Zero };
        GalacticPosition far = GalacticPosition.FromMetres(new Double3(0, 0, 400));
        double t = 0; bool arrived = false;
        while (!arrived && t < 30) { arrived = drone.Step(far, 0.1); t += 0.1; }
        Assert.IsTrue(arrived);
        Assert.AreEqual((400 - TransportRules.ArriveMetres) / TransportRules.DroneSpeed, t, 0.25, "40 m/s, stopping 4 m short");
        Assert.LessOrEqual(GalacticPosition.Distance(drone.Position, far), TransportRules.ArriveMetres + 1e-6);
        Assert.IsTrue(new TransportDrone { Position = far }.Step(far, 0.02), "already there");
    }

    [Test]
    public void ADroneHomesOnADestinationThatMovesAndAcrossSectorBorders()
    {
        var drone = new TransportDrone { Position = GalacticPosition.Zero };
        GalacticPosition goal = GalacticPosition.FromMetres(new Double3(1500, 0, 0)); // past a sector's half width
        for (int i = 0; i < 50; i++) { drone.Step(goal, 0.1); goal = goal + new Double3(0, 0, 5 * 0.1); } // the target drifts
        Assert.AreEqual(200.0, (drone.Position - GalacticPosition.Zero).Length, 0.01, "5 s at 40 m/s, whatever the goal does");
        Assert.Less((goal - drone.Position).Length, 1301.0);
    }

    [Test]
    public void ADroneAndItsCargoSurviveTheSaveFile()
    {
        var drone = new TransportDrone
        {
            Id = 7, FromId = 3, To = UnloadTarget.Station("Trade Station"), Returning = true, Age = 12.5f, Tier = 2,
            Position = new GalacticPosition(new Long3(3, -1, 2), new Double3(100.5, -20.25, 900)),
        };
        drone.Cargo[(int)Matter.Platinum] = 42.5f;
        string json = UnityEngine.JsonUtility.ToJson(drone.ToData());
        TransportDrone back = TransportDrone.FromData(UnityEngine.JsonUtility.FromJson<TransportDroneData>(json));
        Assert.AreEqual(7, back.Id);
        Assert.AreEqual(3, back.FromId);
        Assert.AreEqual(UnloadTarget.Station("Trade Station"), back.To);
        Assert.IsTrue(back.Returning);
        Assert.AreEqual(UnloadTarget.Vessel(3), back.Destination, "on its way back it homes on the sender");
        back.Returning = false;
        Assert.AreEqual(UnloadTarget.Station("Trade Station"), back.Destination);
        Assert.AreEqual(2, back.Tier);
        Assert.AreEqual(drone.Position, back.Position);
        Assert.AreEqual(42.5f, back.Cargo[(int)Matter.Platinum]);
        Assert.IsNull(TransportDrone.FromData(null));
        Assert.IsNull(TransportDrone.FromData(new TransportDroneData()), "no target: nothing to fly to");
    }

    // ------------------------------------------------------------------ selling

    [Test]
    public void SellingAVesselsCargoPaysThePlayerAtTheStationsRate()
    {
        var player = new PlayerState();
        var cargo = new ShipStorage(500f);
        cargo.Add(Matter.Gold, 10f);
        cargo.Add(Matter.Iron, 100f);
        int quote = CargoSale.Quote(new[] { 0f, 100f, 10f }, 0.8f);
        int before = player.Credits;
        SaleReceipt receipt = CargoSale.SellAll(cargo, player, 0.8f);
        Assert.AreEqual(Economy.SaleValue(Matter.Gold, 10f, 0.8f) + Economy.SaleValue(Matter.Iron, 100f, 0.8f), receipt.TotalCredits);
        Assert.AreEqual(quote, receipt.TotalCredits);
        Assert.AreEqual(before + receipt.TotalCredits, player.Credits);
        Assert.IsTrue(cargo.IsEmpty);
        Assert.AreEqual(110f, receipt.TotalMass, 1e-3f);
        Assert.IsTrue(CargoSale.SellAll(cargo, player).IsEmpty);
    }

    // ------------------------------------------------------------------ picking the nearest asteroid

    static RockCandidate Rock(int key, float gap, RockKind kind = RockKind.Asteroid, float mass = -1f, bool held = false, bool banned = false) =>
        new RockCandidate { Key = key, Gap = gap, Kind = kind, Mass = mass, Held = held, Banned = banned };

    [Test]
    public void ThePickIsTheNearestValidAsteroidWithinTwoKilometres()
    {
        var rocks = new List<RockCandidate> { Rock(1, 900), Rock(2, 300), Rock(3, 1500), Rock(4, 2500) };
        Assert.AreEqual(1, AsteroidPicker.Pick(rocks, 500f), "index of the 300 m one");
        Assert.AreEqual(-1, AsteroidPicker.Pick(new List<RockCandidate> { Rock(4, 2500) }, 500f), "nothing within 2 km");
        Assert.AreEqual(-1, AsteroidPicker.Pick(new List<RockCandidate>(), 500f));
        Assert.AreEqual(0, AsteroidPicker.Pick(new List<RockCandidate> { Rock(5, 2000) }, 500f), "exactly 2 km counts");
    }

    [Test]
    public void MoonsPlanetsUsedUpHeldAndBannedRocksAreSkipped()
    {
        var rocks = new List<RockCandidate>
        {
            Rock(1, 10, RockKind.Moon), Rock(2, 20, RockKind.Planet), Rock(3, 30, mass: 0.5f), Rock(4, 40, held: true), Rock(5, 50, banned: true),
            Rock(6, 600, RockKind.Piece, 200f),
        };
        Assert.AreEqual(5, AsteroidPicker.Pick(rocks, 500f));
        Assert.IsTrue(AsteroidPicker.IsValid(Rock(7, 5, mass: 1f), 500f), "1 Mass is not used up");
        Assert.IsTrue(AsteroidPicker.IsValid(Rock(8, 5, mass: -1f), 500f), "a Mass that isn't known yet is not used up");
    }

    [Test]
    public void AChipCountsOnlyWhileTheCargoHasRoomForIt()
    {
        var chip = Rock(1, 15, RockKind.Chip, 12f);
        Assert.IsTrue(AsteroidPicker.IsValid(chip, 12f));
        Assert.IsFalse(AsteroidPicker.IsValid(chip, 11f));
        var rocks = new List<RockCandidate> { chip, Rock(2, 400) };
        Assert.AreEqual(1, AsteroidPicker.Pick(rocks, 5f), "a chip that wouldn't fit is passed over");
        Assert.AreEqual(0, AsteroidPicker.Pick(rocks, 50f));
    }

    [Test]
    public void ATieGoesToTheLowerKey()
    {
        var rocks = new List<RockCandidate> { Rock(9, 100), Rock(3, 100), Rock(5, 100) };
        Assert.AreEqual(1, AsteroidPicker.Pick(rocks, 0f));
    }

    // ------------------------------------------------------------------ the order's state machine

    static HarvestInput Base() => new HarvestInput
    {
        Dt = 0.1f, HasDrill = true, CargoCapacity = 500f, CargoUsed = 0f, CargoFull = false,
        TargetValid = true, TargetName = "Asteroid 7", TargetGap = 100f,
        Unload = UnloadKind.Vessel, UnloadExists = true, UnloadName = "Nomad", UnloadGap = 300f, UnloadRange = 20f, UnloadHasRoom = true,
    };

    [Test]
    public void ItSeeksThenFliesThenDrillsWhileTouching()
    {
        var brain = new HarvestBrain();
        HarvestInput i = Base();
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
        Assert.IsTrue(c.WantCandidate);
        Assert.AreEqual("No asteroids within 2 km", c.Status);
        Assert.AreEqual(HarvestMove.Hold, c.Move);

        i.CandidateFound = true; i.CandidateKey = 42; i.CandidateName = "Asteroid 7";
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Approaching, brain.Stage);
        Assert.AreEqual(42, brain.TargetKey);
        Assert.AreEqual(HarvestMove.ToAsteroid, c.Move);

        c = brain.Step(i);
        Assert.AreEqual(HarvestMove.ToAsteroid, c.Move);
        StringAssert.StartsWith("Flying to Asteroid 7", c.Status);

        i.Touching = true; i.DrillTookMass = true; i.CargoUsed = 170f; // 34%
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
        Assert.AreEqual(HarvestMove.PressAsteroid, c.Move);
        Assert.AreEqual("Harvesting (Asteroid 7, 34% full)", c.Status);
    }

    [Test]
    public void AFullCargoGoesToTheUnloadTargetThenTransfersWithinRangeThenReturnsToSeeking()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.ToUnload, brain.Stage);
        Assert.AreEqual(HarvestMove.ToUnloadTarget, c.Move);
        Assert.AreEqual("Flying to unload at Nomad", c.Status);

        i.UnloadGap = 19f;
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage);
        Assert.AreEqual(HarvestAct.Transfer, c.Act);
        Assert.AreEqual("Unloading into Nomad", c.Status);

        i.CargoUsed = 0f; i.CargoFull = false;
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
        Assert.IsTrue(c.WantCandidate);
        Assert.AreEqual(-1, brain.TargetKey);
    }

    static HarvestBrain DrillingBrain(out HarvestInput i)
    {
        var brain = new HarvestBrain();
        i = Base();
        i.CandidateFound = true; i.CandidateKey = 1; i.CandidateName = "Asteroid 7";
        brain.Step(i); // seeking -> approaching
        i.Touching = true; i.DrillTookMass = true; i.CargoUsed = 100f;
        brain.Step(i);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
        return brain;
    }

    [Test]
    public void ATradeStationBuysTheCargoInsteadOfATransfer()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.Unload = UnloadKind.Station; i.UnloadName = "Trade Station"; i.UnloadGap = 10f; i.UnloadRange = 60f;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage);
        Assert.AreEqual(HarvestAct.Sell, c.Act);
        Assert.AreEqual("Selling at Trade Station", c.Status);
    }

    [Test]
    public void WithATransportBayItLaunchesADroneWhereItIsInsteadOfFlying()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.HasTransportBay = true; i.Launch = LaunchDecision.Launch; i.UnloadGap = 800f;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage);
        Assert.AreEqual(HarvestAct.Launch, c.Act);
        Assert.AreEqual(HarvestMove.Hold, c.Move);

        i.Launch = LaunchDecision.WaitForCharge; i.LaunchCostKJ = 400f; i.StoredKJ = 120f;
        c = brain.Step(i);
        Assert.AreEqual(HarvestAct.None, c.Act);
        StringAssert.Contains("Waiting for charge", c.Status);
        StringAssert.Contains("400 kJ", c.Status);

        i.Launch = LaunchDecision.BayBusy;
        Assert.AreEqual("Waiting for the Transport bay", brain.Step(i).Status);
    }

    [Test]
    public void WhenNoBatteryCouldPayForTheLaunchItFliesInstead()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.HasTransportBay = true; i.Launch = LaunchDecision.FlyInstead; i.UnloadGap = 2600f;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.ToUnload, brain.Stage);
        Assert.AreEqual(HarvestMove.ToUnloadTarget, c.Move);
        i.UnloadGap = 10f;
        Assert.AreEqual(HarvestAct.Transfer, brain.Step(i).Act);
    }

    [Test]
    public void ABayThatCarriesOnlyPartOfTheCargoLaunchesAgainWhenReady()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.HasTransportBay = true; i.Launch = LaunchDecision.Launch;
        Assert.AreEqual(HarvestAct.Launch, brain.Step(i).Act);
        i.CargoUsed = 400f; i.CargoFull = false; i.Launch = LaunchDecision.BayBusy; // 100 Mass left on the drone
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage, "still unloading, not back to drilling with 80% full");
        Assert.AreEqual(HarvestAct.None, c.Act);
        i.Launch = LaunchDecision.Launch;
        Assert.AreEqual(HarvestAct.Launch, brain.Step(i).Act);
    }

    [Test]
    public void AGoneOrMissingUnloadTargetHoldsAndSaysWhy_AndResumesWhenItReturns()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.UnloadExists = false;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestMove.Hold, c.Move);
        Assert.AreEqual(HarvestAct.None, c.Act);
        Assert.AreEqual("Unload target gone: holding", c.Status);

        i.Unload = UnloadKind.None;
        Assert.AreEqual("No unload target chosen: holding", brain.Step(i).Status);

        i.Unload = UnloadKind.Vessel; i.UnloadExists = true;
        Assert.AreEqual(HarvestMove.ToUnloadTarget, brain.Step(i).Move);
    }

    [Test]
    public void AFullTargetVesselMakesItWaitNextToIt()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.UnloadGap = 5f; i.UnloadHasRoom = false;
        brain.Step(i);
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestMove.Hold, c.Move);
        Assert.AreEqual(HarvestAct.None, c.Act);
        Assert.AreEqual("Nomad is full: waiting", c.Status);
        i.UnloadHasRoom = true;
        Assert.AreEqual(HarvestAct.Transfer, brain.Step(i).Act);
    }

    [Test]
    public void ADriftedOffVesselFliesBackToTheTargetBeforeTransferring()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.CargoFull = true; i.CargoUsed = 500f; i.UnloadGap = 10f;
        brain.Step(i);
        Assert.AreEqual(HarvestStage.Unloading, brain.Stage);
        i.UnloadGap = 60f; // pushed away
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestMove.ToUnloadTarget, c.Move);
        Assert.AreEqual(HarvestStage.ToUnload, brain.Stage);
    }

    [Test]
    public void AnAsteroidUsedUpOrTakenByThePlayerSendsItLookingForTheNext()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.TargetValid = false;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
        Assert.IsTrue(c.WantCandidate);
        Assert.IsFalse(c.AbandonTarget, "used up or taken: nothing to ban");

        i.TargetValid = true; i.CandidateFound = true; i.CandidateKey = 9; i.CandidateName = "Asteroid 9";
        brain.Step(i);
        Assert.AreEqual(9, brain.TargetKey);
        i.TargetValid = false;
        brain.Step(i);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage, "also while still flying to it");
    }

    [Test]
    public void LosingTouchBrieflyKeepsPressingButForLongerFliesBack()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.Touching = false; i.TargetGap = 1f;
        for (float t = 0; t < 1.5f; t += i.Dt) Assert.AreEqual(HarvestMove.PressAsteroid, brain.Step(i).Move);
        for (float t = 0; t < 1f; t += i.Dt) brain.Step(i);
        Assert.AreEqual(HarvestStage.Approaching, brain.Stage);
        i.Touching = true;
        brain.Step(i);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
    }

    [Test]
    public void ATouchThatYieldsNothingIsGivenUpAndBanned()
    {
        var brain = DrillingBrain(out HarvestInput i);
        i.DrillTookMass = false;
        i.RepositionDone = true; // each move to a fresh spot gets there at once; the drill touches again and still nothing comes out
        HarvestCommand c = default;
        int sides = 0;
        for (float t = 0; t < 200f && !c.AbandonTarget; t += i.Dt) { c = brain.Step(i); if (c.NewSide) sides++; }
        Assert.AreEqual(HarvestBrain.MaxRepositions, sides, "it tries fresh spots on the same rock first");
        Assert.IsTrue(c.AbandonTarget);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
        StringAssert.StartsWith("Nothing to drill", c.Status);
    }

    [Test]
    public void AnAsteroidItCannotReachIsGivenUpAfterAWhile()
    {
        var brain = new HarvestBrain();
        HarvestInput i = Base();
        i.CandidateFound = true; i.CandidateKey = 3; i.CandidateName = "Asteroid 3";
        brain.Step(i);
        i.CandidateIsTarget = true; // the next looks find the same rock: it is the target already
        i.Dt = 10f;
        HarvestCommand c = default;
        for (int n = 0; n < 30 && !c.AbandonTarget; n++) c = brain.Step(i);
        Assert.IsTrue(c.AbandonTarget);
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
    }

    [Test]
    public void WithoutADrillOrCargoItHoldsAndSaysSo()
    {
        var brain = new HarvestBrain();
        HarvestInput i = Base();
        i.HasDrill = false;
        Assert.AreEqual("No drill to harvest with", brain.Step(i).Status);
        i.HasDrill = true; i.CargoCapacity = 0f;
        Assert.AreEqual("No cargo storage", brain.Step(i).Status);
        Assert.AreEqual(HarvestMove.Hold, brain.Step(i).Move);
        i.CargoCapacity = 500f;
        Assert.IsTrue(brain.Step(i).WantCandidate, "it carries on when the drill and cargo are there again");
    }

    [Test]
    public void ALoadedGameWithAFullCargoGoesStraightToUnloading()
    {
        var brain = new HarvestBrain(); // a new brain, as after stopping and starting Play
        HarvestInput i = Base();
        i.CargoFull = true; i.CargoUsed = 500f;
        HarvestCommand c = brain.Step(i);
        Assert.AreEqual(HarvestStage.ToUnload, brain.Stage);
        Assert.AreEqual(HarvestMove.ToUnloadTarget, c.Move);
    }

    [Test]
    public void ResetStartsOverFromSeeking()
    {
        var brain = DrillingBrain(out _);
        brain.Reset();
        Assert.AreEqual(HarvestStage.Seeking, brain.Stage);
        Assert.AreEqual(-1, brain.TargetKey);
    }

    // ------------------------------------------------------------------ gentle flying

    [Test]
    public void TheApproachSlowsToAGentlePressAtTheSurface()
    {
        Assert.AreEqual(HarvestRules.PressSpeed, HarvestRules.ApproachSpeed(0f, 3f), 1e-5f);
        Assert.AreEqual(HarvestRules.MaxApproachSpeed, HarvestRules.ApproachSpeed(1000f, 3f));
        float last = 0f;
        for (float gap = 0f; gap <= 100f; gap += 5f)
        {
            float v = HarvestRules.ApproachSpeed(gap, 3f);
            Assert.GreaterOrEqual(v, last);
            last = v;
            // It can always stop in time: v^2 / (2 d) never asks for more than the ship's acceleration, for gaps past the last metre.
            if (gap >= 5f) Assert.LessOrEqual((v - HarvestRules.PressSpeed) * (v - HarvestRules.PressSpeed) / (2f * gap), 3f * 0.5f + 1e-4f);
        }
        Assert.Less(HarvestRules.ApproachSpeed(5f, 0.5f), HarvestRules.ApproachSpeed(5f, 3f), "a sluggish ship slows sooner");
        Assert.AreEqual(HarvestRules.PressSpeed, HarvestRules.ApproachSpeed(-2f, 0f), 1e-5f, "a bad gap or no thrust is just the press speed");
    }

    // ------------------------------------------------------------------ the drill ship and the fleet save

    [Test]
    public void TheDrillShipIsThePlayersDrill1AndStillFliesEveryWayOnItsOwnPower()
    {
        ShipDesign d = StarterFleet.DrillVessel();
        Assert.AreEqual(1, d.CountOf(PartKind.Drill));
        ShipStats s = ShipStats.Compute(d);
        for (int i = 0; i < ShipDirs.Count; i++) Assert.Greater(s.ThrustCapacity[i], 0f, ShipDirs.Name(i));
        Assert.AreEqual(0, s.BlockedThrusters, "the drill must not block a thruster's exhaust");
        Assert.Greater(s.StorageCapacity, 0f);
        Assert.Greater(s.SolarOutput, 0f);
        Assert.AreEqual(17, d.Parts.Count, "the player's Drill 1");
        Assert.AreEqual(1, d.CountOf(PartKind.Radiator));
        Assert.AreEqual(1, d.CountOf(PartKind.TransportBay));
        Assert.AreEqual(PartKind.Drill, d.PartAt(StarterFleet.DrillCell)?.Kind);
    }

    [Test]
    public void TheDrillShipStaysCoolWithItsOneRadiatorDrillingNonStop()
    {
        ShipDesign d = StarterFleet.DrillVessel();
        var thermal = new ShipThermal();
        thermal.Rebuild(d);
        for (float t = 0f; t < 1500f; t += 0.1f)
        {
            foreach (ShipPart p in d.Parts) thermal.AddHeat(p, PartHeat.WorkKW(p) * (p.Kind == PartKind.Drill ? 1f : 0.5f) * 0.1f);
            thermal.Step(0.1f);
        }
        Assert.AreEqual(0, thermal.ShutdownCount, "hottest " + thermal.Hottest + " at " + thermal.HottestC + " C");
        Assert.Less(thermal.HottestC, 150f);
    }

    [Test]
    public void TheFleetSaveCarriesTheDrillShipFlagAndTheDronesInFlight()
    {
        var roster = new FleetRoster();
        roster.Add(StarterFleet.DrillName, StarterFleet.DrillVessel(), GalacticPosition.Zero, Quat4.Identity);
        ShipsSaveData data = ShipsSave.ToData(roster);
        Assert.IsFalse(data.drillShipGiven, "a save from before the drill ship has no flag");
        data.drillShipGiven = true;
        var drone = new TransportDrone { Id = 1, FromId = 1, To = UnloadTarget.Vessel(0), Position = GalacticPosition.Zero };
        drone.Cargo[(int)Matter.Iron] = 12f;
        data.drones.Add(drone.ToData());
        string json = UnityEngine.JsonUtility.ToJson(data);
        ShipsSaveData back = UnityEngine.JsonUtility.FromJson<ShipsSaveData>(json);
        Assert.IsTrue(back.drillShipGiven);
        Assert.AreEqual(1, back.drones.Count);
        Assert.AreEqual(12f, TransportDrone.FromData(back.drones[0]).Cargo[(int)Matter.Iron]);
        Assert.AreEqual(1, ShipsSave.FromData(back, out _).Vessels.Count);
        Assert.IsFalse(new ShipsSaveData().drillShipGiven);
    }

    // ------------------------------------------------------------------ the chip spray

    [Test]
    public void AQuarterMoreThanEveryHitComesOffAsChips_ExactOverTime()
    {
        float carry = 0f;
        int units = 0, extra = 0;
        var random = new System.Random(5);
        for (int i = 0; i < 400; i++)
        {
            int hit = 1 + random.Next(0, 7);
            units += hit;
            extra += DrillRules.ExtraUnits(hit, ref carry);
        }
        Assert.AreEqual(units * DrillRules.ChipRatio, extra + carry, 1e-3f, "nothing is lost to rounding");
        Assert.LessOrEqual(Math.Abs(units * 0.25f - extra), 1f);
        Assert.AreEqual(0, DrillRules.ExtraUnits(0, ref carry));
        Assert.AreEqual(0.25f, DrillRules.ChipRatio);
    }

    [Test]
    public void TheExtraNeverTakesMoreThanTheVoxelHasLeft()
    {
        Assert.AreEqual(3, DrillRules.ExtraWithin(10, 3, 127));
        Assert.AreEqual(2, DrillRules.ExtraWithin(10, 5, 12), "12 visible units, 10 taken: 2 left");
        Assert.AreEqual(0, DrillRules.ExtraWithin(12, 5, 12));
    }

    [Test]
    public void ChipsAreReleasedInSpraysOfAboutAMassAndBoundedInNumber()
    {
        Assert.AreEqual(0, DrillRules.ChipCount(0.99f), "gathered first, not one chip a step");
        Assert.AreEqual(CannonChips.CountFor(1f), DrillRules.ChipCount(1f));
        Assert.LessOrEqual(DrillRules.ChipCount(5000f), DrillRules.ChipsPerRelease);
        Assert.IsTrue(DrillRules.ChipsAllowed(0));
        Assert.IsFalse(DrillRules.ChipsAllowed(DrillRules.ChipsAliveLimit));
        Assert.Less(DrillRules.ChipsAliveLimit, CannonChips.MaxAlive, "room is left for the cannon's chips");
        // A tier 1 drill makes 0.25 Mass of chips a second: a spray every four seconds.
        Assert.AreEqual(4f, DrillRules.ChipReleaseMass / (DrillRules.MassPerSecond * DrillRules.ChipRatio), 1e-4f);
    }
}
