using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The dying sun (DyingSun, SunClock), its flares (FlareRules, SunShade, ShieldRules) and neutron stars.</summary>
public class DyingSunTests
{
    static Star Home(long seed) => StarLayout.StarOfCell(seed, Long3.Zero);

    /// <summary>How near home comes to the star's centre: the nearest of galactic zero and the closest the home planet can be.</summary>
    static double Near(Star s) => GalacticPosition.Distance(s.Centre, GalacticPosition.Zero) - 7000.0;

    static Star At(Star home, double hours) => DyingSun.Make(home, DyingSun.LookAt(hours * 3600.0, home.Radius, Near(home)), Near(home));

    [Test]
    public void ItAgesAStageAnHourAndThenCollapses()
    {
        Assert.AreEqual(3600.0, DyingSun.StageSeconds);
        Assert.AreEqual(0, DyingSun.StageAt(0));
        Assert.AreEqual(0, DyingSun.StageAt(3599));
        Assert.AreEqual(1, DyingSun.StageAt(3600));
        Assert.AreEqual(5, DyingSun.StageAt(5.5 * 3600));
        Assert.AreEqual(DyingSun.CollapseStage, DyingSun.StageAt(6 * 3600));
        Assert.AreEqual(DyingSun.CollapseStage, DyingSun.StageAt(1e9));
        Assert.AreEqual(1800.0, DyingSun.UntilNext(1800), 1e-6);
        Assert.IsTrue(double.IsPositiveInfinity(DyingSun.UntilNext(7 * 3600)));
    }

    [Test]
    public void AtFirstItIsTheHealthyStar()
    {
        Star home = Home(42), now = At(home, 0.5);
        Assert.AreEqual(home, now, "the same star");
        Assert.AreEqual(home.Radius, now.Radius, 1e-6);
        Assert.AreEqual(home.Name, now.Name);
        var at = GalacticPosition.Zero;
        double d = GalacticPosition.Distance(at, home.Centre);
        Assert.AreEqual(home.Envelope.Starlight(d, d - home.Radius), now.Envelope.Starlight(d, d - now.Radius), 1e-9);
    }

    [Test]
    public void ItsLightFadesToFortyPercentAndNearlyGoesOut()
    {
        for (long seed = 1; seed <= 40; seed++)
        {
            Star home = Home(seed);
            double d = GalacticPosition.Distance(GalacticPosition.Zero, home.Centre), was = home.Envelope.Starlight(d, d - home.Radius), last = double.MaxValue;
            double[] shares = { 1, 0.95, 0.85, 0.7, 0.55, 0.4 };
            for (int h = 0; h < 6; h++)
            {
                Star s = At(home, h + 0.9);
                double light = s.Envelope.Starlight(d, d - s.Radius);
                Assert.AreEqual(was * shares[h], light, 1e-6);
                Assert.Less(light, last);
                last = light;
            }
            Star dead = At(home, 6.5);
            Assert.AreEqual(StarKind.NeutronStar, dead.Kind);
            Assert.AreEqual(was * DyingSun.NeutronLight, dead.Envelope.Starlight(d, d - dead.Radius), 1e-6);
        }
    }

    [Test]
    public void SwollenItNeverCooksHomeInAnyGalaxy()
    {
        for (long seed = 1; seed <= 300; seed++)
        {
            Star home = Home(seed);
            double near = Near(home), was = home.Envelope.EnvironmentC(near - home.Radius);
            for (double h = 0; h < 7; h += 0.24)
            {
                Star s = At(home, h);
                Assert.Less(s.Radius, near * 0.75, "it keeps well clear of home");
                Assert.LessOrEqual(s.Envelope.EnvironmentC(near - s.Radius), Math.Max(was, DyingSun.HomeLimitC) + 1.5, "seed " + seed + " hour " + h);
                Assert.AreEqual(home.ClearRadius, s.ClearRadius, 1e-6);
            }
        }
    }

    [Test]
    public void TheLookIsNeverASuddenJumpBeforeTheCollapse()
    {
        Star home = Home(7);
        SunLook a = DyingSun.LookAt(0, home.Radius, Near(home));
        for (double t = 5; t < DyingSun.CollapseAge + DyingSun.ImplodeStart; t += 5)
        {
            SunLook b = DyingSun.LookAt(t, home.Radius, Near(home));
            Assert.Less(Math.Abs(b.Radius - a.Radius), home.Radius * 0.05, "at " + t);
            Assert.Less(Math.Abs(b.Light - a.Light), 0.02);
            Assert.Less(Math.Abs(b.G - a.G), 0.03f);
            a = b;
        }
    }

