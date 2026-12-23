using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>The Celestial Engine's stages, pay, contracts and vault (EngineRules, EngineProject, EngineVault).</summary>
public class EngineProjectTests
{
    [Test] public void DicingCutsAtTheThirdsOfTheRock()
    {
        // An L of rock: 6 cells wide at the bottom, 2 wide above, cells of 2 metres, the corner at (-4, -2).
        const int w = 8, h = 6;
        var rock = new bool[w * h];
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) rock[j * w + i] = i >= 1 && (j < 2 ? i < 7 : i < 3);
        var s = new LaserSection(rock, w, h, 2f, -4f, -2f);
        Assert.IsTrue(PlanetLaserRules.Spread(s, 1f, 0f, out float least, out float most));
        Assert.AreEqual(-1f, least, 1e-4f); Assert.AreEqual(9f, most, 1e-4f);
        (float a, float b) = PlanetLaserRules.Thirds(-3f, 6f);
        Assert.AreEqual(0f, a, 1e-4f); Assert.AreEqual(3f, b, 1e-4f);
        Assert.IsTrue(PlanetLaserRules.Spread(s, 0f, -1f, out least, out most));
        Assert.AreEqual(-9f, least, 1e-4f); Assert.AreEqual(1f, most, 1e-4f);
        Assert.IsFalse(PlanetLaserRules.Spread(LaserSection.Empty, 1f, 0f, out _, out _));
        Assert.AreEqual(PlanetLaserRules.LeastSeconds, PlanetLaserRules.SecondsFor(1f));
        Assert.AreEqual(PlanetLaserRules.MostSeconds, PlanetLaserRules.SecondsFor(1e7f));
    }

    static readonly GalacticPosition PlanetAt = GalacticPosition.FromMetres(new Double3(3000, 500, -900));

    static GeneratedAsteroid Rock(GalacticPosition at, double mass)
    {
        var generator = new AsteroidGenerator(12345);
        foreach (GeneratedAsteroid a in generator.Generate(Long3.Zero))
            return new GeneratedAsteroid(a.Id, at, mass, a.BoundingRadius, a.Spacing, a.Family, a.ElementMask, a.ShapeSeed, a.PaletteSeed, a.LumpFraction, a.LumpFrequency, a.Rotation, a.Spin);
        throw new System.InvalidOperationException("the home sector has asteroids");
    }

    [Test] public void TheArrayBringsAnAsteroidRoundThePlanetIntoTheVault()
    {
        const double radius = 600;
        EngineProject p = Works();
        var up = new Double3(0, 1, 0);
        GalacticPosition mouth = PlanetAt + up * radius;
        // From the side, straight over the far side, and nearly so.
        foreach (Double3 from in new[] { new Double3(4000, 200, 0), new Double3(0, -5000, 0), new Double3(30, -900, 10) })
        {
            EngineHaul h = p.Haul(Rock(PlanetAt + from, 1000), 0);
            double before = p.Vault.Total, lowest = double.MaxValue;
            int steps = 0;
            while (p.Hauls.Count > 0 && steps++ < 20000)
            {
                p.StepArray(0.05, PlanetAt, mouth, up);
                if (h.Sunk <= 0f) lowest = System.Math.Min(lowest, (h.Position - PlanetAt).Length);
            }
            Assert.AreEqual(0, p.Hauls.Count, "it arrives");
            Assert.Greater(lowest, radius + 40, "never through the planet");
            Assert.AreEqual(1000, p.Vault.Total - before, 0.01);
        }
        Assert.AreEqual(3000, p.ArrayMass, 1e-6);
        p.Haul(Rock(PlanetAt + new Double3(4000, 0, 0), 500), 0);
        p.StepArray(3600, PlanetAt, mouth, up);
        Assert.AreEqual(0, p.Hauls.Count, "one long step does it too");
    }

    [Test] public void AnAsteroidWaitsOverTheMouthWhileTheVaultIsFull()
    {
        EngineProject p = Works(1, 1);
        var up = new Double3(0, 1, 0);
        GalacticPosition mouth = PlanetAt + up * 600;
        p.Vault.Add(Matter.Iron, p.Vault.FreeRoom - 200);
        EngineHaul h = p.Haul(Rock(mouth + up * 300, 1000), 0);
        for (int i = 0; i < 400; i++) p.StepArray(0.1, PlanetAt, mouth, up);
        Assert.IsTrue(h.Waiting);
        Assert.AreEqual(1, p.Hauls.Count);
        p.Vault.Remove(Matter.Iron, 5000);
        for (int i = 0; i < 400; i++) p.StepArray(0.1, PlanetAt, mouth, up);
        Assert.AreEqual(0, p.Hauls.Count);
    }

    /// <summary>Goes through the whole search, handing every asteroid to Each.</summary>
    static void Sweep(ArraySearch search, AsteroidGenerator generator, Matter? wants, Action<GeneratedAsteroid> each)
    {
        for (int guard = 0; !search.Finished; guard++)
        {
            Assert.Less(guard, 100000, "it ends");
            if (!search.Ready) { search.Build(5); continue; }
            while (search.NextRock(wants, _ => true, out GeneratedAsteroid a)) each(a);
            if (search.NextSector(out Long3 sector)) search.Supply(generator.Generate(sector));
        }
        while (search.NextRock(wants, _ => true, out GeneratedAsteroid a)) each(a);
    }

    [Test] public void TheArraySearchHandsOutEveryAsteroidInReachOnce()
    {
        const double reach = 12000.0;
        var generator = new AsteroidGenerator(12345);
        // Every asteroid there is, from every sector in reach.
        var all = new HashSet<BodyId>();
        for (long x = -6; x <= 6; x++) for (long y = -6; y <= 6; y++) for (long z = -6; z <= 6; z++)
        {
            var sector = new Long3(x, y, z);
            if ((GalacticPosition.CentreOf(sector) - GalacticPosition.Zero).Length > reach) continue;
            foreach (GeneratedAsteroid a in generator.Generate(sector)) all.Add(a.Id);
        }
        Assert.Greater(all.Count, 100);
        foreach (bool smallest in new[] { false, true })
        {
            var search = new ArraySearch(12345, GalacticPosition.Zero, reach, smallest, generator.SatellitesOfCell);
            for (int round = 0; round < 2; round++) // the second time it knows which sectors to pass over
            {
                var seen = new HashSet<BodyId>();
                int size = -1;
                Sweep(search, generator, null, a =>
                {
                    Assert.IsTrue(seen.Add(a.Id), "once only");
                    int s = a.Mass >= 5000 ? 2 : a.Mass >= 500 ? 1 : 0;
                    if (smallest) s = 2 - s;
                    if (size >= 0) Assert.LessOrEqual(s, size, "all of one size before the next");
                    size = s;
                });
                Assert.IsTrue(all.SetEquals(seen), $"{seen.Count} of {all.Count}");
                Assert.AreEqual(1.0, search.Progress, 1e-9);
                search.Restart();
                Assert.AreEqual(0.0, search.Progress, 1e-9);
            }
            int iron = 0;
            Sweep(search, generator, Matter.Iron, a => { iron++; CollectionAssert.Contains(a.Makeup().Palette(), Matter.Iron); });
            Assert.Greater(iron, 10);
            Assert.Less(iron, all.Count);
        }
    }

    [Test] public void TheArraySearchIsMadeALittleAtATimeAndGrowsWithItsReach()
    {
        var generator = new AsteroidGenerator(12345);
        int last = 0;
        foreach (double reach in new[] { 12000.0, 32000.0 })
        {
            var search = new ArraySearch(12345, GalacticPosition.Zero, reach, false, generator.SatellitesOfCell);
            Assert.IsFalse(search.Ready);
            Assert.IsFalse(search.NextSector(out _));
            Assert.IsFalse(search.Finished);
            int steps = 0;
            while (!search.Ready) { search.Build(2); steps++; }
            Assert.Greater(steps, 1);
            Assert.Less(steps, 200, "a few seconds of frames");
            Assert.Greater(search.SectorCount, last);
            Assert.Less(search.SectorCount, 4000, "only the sectors worth a look, of the 17,000 in reach");
            last = search.SectorCount;
        }
    }

    [Test] public void TheArrayKeepsSayingThereIsNoneUntilItFindsOne()
    {
        var generator = new AsteroidGenerator(12345);
        var search = new ArraySearch(12345, GalacticPosition.Zero, 12000, false, generator.SatellitesOfCell);
        while (!search.Ready) search.Build(10);
        string Now(Matter? wants, ArrayState state = ArrayState.Looking) => ArrayWords.Say(state, wants, 12000, search.Progress, search.NothingFound, 41.2);
        Assert.AreEqual("Looking for Phosphorus: 0% of its range", Now(Matter.Phosphorus));
        Assert.AreEqual("Looking for asteroids and comets: 0% of its range", Now(null));
        search.Note(true);
        Assert.AreEqual("No asteroid or comet with Phosphorus within 12 km. Looks again in 42 s", Now(Matter.Phosphorus, ArrayState.NoneLeft));
        search.Restart();
        Assert.AreEqual("No asteroid or comet with Phosphorus within 12 km. Looking again: 0%", Now(Matter.Phosphorus));
        while (search.NextSector(out Long3 sector)) { search.Supply(generator.Generate(sector)); if (search.NextRock(null, _ => true, out _)) break; }
        Assert.IsFalse(search.NothingFound);
        StringAssert.StartsWith("Looking for Phosphorus: ", Now(Matter.Phosphorus));
        search.Note(true);
        search.Restart(true);
        Assert.IsFalse(search.NothingFound, "something else is looked for");
        foreach (ArrayState state in Enum.GetValues(typeof(ArrayState))) Assert.IsNotEmpty(ArrayWords.Say(state, null, 32000, 0.4, true, 5));
    }

    [Test] public void TheArrayReachesBehindThePlanetWithoutTouchingIt()
    {
        const double radius = 900;
        EngineProject p = Works();
        Double3 up = new Double3(0.3, 0.8, -0.5).Normalized;
        GalacticPosition mouth = PlanetAt + up * radius;
        foreach (double height in new[] { 30.0, 200.0, 3000.0, 11000.0 }) // the exact far side, from just over the ground to as far as it reaches
            foreach (double step in new[] { 0.016, 0.3 })
            {
                EngineHaul h = p.Haul(Rock(PlanetAt - up * (radius + height), 100), 0);
                double lowest = double.MaxValue;
                int steps = 0;
                while (p.Hauls.Count > 0 && steps++ < 60000)
                {
                    p.StepArray(step, PlanetAt, mouth, up);
                    if (h.Sunk <= 0f) lowest = Math.Min(lowest, (h.Position - PlanetAt).Length);
                }
                Assert.AreEqual(0, p.Hauls.Count, $"it arrives from {height} m over the far side");
                Assert.Greater(lowest, radius, "never in the planet");
            }
    }

    [Test] public void AProjectAfterTheArrayAddsABeamAndReach()
    {
        var p = new EngineProject();
        FinishStages(p, 3);
        p.Finish(EngineSection.TractorArray);
        Assert.AreEqual(8, p.ProjectsDone);
        Assert.AreEqual(4, p.ArrayBeams);
        Assert.AreEqual(12000.0, p.ArrayReach);
        p.Finish(EngineSection.MooviumThruster);
        Assert.AreEqual(5, p.ArrayBeams);
        Assert.AreEqual(17000.0, p.ArrayReach);
        FinishStages(p = new EngineProject(), 5);
        Assert.IsTrue(p.AllDone);
        Assert.AreEqual(8, p.ArrayBeams);
        Assert.AreEqual(32000.0, p.ArrayReach);
        p.ArrayOn = true;
        for (int i = 0; i < 8; i++) { Assert.IsTrue(p.ArrayReady); p.Haul(Rock(PlanetAt, 100 + i), 0); }
        Assert.IsFalse(p.ArrayReady);
        var q = new EngineProject();
        q.Apply(p.ToData());
        Assert.AreEqual(8, q.Hauls.Count);
    }

    [Test] public void ACometBecomesAHaulWithItsOwnMassAndMatter()
    {
        for (ulong seed = 1; seed < 40; seed++)
        {
            CometPlan comet = CometRules.Plan(seed);
            EngineHaul h = EngineHaul.OfComet(comet, PlanetAt);
            Assert.IsTrue(h.IsComet);
            StringAssert.StartsWith("Comet: Water Ice with ", h.Name);
            Assert.AreEqual(comet.Mass, h.Mass);
            double[] want = CometRules.SharesOf(comet.Spec);
            float[] got = h.Makeup.Shares();
            Assert.AreEqual(want.Length, got.Length);
            for (int i = 0; i < want.Length; i++) Assert.AreEqual(want[i], got[i], 1e-3, h.Makeup.Palette()[i].ToString());
            Assert.IsTrue(ArraySearch.Holds(h.Makeup, Matter.Ammonia));
            Assert.IsFalse(ArraySearch.Holds(h.Makeup, Matter.Gold));
        }
        EngineProject p = Works();
        p.Haul(EngineHaul.OfComet(CometRules.Plan(7), PlanetAt));
        var q = new EngineProject();
        q.Apply(p.ToData());
        Assert.IsTrue(q.Hauls[0].IsComet);
        Assert.IsFalse(q.Haul(Rock(PlanetAt, 10), 0).IsComet);
    }

    [Test] public void TheArraysHaulsAreSaved()
    {
        EngineProject p = Works();
        p.ArrayOn = true; p.ArrayWants = Matter.Gold; p.ArraySmallestFirst = true;
        EngineHaul h = p.Haul(Rock(PlanetAt, 777), 2);
        var q = new EngineProject();
        q.Apply(p.ToData());
        Assert.IsTrue(q.ArrayOn);
        Assert.AreEqual(Matter.Gold, q.ArrayWants);
        Assert.IsTrue(q.ArraySmallestFirst);
        Assert.AreEqual(1, q.Hauls.Count);
        Assert.AreEqual(777, q.Hauls[0].Mass);
        Assert.AreEqual(h.Position, q.Hauls[0].Position);
        CollectionAssert.AreEqual(h.Makeup.Shares(), q.Hauls[0].Makeup.Shares());
        Assert.AreEqual(h.Name, q.Hauls[0].Name);
    }

    static EngineProject Works(double iron = 0, double carbon = 0, double copper = 0)
    {
        var p = new EngineProject();
        foreach (EngineSectionDef d in EngineRules.Sections) p.Finish(d.Section);
        p.Vault.Add(Matter.Iron, iron); p.Vault.Add(Matter.Carbon, carbon); p.Vault.Add(Matter.Copper, copper);
        return p;
    }

    [Test] public void TheRefineryBreaksOnlyWhatIsSwitchedOnAndLosesNothing()
    {
        EngineProject p = Works();
        p.Vault.Add(Matter.Regolith, 800); p.Vault.Add(Matter.WaterIce, 100);
        p.StepWorks(1, null);
        Assert.AreEqual(800, p.Vault.Held(Matter.Regolith), 1e-6, "off at first");
        for (int i = 0; i < Recipes.Breaking.Count; i++) if (Recipes.Breaking[i].Subject == Matter.Regolith) p.SetBreaking(i, true);
        p.StepWorks(1, null); p.StepWorks(1, null);
        Assert.AreEqual(0, p.Vault.Held(Matter.Regolith), 1e-6);
        Assert.AreEqual(80, p.Vault.Held(Matter.Iron), 1e-3);
        Assert.AreEqual(100, p.Vault.Held(Matter.WaterIce), 1e-6);
        Assert.AreEqual(900, p.Vault.Total, 1e-3);
    }

    [Test] public void AFactoryMakesWhatGoesIntoItsProductAndSaysWhatIsMissing()
    {
        EngineProject p = Works(1000, 20, 1000); // Actuator: Copper Wire and Steel, half each, neither in the vault
        Assert.IsTrue(p.Order(Matter.Actuator, 600));
        double before = p.Vault.Total;
        for (int i = 0; i < 10; i++) p.StepWorks(0.25, null);
        Assert.AreEqual(600, p.Vault.Held(Matter.Actuator), 1e-3);
        Assert.AreEqual(before, p.Vault.Total, 1e-3, "nothing is lost");
        Assert.AreEqual(0, p.Orders.Count);
        p.Order(Matter.CircuitBoard, 100);
        p.StepWorks(1, null);
        StringAssert.Contains("Silicon", p.Orders[0].Stuck);
        StringAssert.Contains("Gold", p.Orders[0].Stuck);
        Assert.AreEqual(before, p.Vault.Total, 1e-3);
    }

    [Test] public void FactoriesNeedBlueprintsForPartsAndThereAreThree()
    {
        EngineProject p = Works(1e6, 1e5, 1e5);
        var hull = new PartType(PartKind.Hull, 1);
        for (int i = 0; i < EngineProject.FactoryCount; i++) Assert.IsTrue(p.Order(hull, 5));
        Assert.IsFalse(p.Order(hull, 5));
        p.StepWorks(1, _ => false);
        Assert.AreEqual("No blueprint", p.Orders[0].Stuck);
        foreach (RecipePart r in PartRecipes.For(PartKind.Hull)) p.Vault.Add(r.Matter, 1e5);
        double before = p.Vault.Total;
        for (int i = 0; i < 200; i++) p.StepWorks(0.25, _ => true);
        Assert.AreEqual(15, p.Vault.PartCount(hull));
        Assert.AreEqual(before, p.Vault.Total, 0.01);
    }

    [Test] public void OrdersAndSwitchesAreSaved()
    {
        EngineProject p = Works(10, 1);
        p.SetBreaking(1, true); p.Order(Matter.Steel, 5000); p.Order(new PartType(PartKind.Hull, 2), 3); p.StepWorks(0.01, null);
        var q = new EngineProject();
        q.Apply(p.ToData());
        Assert.IsTrue(q.Breaking(1)); Assert.IsFalse(q.Breaking(0));
        Assert.AreEqual(2, q.Orders.Count);
        Assert.AreEqual(Matter.Steel, q.Orders[0].Matter);
        Assert.AreEqual(p.Orders[0].Made, q.Orders[0].Made, 1e-9);
        Assert.AreEqual(new PartType(PartKind.Hull, 2), q.Orders[1].Part);
        q.Clear();
        Assert.AreEqual(0, q.Orders.Count);
    }

    [Test] public void TheYardUsesFinishedPartsFirstAndTakesNothingItCannotFinish()
    {
        EngineProject p = Works();
        var hull = new PartType(PartKind.Hull, 1);
        var bill = new System.Collections.Generic.List<(PartKind, int, int)> { (PartKind.Hull, 1, 4) };
        p.Vault.DepositPart(hull, 3, Vec3.Zero);
        StringAssert.Contains("blueprint", p.Yard(bill, _ => false, true));
        StringAssert.Contains("Short of", p.Yard(bill, _ => true, true));
        Assert.AreEqual(3, p.Vault.PartCount(hull));
        foreach (RecipePart r in PartRecipes.For(PartKind.Hull)) p.Vault.Add(r.Matter, 100);
        double before = p.Vault.Total;
        Assert.IsNull(p.Yard(bill, _ => true, false));
        Assert.AreEqual(before, p.Vault.Total, 1e-6, "asking takes nothing");
        Assert.IsNull(p.Yard(bill, _ => true, true));
        Assert.AreEqual(0, p.Vault.PartCount(hull));
        Assert.AreEqual(before - 4 * hull.Mass, p.Vault.Total, 1e-3);
        Assert.IsNotNull(new EngineProject().Yard(bill, null, false), "no yard, no ship");
    }

    static BodyContents Rock(float iron, float basalt) { var c = new BodyContents(); c.Add(Matter.Iron, iron); c.Add(Matter.Basalt, basalt); return c; }

    [Test] public void TheGroundGrinderFillsTheVaultWithWholeBodiesOnly()
    {
        var p = new EngineProject();
        Assert.IsNotNull(p.WhyNotGrind(10));
        Assert.AreEqual(0.0, p.Grind(Rock(10, 20)));
        foreach (EngineSection s in new[] { EngineSection.SurveyCamp, EngineSection.Observatory, EngineSection.Vault, EngineSection.GroundGrinder }) p.Finish(s);
        double need = p.Needed(Matter.Steel);
        Assert.AreEqual(30.0, p.Grind(Rock(10, 20)), 1e-3);
        Assert.AreEqual(10.0, p.Vault.Held(Matter.Iron), 1e-3);
        Assert.AreEqual(need, p.Needed(Matter.Steel), "nothing goes to the project by itself");
        Assert.IsNotNull(p.WhyNotGrind(p.Vault.Room));
        Assert.AreEqual(0.0, p.Grind(Rock((float)p.Vault.Room, 0)), "a body that doesn't fit isn't taken in part");
        Assert.AreEqual(30.0, p.Vault.Total, 1e-3);
        var makeup = new AsteroidMakeup(Matter.Basalt, new[] { Matter.Gold }, new[] { 1f });
        Assert.AreEqual(1000.0, p.Grind(makeup, 1000.0), 0.01);
        Assert.Greater(p.Vault.Held(Matter.Gold), 0.0);
    }

    DateTime now;

    [SetUp]
    public void SetClock() { now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc); StationBook.Now = () => now; }

    [TearDown]
    public void PutClockBack() => StationBook.Now = () => DateTime.UtcNow;

    static void FinishStages(EngineProject p, int stages)
    {
        foreach (EngineSectionDef d in EngineRules.Sections) if (d.Stage <= stages) Assert.IsTrue(p.Finish(d.Section), d.Name);
    }

    [Test]
    public void EachStageTakesTenTimesTheOneBefore()
    {
        double want = 1000.0;
        for (int s = 1; s <= EngineRules.StageCount; s++, want *= 10.0)
        {
            double mass = 0.0;
            foreach (EngineSectionDef d in EngineRules.Sections) if (d.Stage == s) mass += d.Mass;
            Assert.AreEqual(want, mass, 1e-6, EngineRules.StageName(s));
        }
        for (int i = 0; i < EngineRules.Sections.Count; i++) Assert.AreEqual((EngineSection)i, EngineRules.Sections[i].Section, "in enum order");
        // The foundations are mostly common rock.
        foreach (EngineSection s in new[] { EngineSection.Vault, EngineSection.GroundGrinder })
            Assert.Greater(EngineRules.Of(s).Needs[0].Mass, EngineRules.Of(s).Mass * 0.7);
        Assert.IsTrue(EngineRules.Of(EngineSection.Vault).Needs[0].Takes(Matter.Basalt));
        Assert.IsTrue(EngineRules.Of(EngineSection.Vault).Needs[0].Takes(Matter.Regolith));
    }

    [Test]
    public void BeforeTheSurveyCampOnlyWhatItNeedsIsTakenAndNobodyPays()
    {
        var p = new EngineProject();
        Assert.AreEqual(0.0, p.HandOver(Matter.Iron, 500).Taken);
        EngineDelivery steel = p.HandOver(Matter.Steel, 1000);
        Assert.AreEqual(300.0, steel.Taken);
        Assert.AreEqual(0, steel.Credits);
        EngineDelivery glass = p.HandOver(Matter.Glass, 1000);
        Assert.AreEqual(100.0, glass.Taken);
        CollectionAssert.AreEqual(new[] { EngineSection.SurveyCamp }, glass.Finished);
        Assert.IsTrue(p.Done(EngineSection.SurveyCamp));
        Assert.AreEqual(0, p.StagesDone, "the Observatory is still to come");
    }

    [Test]
    public void TheSitePaysHalfForEverythingEvenWhatItDoesNotNeed()
    {
        var p = new EngineProject();
        p.Finish(EngineSection.SurveyCamp);
        EngineDelivery gold = p.HandOver(Matter.Gold, 100);
        Assert.AreEqual(100.0, gold.Taken);
        Assert.AreEqual(0.0, gold.Built);
        Assert.AreEqual((int)Math.Floor(100 * Economy.BasePrice(Matter.Gold) * 0.5f + 1e-3), gold.Credits);
        EngineDelivery quote = p.Quote(Matter.Glass, 1000);
        Assert.AreEqual(400.0, quote.Built);
        Assert.AreEqual(0.0, p.Given(EngineSection.Observatory, 1), "a quote changes nothing");
        EngineDelivery glass = p.HandOver(Matter.Glass, 1000);
        Assert.AreEqual(1000.0, glass.Taken);
        Assert.AreEqual(400.0, glass.Built);
        Assert.AreEqual(quote.Credits, glass.Credits);
        Assert.Less(EngineRules.ContractRate, Economy.StationBuyRate, "stations always pay more");
        Assert.AreEqual(0, p.HandOver(Matter.OrganicGoo, 10).Taken, "nobody trades Goo");
    }

    [Test]
    public void SmallDeliveriesArePaidInTheEnd()
    {
        var p = new EngineProject();
        p.Finish(EngineSection.SurveyCamp);
        int paid = 0;
        for (int i = 0; i < 100; i++) paid += p.HandOver(Matter.Iron, 1).Credits;
        Assert.AreEqual(p.Quote(Matter.Iron, 100).Credits, paid, 1);
    }

    [Test]
    public void AStageOpensWhenTheOneBeforeIsDoneAndThePickedSectionComesFirst()
    {
        var p = new EngineProject();
        p.Finish(EngineSection.SurveyCamp);
        Assert.IsFalse(p.Building(EngineSection.Vault));
        Assert.AreEqual(0.0, p.HandOver(Matter.Basalt, 100).Built);
        p.Finish(EngineSection.Observatory);
        Assert.AreEqual(2, p.OpenStage);
        p.Focus = EngineSection.GroundGrinder;
        p.HandOver(Matter.Basalt, 5000);
        Assert.AreEqual(4800.0, p.Given(EngineSection.GroundGrinder, 0), 1e-6);
        Assert.AreEqual(200.0, p.Given(EngineSection.Vault, 0), 1e-6, "the rest goes to the stage's other section");
        var done = new List<EngineSection>();
        p.SectionDone += done.Add;
        p.HandOver(Matter.Steel, 1200);
        CollectionAssert.AreEqual(new[] { EngineSection.GroundGrinder }, done);
        p.HandOver(Matter.Regolith, 3200);
        p.HandOver(Matter.Steel, 600);
        Assert.AreEqual(2, p.StagesDone);
        Assert.AreEqual(170000.0, p.Vault.Room);
    }

    /// <summary>What the vault held when it grew by whole stages (until 2026-12-23).</summary>
    static double RoomByStage(EngineProject p) => p.Done(EngineSection.Vault) ? 100000.0 * Math.Pow(5.0, Math.Max(0, p.StagesDone - 2)) : 0.0;

    [Test]
    public void TheVaultGrowsWithEachProjectAndIsNeverSmallerThanItWas()
    {
        var p = new EngineProject();
        Assert.AreEqual(0.0, p.Vault.Add(Matter.Iron, 10), "no vault yet");
        double last = 0.0;
        foreach (EngineSectionDef d in EngineRules.Sections)
        {
            Assert.IsTrue(p.Finish(d.Section));
            Assert.GreaterOrEqual(p.Vault.Room, RoomByStage(p), d.Name);
            if (p.Done(EngineSection.Vault)) Assert.Greater(p.Vault.Room, last, d.Name);
            last = p.Vault.Room;
        }
        Assert.AreEqual(12500000.0, last);
        Assert.AreEqual(last, EngineRules.VaultCapacity(true, 99));
        // Within a stage the order is free: the last section of each stage first.
        p = new EngineProject();
        while (!p.AllDone)
        {
            for (int i = EngineRules.Sections.Count - 1; i >= 0; i--) if (p.Finish(EngineRules.Sections[i].Section)) break;
            Assert.GreaterOrEqual(p.Vault.Room, RoomByStage(p));
        }
        Assert.AreEqual(last - 5.0, p.Vault.Add(Matter.Iron, last - 5.0));
        Assert.AreEqual(5.0, p.Vault.Add(Matter.Gold, 100), 1e-3, "only what fits");
        Assert.AreEqual(5.0, p.Vault.Remove(Matter.Gold, 100), 1e-3);
    }

    [Test]
    public void EachProjectOpensAContractThatIsPostedAtOnce()
    {
        var p = new EngineProject();
        int want = 3;
        foreach (EngineSectionDef d in EngineRules.Sections)
        {
            p.Finish(d.Section);
            p.TickContracts(5, now);
            Assert.AreEqual(want++, p.Contracts.Count, d.Name);
            var kinds = new HashSet<Matter>();
            foreach (EngineContract c in p.Contracts) { Assert.IsTrue(c.Open); Assert.IsTrue(kinds.Add(c.Matter), "never the same twice at once"); }
        }
        Assert.AreEqual(14, p.Contracts.Count);
        var q = new EngineProject();
        q.Apply(p.ToData());
        Assert.AreEqual(14, q.Contracts.Count);
        for (int i = 0; i < 14; i++) { Assert.AreEqual(p.Contracts[i].Matter, q.Contracts[i].Matter); Assert.AreEqual(p.Contracts[i].Left, q.Contracts[i].Left, 1e-6); }
        q.Clear();
        Assert.AreEqual(3, q.Contracts.Count);
    }

    [Test]
    public void ASaveWithThreeContractsGetsItsNewSlotsAndKeepsWhatItHeld()
    {
        var p = new EngineProject();
        FinishStages(p, 3);
        p.TickContracts(5, now);
        EngineSave old = p.ToData();
        Array.Resize(ref old.contracts, 3); // as saved before the slots grew
        old.contracts[1].nextTicks = now.AddSeconds(300).Ticks;
        var q = new EngineProject();
        q.Apply(old);
        Assert.AreEqual(9, q.Contracts.Count);
        Assert.AreEqual(p.Contracts[0].Matter, q.Contracts[0].Matter);
        q.TickContracts(5, now);
        Assert.IsFalse(q.Contracts[1].Open, "it still waits");
        for (int i = 3; i < 9; i++) Assert.IsTrue(q.Contracts[i].Open);
        old.contracts = null;
        q.Apply(old);
        Assert.AreEqual(9, q.Contracts.Count);
        // More than the progress opens are kept too.
        EngineSave more = p.ToData();
        foreach (EngineSectionSave s in more.sections) if (s.section != EngineSection.SurveyCamp.ToString()) s.done = false;
        q.Apply(more);
        Assert.AreEqual(9, q.Contracts.Count);
    }

    static EngineProject GrinderOnly()
    {
        var p = new EngineProject();
        FinishStages(p, 1);
        p.Finish(EngineSection.GroundGrinder);
        return p;
    }

    [Test]
    public void WithNoVaultTheGrinderUsesWhatIsNeededAndWastesTheRest()
    {
        EngineProject p = GrinderOnly();
        Assert.IsTrue(p.GrindsToWaste);
        Assert.AreEqual(0.0, p.Grind(Rock(10, 20)), "nothing goes in the usual way");
        Assert.IsNotNull(p.WhyNotGrind(10), "the array still needs the vault");
        // The vault needs 3,400 Planetcrete and 600 Steel: Basalt is Planetcrete, Iron is nothing to it.
        EngineWaste quote = p.QuoteWaste(Rock(4563, 1200));
        Assert.AreEqual(1200.0, quote.Used, 1e-3);
        Assert.AreEqual("No vault yet: 1,200 of 5,763 Mass is used, the rest is wasted", quote.Warning);
        Assert.AreEqual(0.0, p.Given(EngineSection.Vault, 0), "asking changes nothing");
        int pays = p.Quote(Matter.Basalt, 1200).Credits;
        EngineWaste done = p.GrindToWaste(Rock(4563, 1200));
        Assert.AreEqual(quote.Used, done.Used);
        Assert.AreEqual(pays, done.Credits);
        Assert.AreEqual(quote.Credits, done.Credits);
        Assert.AreEqual("1,200 Mass used, 4,563 wasted", done.Report);
        Assert.AreEqual(1200.0, p.Given(EngineSection.Vault, 0), 1e-3);
        Assert.IsTrue(p.Vault.IsEmpty);
        StringAssert.Contains("all of it is wasted", p.QuoteWaste(Rock(50, 0)).Warning);
        StringAssert.Contains("all of its 50 Mass is used", p.QuoteWaste(Rock(0, 50)).Warning);
        // Basalt and Regolith fill the same need: together no more than it takes.
        var both = new BodyContents();
        both.Add(Matter.Basalt, 2000); both.Add(Matter.Regolith, 2000);
        Assert.AreEqual(2200.0, p.QuoteWaste(both).Used, 1e-3);
    }

    [Test]
    public void AContractCountsForAGrinderWithNoVaultAndTryingItTellsNobody()
    {
        EngineProject p = GrinderOnly();
        p.TickContracts(5, now);
        int told = 0;
        p.SectionDone += _ => told++;
        EngineContract asked = null;
        foreach (EngineContract c in p.Contracts) if (p.Needed(c.Matter) <= 0.0) asked = c;
        Assert.IsNotNull(asked, "one of them asks for something no project needs");
        var body = new BodyContents();
        body.Add(asked.Matter, (float)asked.Mass + 500f);
        body.Add(Matter.Steel, 600);
        if (asked.Matter != Matter.Basalt) body.Add(Matter.Basalt, 3400);
        double left = asked.Left;
        EngineWaste quote = p.QuoteWaste(body);
        Assert.AreEqual(500.0, quote.Wasted, 1.0);
        Assert.IsTrue(quote.ContractFilled);
        Assert.AreEqual(0, told);
        Assert.IsTrue(p.GrindsToWaste, "the vault isn't done by asking");
        Assert.IsTrue(asked.Open);
        Assert.AreEqual(left, asked.Left);
        EngineWaste done = p.GrindToWaste(body);
        Assert.AreEqual(quote.Used, done.Used, 1e-6);
        Assert.AreEqual(quote.Credits, done.Credits);
        Assert.AreEqual(1, told, "it finished the vault");
        Assert.IsFalse(p.GrindsToWaste);
        Assert.AreEqual(0.0, p.QuoteWaste(body).Mass, "with a vault a body goes into it");
        Assert.IsFalse(asked.Open);
    }

    [Test]
    public void TheVaultKnowsItsWorthAndTrashingIsNeverMoreThanThereIs()
    {
        EngineProject p = Works();
        var hull = new PartType(PartKind.Hull, 1);
        p.Vault.Add(Matter.Gold, 1000); p.Vault.Add(Matter.OrganicGoo, 50);
        p.Vault.DepositPart(hull, 4, Vec3.Zero);
        Assert.AreEqual(Economy.SaleValue(Matter.Gold, 1000), p.Vault.Worth(Matter.Gold), 0.5);
        Assert.AreEqual(0.0, p.Vault.Worth(Matter.OrganicGoo));
        Assert.AreEqual(p.Vault.Worth(Matter.Gold) + 4 * PartShop.SellValue(PartKind.Hull), p.Vault.WorthOfAll, 1e-6);
        Assert.AreEqual(300.0, p.Vault.Trash(Matter.Gold, 300));
        Assert.AreEqual(700.0, p.Vault.Trash(Matter.Gold, double.MaxValue));
        Assert.AreEqual(0.0, p.Vault.Trash(Matter.Gold, 10));
        Assert.AreEqual(3, p.Vault.TrashParts(hull, 3));
        Assert.AreEqual(1, p.Vault.TrashParts(hull, 100));
        Assert.AreEqual(0, p.Vault.TrashParts(hull, 1));
        var guard = new TrashGuard();
        Assert.IsTrue(guard.Asks(0.0));
        guard.Confirmed(5.0);
        Assert.IsFalse(guard.Asks(64.9));
        Assert.IsTrue(guard.Asks(65.0));
    }

    [Test]
    public void TheLastMinuteCountsRisesAndFalls()
    {
        var h = new MinuteHistory(2);
        h.LastMinute(0, out double gained, out double used);
        Assert.AreEqual(0.0, gained + used, "nothing is known yet");
        for (int i = 0; i <= 200; i++) { double[] row = h.Next(); row[0] = i * 2.0; row[1] = i % 2 == 0 ? 100.0 : 97.0; }
        h.LastMinute(0, out gained, out used);
        Assert.AreEqual(120.0, gained, 1e-6); Assert.AreEqual(0.0, used);
        h.LastMinute(-1, out gained, out used);
        Assert.AreEqual(210.0, gained, 1e-6); Assert.AreEqual(90.0, used, 1e-6);
        h.Clear();
        for (int i = 0; i <= 10; i++) { double[] row = h.Next(); row[0] = i; row[1] = 0.0; }
        h.LastMinute(0, out gained, out used);
        Assert.AreEqual(60.0, gained, 1e-6, "ten seconds scaled up");
    }

    [Test]
    public void ContractsPaySevenTenthsAndAFilledOneIsReplacedLater()
    {
        var p = new EngineProject();
        p.TickContracts(5, now);
        Assert.IsFalse(p.Contracts[0].Open, "no council before the camp");
        p.Finish(EngineSection.SurveyCamp);
        p.TickContracts(5, now);
        var kinds = new HashSet<Matter>();
        foreach (EngineContract c in p.Contracts) { Assert.IsTrue(c.Open); Assert.IsTrue(kinds.Add(c.Matter), "never the same twice at once"); }
        EngineContract first = p.Contracts[0];
        Matter m = first.Matter;
        double mass = first.Mass;
        EngineDelivery d = p.HandOver(m, mass);
        Assert.IsTrue(d.ContractFilled);
        Assert.AreEqual(mass * Economy.BasePrice(m) * 0.7, d.Credits, 1.01);
        Assert.IsFalse(first.Open);
        p.TickContracts(5, now);
        Assert.IsFalse(first.Open, "not at once");
        now = now.AddSeconds(EngineRules.ContractSeconds + 1);
        p.TickContracts(5, now);
        Assert.IsTrue(first.Open);
        p.Decline(1);
        Assert.IsFalse(p.Contracts[1].Open);
    }

    [Test]
    public void ContractsAskForSensibleAmounts()
    {
        for (int stage = 1; stage <= EngineRules.StageCount + 1; stage++)
            for (int n = 0; n < 200; n++)
            {
                EngineContract c = EngineRules.MakeContract(77, n, stage);
                Assert.IsTrue(MatterInfo.Tradeable(c.Matter));
                Assert.IsFalse(MatterInfo.IsGas(c.Matter));
                if (stage < 4) Assert.IsFalse(MatterInfo.IsRare(c.Matter), c.Matter + " at stage " + stage);
                Assert.GreaterOrEqual(c.Mass, 20.0);
                Assert.LessOrEqual(c.Mass, 6000000.0);
                Assert.AreEqual(c.Mass, EngineRules.MakeContract(77, n, stage).Mass);
            }
    }

    [Test]
    public void ItAllComesBackFromASave()
    {
        var book = new StationBook();
        EngineProject p = book.Engine;
        FinishStages(p, 2);
        p.TickContracts(5, now);
        p.Focus = EngineSection.HomeShipyard;
        p.HandOver(Matter.Steel, 12345);
        p.Vault.Add(Matter.Basalt, 54321.5);
        p.Vault.DepositPart(new PartType(PartKind.Thruster, 3), 7, Vec3.Zero);
        string json = JsonUtility.ToJson(book.ToData());
        var back = new StationBook();
        back.Apply(JsonUtility.FromJson<StationBookData>(json));
        EngineProject q = back.Engine;
        Assert.AreEqual(2, q.StagesDone);
        Assert.AreEqual(EngineSection.HomeShipyard, q.Focus);
        Assert.AreEqual(12345.0, q.Given(EngineSection.HomeShipyard, 0), 1e-6);
        Assert.AreEqual(54321.5, q.Vault.Held(Matter.Basalt), 1e-6);
        Assert.AreEqual(7, q.Vault.PartCount(new PartType(PartKind.Thruster, 3)));
        Assert.AreEqual(p.Contracts.Count, q.Contracts.Count);
        for (int i = 0; i < p.Contracts.Count; i++)
        {
            Assert.AreEqual(p.Contracts[i].Matter, q.Contracts[i].Matter);
            Assert.AreEqual(p.Contracts[i].Left, q.Contracts[i].Left, 1e-6);
        }
        back.Clear();
        Assert.IsFalse(q.Started);
        Assert.IsTrue(q.Vault.IsEmpty);
        back.Apply(JsonUtility.FromJson<StationBookData>("{}"));
        Assert.AreEqual(0, q.StagesDone, "a save from before the engine");
        Assert.IsFalse(q.ArraySmallestFirst);
    }

    [Test]
    public void MovingBetweenAHoldAndTheVaultLosesNothing()
    {
        var p = new EngineProject();
        FinishStages(p, 2);
        var small = new EngineVault(() => 50.0);
        p.Vault.Add(Matter.Iron, 80);
        Assert.AreEqual(50.0, EngineVault.Move(p.Vault, small, Matter.Iron, 80, Vec3.Zero), 1e-3);
        Assert.AreEqual(30.0, p.Vault.Held(Matter.Iron), 1e-3);
        var hull = new PartType(PartKind.Hull, 1);
        p.Vault.DepositPart(hull, 9, Vec3.Zero);
        small.Clear();
        Assert.AreEqual(5, EngineVault.MoveParts(p.Vault, small, hull, 9, Vec3.Zero), "10 Mass each, 50 fit");
        Assert.AreEqual(4, p.Vault.PartCount(hull));
    }
}
