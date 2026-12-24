using System;
using NUnit.Framework;

public class TractorTests
{
    const float Dt = 0.02f;

    [Test]
    public void AHeavyBodyAnswersSlowlyButAlwaysAnswers()
    {
        float force = TractorRules.Force(1f);
        Assert.AreEqual(TractorRules.MaxAcceleration, TractorRules.Acceleration(force, 10f), "a pebble isn't fired off");
        Assert.AreEqual(2f, TractorRules.Acceleration(force, 10000f), 1e-4f);
        Assert.Greater(TractorRules.Acceleration(force, 1e9f), 0f, "no hard limit");
        Assert.AreEqual(0f, TractorRules.Acceleration(force, 0f));
        Assert.Greater(TractorRules.Range(3), TractorRules.Range(1));
    }

    [TestCase(100f)] [TestCase(10000f)] [TestCase(1000000f)]
    public void ATargetGoesToItsPlaceAndStaysThere(float mass)
    {
        float most = TractorRules.Acceleration(TractorRules.Force(1f), mass);
        Vec3 at = new Vec3(30f, -12f, 5f), v = new Vec3(0f, 1f, 0f);
        float furthest = 0f;
        for (int i = 0; i < 20000; i++)
        {
            v += TractorRules.Toward(-at, v, most, TractorRules.MaxSpeed, Dt) * Dt;
            at += v * Dt;
            furthest = Math.Max(furthest, at.Magnitude);
        }
        Assert.Less(at.Magnitude, 0.05f);
        Assert.Less(v.Magnitude, 0.01f);
        Assert.Less(furthest, 80f);
    }

    [Test]
    public void LettingGoOfAKeyLeavesItWhereItCanStopWithoutComingBack()
    {
        float most = 0.2f;
        Vec3 v = new Vec3(4f, 0f, 0f), at = Vec3.Zero, goal = TractorRules.StopOffset(v, most);
        float furthest = 0f;
        for (int i = 0; i < 10000; i++)
        {
            v += TractorRules.Toward(goal - at, v, most, TractorRules.MaxSpeed, Dt) * Dt;
            at += v * Dt;
            furthest = Math.Max(furthest, at.X);
        }
        Assert.AreEqual(goal.X, at.X, 0.1f);
        Assert.Less(furthest, goal.X + 0.5f, "no swinging past and back");
        Assert.AreEqual(Vec3.Zero, TractorRules.StopOffset(Vec3.Zero, most));
    }

    [Test]
    public void TheReadoutShowsEvenTheSlightestMovement()
    {
        Assert.AreEqual("12 m/s", TractorRules.SpeedText(12.3f));
        Assert.AreEqual("1.4 m/s", TractorRules.SpeedText(1.4f));
        Assert.AreEqual("42 cm/s", TractorRules.SpeedText(0.42f));
        Assert.AreEqual("4.2 cm/s", TractorRules.SpeedText(0.042f));
        Assert.AreEqual("3.1 mm/s", TractorRules.SpeedText(0.0031f));
        Assert.AreEqual("0.02 mm/s", TractorRules.SpeedText(0.00002f));
        Assert.AreEqual("not moving", TractorRules.SpeedText(0f));
        Assert.AreEqual("not moving", TractorRules.SpeedText(float.NaN));
        Assert.AreEqual("+2.0 m/s each second", TractorRules.GainText(2f));
        Assert.AreEqual("holding", TractorRules.GainText(0f));
    }