    [Test]
    public void TheHomeOverrideChangesNothingThatIsGenerated()
    {
        const long seed = 99;
        var layout = new StarLayout(seed);
        Star home = layout.InCell(Long3.Zero);
        layout.HomeOverride = At(home, 5.5);
        Assert.Greater(layout.InCell(Long3.Zero).Radius, home.Radius);
        Assert.AreEqual(home.Radius, StarLayout.StarOfCell(seed, Long3.Zero).Radius, "the generators' star");
        layout.HomeOverride = null;
        Assert.AreEqual(home.Radius, layout.InCell(Long3.Zero).Radius);
    }

    [Test]
    public void TheClockTellsEachStageOnceAndSaves()
    {
        var clock = new SunClock();
        int stages = 0, collapses = 0, strikes = 0, warnings = 0;
        for (double t = 0; t < 7 * 3600; t += 0.5)
        {
            SunNews news = clock.Advance(0.5, 5);
            if ((news & SunNews.Stage) != 0) stages++;
            if ((news & SunNews.Collapsed) != 0) collapses++;
            if ((news & SunNews.FlareWarning) != 0) warnings++;
            if ((news & SunNews.FlareStrikes) != 0) strikes++;
            if (clock.Stage == 0) Assert.IsFalse(clock.HasFlare, "a healthy sun has none");
        }
        Assert.AreEqual(6, stages);
        Assert.AreEqual(1, collapses);
        Assert.AreEqual(warnings, strikes, "every flare is warned of and comes");
        Assert.That(strikes, Is.InRange(16, 40));
        Assert.IsTrue(clock.Collapsed);
        Assert.IsFalse(clock.HasFlare, "a dead star has none");

        var half = new SunClock();
        half.Advance(2.4 * 3600, 5);
        half.Advance(1, 5);
        var back = new SunClock();
        back.Apply(half.ToData());
        Assert.AreEqual(half.Age, back.Age);
        Assert.AreEqual(half.FlareIn, back.FlareIn);
        Assert.AreEqual(half.Announced, back.Announced);
        back.Apply(new SunClockData());
        Assert.AreEqual(0.0, back.Age, "a save from before it starts healthy");
        back.Apply(null);
        Assert.AreEqual(0.0, back.Age);
    }

    [Test]
    public void TheBlastArrivesAsItCollapsesAfterItsWarning()
    {
        var clock = new SunClock();
        clock.SkipTo(DyingSun.CollapseStage);
        double warned = -1, struck = -1, collapsed = -1;
        for (double t = 0; t < 90; t += 0.1)
        {
            SunNews n = clock.Advance(0.1, 3);
            if ((n & SunNews.FlareWarning) != 0) warned = t;
            if ((n & SunNews.FlareStrikes) != 0) { struck = t; Assert.AreEqual(FlareRules.BlastStrength, clock.FlareStrength); }
            if ((n & SunNews.Collapsed) != 0) collapsed = t;
        }
        Assert.GreaterOrEqual(warned, 0);
        Assert.AreEqual(collapsed, struck, 0.3);
        Assert.Greater(struck - warned, 20);
    }

    [Test]
    public void ItCanBePushedOnAndHeldStill()
    {
        var clock = new SunClock();
        clock.SkipTo(4);
        Assert.AreEqual(4, clock.Stage);
        Assert.AreNotEqual(SunNews.None, clock.Advance(0.1, 1) & SunNews.Stage);
        clock.Paused = true;
        double age = clock.Age;
        clock.SendFlare(10);
        SunNews all = SunNews.None;
        for (int i = 0; i < 500; i++) all |= clock.Advance(0.1, 1);
        Assert.AreEqual(age, clock.Age);
        Assert.AreNotEqual(SunNews.None, all & SunNews.FlareStrikes);
        clock.SkipTo(1);
        clock.Paused = false;
        Assert.AreNotEqual(SunNews.None, clock.Advance(0.1, 1) & SunNews.Stage, "going back tells it again");
    }

    [Test]
    public void FlaresGrowWithTheStagesAndFadeWithDistance()
    {
        for (int i = 1; i < DyingSun.Stages.Length; i++) Assert.Greater(DyingSun.Stages[i].Flare, DyingSun.Stages[i - 1].Flare);
        Assert.AreEqual(0f, FlareRules.Harm(1f, DyingSun.Stages[1].Flare), "the first ones are only a sight");
        Assert.Greater(FlareRules.Harm(1f, DyingSun.Stages[2].Flare * 0.85f), 0f);
        Assert.AreEqual(1f, FlareRules.Reach(30000));
        Assert.AreEqual(0.25f, FlareRules.Reach(120000), 1e-4f);
        Assert.AreEqual(0f, FlareRules.Shape(-1));
        Assert.AreEqual(1f, FlareRules.Shape(12));
        Assert.AreEqual(0f, FlareRules.Shape(FlareRules.Seconds));
        float mix = 0f;
        foreach (var kv in FlareRules.ScoopMix) mix += kv.Value;
        Assert.AreEqual(1f, mix, 1e-4f);
    }

