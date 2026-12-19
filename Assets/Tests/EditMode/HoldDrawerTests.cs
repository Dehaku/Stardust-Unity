using NUnit.Framework;

/// <summary>The hold drawer's grid of squares and the job markers' screen sums: the Core rules.</summary>
public class HoldDrawerTests
{
    [Test]
    public void UnitIsTenMassUntilTheHoldIsBig()
    {
        Assert.AreEqual(10f, HoldGrid.UnitFor(0f));
        Assert.AreEqual(10f, HoldGrid.UnitFor(500f));
        Assert.AreEqual(10f, HoldGrid.UnitFor(1000f));
        Assert.AreEqual(20f, HoldGrid.UnitFor(1001f));
        Assert.AreEqual(25f, HoldGrid.UnitFor(2300f));
        Assert.AreEqual(50f, HoldGrid.UnitFor(5000f));
        Assert.AreEqual(100f, HoldGrid.UnitFor(8000f));
    }

    [Test]
    public void NeverMoreThanTheMostSquares()
    {
        foreach (float capacity in new[] { 1f, 99f, 1000f, 1234f, 77777f, 3_000_000f })
            Assert.LessOrEqual(HoldGrid.CellCount(capacity, HoldGrid.UnitFor(capacity)), HoldGrid.MaxCells, "capacity " + capacity);
        Assert.AreEqual(50, HoldGrid.CellCount(500f, 10f));
        Assert.AreEqual(1, HoldGrid.CellCount(3f, 10f));
        Assert.AreEqual(0, HoldGrid.CellCount(0f, 10f));
    }

    [Test]
    public void SquaresFillBiggestFirstThenOtherThenEmpty()
    {
        var amounts = new float[4];
        amounts[1] = 30f; amounts[3] = 60f;
        var cells = new int[20];
        HoldGrid.Layout(amounts, 4, 20f, 10f, cells);
        for (int i = 0; i < 6; i++) Assert.AreEqual(3, cells[i], "cell " + i);
        for (int i = 6; i < 9; i++) Assert.AreEqual(1, cells[i], "cell " + i);
        for (int i = 9; i < 11; i++) Assert.AreEqual(HoldGrid.Other, cells[i], "cell " + i);
        for (int i = 11; i < 20; i++) Assert.AreEqual(HoldGrid.Empty, cells[i], "cell " + i);
    }

    [Test]
    public void FilledSquaresAddUpToTheTotalHeld()
    {
        var amounts = new float[] { 14f, 14f, 14f, 14f, 14f }; // 70 Mass in five parts that each round to 1 square on their own
        var cells = new int[30];
        HoldGrid.Layout(amounts, 5, 0f, 10f, cells);
        int filled = 0;
        foreach (int c in cells) if (c != HoldGrid.Empty) filled++;
        Assert.AreEqual(7, filled);
    }

    [Test]
    public void AFullHoldHasNoEmptySquaresAndOverfullDoesNotOverflow()
    {
        var amounts = new float[] { 400f, 200f };
        var cells = new int[50];
        HoldGrid.Layout(amounts, 2, 0f, 10f, cells);
        foreach (int c in cells) Assert.AreNotEqual(HoldGrid.Empty, c);
    }

    [Test]
    public void SquareIsNeverSmallerThanTheMinimum()
    {
        Assert.AreEqual(JobMarkerMath.MinSide, JobMarkerMath.SquareSide(0f));
        Assert.AreEqual(JobMarkerMath.MinSide, JobMarkerMath.SquareSide(5f));
        Assert.AreEqual(108f, JobMarkerMath.SquareSide(50f), 0.001f);
        Assert.AreEqual(JobMarkerMath.MaxSide, JobMarkerMath.SquareSide(100000f));
    }

    [Test]
    public void ApparentSizeShrinksWithDistance()
    {
        float near = JobMarkerMath.ApparentRadius(10f, 100.0, 60f, 1080f);
        float far = JobMarkerMath.ApparentRadius(10f, 200.0, 60f, 1080f);
        Assert.AreEqual(near * 0.5f, far, 0.01f);
        Assert.AreEqual(0f, JobMarkerMath.ApparentRadius(0f, 100.0, 60f, 1080f));
    }

    [Test]
    public void PinsStayInsideTheMarginAndPointAtTheTarget()
    {
        Assert.IsFalse(JobMarkerMath.EdgePin(960f, 540f, 1920f, 1080f, 60f, out float x, out float y, out _));
        Assert.AreEqual(960f, x); Assert.AreEqual(540f, y);
        Assert.IsTrue(JobMarkerMath.EdgePin(5000f, 540f, 1920f, 1080f, 60f, out x, out y, out float angle));
        Assert.AreEqual(1860f, x, 0.01f); Assert.AreEqual(540f, y, 0.01f); Assert.AreEqual(0f, angle, 0.01f);
        Assert.IsTrue(JobMarkerMath.EdgePin(960f, -3000f, 1920f, 1080f, 60f, out x, out y, out angle));
        Assert.AreEqual(960f, x, 0.01f); Assert.AreEqual(60f, y, 0.01f); Assert.AreEqual(-90f, angle, 0.01f);
    }
}
