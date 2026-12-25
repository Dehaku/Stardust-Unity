using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Which way a ship turns to gain the most from the star, and when it stops waiting for charge that isn't coming.</summary>
public class SolarFacingTests
{
    static readonly Vec3 Up = new Vec3(0f, 1f, 0f), Right = new Vec3(1f, 0f, 0f), Forward = new Vec3(0f, 0f, 1f);

    static List<SolarFacing.Panel> Panels(params SolarFacing.Panel[] panels) => new List<SolarFacing.Panel>(panels);
    static SolarFacing.Panel P(Vec3 normal, float output, bool twoSided = false) => new SolarFacing.Panel(normal, output, twoSided);

    static void Same(Vec3 wanted, Vec3 got, string why = null) => Assert.Less((wanted.Normalized - got).Magnitude, 0.01f, $"{why} wanted {wanted.X} {wanted.Y} {wanted.Z}, got {got.X} {got.Y} {got.Z}");

    [Test]
    public void OnePanelFacesTheStar()
    {
        Vec3 d = SolarFacing.Best(Panels(P(Up, 150f)), Forward, out float kW);
        Same(Up, d);
        Assert.AreEqual(150f, kW, 0.1f);
    }

    [Test]
    public void OfOppositePanelsTheNearerOrTheBiggerFacesTheStar()
    {
        List<SolarFacing.Panel> same = Panels(P(Up, 100f), P(-Up, 100f));
        Same(-Up, SolarFacing.Best(same, new Vec3(0.3f, -1f, 0f), out float kW), "the smaller turn");
        Same(Up, SolarFacing.Best(same, new Vec3(0.3f, 1f, 0f), out _), "the smaller turn");
        Assert.AreEqual(100f, kW, 0.1f, "never both");
        Same(Up, SolarFacing.Best(Panels(P(Up, 100f), P(-Up, 50f)), -Up, out _), "the bigger one is worth the turn");
        Same(-Up, SolarFacing.Best(Panels(P(Up, 100f, twoSided: true)), -Up, out _), "a two-sided panel is as good either way");
    }

    [Test]
    public void PanelsOnDifferentSidesShareTheStarByTheirOutput()
    {
        Vec3 d = SolarFacing.Best(Panels(P(Up, 100f), P(Right, 100f)), Forward, out float kW);
        Same(new Vec3(1f, 1f, 0f), d);
        Assert.AreEqual(141.4f, kW, 0.1f);
        Same(new Vec3(1f, 3f, 0f), SolarFacing.Best(Panels(P(Up, 300f), P(Right, 100f)), Forward, out _));
        SolarFacing.Best(Panels(P(Up, 100f), P(Right, 100f), P(Forward, 100f), P(-Up, 40f)), Forward, out float three);
        Assert.AreEqual(173.2f, three, 0.2f, "the odd one out is left in the dark");
    }

