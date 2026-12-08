using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The hyperdrive part and its rules: speeds and ramps, trip times, the mass lock's geometry, the lock zones of fields and bodies, and heat and power.</summary>
public class HyperdriveTests
{
    static readonly Rot24 Id = Rot24.Identity;
    static readonly Double3 Forward = new Double3(0, 0, 1);

    // ------------------------------------------------------------------ the part

    [Test]
    public void ThePartIsOneBlockAt196Point9Credits_UsesAMegawatt_AndIsElectronics()
    {
        PartDef def = PartDef.Of(PartKind.Hyperdrive);
        Assert.AreEqual(new Int3(1, 1, 1), def.Size);
        Assert.AreEqual(196.9f, def.Price, 1e-3f);
        Assert.AreEqual(1000f, def.PowerUse);
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(PartKind.Hyperdrive));
        Assert.AreEqual(150f, PartHeat.ShutdownC(PartKind.Hyperdrive));
        Assert.AreEqual(PartHeat.HyperKW, PartHeat.WorkKW(PartKind.Hyperdrive));
    }

    [Test]
    public void ThePartIsAppendedAfterTheChargeLauncher_AndIsOnTheFlightPage()
    {
        Assert.AreEqual((int)PartKind.ChargeLauncher + 1, (int)PartKind.Hyperdrive, "saves store part counts by index: new kinds go last");
        Assert.AreEqual(PartDef.All.Count - 1, (int)PartKind.Hyperdrive);
        Assert.AreEqual(1, PalettePages.PageOf(PartKind.Hyperdrive));
        Assert.LessOrEqual(PalettePages.Get(1).Kinds.Count, PalettePages.PageSize);
    }

    [Test]
    public void TheHyperdriveIsTheLastToGetPower()
    {
        PowerUser[] users = (PowerUser[])Enum.GetValues(typeof(PowerUser));
        Assert.AreEqual(PowerUser.Hyperdrive, users[users.Length - 1]);
        Assert.Greater((int)PowerUser.Hyperdrive, (int)PowerUser.PhotonThrusters);
        Assert.Greater((int)PowerUser.Hyperdrive, (int)PowerUser.Gyroscopes);
    }

    [Test]
    public void ItGoesOnAShipLikeAnyOtherPart()
    {
        var design = new ShipDesign();
        Assert.IsNotNull(design.Place(PartKind.Hull, Id, new Int3(0, 0, 0)));
        ShipPart drive = design.Place(PartKind.Hyperdrive, Id, new Int3(1, 0, 0));
        Assert.IsNotNull(drive);
        Assert.AreEqual(PartKind.Hyperdrive, drive.Kind);
        ShipStats stats = ShipStats.Compute(design);
        Assert.AreEqual(2, stats.PartCount);
        Assert.AreEqual(1000f, stats.PeakPowerUse, 1e-3f, "everything on: the drive's megawatt");
    }

    // ------------------------------------------------------------------ speeds

    [Test]
    public void OneBlockGivesTwoAndAHalfKilometresASecond_AndMoreBlocksAddUpBySquareRoot()
    {
        Assert.AreEqual(2500f, HyperRules.TopSpeed(1), 1e-3f);
        Assert.AreEqual(5000f, HyperRules.TopSpeed(4), 1e-2f);
        Assert.AreEqual(0f, HyperRules.TopSpeed(0));
        Assert.Greater(HyperRules.TopSpeed(2), HyperRules.TopSpeed(1));
        Assert.Less(HyperRules.TopSpeed(2), 2f * HyperRules.TopSpeed(1), "twice the drive is not twice the speed");
    }

    [Test]
    public void NoDriveGoesFasterThanTheCap()
    {
        Assert.AreEqual(HyperRules.MaxSpeed, HyperRules.TopSpeed(1000), 1e-3f);
        Assert.AreEqual(HyperRules.MaxSpeed, HyperRules.TopSpeed(27), 1e-3f);
    }

    [Test]
    public void SeveralDrivesAddTheirPowerAndHeatByTheBlock()
    {
        Assert.AreEqual(3000f, HyperRules.PowerKW(3), 1e-3f);
        Assert.AreEqual(PartHeat.HyperKW * 3f, HyperRules.HeatKW(3), 1e-3f);
    }

    [Test]
    public void TheSpeedClimbsToTheTopInFourSeconds_AndFallsInTwo()
    {
        float top = HyperRules.TopSpeed(1), speed = 0f;
        float t = 0f;
        while (speed < top - 0.01f && t < 20f) { speed = HyperRules.Step(speed, top, true, 0.02f); t += 0.02f; }
        Assert.AreEqual(HyperRules.AccelSeconds, t, 0.05f);
        Assert.AreEqual(top, speed, 1e-3f);
        t = 0f;
        while (speed > 0f && t < 20f) { speed = HyperRules.Step(speed, top, false, 0.02f); t += 0.02f; }
        Assert.AreEqual(HyperRules.DropSeconds, t, 0.05f);
    }

    [Test]
    public void ADriveThatLosesBlocksSlowsToItsNewTop()
    {
        float speed = 5000f;
        for (int i = 0; i < 400; i++) speed = HyperRules.Step(speed, 2500f, true, 0.02f);
        Assert.AreEqual(2500f, speed, 1e-3f);
    }

    [Test]
    public void TheBrakingDistanceIsHalfTheSpeedTimesTheDropTime_AndGrowsWithTheSquare()
    {
        float top = 2500f;
        Assert.AreEqual(top * HyperRules.DropSeconds / 2.0, HyperRules.BrakingDistance(top, top), 1e-3);
        Assert.AreEqual(HyperRules.BrakingDistance(1000f, top) * 4.0, HyperRules.BrakingDistance(2000f, top), 1e-3);
        // Walking the ramp down step by step covers about the same distance (a step of 20 ms is 25 m at the start).
        double walked = 0.0;
        float speed = top;
        while (speed > 0f) { speed = HyperRules.Step(speed, top, false, 0.02f); walked += speed * 0.02f; }
        Assert.AreEqual(HyperRules.BrakingDistance(top, top), walked, 30.0);
    }

    [Test]
    public void TheLookaheadCoversTheBrakingFromTheNextStepAndAMargin()
    {
        double look = HyperRules.Lookahead(2500f, 2500f, true, 0.02f);
        Assert.Greater(look, HyperRules.BrakingDistance(2500f, 2500f) + HyperRules.LookaheadMargin);
        Assert.Less(look, HyperRules.BrakingDistance(2500f, 2500f) + HyperRules.LookaheadMargin + 200.0);
        Assert.Less(HyperRules.Lookahead(0f, 2500f, true, 0.02f), 400.0, "just starting: little to brake");
    }

    [Test]
    public void AFortyKilometreTripAtOneBlockTakesAboutTwentySeconds()
    {
        double seconds = HyperRules.TripSeconds(40000.0, 2500f);
        Assert.AreEqual(2.0 + 4.0 + 2.0 + (40000.0 - 5000.0 - 2500.0) / 2500.0, seconds, 1e-6);
        Assert.Greater(seconds, 18.0);
        Assert.Less(seconds, 25.0);
    }

    [Test]
    public void AShortTripNeverReachesTheTop_AndTakesLessThanTheFullRamps()
    {
        double seconds = HyperRules.TripSeconds(1000.0, 2500f);
        Assert.Less(seconds, HyperRules.SpoolSeconds + HyperRules.AccelSeconds + HyperRules.DropSeconds);
        Assert.Greater(seconds, HyperRules.SpoolSeconds);
    }

    [Test]
    public void TheDirectionFollowsTheFacingByAShareThatGrowsWithTime()
    {
        Assert.AreEqual(0f, HyperRules.FollowShare(2.5f, 0f), 1e-6f);
        Assert.Greater(HyperRules.FollowShare(2.5f, 0.1f), HyperRules.FollowShare(2.5f, 0.02f));
        Assert.Less(HyperRules.FollowShare(2.5f, 10f), 1.0001f);
    }

    // ------------------------------------------------------------------ the mass lock's geometry

    static LockZone Zone(double x, double y, double z, double reach, double safe, LockKind kind = LockKind.Asteroid) =>
        new LockZone(GalacticPosition.FromMetres(new Double3(x, y, z)), reach, safe, kind);

    [Test]
    public void ARayHeadOnMeetsTheZoneAtItsEdge()
    {
        LockZone zone = Zone(0, 0, 5000, 100, 300);
        double entry = zone.Entry(GalacticPosition.Zero, Forward, 10000.0);
        Assert.AreEqual(5000.0 - 400.0, entry, 1e-6);
        Assert.AreEqual(5000.0 - 100.0, zone.Surface(GalacticPosition.Zero), 1e-9);
        Assert.AreEqual(5000.0 - 400.0, zone.Gap(GalacticPosition.Zero), 1e-9);
    }

    [Test]
    public void ARayThatMissesTheZoneSailsPast_AndOneThatGrazesIsStopped()
    {
        LockZone grazed = Zone(300, 0, 5000, 100, 300); // the zone is 400 m in radius
        double entry = grazed.Entry(GalacticPosition.Zero, Forward, 10000.0);
        Assert.IsFalse(double.IsPositiveInfinity(entry), "300 m off the line is inside the 400 m zone");
        Assert.Greater(entry, 4000.0, "a graze meets the zone later than a head-on run");
        LockZone clear = Zone(500, 0, 5000, 100, 300);
        Assert.IsTrue(double.IsPositiveInfinity(clear.Entry(GalacticPosition.Zero, Forward, 10000.0)), "500 m off the line is outside it");
    }

    [Test]
    public void AZoneBehindOrBeyondTheLookaheadIsNotMet()
    {
        Assert.IsTrue(double.IsPositiveInfinity(Zone(0, 0, -5000, 100, 300).Entry(GalacticPosition.Zero, Forward, 10000.0)), "behind");
        Assert.IsTrue(double.IsPositiveInfinity(Zone(0, 0, 5000, 100, 300).Entry(GalacticPosition.Zero, Forward, 3000.0)), "too far to matter yet");
        Assert.AreEqual(4600.0, Zone(0, 0, 5000, 100, 300).Entry(GalacticPosition.Zero, Forward, 4700.0), 1e-6);
    }

    [Test]
    public void StartingInsideAZoneIsDistanceZero_InEveryDirection()
    {
        LockZone zone = Zone(0, 0, 300, 100, 300);
        Assert.AreEqual(0.0, zone.Entry(GalacticPosition.Zero, Forward, 1000.0));
        Assert.AreEqual(0.0, zone.Entry(GalacticPosition.Zero, -Forward, 1000.0), "even flying away: it can't be engaged inside");
        Assert.Less(zone.Gap(GalacticPosition.Zero), 0.0);
    }

    [Test]
    public void TheLockWorksAcrossSectorsInExactDoubles()
    {
        // Ten million kilometres out: the same geometry, to the metre.
        var far = new GalacticPosition(new Long3(5_000_000, 0, 0), Double3.Zero);
        var zone = new LockZone(far + new Double3(0, 0, 2000), 100.0, 300.0, LockKind.Moon);
        Assert.AreEqual(1600.0, zone.Entry(far, Forward, 5000.0), 1e-6);
    }

    [Test]
    public void LookFindsTheNearestZoneAndNamesIt()
    {
        var zones = new List<LockZone> { Zone(0, 0, 6000, 100, 300, LockKind.Moon), Zone(0, 0, 3000, 50, 300, LockKind.Station), Zone(0, 3000, 100, 50, 300) };
        LockVerdict v = MassLock.Look(GalacticPosition.Zero, Forward, 10000.0, zones);
        Assert.IsTrue(v.Locked);
        Assert.AreEqual(LockKind.Station, v.Kind);
        Assert.AreEqual(3000.0 - 350.0, v.Distance, 1e-6);
        Assert.AreEqual(3000.0 - 50.0, v.Surface, 1e-6);
        Assert.IsFalse(MassLock.Look(GalacticPosition.Zero, -Forward, 10000.0, zones).Locked, "nothing behind");
        StringAssert.Contains("Station", v.Describe());
    }

    [Test]
    public void ALockedVerdictInsideHasZeroDistance_AndClearIsNotLocked()
    {
        var zones = new List<LockZone> { Zone(0, 0, 200, 50, 300, LockKind.Station) };
        LockVerdict v = MassLock.Look(GalacticPosition.Zero, Forward, 100.0, zones);
        Assert.IsTrue(v.Inside);
        Assert.IsFalse(MassLock.Look(GalacticPosition.Zero, Forward, 100.0, new List<LockZone>()).Locked);
        Assert.AreEqual("Clear", LockVerdict.Clear.Describe());
    }

    [Test]
    public void ShipThatBrakesAtTheLookaheadStopsOutsideTheZone()
    {
        // Fly straight at a planet's lock zone at the top speed, dropping the moment the zone is within the lookahead (as the drive does).
        LockZone planet = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 20000)), 600.0, MassLock.BigSafe, LockKind.Planet);
        var zones = new List<LockZone> { planet };
        GalacticPosition at = GalacticPosition.Zero;
        float top = 2500f, speed = 0f;
        bool wanted = true;
        for (int step = 0; step < 5000; step++)
        {
            if (wanted && MassLock.Look(at, Forward, HyperRules.Lookahead(speed, top, wanted, 0.02f), zones).Locked) wanted = false;
            speed = HyperRules.Step(speed, top, wanted, 0.02f);
            at = at + Forward * (speed * 0.02);
            if (!wanted && speed <= 0f) break;
        }
        Assert.AreEqual(0f, speed);
        Assert.Greater(planet.Gap(at), 0.0, "stopped outside the zone");
        Assert.Less(planet.Gap(at), 400.0, "and not far outside it: the margin is a couple of hundred metres");
        Assert.Greater(planet.Surface(at), MassLock.BigSafe, "more than a kilometre from the surface");
    }

    [Test]
    public void TheSameStopWorksFromTheTopSpeedOfFourDrives()
    {
        LockZone moon = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 40000)), 300.0, MassLock.BigSafe, LockKind.Moon);
        var zones = new List<LockZone> { moon };
        GalacticPosition at = GalacticPosition.Zero;
        float top = HyperRules.TopSpeed(4), speed = 0f;
        bool wanted = true;
        for (int step = 0; step < 20000; step++)
        {
            if (wanted && MassLock.Look(at, Forward, HyperRules.Lookahead(speed, top, wanted, 0.02f), zones).Locked) wanted = false;
            speed = HyperRules.Step(speed, top, wanted, 0.02f);
            at = at + Forward * (speed * 0.02);
            if (!wanted && speed <= 0f) break;
        }
        Assert.Greater(moon.Gap(at), 0.0);
    }

    // ------------------------------------------------------------------ zones from the generator's data

    [Test]
    public void AFieldBecomesOneZonePerLobe_ReachingTheLargestAsteroidBeyondTheLobe()
    {
        GalaxyField field = null;
        for (long x = 0; x < 20 && field == null; x++) field = GalaxyLayout.FieldOfCell(12345L, new Long3(x, 1, 1));
        Assert.IsNotNull(field);
        var zones = new List<LockZone>();
        MassLock.AddField(field, zones);
        Assert.AreEqual(field.Lobes.Length, zones.Count);
        for (int i = 0; i < zones.Count; i++)
        {
            Assert.AreEqual(field.Lobes[i].Radius + GalaxyRules.MaxBoundingRadius, zones[i].Reach, 1e-9);
            Assert.AreEqual(MassLock.AsteroidSafe, zones[i].Safe);
            Assert.AreEqual(LockKind.Field, zones[i].Kind);
        }
        // Every asteroid the generator makes in the field's own cell is inside a zone's reach.
        var generator = new AsteroidGenerator(12345L);
        int checkedAny = 0;
        Long3 middle = field.Centre.Sector;
        for (long dx = -1; dx <= 1; dx++)
            for (long dy = -1; dy <= 1; dy++)
                for (long dz = -1; dz <= 1; dz++)
                    foreach (GeneratedAsteroid a in generator.Generate(middle + new Long3(dx, dy, dz)))
                    {
                        bool inside = false;
                        foreach (LockZone z in zones) if ((z.Centre - a.Position).Length <= z.Reach) { inside = true; break; }
                        Assert.IsTrue(inside, "asteroid " + a.Id + " is outside every lobe's zone");
                        checkedAny++;
                    }
        Assert.Greater(checkedAny, 0);
    }

    [Test]
    public void AMoonOrPlanetIsAZoneAKilometrePastItsReach()
    {
        var layout = new BigBodyLayout(777L);
        GeneratedAsteroid planet = default, moon = default;
        bool havePlanet = false, haveMoon = false;
        foreach (GeneratedAsteroid body in layout.BodiesOfRegion(Long3.Zero)) // every region has both
        {
            if (BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet && !havePlanet) { planet = body; havePlanet = true; }
            if (BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Moon && !haveMoon) { moon = body; haveMoon = true; }
        }
        Assert.IsTrue(havePlanet && haveMoon);
        LockZone p = MassLock.OfBigBody(planet), m = MassLock.OfBigBody(moon);
        Assert.AreEqual(LockKind.Planet, p.Kind);
        Assert.AreEqual(LockKind.Moon, m.Kind);
        Assert.AreEqual(planet.BoundingRadius, p.Reach, 1e-3);
        Assert.AreEqual(1000.0, p.Safe);
        Assert.AreEqual(planet.Position, p.Centre);
    }

    [Test]
    public void TheSafeDistancesAreTheLeadsNumbers()
    {
        Assert.AreEqual(300.0, MassLock.SafeFor(LockKind.Station));
        Assert.AreEqual(300.0, MassLock.SafeFor(LockKind.Asteroid));
        Assert.AreEqual(300.0, MassLock.SafeFor(LockKind.Field));
        Assert.AreEqual(1000.0, MassLock.SafeFor(LockKind.Moon));
        Assert.AreEqual(1000.0, MassLock.SafeFor(LockKind.Planet));
    }

    // ------------------------------------------------------------------ heat

    /// <summary>A ship of hull blocks, batteries and one drive, no radiators: the drive runs for a whole trip and heats its neighbours.</summary>
    static ShipThermal CompactShip(out ShipPart drive, bool radiators = false)
    {
        var d = new ShipDesign();
        drive = null;
        for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
                for (int z = 0; z < 3; z++)
                {
                    PartKind kind = x == 1 && y == 1 && z == 2 ? PartKind.Hyperdrive : (x + y + z) % 3 == 0 ? PartKind.Battery : PartKind.Hull;
                    ShipPart p = d.Place(kind, Id, new Int3(x, y, z));
                    if (kind == PartKind.Hyperdrive) drive = p;
                }
        var t = new ShipThermal { RadiatorsOn = radiators };
        t.Rebuild(d);
        return t;
    }

    [Test]
    public void AFortyKilometreTripAtOneBlockDoesNotOverheatACompactShipWithNoRadiators()
    {
        ShipThermal t = CompactShip(out ShipPart drive);
        double seconds = HyperRules.TripSeconds(40000.0, HyperRules.TopSpeed(1));
        for (float time = 0f; time < seconds; time += 0.02f)
        {
            t.AddHeat(drive, HyperRules.HeatKW(1) * 0.02f);
            t.Step(0.02f);
        }
        Assert.IsFalse(t.IsShutdown(drive), "the drive reached " + t.Temperature(drive) + " C after " + seconds + " s");
        Assert.Less(t.Temperature(drive), PartHeat.ShutdownC(PartKind.Hyperdrive));
    }

    [Test]
    public void ALongerTripDoesOverheatItWithNoRadiators_SoHeatIsAPriceNotDecoration()
    {
        ShipThermal t = CompactShip(out ShipPart drive);
        for (float time = 0f; time < 400f && !t.IsShutdown(drive); time += 0.02f)
        {
            t.AddHeat(drive, HyperRules.HeatKW(1) * 0.02f);
            t.Step(0.02f);
        }
        Assert.IsTrue(t.IsShutdown(drive), "ten times the trip must overheat a closed-in ship");
    }
}
