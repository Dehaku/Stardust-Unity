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
    public void AnchoredDragIsHeavyAndPositive()
    {
        Assert.Greater(AnchorRules.LinearDrag, 0f);
        Assert.Greater(AnchorRules.AngularDrag, 0f);
        // a 2 m/s bump at drag 3 travels about speed / drag, well under a metre
        Assert.Less(2f / AnchorRules.LinearDrag, 1f);
    }
}