    [Test]
    public void EvenAHarmlessFlareIsASight()
    {
        float weak = DyingSun.Stages[1].Flare * 0.85f;
        Assert.AreEqual(0f, FlareRules.Harm(1f, weak));
        Assert.GreaterOrEqual(FlareRules.Sight(weak), FlareRules.LeastSight);
        Assert.AreEqual(0f, FlareRules.Sight(0f));
        for (float s = 0.1f; s < 2f; s += 0.1f) { Assert.GreaterOrEqual(FlareRules.Sight(s), s); Assert.Greater(FlareRules.Sight(s + 0.1f), FlareRules.Sight(s)); }

        // The eruption: nothing before the warning, growing through it, at its height in the flare, gone at its end, and never a jump.
        Assert.AreEqual(0f, FlareRules.Eruption(FlareRules.WarningSeconds + 1));
        float before = 0f;
        for (double t = FlareRules.WarningSeconds; t >= -FlareRules.Seconds; t -= 0.05)
        {
            float now = FlareRules.Eruption(t);
            Assert.Less(Math.Abs(now - before), 0.03f, "a jump at " + t);
            if (t > -10.0) Assert.GreaterOrEqual(now, before);
            before = now;
        }
        Assert.AreEqual(1f, FlareRules.Eruption(-10));
        Assert.AreEqual(0f, FlareRules.Eruption(-FlareRules.Seconds), 1e-4f);
        Assert.Less(FlareRules.Front(1), 0f);
        Assert.AreEqual(0.5f, FlareRules.Front(-FlareRules.FrontSeconds / 2), 1e-4f);
        Assert.Less(FlareRules.Front(-FlareRules.FrontSeconds), 0f);

        var clock = new SunClock();
        clock.SendFlare(20, weak);
        Assert.AreEqual(0f, clock.FlareSight);
        Assert.Greater(clock.Eruption, 0f, "it is seen coming");
        clock.Advance(30, 1);
        Assert.Greater(clock.FlareSight, 0.6f);
        Assert.Less(clock.FlareLevel, FlareRules.HarmlessBelow, "and does no more than before");
    }

    [Test]
    public void ABodyInTheWayHidesTheStar()
    {
        var star = new Double3(0, 0, 30000);
        Assert.AreEqual(1.0, SunShade.Hidden(star, 3500, new Double3(0, 0, 2000), 1000), 1e-9, "behind a planet");
        Assert.AreEqual(0.0, SunShade.Hidden(star, 3500, new Double3(0, 0, -2000), 1000), 1e-9, "a planet behind the ship");
        Assert.AreEqual(0.0, SunShade.Hidden(star, 3500, new Double3(3000, 0, 2000), 500), 1e-9, "off to the side");
        Assert.AreEqual(0.0, SunShade.Hidden(star, 3500, new Double3(0, 0, 40000), 5000), 1e-9, "beyond the star");
        Assert.AreEqual(1.0, SunShade.Hidden(star, 3500, new Double3(0, 0, 50), 60), 1e-9, "inside it");
        double small = SunShade.Hidden(star, 3500, new Double3(0, 0, 1000), 20);
        Assert.That(small, Is.InRange(0.01, 0.06), "a small rock covers a little");
        double last = 0;
        for (int i = 0; i <= 40; i++)
        {
            double h = SunShade.Hidden(star, 3500, new Double3(1600 - 40 * i, 0, 4000), 800);
            Assert.GreaterOrEqual(h, last - 1e-9, "it covers more as it slides in");
            Assert.LessOrEqual(h - last, 0.12);
            last = h;
        }
        Assert.AreEqual(1.0, last, 1e-6);
    }

