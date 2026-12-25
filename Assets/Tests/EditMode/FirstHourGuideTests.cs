using System.Collections.Generic;
using NUnit.Framework;

/// <summary>What the First Hour says, marks and lights up as things stand (FirstHourGuide).</summary>
public class FirstHourGuideTests
{
    static Goal Of(FirstHourGoal kind, StartKind start = StartKind.Standard)
    {
        foreach (Goal g in FirstHourPlan.For(start)) if (g.Kind == kind) return g;
        Assert.Fail("no " + kind);
        return null;
    }

    static GuideState Standard() => new GuideState { GrinderId = 2, ClampId = 3 };

    [Test] public void EveryGoalOfEveryStartHasAHintWithKnownKeys()
    {
        var actions = new HashSet<string> { "Clamp", "Fleet", "Hold", "Arrange", "BuildMode", "Map", "Interact", "Fire", "Move", "Vertical", "Roll", "LookAround", "LookHold" };
        foreach (StartKind start in new[] { StartKind.Standard, StartKind.Nothing, StartKind.Fleet })
            foreach (Goal g in FirstHourPlan.For(start))
                foreach (GuideState s in new[] { default, Standard(), new GuideState { OpsTab = "Make", Want = PartKind.Electrolysis, PartHeld = true, Order = Matter.Steel }, new GuideState { Want = PartKind.Electrolysis, PartOrdered = true, PartStuck = true, MapOpen = true, HasIce = true }, new GuideState { GrinderId = 2, FlyingClamp = true, FlyingGrinder = true, Building = true, AtTradeStation = true, Want = PartKind.Drill, Order = Matter.Glass, RoomNeeded = 3.2f } })
                {
                    GuideStep step = FirstHourGuide.For(g, s);
                    Assert.IsNotEmpty(step.Hint, g.Title);
                    Assert.IsNotNull(step.Glow, g.Title);
                    int at = 0;
                    while ((at = step.Hint.IndexOf('{', at)) >= 0)
                    {
                        int end = step.Hint.IndexOf('}', at);
                        Assert.IsTrue(actions.Contains(step.Hint.Substring(at + 1, end - at - 1).Split(':', '|')[0]), step.Hint);
                        at = end;
                    }
                }
    }

    [Test] public void UndockingPointsAtTheArmAndItsButtonOnly()
    {
        var s = Standard();
        s.ArmKeyA = FirstHourGuide.UndockKey(3, 9);
        s.ArmKeyB = FirstHourGuide.UndockKey(2, 14);
        GuideStep step = FirstHourGuide.For(Of(FirstHourGoal.Undock), s);
        Assert.AreEqual(GuideMark.ClampArm, step.Mark);
        CollectionAssert.AreEqual(new[] { "panel:undock:3:9", "panel:undock:2:14" }, step.Glow); // never the Tug's link
    }

    [Test] public void ThePlayerIsSentToTheRightShipFirst()
    {
        GuideStep tow = FirstHourGuide.For(Of(FirstHourGoal.Tow), Standard());
        Assert.AreEqual(GuideMark.ClampShip, tow.Mark);
        StringAssert.Contains("Clamp 1", tow.Hint);
        CollectionAssert.Contains(tow.Glow, FirstHourGuide.PilotKey(3));
        var s = Standard(); s.FlyingClamp = true;
        Assert.AreEqual(GuideMark.Rock, FirstHourGuide.For(Of(FirstHourGoal.Tow), s).Mark);

        GuideStep sell = FirstHourGuide.For(Of(FirstHourGoal.Sell), s);
        StringAssert.Contains("Grinder 1", sell.Hint);
        CollectionAssert.Contains(sell.Glow, FirstHourGuide.PilotKey(2));
        s = Standard(); s.FlyingGrinder = true;
        CollectionAssert.AreEqual(new[] { FirstHourGuide.HoldSendKey, FirstHourGuide.HoldSquaresKey, FirstHourGuide.HoldTabKey }, FirstHourGuide.For(Of(FirstHourGoal.Sell), s).Glow);
        Assert.AreEqual(GuideMark.TradeStation, FirstHourGuide.For(Of(FirstHourGoal.Sell, StartKind.Nothing), default).Mark);
    }

    [Test] public void TheGrindersMarkerBlinksWhileARockIsBroughtToIt()
    {
        var s = Standard(); s.HoldingRock = true;
        GuideStep bring = FirstHourGuide.For(Of(FirstHourGoal.ClampAtGrinder), s);
        Assert.IsTrue(bring.BlinkGrinder);
        Assert.AreEqual(GuideMark.None, bring.Mark);
        Assert.AreEqual(GuideMark.Rock, FirstHourGuide.For(Of(FirstHourGoal.ClampAtGrinder), Standard()).Mark, "it got away");
        GuideStep feed = FirstHourGuide.For(Of(FirstHourGoal.Grind), s);
        Assert.AreEqual(GuideMark.GrinderMouth, feed.Mark);
        StringAssert.DoesNotContain("dock", feed.Hint.ToLowerInvariant());
    }

