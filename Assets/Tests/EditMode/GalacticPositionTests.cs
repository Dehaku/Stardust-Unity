using NUnit.Framework;

public class GalacticPositionTests
{
    const double S = GalacticPosition.SectorSize;

    [Test]
    public void OffsetsCarryIntoNeighbouringSectorsAndStayWithinHalfASector()
    {
        var p = GalacticPosition.FromMetres(new Double3(1000, -1000.5, 4500));
        Assert.AreEqual(new Long3(1, -1, 2), p.Sector);
        Assert.AreEqual(-1000, p.Offset.X, 1e-12, "exactly on the edge belongs to the next sector");
        Assert.AreEqual(999.5, p.Offset.Y, 1e-12);
        Assert.AreEqual(500, p.Offset.Z, 1e-12);
    }

    [Test]
    public void MovingAddsUpAndSubtractingGivesTheOffsetBetween()
    {
        var a = GalacticPosition.FromMetres(new Double3(10, 20, 30));
        var b = a + new Double3(5000.25, -7000, 0.001);
        Double3 d = b - a;
        Assert.AreEqual(5000.25, d.X, 1e-9);
        Assert.AreEqual(-7000, d.Y, 1e-9);
        Assert.AreEqual(0.001, d.Z, 1e-12);
        Assert.AreEqual(a, b - new Double3(5000.25, -7000, 0.001));
    }

    [Test]
    public void PrecisionDoesNotDependOnDistance()
    {
        // Ten trillion sectors out (2e16 m, about two light years): a millimetre step is still exact.
        var far = GalacticPosition.CentreOf(new Long3(10_000_000_000_000, -3, 7_000_000_000_000));
        var moved = far;
        for (int i = 0; i < 1000; i++) moved += new Double3(0.001, 0, -0.001);
        Double3 d = moved - far;
        Assert.AreEqual(1.0, d.X, 1e-9);
        Assert.AreEqual(-1.0, d.Z, 1e-9);
        Assert.AreEqual(far.Sector, moved.Sector);
    }

    [Test]
    public void DistancesAcrossManySectorsAreRight()
    {
        var a = GalacticPosition.CentreOf(new Long3(-500, 0, 0)) + new Double3(-999, 0, 0);
        var b = GalacticPosition.CentreOf(new Long3(500, 0, 0)) + new Double3(999, 0, 0);
        Assert.AreEqual(1000 * S + 1998, GalacticPosition.Distance(a, b), 1e-6);
    }

    [Test]
    public void SaveDataRoundTrips()
    {
        var p = GalacticPosition.CentreOf(new Long3(123456789012, -42, 0)) + new Double3(-12.3456789, 999.999, -1000);
        Assert.AreEqual(p, p.ToData().ToPosition());
    }

    [Test]
    public void TheOriginMovesOnlyPastTheShiftDistanceAndToTheFocusSectorCentre()
    {
        Assert.IsFalse(FloatingOrigin.ShouldShift(new Double3(1249, -1249, 1249)));
        Assert.IsTrue(FloatingOrigin.ShouldShift(new Double3(0, -1251, 0)));

        var origin = GalacticPosition.CentreOf(new Long3(3, 3, 3));
        var focus = origin + new Double3(1300, 0, -40);
        GalacticPosition next = FloatingOrigin.NewOrigin(focus);
        Assert.AreEqual(GalacticPosition.CentreOf(new Long3(4, 3, 3)), next);

        // Everything in Unity moves by Delta, and the focus lands where its new offset from the origin says.
        Double3 delta = FloatingOrigin.Delta(origin, next);
        Assert.AreEqual(-S, delta.X, 1e-12);
        Double3 focusUnityBefore = focus - origin, focusUnityAfter = focusUnityBefore + delta;
        Assert.AreEqual((focus - next).X, focusUnityAfter.X, 1e-12);
        Assert.IsFalse(FloatingOrigin.ShouldShift(focusUnityAfter), "no shifting straight back");
    }
}
