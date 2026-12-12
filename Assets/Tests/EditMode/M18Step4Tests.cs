using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Milestone 18 step 4: the part panels' engine-free rules (tap or hold, the refresh clock, where a panel stands, which panel Esc closes, read-out text).</summary>
public class M18Step4Tests
{
    // ------------------------------------------------------------------ tap or hold

    [Test]
    public void AQuickPressWithoutMovingIsATap()
    {
        var t = new TapDetector();
        t.Press(1.00f, 100f, 100f);
        t.Move(102f, 101f);
        Assert.IsTrue(t.Release(1.20f, 102f, 101f));
    }

    [Test]
    public void APressHeldLongerThanAQuarterSecondIsAHold()
    {
        var t = new TapDetector();
        t.Press(1.00f, 100f, 100f);
        Assert.IsFalse(t.Release(1.26f, 100f, 100f));
    }

    [Test]
    public void APressThatMovedFarIsAHoldEvenIfItCameBack()
    {
        var t = new TapDetector();
        t.Press(1.00f, 100f, 100f);
        t.Move(140f, 100f);
        t.Move(100f, 100f);
        Assert.IsFalse(t.Release(1.10f, 100f, 100f));
    }

    [Test]
    public void AReleaseWithNoPressAndACancelledPressAreNeverTaps()
    {
        var t = new TapDetector();
        Assert.IsFalse(t.Release(1f, 0f, 0f));
        t.Press(1f, 0f, 0f);
        t.Cancel();
        Assert.IsFalse(t.Release(1.1f, 0f, 0f));
        Assert.IsFalse(t.Watching);
    }

    [Test]
    public void ATapIsOneShotAndTheNextPressStartsAfresh()
    {
        var t = new TapDetector();
        t.Press(1f, 0f, 0f);
        Assert.IsTrue(t.Release(1.1f, 0f, 0f));
        Assert.IsFalse(t.Release(1.15f, 0f, 0f));
        t.Press(2f, 50f, 50f);
        Assert.IsTrue(t.Release(2.2f, 52f, 50f));
    }

    // ------------------------------------------------------------------ the refresh clock

    [Test]
    public void TheRefreshClockIsDueFirstThenAboutFiveTimesASecond()
    {
        var c = new RefreshClock();
        int due = 0;
        for (int frame = 0; frame < 120; frame++) if (c.Due(frame / 60f)) due++; // two seconds at 60 fps
        Assert.AreEqual(10, due, 1);
    }

    [Test]
    public void TheRefreshClockCatchesUpAfterAJumpBackAndAfterReset()
    {
        var c = new RefreshClock();
        Assert.IsTrue(c.Due(100f));
        Assert.IsFalse(c.Due(100.05f));
        Assert.IsTrue(c.Due(5f), "the clock went back: due again");
        Assert.IsFalse(c.Due(5.01f));
        c.Reset();
        Assert.IsTrue(c.Due(5.02f));
    }

    // ------------------------------------------------------------------ where the panel stands

    [Test]
    public void APanelStandsToTheRightOfItsPartAndFlipsLeftAtTheEdge()
    {
        PanelPlacement.Place(500f, 400f, 0f, 0f, 200f, 100f, 1920f, 1080f, 20f, out float left, out float top);
        Assert.AreEqual(520f, left, 1e-3f);
        Assert.AreEqual(450f, top, 1e-3f);
        PanelPlacement.Place(1800f, 400f, 0f, 0f, 200f, 100f, 1920f, 1080f, 20f, out left, out top);
        Assert.AreEqual(1580f, left, 1e-3f, "no room on the right: on the left of the part");
    }

    [Test]
    public void APanelIsKeptOnTheScreenWhateverTheAnchorAndTheDrag()
    {
        PanelPlacement.Place(-300f, 2000f, 0f, 0f, 200f, 100f, 1920f, 1080f, 20f, out float left, out float top);
        Assert.GreaterOrEqual(left, 0f);
        Assert.LessOrEqual(top, 1080f);
        PanelPlacement.Place(500f, 400f, 5000f, -5000f, 200f, 100f, 1920f, 1080f, 20f, out left, out top);
        Assert.AreEqual(1720f, left, 1e-3f);
        Assert.AreEqual(100f, top, 1e-3f, "the whole panel stays above the bottom edge");
    }