    [Test] public void AFullGrinderIsSaidAndSentToTheHold()
    {
        foreach (Goal g in FirstHourPlan.For(StartKind.Standard))
        {
            if (g.Kind != FirstHourGoal.Grind) continue;
            var s = Standard(); s.GrinderFull = true;
            GuideStep away = FirstHourGuide.For(g, s);
            StringAssert.Contains("is full", away.Hint);
            CollectionAssert.Contains(away.Glow, FirstHourGuide.PilotKey(2)); // its ore is sold from its own hold
            Assert.IsTrue(away.BlinkGrinder);
            s.FlyingGrinder = true;
            GuideStep there = FirstHourGuide.For(g, s);
            StringAssert.Contains("{Hold}", there.Hint);
            CollectionAssert.Contains(there.Glow, FirstHourGuide.HoldTabKey);
            s.GrinderFull = false;
            Assert.AreEqual(g.Hint, FirstHourGuide.For(g, s).Hint);
        }
        Assert.IsTrue(FetchRules.HoldFull(false, 0.5f, 1000f));
        Assert.IsTrue(FetchRules.HoldFull(true, 10f, 1000f), "a little room is not enough to go on");
        Assert.IsFalse(FetchRules.HoldFull(false, 10f, 1000f));
        Assert.IsFalse(FetchRules.HoldFull(true, 40f, 1000f));
    }

    [Test] public void TheControlsChecklistMarksWhatWasUsed()
    {
        string none = FirstHourGuide.ControlsHint(FlightControl.None), some = FirstHourGuide.ControlsHint(FlightControl.Forward | FlightControl.Steer);
        StringAssert.DoesNotContain("done", none);
        StringAssert.Contains("{Move:up|done}", some);
        StringAssert.Contains("{LookHold|done}", some);
        StringAssert.Contains("{Move:down}", some);
        Assert.AreEqual(10, FirstHourGuide.ControlsHint(FlightControl.All).Split(new[] { "|done}" }, System.StringSplitOptions.None).Length - 1);
    }

    [Test] public void BuyingPlacingAndOrderingFollowTheNextPart()
    {
        var s = Standard(); s.Want = PartKind.Fabricator;
        Assert.AreEqual(GuideMark.TradeStation, FirstHourGuide.For(Of(FirstHourGoal.BuyMachines), s).Mark);
        s.AtTradeStation = true;
        GuideStep buy = FirstHourGuide.For(Of(FirstHourGoal.BuyMachines), s);
        Assert.AreEqual(FirstHourGuide.PartBuyKey(PartKind.Fabricator), buy.Glow[0]);
        StringAssert.Contains("Fabricator", buy.Hint);

        s.Building = true;
        Assert.AreEqual(FirstHourGuide.BuildTileKey(PartKind.Fabricator), FirstHourGuide.For(Of(FirstHourGoal.BuildMachines), s).Glow[0]);
        s.WantInHand = true;
        Assert.IsEmpty(FirstHourGuide.For(Of(FirstHourGoal.BuildMachines), s).Glow);
        s.Want = PartKind.SensorArray;
        StringAssert.Contains("top", FirstHourGuide.For(Of(FirstHourGoal.BuildGift), s).Hint);
        s.Want = PartKind.Drill;
        StringAssert.Contains("front", FirstHourGuide.For(Of(FirstHourGoal.BuildGift), s).Hint);
        Assert.AreEqual(FirstHourGuide.PartOrderKey(PartKind.Drill), FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Glow[0]);
        s.RoomNeeded = 12.3f;
        StringAssert.Contains("13 Mass", FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Hint);
    }

    [Test] public void TheSurveyCampAsksForBothOrdersThenTheSite()
    {
        var s = Standard(); s.Order = Matter.Steel;
        GuideStep steel = FirstHourGuide.For(Of(FirstHourGoal.SurveyCamp), s);
        StringAssert.Contains("order 300", steel.Hint);
        s.Order = Matter.Glass;
        StringAssert.Contains("order 100", FirstHourGuide.For(Of(FirstHourGoal.SurveyCamp), s).Hint);
        s.Order = null;
        Assert.AreEqual(GuideMark.EngineSite, FirstHourGuide.For(Of(FirstHourGoal.SurveyCamp), s).Mark);
    }

    [Test] public void TheHomeStationAlwaysSellsTheThreeMachines()
    {
        foreach (PartKind k in CouncilGift.Machines)
        {
            bool sold = false;
            foreach (StockOffer o in TradeRules.Generate(0, "home")) if (o.Kind == StockKind.Part && o.Part == k && o.Tier == 1 && o.Lock < 0) sold = true;
            Assert.IsTrue(sold, k.ToString());
        }
    }

