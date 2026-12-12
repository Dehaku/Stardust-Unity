using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The HUD's harvest strip: what came in over the last three seconds, the biggest first, fading out after.</summary>
public class HarvestWindowTests
{
    [Test] public void AmountsAddUpPerMatterWithinTheWindow()
    {
        var w = new HarvestWindow();
        w.Add(0f, Matter.Regolith, 0.5f);
        w.Add(1f, Matter.Iron, 0.25f);
        w.Add(2f, Matter.Regolith, 0.5f);
        var totals = new Dictionary<Matter, float>();
        w.AddTotals(2.5f, totals);
        Assert.AreEqual(1f, totals[Matter.Regolith], 1e-6f);
        Assert.AreEqual(0.25f, totals[Matter.Iron], 1e-6f);
    }
    [Test] public void AnAmountDropsOutAfterThreeSeconds()
    {
        var w = new HarvestWindow();
        w.Add(0f, Matter.Regolith, 1f);
        w.Add(2f, Matter.Iron, 0.25f);
        var totals = new Dictionary<Matter, float>();
        w.AddTotals(3.5f, totals);
        Assert.IsFalse(totals.ContainsKey(Matter.Regolith), "3.5 s old");
        Assert.AreEqual(0.25f, totals[Matter.Iron], 1e-6f);
        Assert.AreEqual(1, w.Count);
    }
    [Test] public void NothingOrLessIsIgnored()
    {
        var w = new HarvestWindow();
        w.Add(0f, Matter.Iron, 0f);
        w.Add(0f, Matter.Iron, -1f);
        w.Add(0f, Matter.Iron, float.NaN);
        Assert.AreEqual(0, w.Count);
    }
    [Test] public void TheBiggestComesFirst()
    {
        var totals = new Dictionary<Matter, float> { { Matter.Iron, 0.25f }, { Matter.Regolith, 1f }, { Matter.Nickel, 0.05f } };
        var sorted = new List<KeyValuePair<Matter, float>>();
        HarvestWindow.Sorted(totals, sorted);
        CollectionAssert.AreEqual(new[] { Matter.Regolith, Matter.Iron, Matter.Nickel }, sorted.ConvertAll(p => p.Key));
    }
    [Test] public void TheStripStaysThreeSecondsAndFadesAtTheEnd()
    {
        Assert.AreEqual(1f, HarvestWindow.Visibility(10f, 10f));
        Assert.AreEqual(1f, HarvestWindow.Visibility(12.4f, 10f));
        Assert.AreEqual(0.5f, HarvestWindow.Visibility(12.75f, 10f), 1e-4f);
        Assert.AreEqual(0f, HarvestWindow.Visibility(13f, 10f));
        Assert.AreEqual(0f, HarvestWindow.Visibility(20f, 10f));
    }
}