    [Test]
    public void SomeOtherStarsAreNeutronStarsWithTheOldOnesPlaceAndClearing()
    {
        int stars = 0, dead = 0;
        for (long x = -8; x <= 8; x++)
            for (long y = -8; y <= 8; y++)
                for (long z = -8; z <= 8; z++)
                {
                    Star s = StarLayout.StarOfCell(7, new Long3(x, y, z));
                    if (s == null) continue;
                    stars++;
                    if (s.Kind != StarKind.NeutronStar) continue;
                    dead++;
                    Assert.That(s.Radius, Is.InRange(150.0, 250.0));
                    Assert.Greater(s.ClearRadius, 6000.0, "it keeps the old star's clear zone");
                    float mix = 0f, neutronium = 0f;
                    foreach (KeyValuePair<Matter, float> kv in s.Envelope.Mix) { mix += kv.Value; if (kv.Key == Matter.Neutronium) neutronium = kv.Value; }
                    Assert.AreEqual(1f, mix, 1e-4f);
                    Assert.Greater(neutronium, 0f);
                }
        Assert.That(dead / (double)stars, Is.InRange(0.07, 0.13));
        for (long seed = 1; seed < 200; seed++) Assert.AreEqual(StarKind.Yellow, Home(seed).Kind);
    }

    [Test]
    public void NeutroniumAndVoidglassArePricedByTheirRecipes()
    {
        Assert.AreEqual(78f, Economy.BasePrice(Matter.Neutronium), 0.1f);
        Assert.AreEqual(25.2f, Economy.BasePrice(Matter.Voidglass), 0.1f);
        Assert.IsFalse(MatterShop.IsForSale(Matter.Neutronium));
    }

    [Test]
    public void TheShieldGeneratorIsAPartLikeAnyOther()
    {
        PartDef d = PartDef.Of(PartKind.ShieldGenerator);
        Assert.AreEqual(100f, d.PowerUse);
        Assert.AreEqual(150f, PartHeat.ShutdownC(PartKind.ShieldGenerator));
        Assert.Greater(ShieldRules.Range(2), ShieldRules.Range(1));
        StringAssert.Contains("25 m", PartFacts.Lines(PartKind.ShieldGenerator, 1));
        bool home = false;
        foreach (StockOffer o in TradeRules.Generate(0, "home")) home |= o.Kind == StockKind.Part && o.Part == PartKind.ShieldGenerator;
        Assert.IsTrue(home, "sold at home, where the flares are");
        int stocking = 0;
        for (long id = 1; id <= 400; id++)
            if (TradeRules.Generate(id, "s" + id).Exists(o => o.Kind == StockKind.Part && o.Part == PartKind.ShieldGenerator)) stocking++;
        Assert.That(stocking / 400.0, Is.InRange(0.42, 0.58));
    }

    [Test]
    public void AFissionGeneratorBurnsNeutroniumWhenTheUraniumIsGone()
    {
        var hold = new ShipStorage(1000f);
        Assert.AreEqual(Matter.Uranium, ReactorRules.FuelFrom(PartKind.FissionGenerator, hold, out float rich));
        hold.Deposit(Matter.Neutronium, 5f);
        Assert.AreEqual(Matter.Neutronium, ReactorRules.FuelFrom(PartKind.FissionGenerator, hold, out rich));
        Assert.AreEqual(10f, rich);
        hold.Deposit(Matter.Uranium, 1f);
        Assert.AreEqual(Matter.Uranium, ReactorRules.FuelFrom(PartKind.FissionGenerator, hold, out rich));
        Assert.AreEqual(1f, rich);
        Assert.AreEqual(Matter.Helium3, ReactorRules.FuelFrom(PartKind.FusionGenerator, hold, out _));
    }

    [Test]
    public void DebugSpeedAgesItFasterButTheCollapseTakesItsOwnTime()
    {
        var clock = new SunClock();
        for (int i = 0; i < 60; i++) clock.Advance(1.0, 1, 60.0);
        Assert.AreEqual(1, clock.Stage, "a stage a minute");
        clock.SkipTo(DyingSun.CollapseStage - 1);
        while (clock.Age < DyingSun.CollapseAge - FlareRules.WarningSeconds) clock.Advance(1.0, 1, 1000.0);
        double at = clock.Age;
        Assert.LessOrEqual(at, DyingSun.CollapseAge - FlareRules.WarningSeconds + 1.0);
        clock.Advance(1.0, 1, 1000.0);
        Assert.AreEqual(at + 1.0, clock.Age, 1e-6);
    }

    [Test]
    public void TheCouncilPaysMoreAsTheSunDies()
    {
        var p = new EngineProject();
        Assert.AreEqual(EngineRules.ContractRate, p.ContractRate, 1e-6f);
        p.SunStage = 3;
        Assert.AreEqual(EngineRules.ContractRate + 3 * EngineRules.ContractRatePerSunStage, p.ContractRate, 1e-6f);
        p.SunStage = 99;
        Assert.Less(p.ContractRate, Economy.StationBuyRate, "stations always pay more");
    }
}
