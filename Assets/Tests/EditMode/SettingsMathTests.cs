using System.Collections.Generic;
using NUnit.Framework;

public class SettingsMathTests
{
    [Test]
    public void SnapKeepsSliderValuesOnTheirStepsAndInsideTheRange()
    {
        Assert.AreEqual(0.85f, SettingsMath.Snap(0.8512f, 0.5f, 2f, 0.05f), 1e-5f);
        Assert.AreEqual(0.5f, SettingsMath.Snap(0.1f, 0.5f, 2f, 0.05f));
        Assert.AreEqual(1f, SettingsMath.Snap(1.7f, 0.5f, 1f, 0.05f)); // a web build stops at 100 %
        Assert.AreEqual(0.3f, SettingsMath.Snap(0.30000001f, 0.25f, 3f, 0.05f), 1e-6f);
        Assert.AreEqual(1.234f, SettingsMath.Snap(1.234f, 0f, 2f, 0f), 1e-6f); // no step: only clamps
    }

    [Test]
    public void RenderScaleStopsAtFullSizeOnTheWebOnly()
    {
        Assert.AreEqual(1f, SettingsMath.RenderScaleMax(true));
        Assert.AreEqual(2f, SettingsMath.RenderScaleMax(false));
    }

    [Test]
    public void PercentReadsFractionsAndWholeNumbers()
    {
        Assert.AreEqual("85%", SettingsMath.Percent(0.85f));
        Assert.AreEqual("100%", SettingsMath.Percent(100f, true));
    }

    [Test]
    public void ActionNamesReadAsWords()
    {
        Assert.AreEqual("Build mode", SettingsMath.Humanise("BuildMode"));
        Assert.AreEqual("Tool 1", SettingsMath.Humanise("Tool1"));
        Assert.AreEqual("Flight assist", SettingsMath.Humanise("FlightAssist"));
        Assert.AreEqual("Hyperdrive", SettingsMath.Humanise("Hyperdrive"));
        Assert.AreEqual("", SettingsMath.Humanise(null));
    }

    [Test]
    public void CompositePartsGetOwnLabels()
    {
        Assert.AreEqual("Move forward", SettingsMath.PartLabel("Move", "up"));
        Assert.AreEqual("Turn right", SettingsMath.PartLabel("Turn", "right"));
        Assert.AreEqual("Roll +", SettingsMath.PartLabel("Roll", "positive"));
        Assert.AreEqual("Reel -", SettingsMath.PartLabel("Reel", "negative"));
    }

    [Test]
    public void SameKeyFindsTheOtherRowsOnThatKey()
    {
        var paths = new List<string> { "<Keyboard>/x", "<Keyboard>/z", "<Keyboard>/X", "", "<Keyboard>/anyKey", "<Keyboard>/anyKey" };
        CollectionAssert.AreEqual(new[] { 2 }, SettingsMath.SameKey(paths, 0));
        CollectionAssert.AreEqual(new[] { 0 }, SettingsMath.SameKey(paths, 2));
        Assert.IsEmpty(SettingsMath.SameKey(paths, 1));
        Assert.IsEmpty(SettingsMath.SameKey(paths, 3)); // empty is nobody's
        Assert.IsEmpty(SettingsMath.SameKey(paths, 4)); // a spare composite part matches any key and is nobody's
        Assert.IsEmpty(SettingsMath.SameKey(paths, 99));
    }
}
