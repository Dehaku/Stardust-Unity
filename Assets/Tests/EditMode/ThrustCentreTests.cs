using NUnit.Framework;

/// <summary>The centre of thrust and how far its line passes from the centre of mass.</summary>
public class ThrustCentreTests
{
    static Vec3 Fwd(float n) => new Vec3(0, 0, n);

    [Test]
    public void EqualParallelThrustersGiveTheMiddle()
    {
        Assert.IsTrue(ThrustCentre.TryCompute(new[] { new Vec3(-1, 0, -2), new Vec3(1, 0, -2) }, new[] { Fwd(100), Fwd(100) }, out ThrustCentre c));
        Assert.AreEqual(0f, c.Centre.X, 1e-4f);
        Assert.AreEqual(-2f, c.Centre.Z, 1e-4f);
        Assert.AreEqual(200f, c.Force, 1e-3f);
        Assert.AreEqual(1f, c.Direction.Z, 1e-5f);
    }

    [Test]
    public void StrongerThrusterPullsTheCentreToIt()
    {
        Assert.IsTrue(ThrustCentre.TryCompute(new[] { new Vec3(0, 0, 0), new Vec3(4, 0, 0) }, new[] { Fwd(300), Fwd(100) }, out ThrustCentre c));
        Assert.AreEqual(1f, c.Centre.X, 1e-4f);
    }

    [Test]
    public void OffsetIsZeroWhenTheLineGoesThroughTheCentreOfMass()
    {
        ThrustCentre.TryCompute(new[] { new Vec3(-1, 0, -2), new Vec3(1, 0, -2) }, new[] { Fwd(100), Fwd(100) }, out ThrustCentre c);
        Assert.AreEqual(0f, c.OffsetFrom(new Vec3(0, 0, 3)), 1e-4f);
    }

    [Test]
    public void OffsetIsTheSidewaysDistance()
    {
        ThrustCentre.TryCompute(new[] { new Vec3(2, 0, -2) }, new[] { Fwd(100) }, out ThrustCentre c);
        Assert.AreEqual(2f, c.OffsetFrom(new Vec3(0, 0, 5)), 1e-4f);
        Assert.AreEqual(1f, c.OffsetFrom(new Vec3(2, 1, 0)), 1e-4f);
    }

    [Test]
    public void NoThrustOrCancellingThrustGivesNothing()
    {
        Assert.IsFalse(ThrustCentre.TryCompute(new Vec3[0], new Vec3[0], out _));
        Assert.IsFalse(ThrustCentre.TryCompute(new[] { new Vec3(0, 0, 0), new Vec3(1, 0, 0) }, new[] { Fwd(100), Fwd(-100) }, out _));
    }

    [Test]
    public void DistanceToLineIgnoresTheAlongComponent()
    {
        Assert.AreEqual(3f, ThrustCentre.DistanceToLine(new Vec3(3, 0, 50), Vec3.Zero, new Vec3(0, 0, 1)), 1e-4f);
    }
}
