using NUnit.Framework;

/// <summary>The Vein and Seam charges' and the Ooze beam's numbers.</summary>
public class VeinChargeRulesTests
{
    [Test] public void VeinAndSeamChargesCostMore()
    {
        Assert.AreEqual(ChargeRules.CostFor(1), ChargeRules.CostFor(1, ChargeKind.Blast));
        Assert.AreEqual(2f * ChargeRules.CostFor(1), ChargeRules.CostFor(1, ChargeKind.Vein));
        Assert.AreEqual(4f * ChargeRules.CostFor(27), ChargeRules.CostFor(27, ChargeKind.Seam));
    }

    [Test] public void AVeinIsFollowedFurtherByABiggerLauncher()
    {
        Assert.AreEqual(6f, ChargeRules.VeinReach(1), 1e-4f);
        Assert.AreEqual(18f, ChargeRules.VeinReach(27), 1e-3f);
    }

    [Test] public void OneChipPerDestroyedVoxelUpToTheCap()
    {
        Assert.AreEqual(12, ChargeRules.BlastChips(12, 1.25, out float mass));
        Assert.AreEqual(1.25f, mass, 1e-5f);
        Assert.AreEqual(ChargeRules.MaxBlastChips, ChargeRules.BlastChips(50000, 1.25, out _));
        ChargeRules.BlastChips(3, 1e6, out float coarse);
        Assert.AreEqual(ChargeRules.BlastChipMaxMass, coarse, "a planet's voxel is no boulder of a chip");
        Assert.AreEqual(0, ChargeRules.BlastChips(0, 1.25, out _));
    }

    [Test] public void ASeamChargeSplitsAnythingButAPlanet()
    {
        Assert.IsTrue(ChargeRules.SeamWorksOn(5000));
        Assert.IsTrue(ChargeRules.SeamWorksOn(BigBodyLayout.MoonMinMass));
        Assert.IsFalse(ChargeRules.SeamWorksOn(BigBodyLayout.PlanetMinMass));
    }

    [Test] public void TheOozeBeamGrowsWithItsBlocks()
    {
        Assert.IsTrue(OozeRules.PaidInParts(156250f, 27), "a planet's voxel is paid as it melts");
        Assert.IsFalse(OozeRules.PaidInParts(1.25f, 1), "an asteroid's goes at once");
        Assert.Greater(OozeRules.LockRange(25f), OozeRules.Range + 20f);
        Assert.AreEqual(8f, OozeRules.ReachFor(1), 1e-4f);
        Assert.AreEqual(24f, OozeRules.ReachFor(27), 1e-3f);
        Assert.AreEqual(4f, OozeRules.RateFor(1));
        Assert.AreEqual(108f, OozeRules.RateFor(27));
        Assert.AreEqual(OozeRules.PowerPerBlockKW, PartDef.Of(PartKind.OozeBeam).PowerUse);
    }

    [Test] public void TheOozeBeamIsAHotElectronicsPartOnTheMiningPage()
    {
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(PartKind.OozeBeam));
        Assert.Greater(PartHeat.WorkKW(PartKind.OozeBeam), 0f);
        Assert.AreEqual("Mining", PalettePages.Get(PalettePages.PageOf(PartKind.OozeBeam)).Name);
    }
}
