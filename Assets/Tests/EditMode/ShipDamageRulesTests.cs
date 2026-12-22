using NUnit.Framework;

public class ShipDamageRulesTests
{
    [Test]
    public void ShipFlyingItselfOnHarvestTakesNoCollisionDamage()
    {
        Assert.IsFalse(ShipDamageRules.TakesCollisionDamage(true, true));
    }

    [Test]
    public void PilotedOrOtherOrdersStillTakeCollisionDamage()
    {
        Assert.IsTrue(ShipDamageRules.TakesCollisionDamage(true, false)); // harvest order, but the player flies it
        Assert.IsTrue(ShipDamageRules.TakesCollisionDamage(false, true)); // flying itself on another order
        Assert.IsTrue(ShipDamageRules.TakesCollisionDamage(false, false));
    }
}