    [Test]
    public void TapsAndHoldsAreToldApart()
    {
        var key = new TapHold();
        Assert.AreEqual(BeamPress.None, key.Step(true, Dt));
        Assert.AreEqual(BeamPress.Tap, key.Step(false, Dt));
        Assert.AreEqual(BeamPress.None, key.Step(false, Dt));
        int holds = 0;
        for (int i = 0; i < 60; i++) if (key.Step(true, Dt) == BeamPress.Hold) holds++;
        Assert.AreEqual(1, holds);
        Assert.AreEqual(BeamPress.None, key.Step(false, Dt), "a hold is no tap when it ends");
        key.Step(true, Dt);
        key.Spend();
        for (int i = 0; i < 60; i++) Assert.AreEqual(BeamPress.None, key.Step(true, Dt), "the press that gripped does nothing else");
        Assert.AreEqual(BeamPress.None, key.Step(false, Dt));
        key.Step(true, Dt);
        Assert.AreEqual(BeamPress.Tap, key.Step(false, Dt));
    }

    [Test]
    public void OnlyTwoQuickPressesAreADoubleTap()
    {
        var key = new DoublePress();
        Assert.IsFalse(key.Step(true, Dt));
        key.Step(false, Dt);
        Assert.IsTrue(key.Step(true, Dt));
        key.Step(false, Dt);
        Assert.IsFalse(key.Step(true, Dt), "a third press starts over");
        key.Step(false, Dt);
        for (int i = 0; i < 40; i++) key.Step(false, Dt);
        Assert.IsFalse(key.Step(true, Dt), "too slow");
        for (int i = 0; i < 100; i++) Assert.IsFalse(key.Step(true, Dt), "held down");
    }

    // ------------------------------------------------------------------ feeding

    [Test]
    public void FeedingClosesFastThenCreepsThenHoldsAndBacksOff()
    {
        Assert.Greater(TractorRules.FeedRate(40f, 40f, 1, 2f, false), 2f);
        Assert.AreEqual(TractorRules.FeedSpeed(1), TractorRules.FeedRate(2f, 2f, 1, 2f, false), 1e-5f);
        Assert.AreEqual(TractorRules.FeedSpeed(1), TractorRules.FeedRate(10f, 0f, 1, 2f, false), 1e-5f, "a hollow in front: the high spots still pass first");
        Assert.AreEqual(0f, TractorRules.FeedRate(0.6f, 0f, 1, 2f, false));
        Assert.Less(TractorRules.FeedRate(0.1f, 0f, 1, 2f, false), 0f);
        Assert.Less(TractorRules.FeedRate(5f, 5f, 1, 2f, true), 0f, "touching the ship");
    }

    [Test]
    public void ATurningFedRockStillCountsAsHeldStill()
    {
        for (int tier = 1; tier <= 10; tier++)
            for (float r = 0.5f; r < 300f; r *= 1.5f)
            {
                float surface = TractorRules.LatheSpin(r) * r, tilt = surface * TractorRules.LatheTilt(r, 5f * tier), feed = TractorRules.FeedSpeed(tier);
                float speed = (float)Math.Sqrt(surface * surface + tilt * tilt + feed * feed);
                Assert.AreEqual(GrindState.Held, GrinderRules.StateOf(true, speed), "tier " + tier + ", radius " + r + ": " + speed);
            }
    }

    [Test]
    public void TheWayToTheMouthGoesRoundTheShip()
    {
        Vec3 at = new Vec3(0f, 0f, -1f), mouth = new Vec3(0f, 0f, 1f);
        int steps = 0;
        while ((at - mouth).Magnitude > 1e-3f && steps++ < 50)
        {
            Vec3 next = TractorRules.Detour(at, mouth, 0.3f);
            Assert.AreEqual(1f, next.Magnitude, 1e-3f, "along the arc, never through the middle");
            at = next;
        }
        Assert.Less(steps, 15);
    }

