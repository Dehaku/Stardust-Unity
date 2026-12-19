using NUnit.Framework;

public class HudStripRulesTests
{
    [Test] public void HeatLevelsStepUp()
    {
        Assert.AreEqual(StripLevel.Ok, HudStripRules.HeatLevel(0.3f));
        Assert.AreEqual(StripLevel.Warn, HudStripRules.HeatLevel(0.6f));
        Assert.AreEqual(StripLevel.Bad, HudStripRules.HeatLevel(0.9f));
    }

    [Test] public void PowerIsFineWhenMakingMoreThanUsing()
    {
        Assert.AreEqual(StripLevel.Ok, HudStripRules.PowerLevel(3f, 0.8f));
        Assert.AreEqual(StripLevel.Ok, HudStripRules.PowerLevel(-0.2f, 0.8f)); // rounding noise
    }

    [Test] public void PowerWarnsWhenDrainingAndAlarmsWhenLow()
    {
        Assert.AreEqual(StripLevel.Warn, HudStripRules.PowerLevel(-3f, 0.8f));
        Assert.AreEqual(StripLevel.Bad, HudStripRules.PowerLevel(-3f, 0.2f));
        Assert.AreEqual(StripLevel.Bad, HudStripRules.PowerLevel(5f, 0.05f));
    }

    [Test] public void TrackerShowsFiveAndCountsTheRest()
    {
        Assert.AreEqual(3, HudStripRules.TrackerShown(3));
        Assert.AreEqual(0, HudStripRules.TrackerMore(3));
        Assert.AreEqual(5, HudStripRules.TrackerShown(8));
        Assert.AreEqual(3, HudStripRules.TrackerMore(8));
        Assert.AreEqual(0, HudStripRules.TrackerMore(5));
    }

    [Test] public void DistancesReadInMetresThenKilometres()
    {
        Assert.AreEqual("371 m", HudStripRules.Distance(371.2));
        Assert.AreEqual("1.2 km", HudStripRules.Distance(1234.0));
    }

    [Test] public void HoldWidthsAreFractionsOfCapacityAndNeverOverfill()
    {
        var into = new float[3];
        HudStripRules.HoldWidths(new[] { 50f, 25f, 0f }, 3, 100f, into);
        Assert.AreEqual(0.5f, into[0], 1e-5f);
        Assert.AreEqual(0.25f, into[1], 1e-5f);
        Assert.AreEqual(0f, into[2], 1e-5f);
        HudStripRules.HoldWidths(new[] { 90f, 90f, 10f }, 3, 100f, into);
        Assert.LessOrEqual(into[0] + into[1] + into[2], 1.0001f);
        HudStripRules.HoldWidths(new[] { 5f }, 1, 0f, into);
        Assert.AreEqual(0f, into[0]);
    }

    [Test] public void BatterySegmentsFollowTheCountWithinLimits()
    {
        Assert.AreEqual(1, HudStripRules.BatterySegments(0));
        Assert.AreEqual(1, HudStripRules.BatterySegments(1));
        Assert.AreEqual(2, HudStripRules.BatterySegments(2));
        Assert.AreEqual(HudStripRules.MaxBatterySegments, HudStripRules.BatterySegments(40));
    }

    [Test] public void SegmentsFillInOrder()
    {
        Assert.AreEqual(1f, HudStripRules.SegmentFill(0.5f, 2, 0), 1e-5f);
        Assert.AreEqual(0f, HudStripRules.SegmentFill(0.5f, 2, 1), 1e-5f);
        Assert.AreEqual(0.5f, HudStripRules.SegmentFill(0.75f, 2, 1), 1e-5f);
        Assert.AreEqual(1f, HudStripRules.SegmentFill(2f, 3, 2), 1e-5f);
        Assert.AreEqual(0f, HudStripRules.SegmentFill(-1f, 3, 0), 1e-5f);
        Assert.AreEqual(0f, HudStripRules.SegmentFill(float.NaN, 3, 0));
    }
}
