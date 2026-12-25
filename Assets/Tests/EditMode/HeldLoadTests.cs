using System.Collections.Generic;
using NUnit.Framework;

/// <summary>A ship's Mass while the body in its clamps is ground up: when the load is counted again, and what the ship weighs then.</summary>
public class HeldLoadTests
{
    static CarriedLoad Load(float mass, float x = 0f) => new CarriedLoad(mass, new Vec3(x, 0f, 0f), 5f);

    [Test]
    public void AHeldBodyIsCountedAgainOnceAPercentOfItIsGone()
    {
        CarriedLoad counted = Load(1000f);
        Assert.IsFalse(HeldLoadRules.OutOfDate(counted, 1000f, counted.Centre));
        Assert.IsFalse(HeldLoadRules.OutOfDate(counted, 991f, counted.Centre));
        Assert.IsTrue(HeldLoadRules.OutOfDate(counted, 989f, counted.Centre));
        Assert.IsTrue(HeldLoadRules.OutOfDate(counted, 1100f, counted.Centre), "it can grow too (a recount)");
        Assert.IsFalse(HeldLoadRules.OutOfDate(Load(3f), 2.6f, Vec3.Zero), "crumbs aren't worth a count");
        Assert.IsFalse(HeldLoadRules.OutOfDate(counted, float.NaN, counted.Centre));
    }

    [Test]
    public void ACentreThatMovedCountsToo()
    {
        Assert.IsFalse(HeldLoadRules.OutOfDate(Load(1000f), 1000f, new Vec3(0.1f, 0f, 0f)));
        Assert.IsTrue(HeldLoadRules.OutOfDate(Load(1000f), 1000f, new Vec3(0.5f, 0f, 0f)));
    }

    [Test]
    public void TheSizeGoesWithTheVolumeLeft()
    {
        Assert.AreEqual(8f, HeldLoadRules.Radius(8f, 1000f, 1000f), 1e-3f);
        Assert.AreEqual(4f, HeldLoadRules.Radius(8f, 1000f, 125f), 1e-3f);
        Assert.AreEqual(0.5f, HeldLoadRules.Radius(8f, 1000f, 0f), 1e-3f);
        Assert.AreEqual(8f, HeldLoadRules.Radius(8f, 0f, 500f), 1e-3f, "never counted: as it was measured");
    }

    /// <summary>A whole rock ground up with the rule applied as ShipAssembly does: the ship's Mass follows it all the way down to the empty ship.</summary>
    [Test]
    public void TheShipsMassFollowsTheRockDown()
    {
        ShipDesign design = StarterFleet.ClampVessel();
        float empty = ShipStats.Compute(design).Mass;
        CarriedLoad counted = Load(1000f, 6f);
        int counts = 0;
        for (float left = 1000f; left >= 0f; left -= 0.5f)
        {
            float size = HeldLoadRules.Radius(5f, 1000f, left);
            if (HeldLoadRules.OutOfDate(counted, left, counted.Centre)) { counted = new CarriedLoad(left, counted.Centre, size); counts++; }
            float mass = ShipStats.Compute(design, new List<CarriedLoad> { counted }).Mass;
            Assert.AreEqual(empty + left, mass, System.Math.Max(1f, left * 0.011f + 0.5f));
        }
        Assert.Less(counts, 700, "not one count a step");
    }
}