    [TestCase(1f)] [TestCase(2f)] [TestCase(4f)]
    public void TheLatheBringsEveryPartOfTheRockPastTheGrinder(float radiusInWidths)
    {
        const int n = 600;
        var points = new Vec3[n];
        var seen = new bool[n];
        for (int i = 0; i < n; i++)
        {
            double y = 1.0 - 2.0 * (i + 0.5) / n, a = Math.PI * (1.0 + Math.Sqrt(5.0)) * i, r = Math.Sqrt(1.0 - y * y);
            points[i] = new Vec3((float)(r * Math.Cos(a)), (float)y, (float)(r * Math.Sin(a)));
        }
        var up = new Vec3(0f, 1f, 0f);
        var axis = new Vec3(1f, 0f, 0f); // fixed in the rock, starting across the mouth
        float share = TractorRules.LatheTilt(radiusInWidths, 1f), cap = (float)Math.Cos(0.5 / radiusInWidths);
        const float step = 0.05f;
        int laps = (int)Math.Ceiling(Math.PI / (share * 2.0 * Math.PI)) + 1;
        for (int k = 0; k < laps * 2.0 * Math.PI / step; k++)
        {
            Vec3 flat = (axis - up * axis.Dot(up)).Normalized;
            Vec3 w = up + flat * share;
            float size = w.Magnitude;
            Vec3 u = w * (1f / size);
            for (int i = 0; i < n; i++) points[i] = Turn(points[i], u, size * step);
            axis = Turn(axis, u, size * step);
            for (int i = 0; i < n; i++) if (points[i].Z > cap) seen[i] = true;
        }
        int reached = 0;
        foreach (bool s in seen) if (s) reached++;
        Assert.Greater(reached / (float)n, 0.98f, "in " + laps + " laps");
    }

    static Vec3 Turn(Vec3 v, Vec3 axis, float angle)
    {
        float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
        return v * c + axis.Cross(v) * s + axis * (axis.Dot(v) * (1f - c));
    }

    // ------------------------------------------------------------------ the part

    [Test]
    public void TheTractorBeamIsANewPartOfItsOwn()
    {
        const PartKind kind = PartKind.TractorProjector;
        Assert.AreEqual((int)PartKind.FissionConverter + 1, (int)kind, "appended: saves store kinds by number");
        PartDef d = PartDef.Of(kind);
        Assert.AreEqual(kind, d.Kind);
        Assert.AreEqual("Tractor beam", d.Name);
        Assert.AreEqual(new Int3(1, 1, 1), d.Size);
        Assert.AreEqual(100f, d.PowerUse);
        Assert.IsTrue(d.Unique);
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(kind));
        Assert.Greater(PartHeat.WorkKW(kind), 0f);
        Assert.AreEqual("Mining", PalettePages.Get(PalettePages.PageOf(kind)).Name);
        Assert.IsTrue(PartRecipes.CanMake(kind));
        Assert.Greater(PartRecipes.Needs(new PartType(kind, 1), Matter.Moovium), 0f);
        Assert.Greater(PartShop.BuyPrice(kind, 1), PartShop.BuyPrice(PartKind.TowingTether, 1), "the tether stays the cheap one");
        StringAssert.Contains("on the target only", PartFacts.Lines(kind, 1));
    }

    [Test]
    public void AboutOneTradeStationInFourSellsItAfterEveryOlderLine()
    {
        int stocking = 0;
        for (long id = 1; id <= 400; id++)
        {
            bool has = false;
            foreach (StockOffer o in TradeRules.Generate(id, "s" + id))
            {
                bool beam = o.Kind == StockKind.Part && o.Part == PartKind.TractorProjector;
                if (TradeRules.IsSunLine(o)) continue; // added after it
                if (beam) has = true; else Assert.IsFalse(has, "an older line after the beam's");
            }
            if (has) stocking++;
        }
        Assert.That(stocking / 400.0, Is.InRange(0.18, 0.32));
    }

    [Test]
    public void TheLatheSwitchIsSavedWithThePart()
    {
        var states = new PartStates();
        var key = new PartKey(new Int3(1, 2, 3), PartKind.TractorProjector);
        Assert.IsFalse(states.Get(key).Lathe);
        states.Get(key).Lathe = true;
        var back = new PartStates();
        back.FromData(states.ToData());
        Assert.IsTrue(back.Get(key).Lathe);
    }
}
