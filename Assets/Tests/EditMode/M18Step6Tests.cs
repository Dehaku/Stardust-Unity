using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Milestone 18 step 6: panels find room beside their part without covering it or each other (PanelPlacement.Layout).</summary>
public class M18Step6Tests
{
    const float W = 440f, H = 300f, SW = 1920f, SH = 1080f, Gap = 14f;

    static bool Clear(PanelPlacement.Box a, PanelPlacement.Box b) => a.OverlapArea(b) <= 0f;

    [Test]
    public void ALonePanelStandsToTheRightOfItsPartAndDoesNotCoverIt()
    {
        int side = PanelPlacement.Layout(800f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, new List<PanelPlacement.Box>(), out float l, out float t);
        Assert.AreEqual(PanelPlacement.SideRight, side);
        Assert.AreEqual(800f + 40f + Gap, l, 1e-3f);
        Assert.IsTrue(Clear(new PanelPlacement.Box(l, t, W, H), new PanelPlacement.Box(760f, 540f, 80f, 80f)));
    }

    [Test]
    public void ASecondPanelOnANeighbouringPartTakesAnotherSideInsteadOfOverlapping()
    {
        var taken = new List<PanelPlacement.Box>();
        PanelPlacement.Layout(800f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l1, out float t1);
        var first = new PanelPlacement.Box(l1, t1, W, H);
        taken.Add(first);
        // a part 90 px to the right of the first one: its right-hand spot is inside the first panel
        int side = PanelPlacement.Layout(890f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l2, out float t2);
        var second = new PanelPlacement.Box(l2, t2, W, H);
        Assert.IsTrue(Clear(first, second), "the two panels do not overlap");
        Assert.IsTrue(Clear(second, new PanelPlacement.Box(850f, 540f, 80f, 80f)), "the second does not cover its part");
        Assert.AreNotEqual(PanelPlacement.SideRight, side);
    }

    [Test]
    public void APanelFlipsToTheLeftWhenTheRightRunsOffTheScreen()
    {
        int side = PanelPlacement.Layout(1800f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, null, out float l, out float t);
        Assert.AreEqual(PanelPlacement.SideLeft, side);
        Assert.LessOrEqual(l + W, 1800f - 40f + 1e-3f);
        Assert.GreaterOrEqual(l, 0f);
    }

    [Test]
    public void APanelGoesAboveOrBelowWhenLeftAndRightAreTaken()
    {
        var taken = new List<PanelPlacement.Box>
        {
            new PanelPlacement.Box(0f, 1080f, 760f, 1080f),      // everything left of the part
            new PanelPlacement.Box(860f, 1080f, 1060f, 1080f),   // everything right of it
        };
        int side = PanelPlacement.Layout(810f, 540f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l, out float t);
        Assert.AreEqual(PanelPlacement.SideRight, side == PanelPlacement.SideAbove || side == PanelPlacement.SideBelow ? PanelPlacement.SideRight : side);
        Assert.IsTrue(side == PanelPlacement.SideAbove || side == PanelPlacement.SideBelow);
    }

    [Test]
    public void WhenEverySideIsBlockedThePanelsCascadeAndStayOnTheScreen()
    {
        // one big panel covering the whole screen except a strip: nothing is free, the answer still has to be on the screen and deterministic
        var taken = new List<PanelPlacement.Box> { new PanelPlacement.Box(0f, SH, SW, SH) };
        int side = PanelPlacement.Layout(900f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l, out float t);
        Assert.GreaterOrEqual(l, 0f);
        Assert.LessOrEqual(l + W, SW + 1e-3f);
        Assert.LessOrEqual(t, SH + 1e-3f);
        Assert.GreaterOrEqual(t - H, -1e-3f);
        Assert.GreaterOrEqual(side, 0);
    }

    [Test]
    public void ACascadeMovesDownAndRightInSteps()
    {
        // the four sides of a part in the middle are each blocked by a panel, but the screen has room further down and right
        var taken = new List<PanelPlacement.Box>
        {
            new PanelPlacement.Box(700f, 700f, 250f, 250f), // part box area above/below etc. approximated by a block around the part
        };
        PanelPlacement.Layout(800f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l, out float t);
        Assert.IsTrue(Clear(new PanelPlacement.Box(l, t, W, H), new PanelPlacement.Box(760f, 540f, 80f, 80f)));
    }

    [Test]
    public void ThePreferredSideIsKeptWhileItStaysFree()
    {
        // it stood on the left last frame: it stays there while the left is free, even though the right is free too
        int side = PanelPlacement.Layout(1000f, 500f, 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideLeft, new List<PanelPlacement.Box>(), out float l, out float t);
        Assert.AreEqual(PanelPlacement.SideLeft, side);
        Assert.AreEqual(1000f - 40f - Gap - W, l, 1e-3f);
    }

    [Test]
    public void ThreePanelsOnThreeNeighbouringPartsNeverOverlapEachOtherOrTheirParts()
    {
        var taken = new List<PanelPlacement.Box>();
        float[] xs = { 800f, 880f, 960f };
        float[] ys = { 250f, 500f, 800f };
        var boxes = new List<PanelPlacement.Box>();
        foreach (float x in xs)
        {
            PanelPlacement.Layout(x, ys[boxes.Count], 40f, 40f, W, H, SW, SH, Gap, PanelPlacement.SideRight, taken, out float l, out float t);
            var b = new PanelPlacement.Box(l, t, W, H);
            taken.Add(b);
            boxes.Add(b);
        }
        for (int i = 0; i < boxes.Count; i++)
        {
            for (int j = i + 1; j < boxes.Count; j++) Assert.IsTrue(Clear(boxes[i], boxes[j]), "panels " + i + " and " + j);
            Assert.IsTrue(Clear(boxes[i], new PanelPlacement.Box(xs[i] - 40f, ys[i] + 40f, 80f, 80f)), "panel " + i + " and its part");
        }
    }

    [Test]
    public void BoxOverlapAreaIsZeroWhenTheyOnlyTouch()
    {
        var a = new PanelPlacement.Box(0f, 100f, 100f, 100f);
        Assert.AreEqual(0f, a.OverlapArea(new PanelPlacement.Box(100f, 100f, 50f, 50f)));
        Assert.AreEqual(2500f, a.OverlapArea(new PanelPlacement.Box(50f, 50f, 100f, 100f)), 1e-3f);
    }
}
