using NUnit.Framework;

public class PlacementLockTests
{
    [Test]
    public void ItStartsUnlockedAndNudgingDoesNothingUntilLocked()
    {
        var l = new PlacementLock();
        l.Nudge(PasteAxes.Identity, 1, 0, 0);
        Assert.IsFalse(l.Locked);
        Assert.AreEqual(Int3.Zero, l.Origin);
    }

    [Test]
    public void LockingKeepsTheCellAndNudgesMoveOneCellAlongTheCameraAxes()
    {
        var l = new PlacementLock();
        l.Lock(new Int3(2, 3, 4));
        Assert.AreEqual(new Int3(2, 3, 4), l.Origin);
        var axes = new PasteAxes(Int3.Right, Int3.Forward, Int3.Up);
        l.Nudge(axes, 1, 0, 0); l.Nudge(axes, 0, 1, 0); l.Nudge(axes, 0, 0, -1);
        Assert.AreEqual(new Int3(3, 2, 5), l.Origin, "right +x, forward +z, down -y");
    }

    [Test]
    public void UnlockingStopsNudges()
    {
        var l = new PlacementLock();
        l.Lock(Int3.Zero);
        l.Unlock();
        l.Nudge(PasteAxes.Identity, 1, 1, 1);
        Assert.AreEqual(Int3.Zero, l.Origin);
    }

    [Test]
    public void ABoxThatChangesSizeKeepsItsMiddle()
    {
        Assert.AreEqual(new Int3(1, 5, 7), PasteLayout.OriginKeepingCentre(new Int3(0, 5, 8), new Int3(3, 3, 1), new Int3(1, 3, 3)));
        Assert.AreEqual(new Int3(4, 4, 4), PasteLayout.OriginKeepingCentre(new Int3(5, 5, 5), new Int3(1, 1, 1), new Int3(3, 3, 3)));
        var l = new PlacementLock();
        l.Lock(new Int3(5, 5, 5));
        l.Resize(new Int3(1, 1, 1), new Int3(3, 3, 3));
        Assert.AreEqual(new Int3(4, 4, 4), l.Origin);
    }

    [Test]
    public void ARayHitsTheGhostBoxOrMissesIt()
    {
        Assert.IsTrue(PlacementLock.RayHitsBox(new Vec3(0.5f, 0.5f, -5f), new Vec3(0, 0, 1), Int3.Zero, new Int3(1, 1, 1), out float t));
        Assert.AreEqual(5f, t, 1e-4f);
        Assert.IsFalse(PlacementLock.RayHitsBox(new Vec3(3f, 0.5f, -5f), new Vec3(0, 0, 1), Int3.Zero, new Int3(1, 1, 1), out _));
        Assert.IsFalse(PlacementLock.RayHitsBox(new Vec3(0.5f, 0.5f, 5f), new Vec3(0, 0, 1), Int3.Zero, new Int3(1, 1, 1), out _), "box behind the ray");
    }
}
