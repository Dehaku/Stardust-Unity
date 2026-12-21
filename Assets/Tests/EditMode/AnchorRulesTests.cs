using NUnit.Framework;

public class AnchorRulesTests
{
    [Test]
    public void OnlyAStillFreeShipWithAGrinderCanAnchor()
    {
        Assert.IsNull(AnchorRules.Refusal(true, false, false, 0.3f, 0.05f));
        Assert.IsNotNull(AnchorRules.Refusal(false, false, false, 0f, 0f), "no grinder");
        Assert.IsNotNull(AnchorRules.Refusal(true, true, false, 0f, 0f), "docked to another ship");
        Assert.IsNotNull(AnchorRules.Refusal(true, false, true, 0f, 0f), "jumping");
        Assert.IsNotNull(AnchorRules.Refusal(true, false, false, AnchorRules.MaxSpeed + 0.5f, 0f), "too fast");
        Assert.IsNotNull(AnchorRules.Refusal(true, false, false, 0f, AnchorRules.MaxSpin + 0.1f), "turning");
        Assert.IsNotNull(AnchorRules.Refusal(true, false, false, float.NaN, 0f));
    }

    [Test]
    public void AnchoredGrindsTwiceAsFast()
    {
        Assert.AreEqual(2f, AnchorRules.RateFactor(true));
        Assert.AreEqual(1f, AnchorRules.RateFactor(false));
    }

    [Test]
    public void CorrectionReturnsTheShipInOneStepButNeverFasterThanTheCap()
    {
        Vec3 small = AnchorRules.Correction(new Vec3(0.01f, 0f, 0f), 0.02f);
        Assert.AreEqual(0.5f, small.X, 1e-4f);
        Vec3 big = AnchorRules.Correction(new Vec3(0f, 10f, 0f), 0.02f);
        Assert.AreEqual(AnchorRules.MaxCorrection, big.Magnitude, 1e-3f);
        Assert.AreEqual(0f, AnchorRules.Correction(new Vec3(1f, 0f, 0f), 0f).Magnitude);
    }
}