    [Test] public void AMenusTabIsNamedInFullAndTheWayToItSaid()
    {
        var s = Standard(); s.Want = PartKind.Drill;
        StringAssert.Contains("{Arrange}", FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Hint);
        StringAssert.Contains("switch to its 'Parts' tab", FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Hint);
        s.OpsTab = "Make";
        StringAssert.Contains("Switch to the 'Parts' tab at the top of the Operations menu", FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Hint);
        s.OpsTab = "Parts";
        StringAssert.StartsWith("Pick the", FirstHourGuide.For(Of(FirstHourGoal.MakePart), s).Hint);
        foreach (StartKind start in new[] { StartKind.Standard, StartKind.Nothing })
            foreach (Goal g in FirstHourPlan.For(start))
                foreach (string tab in new[] { "Make", "Parts", "Scan" }) StringAssert.DoesNotContain(" " + tab + " tab", g.Hint);
    }

    [Test] public void TheElectrolysisIsOrderedOrBoughtThenPlaced()
    {
        Goal g = Of(FirstHourGoal.BuildElectrolysis);
        var s = Standard(); s.Want = PartKind.Electrolysis;
        Assert.AreEqual(FirstHourGuide.PartOrderKey(PartKind.Electrolysis), FirstHourGuide.For(g, s).Glow[0]);
        s.PartOrdered = true;
        Assert.AreEqual(GuideMark.None, FirstHourGuide.For(g, s).Mark);
        s.PartStuck = true;
        Assert.AreEqual(GuideMark.TradeStation, FirstHourGuide.For(g, s).Mark, "no Titanium: buy it");
        s.AtTradeStation = true;
        Assert.AreEqual(FirstHourGuide.PartBuyKey(PartKind.Electrolysis), FirstHourGuide.For(g, s).Glow[0]);
        s.PartHeld = true;
        StringAssert.Contains("{BuildMode}", FirstHourGuide.For(g, s).Hint);
        s.Building = true;
        Assert.AreEqual(FirstHourGuide.BuildTileKey(PartKind.Electrolysis), FirstHourGuide.For(g, s).Glow[0]);
        s.Want = null;
        StringAssert.Contains("finishing", FirstHourGuide.For(g, s).Hint);
    }

    [Test] public void WhatToScanForFollowsTheGoal()
    {
        Assert.AreEqual(Matter.Silicon, FirstHourGuide.ScanFor(FirstHourGoal.ScanSilicon));
        Assert.AreEqual(Matter.WaterIce, FirstHourGuide.ScanFor(FirstHourGoal.GetOxygen));
        Assert.IsNull(FirstHourGuide.ScanFor(FirstHourGoal.VisitHome));
        Assert.IsTrue(ScanRules.Scannable(Matter.Silicon) && ScanRules.Scannable(Matter.WaterIce));
        Assert.AreEqual(FirstHourGuide.ScanKey, FirstHourGuide.For(Of(FirstHourGoal.ScanSilicon), Standard()).Glow[0]);
        var s = Standard(); s.Scanning = true;
        Assert.IsEmpty(FirstHourGuide.For(Of(FirstHourGoal.ScanSilicon), s).Glow);
    }

    [Test] public void TheOpenMapPointsAtAlign()
    {
        var s = Standard(); s.MapOpen = true;
        GuideStep step = FirstHourGuide.For(Of(FirstHourGoal.VisitHome), s);
        CollectionAssert.AreEqual(new[] { FirstHourGuide.MapAlignKey }, step.Glow);
        StringAssert.Contains("Align", step.Hint);
    }

    [Test] public void OreIsSoldFromAnyShipThatSharesTheGrindersHold()
    {
        var s = Standard(); s.SharesGrinder = true;
        CollectionAssert.Contains(FirstHourGuide.For(Of(FirstHourGoal.Sell), s).Glow, FirstHourGuide.HoldTabKey);
    }

    [Test] public void LowPowerWarnsOnceOnTheWayDown()
    {
        Assert.AreEqual(0, HudStripRules.PowerWarningAfter(0, 50f, 0.2f), "charging up again");
        Assert.AreEqual(0, HudStripRules.PowerWarningAfter(0, -50f, 0.5f));
        Assert.AreEqual(1, HudStripRules.PowerWarningAfter(0, -50f, 0.24f));
        Assert.AreEqual(1, HudStripRules.PowerWarningAfter(1, 50f, 0.26f), "it wavers: no second warning");
        Assert.AreEqual(2, HudStripRules.PowerWarningAfter(1, -50f, 0.02f));
        Assert.AreEqual(2, HudStripRules.PowerWarningAfter(2, 50f, 0.1f));
        Assert.AreEqual(0, HudStripRules.PowerWarningAfter(2, 50f, 0.31f));
    }
}
