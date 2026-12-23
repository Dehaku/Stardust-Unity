using System;
using NUnit.Framework;

/// <summary>Scrapping a part held as cargo: all of its recipe's matter, all or nothing, and never more than making it took.</summary>
public class PartScrapTests
{
    static BayNetwork Cargo(params float[] capacities)
    {
        var net = new BayNetwork();
        for (int i = 0; i < capacities.Length; i++)
            net.Add(new BayRef(1, new PartKey(new Int3(i, 0, 0), PartKind.StorageBay), new PartState(), capacities[i], new Vec3(i * 5f, 0, 0)));
        return net;
    }

    [Test]
    public void EveryPartWithARecipe_GivesBackJustWhatMakingItTakes()
    {
        foreach (PartKind kind in Enum.GetValues(typeof(PartKind)))
            for (int tier = 1; tier <= PartDef.Of(kind).MaxTier; tier++)
            {
                var part = new PartType(kind, tier);
                BayNetwork net = Cargo(part.Mass); // room for the part and nothing else
                Assert.IsTrue(net.DepositPart(part, 1, Vec3.Zero));
                ScrapResult result = PartScrap.Scrap(part, net, net, Vec3.Zero);
                if (!PartRecipes.CanMake(kind))
                {
                    Assert.AreEqual(ScrapResult.NoRecipe, result, part.Name);
                    Assert.AreEqual(1, net.PartCount(part), part.Name + " is kept");
                    continue;
                }
                Assert.AreEqual(ScrapResult.Ok, result, part.Name);
                Assert.AreEqual(0, net.PartCount(part), part.Name);
                for (int i = 0; i < MatterInfo.Count; i++)
                    Assert.AreEqual(PartRecipes.Needs(part, (Matter)i), net.Amount((Matter)i), part.Mass * 1e-3f, part.Name + ": " + (Matter)i);
            }
    }

    [Test]
    public void OnlyOneIsScrapped()
    {
        var hull = new PartType(PartKind.Hull, 1);
        BayNetwork net = Cargo(100f);
        net.DepositPart(hull, 3, Vec3.Zero);
        Assert.AreEqual(ScrapResult.Ok, PartScrap.Scrap(hull, net, net, Vec3.Zero));
        Assert.AreEqual(2, net.PartCount(hull));
        Assert.AreEqual(5f, net.Amount(Matter.TitaniumAlloy), 1e-3f);
        Assert.AreEqual(5f, net.Amount(Matter.CarbonFiber), 1e-3f);
        Assert.AreEqual(30f, net.Used, 1e-3f, "the cargo weighs the same");
    }

    [Test]
    public void APartBiggerThanAnyBay_SpreadsItsMatterOverThem()
    {
        var big = new PartType(PartKind.Hull, 2);
        BayNetwork net = Cargo(big.Mass * 0.4f, big.Mass * 0.6f);
        Assert.IsTrue(net.DepositPart(big, 1, Vec3.Zero));
        Assert.AreEqual(ScrapResult.Ok, PartScrap.Scrap(big, net, net, Vec3.Zero));
        Assert.AreEqual(big.Mass, net.Used, big.Mass * 1e-3f);
    }

    [Test]
    public void AnOverfullCargoRefuses_AndNothingChanges()
    {
        var hull = new PartType(PartKind.Hull, 1);
        BayNetwork net = Cargo(20f);
        net.Deposit(Matter.Iron, 15f, Vec3.Zero);
        net.DepositPart(hull, 1, Vec3.Zero, true); // a part taken off a ship goes in even when it doesn't fit
        Assert.AreEqual(5f, PartScrap.Over(net), 1e-3f);
        Assert.AreEqual(ScrapResult.NoRoom, PartScrap.Check(hull, net, net));
        Assert.AreEqual(ScrapResult.NoRoom, PartScrap.Scrap(hull, net, net, Vec3.Zero));
        Assert.AreEqual(1, net.PartCount(hull));
        Assert.AreEqual(15f, net.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(0f, net.Amount(Matter.TitaniumAlloy));
        net.Take(Matter.Iron, 5f);
        Assert.AreEqual(ScrapResult.Ok, PartScrap.Scrap(hull, net, net, Vec3.Zero), "with the room back it goes");
    }

    [Test]
    public void NoneHeld_IsRefused()
    {
        BayNetwork net = Cargo(100f);
        Assert.AreEqual(ScrapResult.NoneHeld, PartScrap.Scrap(new PartType(PartKind.Hull, 1), net, net, Vec3.Zero));
        Assert.IsTrue(net.IsEmpty);
    }

    [Test]
    public void ReturnsText_NamesTheMatter()
    {
        Assert.AreEqual("5 " + MatterInfo.DisplayName(Matter.TitaniumAlloy) + ", 5 " + MatterInfo.DisplayName(Matter.CarbonFiber), PartScrap.ReturnsText(new PartType(PartKind.Hull, 1)));
        Assert.AreEqual("15 " + MatterInfo.DisplayName(Matter.TitaniumAlloy) + ", 15 " + MatterInfo.DisplayName(Matter.CarbonFiber), PartScrap.ReturnsText(new PartType(PartKind.Hull, 1), 3), "for three");
    }
}