    [Test]
    public void ADragOffsetKeepsThePanelWhereTheStartedFromWhenThePartMoves()
    {
        PanelPlacement.Place(500f, 400f, 0f, 0f, 200f, 100f, 1920f, 1080f, 20f, out float l0, out float t0);
        PanelPlacement.Offset(l0 + 40f, t0 - 30f, l0, t0, out float ux, out float uy);
        PanelPlacement.Place(700f, 500f, ux, uy, 200f, 100f, 1920f, 1080f, 20f, out float l1, out float t1);
        Assert.AreEqual(720f + 40f, l1, 1e-3f);
        Assert.AreEqual(550f - 30f, t1, 1e-3f);
    }

    // ------------------------------------------------------------------ which panel Esc closes

    [Test]
    public void EscClosesTheMostRecentlyOpenedOrClickedPanel()
    {
        var stack = new PanelStack<string>();
        stack.Raise("a"); stack.Raise("b"); stack.Raise("c");
        Assert.AreEqual("c", stack.Top);
        stack.Raise("a"); // clicked
        Assert.AreEqual("a", stack.Pop());
        Assert.AreEqual("c", stack.Pop());
        Assert.AreEqual(1, stack.Count);
        stack.Remove("b");
        Assert.IsNull(stack.Pop());
    }

    // ------------------------------------------------------------------ read-out text

    [Test]
    public void HeatStateIsNormalHotOrShutDown()
    {
        Assert.AreEqual("normal", PanelText.HeatState(0.2f, false));
        Assert.AreEqual("hot", PanelText.HeatState(0.7f, false));
        Assert.AreEqual("shut down", PanelText.HeatState(0.3f, true));
    }

    [Test]
    public void ABaysMatterListIsBiggestFirstAndItsSignatureChangesWithTheListNotTheAmounts()
    {
        var state = new PartState();
        state.SetAmount(Matter.Regolith, 10f);
        state.SetAmount(Matter.WaterIce, 30f);
        var lines = new List<KeyValuePair<Matter, float>>();
        PanelText.SortedMatter(state, lines);
        Assert.AreEqual(2, lines.Count);
        Assert.AreEqual(Matter.WaterIce, lines[0].Key);
        int sig = PanelText.Signature(lines);

        state.SetAmount(Matter.WaterIce, 31f);
        PanelText.SortedMatter(state, lines);
        Assert.AreEqual(sig, PanelText.Signature(lines), "only an amount changed");

        state.SetAmount(Matter.Regolith, 50f); // now the biggest: the order changed
        PanelText.SortedMatter(state, lines);
        Assert.AreNotEqual(sig, PanelText.Signature(lines));
        state.SetAmount(Matter.Basalt, 1f);
        PanelText.SortedMatter(state, lines);
        Assert.AreEqual(3, lines.Count);
    }

    [Test]
    public void AnEmptyOrNeverUsedBayHasNoLines()
    {
        var lines = new List<KeyValuePair<Matter, float>> { new KeyValuePair<Matter, float>(Matter.Regolith, 1f) };
        PanelText.SortedMatter(new PartState(), lines);
        Assert.AreEqual(0, lines.Count);
        PanelText.SortedMatter(null, lines);
        Assert.AreEqual(0, lines.Count);
    }

    [Test]
    public void ChargeAndFillTextShowTheNumbersAndThePercent()
    {
        Assert.AreEqual("2500 / 10000 kJ (25%)", PanelText.Charge(2500f, 10000f));
        Assert.AreEqual("0 / 0 kJ (0%)", PanelText.Charge(0f, 0f));
        Assert.AreEqual("125 / 500 Mass (25%)", PanelText.Fill(125f, 500f));
    }
}