    [Test]
    public void NoOtherDirectionBeatsTheBestOne()
    {
        var random = new Random(7);
        Vec3 Any() => new Vec3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f).Normalized;
        for (int ship = 0; ship < 40; ship++)
        {
            var panels = new List<SolarFacing.Panel>();
            for (int i = 0; i <= ship % 7; i++) panels.Add(P(Any(), 50f + 300f * (float)random.NextDouble(), random.Next(3) == 0));
            SolarFacing.Best(panels, Any(), out float best);
            for (int t = 0; t < 400; t++) Assert.LessOrEqual(SolarFacing.Output(panels, Any()) * SolarFacing.AsGood, best * 1.0001f);
        }
    }

    [Test]
    public void NoPanelsGainNothing()
    {
        Assert.AreEqual(Vec3.Zero, SolarFacing.Best(Panels(), Up, out float kW));
        Assert.AreEqual(0f, kW);
        Assert.AreEqual(Vec3.Zero, SolarFacing.Best(Panels(P(Up, 0f)), Up, out kW));
        Assert.AreEqual(0f, kW);
    }

    [Test]
    public void TheTurnBringsThePanelToTheStarByTheSmallestWay()
    {
        var random = new Random(3);
        Vec3 Any() => new Vec3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f).Normalized;
        Quat4 present = Quat4.Identity;
        for (int i = 0; i < 50; i++)
        {
            Vec3 local = Any(), star = Any();
            float angle = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, SolarFacing.Rotate(present, local).Dot(star))));
            Quat4 next = SolarFacing.Turn(present, local, star);
            Same(star, SolarFacing.Rotate(next, local));
            float w = Math.Abs(next.X * present.X + next.Y * present.Y + next.Z * present.Z + next.W * present.W);
            Assert.AreEqual(angle, 2f * (float)Math.Acos(Math.Min(1f, w)), 0.01f, "it turns only as far as it must");
            present = next;
        }
    }

    [Test]
    public void ThePanelTurnsRoundFromTheVeryOtherSideAndStaysOnceItIsThere()
    {
        foreach (Vec3 axis in new[] { Up, Right, Forward })
            Same(-axis, SolarFacing.Rotate(SolarFacing.Turn(Quat4.Identity, axis, -axis), axis));
        Quat4 there = SolarFacing.Turn(Quat4.Identity, Up, Up);
        Assert.AreEqual(1f, Math.Abs(there.W), 1e-5f);
        Quat4 none = SolarFacing.Turn(Quat4.Identity, Vec3.Zero, Up);
        Assert.AreEqual(1f, none.W, 1e-5f, "no panels: it stays as it is");
    }

    [Test]
    public void TheGamesOwnShipsFindTheirBestFacingWithTheirOwnShadeCounted()
    {
        var checkedShips = 0;
        foreach (ShipDesign design in new[] { StarterFleet.ClampVessel(), StarterFleet.TugVessel(), StarterFleet.GrinderVessel(), StarterFleet.DrillVessel(), StarterFleet.PathfinderVessel() })
        {
            var panels = new List<ShipPart>();
            foreach (ShipPart p in design.Parts) if (p.Kind == PartKind.SolarGenerator) panels.Add(p);
            if (panels.Count == 0) continue;
            var ways = new List<SolarFacing.Way>();
            SolarFacing.Ways(design, panels, ways);
            Assert.IsNotEmpty(ways, $"ship {checkedShips}");
            float best = SolarFacing.Nearest(ways, Vec3.Zero).Output;
            // Nothing on the 26 grid directions makes more than what it chose, shade and all.
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            {
                if (x == 0 && y == 0 && z == 0) continue;
                float made = 0f;
                foreach (ShipPart p in panels) made += ShipExposure.SolarOutput(design, p, new Vec3(x, y, z).Normalized);
                Assert.LessOrEqual(made * SolarFacing.AsGood, best * 1.0001f, $"ship {checkedShips}");
            }
            checkedShips++;
        }
        Assert.Greater(checkedShips, 0);
    }

    // ------------------------------------------------------------------ is it getting anywhere

    [Test]
    public void AHopelessRechargeIsKnownAtOnce()
    {
        var watch = new RechargeWatch();
        Assert.AreEqual(SunCharge.NoPanels, watch.Step(0.02f, 0.3f, 0.9f, 20000f, false, 0f, 0f, false));
        Assert.AreEqual(SunCharge.Shadow, watch.Step(0.02f, 0.3f, 0.9f, 20000f, true, 0f, 1f, false));
        Assert.AreEqual(SunCharge.TooDim, watch.Step(0.02f, 0.3f, 0.9f, 20000f, true, 1f, 0f, false), "over three hours");
        Assert.AreEqual(SunCharge.Gaining, watch.Step(0.02f, 0.3f, 0.9f, 20000f, true, 150f, 0f, false));
        Assert.AreEqual(SunCharge.Gaining, watch.Step(0.02f, 0.95f, 0.9f, 20000f, true, 0f, 1f, false), "nothing more is needed");
    }

    [Test]
    public void AChargeThatDoesNotRiseIsNoticedAndOneThatDoesIsNot()
    {
        SunCharge Run(RechargeWatch w, float seconds, float from, float perSecond, bool inPlace)
        {
            SunCharge c = SunCharge.Gaining;
            for (float t = 0f; t < seconds; t += 0.1f) c = w.Step(0.1f, from + perSecond * t, 0.9f, 20000f, true, 150f, 0f, inPlace);
            return c;
        }
        Assert.AreEqual(SunCharge.Gaining, Run(new RechargeWatch(), 200f, 0.3f, 0.002f, true));
        Assert.AreEqual(SunCharge.NotGaining, Run(new RechargeWatch(), 70f, 0.3f, 0f, true));
        Assert.AreEqual(SunCharge.Gaining, Run(new RechargeWatch(), 100f, 0.3f, 0f, false), "still on its way");
        Assert.AreEqual(SunCharge.NotGaining, Run(new RechargeWatch(), 200f, 0.3f, 0f, false), "but not for ever");
        var again = new RechargeWatch();
        Run(again, 70f, 0.3f, 0f, true);
        Assert.AreEqual(SunCharge.Gaining, Run(again, 130f, 0.3f, 0.002f, true), "the light came back");
    }
}
