using NUnit.Framework;

/// <summary>The tools bar's layout and small rules (ToolsBarRules), and its icons (ToolIconShapes).</summary>
public class ToolsBarTests
{
    static int Mask(params ToolSlot[] slots) { int m = 0; foreach (ToolSlot s in slots) m |= 1 << (int)s; return m; }

    [Test]
    public void ButtonsStandInARowWithoutGapsForMissingTools()
    {
        int mask = Mask(ToolSlot.LaserCutter, ToolSlot.OozeBeam);
        Assert.AreEqual(ToolsBarRules.Pad, ToolsBarRules.Left(mask, (int)ToolSlot.LaserCutter));
        Assert.AreEqual(ToolsBarRules.Pad + ToolsBarRules.Button + ToolsBarRules.Gap, ToolsBarRules.Left(mask, (int)ToolSlot.OozeBeam));
        Assert.AreEqual(2f * ToolsBarRules.Pad + 2f * ToolsBarRules.Button + ToolsBarRules.Gap, ToolsBarRules.Width(mask));
        Assert.AreEqual(0f, ToolsBarRules.Width(0));
    }

    [Test]
    public void TheSwitchesStandApartFromTheHandToolsOnlyWhenThereAreSome()
    {
        int both = Mask(ToolSlot.MassCannon, ToolSlot.Clamps, ToolSlot.Grinder), alone = Mask(ToolSlot.Clamps, ToolSlot.Grinder);
        Assert.AreEqual(ToolsBarRules.Pad + ToolsBarRules.Button + ToolsBarRules.GroupGap, ToolsBarRules.Left(both, (int)ToolSlot.Clamps));
        Assert.AreEqual(ToolsBarRules.Left(both, (int)ToolSlot.Clamps) + ToolsBarRules.Button + ToolsBarRules.Gap, ToolsBarRules.Left(both, (int)ToolSlot.Grinder));
        Assert.AreEqual(ToolsBarRules.Pad, ToolsBarRules.Left(alone, (int)ToolSlot.Clamps));
    }

    [Test]
    public void AFullBarLeavesTheTrackerRoomOnTheLeft()
    {
        float width = ToolsBarRules.Width((1 << ToolsBarRules.Slots) - 1);
        Assert.Less(width, 640f);
        Assert.Greater(960f - width * 0.5f, 600f);
    }

    [Test]
    public void ThePlateIsOnTheSideFacingTheMiddleOfTheScreen()
    {
        Assert.IsTrue(ToolsBarRules.PlateAbove(70f, 1080f));
        Assert.IsFalse(ToolsBarRules.PlateAbove(1000f, 1080f));
    }

    [Test]
    public void TheSweepIsWhatIsLeftOfTheWait()
    {
        Assert.AreEqual(0.5f, ToolsBarRules.Sweep(4f, 8f));
        Assert.AreEqual(1f, ToolsBarRules.Sweep(9f, 8f));
        Assert.AreEqual(0f, ToolsBarRules.Sweep(-3f, 8f));
        Assert.AreEqual(0f, ToolsBarRules.Sweep(3f, 0f));
    }

    [TestCase(0f, "0")]
    [TestCase(85.4f, "85")]
    [TestCase(1234f, "1.2k")]
    [TestCase(34400f, "34k")]
    [TestCase(2100000f, "2.1M")]
    public void AmountsAreShort(float amount, string text) => Assert.AreEqual(text, ToolsBarRules.Short(amount));

    [Test]
    public void TheHandToolsAreInTheOrderOfTheirKeys()
    {
        Assert.IsTrue(ToolsBarRules.IsHandTool(ToolSlot.SeamCharge));
        Assert.IsFalse(ToolsBarRules.IsHandTool(ToolSlot.Tether));
        Assert.AreEqual(ToolsBarRules.Slots, System.Enum.GetValues(typeof(ToolSlot)).Length);
        Assert.AreEqual(ToolsBarRules.HandTools, (int)ToolSlot.SeamCharge + 1);
    }

    [Test]
    public void EveryIconIsDrawnAndStaysInsideItsSquare()
    {
        const int n = 48;
        foreach (ToolSlot slot in System.Enum.GetValues(typeof(ToolSlot)))
        {
            int inside = 0;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool ink = ToolIconShapes.Distance(slot, (x + 0.5f) * 2f / n - 1f, (y + 0.5f) * 2f / n - 1f) < 0f;
                    if (ink) inside++;
                    if (x == 0 || y == 0 || x == n - 1 || y == n - 1) Assert.IsFalse(ink, slot + " touches the edge");
                }
            Assert.That(inside / (float)(n * n), Is.InRange(0.12f, 0.65f), slot.ToString());
        }
    }
}
