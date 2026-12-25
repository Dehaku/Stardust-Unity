using NUnit.Framework;

/// <summary>The cards of the Sensor Array's and the Towing tether's aim marks: on the screen, off each other and off the marks.</summary>
public class AimCardsTests
{
    static readonly HudRect Bounds = new HudRect(16f, 100f, 1904f, 1064f);
    const float ScanW = 412f, ScanH = 320f, ToolW = 412f, ToolH = 130f;

    static void Both(float sx, float sy, float tx, float ty, ref CardSide scanSide, ref CardSide toolSide, out HudRect scan, out HudRect tool)
    {
        HudRect sensorMark = AimCards.Mark(sx, sy), toolMark = AimCards.Mark(tx, ty);
        scan = AimCards.Place(AimCards.BigOrder, ref scanSide, sx, sy, ScanW, ScanH, Bounds, sensorMark, toolMark, default);
        tool = AimCards.Place(AimCards.ToolOrder, ref toolSide, tx, ty, ToolW, ToolH, Bounds, toolMark, sensorMark, scan);
    }

    static void Inside(HudRect r)
    {
        Assert.GreaterOrEqual(r.XMin, Bounds.XMin - 0.01f);
        Assert.GreaterOrEqual(r.YMin, Bounds.YMin - 0.01f);
        Assert.LessOrEqual(r.XMax, Bounds.XMax + 0.01f);
        Assert.LessOrEqual(r.YMax, Bounds.YMax + 0.01f);
    }

    [Test]
    public void TheScanHangsRightOfItsMark()
    {
        CardSide side = CardSide.None;
        HudRect r = AimCards.Place(AimCards.BigOrder, ref side, 900f, 600f, ScanW, ScanH, Bounds, AimCards.Mark(900f, 600f), default, default);
        Assert.AreEqual(CardSide.Right, side);
        Assert.AreEqual(900f + AimCards.Gap, r.XMin, 1e-3f);
        Assert.AreEqual(600f + AimCards.Rise, r.YMax, 1e-3f);
        Assert.AreEqual(ScanW, r.Width, 1e-3f);
        Assert.AreEqual(ScanH, r.Height, 1e-3f);
    }

    [Test]
    public void NearTheRightEdgeItFlipsLeft()
    {
        CardSide side = CardSide.None;
        HudRect r = AimCards.Place(AimCards.BigOrder, ref side, 1800f, 600f, ScanW, ScanH, Bounds, AimCards.Mark(1800f, 600f), default, default);
        Assert.AreEqual(CardSide.Left, side);
        Assert.LessOrEqual(r.XMax, 1800f - AimCards.MarkHalf);
    }

    [Test]
    public void MarksOnTheSamePointKeepTheirCardsApartAllOverTheScreen()
    {
        for (float x = 70f; x <= 1850f; x += 89f)
            for (float y = 110f; y <= 1010f; y += 75f)
            {
                CardSide scanSide = CardSide.None, toolSide = CardSide.None;
                Both(x, y, x, y, ref scanSide, ref toolSide, out HudRect scan, out HudRect tool);
                Inside(scan);
                Inside(tool);
                Assert.AreEqual(0f, AimCards.Overlap(scan, tool), 0.01f, $"the cards at {x}, {y}");
                Assert.AreEqual(0f, AimCards.Overlap(scan, AimCards.Mark(x, y)), 0.01f, $"the scan over the mark at {x}, {y}");
            }
    }

    [Test]
    public void TheScanKeepsOffTheTethersMarkBesideIt()
    {
        CardSide scanSide = CardSide.None, toolSide = CardSide.None;
        Both(900f, 600f, 1000f, 580f, ref scanSide, ref toolSide, out HudRect scan, out HudRect tool);
        Assert.AreEqual(0f, AimCards.Overlap(scan, AimCards.Mark(1000f, 580f)), 0.01f);
        Assert.AreEqual(0f, AimCards.Overlap(scan, tool), 0.01f);
    }

    [Test]
    public void ACardStaysOnItsSideWhileThatStillDoes()
    {
        CardSide side = CardSide.Left;
        AimCards.Place(AimCards.BigOrder, ref side, 900f, 600f, ScanW, ScanH, Bounds, AimCards.Mark(900f, 600f), default, default);
        Assert.AreEqual(CardSide.Left, side);
    }

    [Test]
    public void AnEmptyRectIsNeverInTheWay() => Assert.AreEqual(0f, AimCards.Overlap(new HudRect(-50f, -50f, 50f, 50f), default));
}
