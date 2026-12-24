using NUnit.Framework;
using UnityEngine;

public class PartEconomyTests
{
    [Test]
    public void Inventory_TakeGiveAndRefuse()
    {
        var inv = new PartInventory();
        Assert.AreEqual(0, inv.Count(PartKind.Thruster));
        Assert.IsFalse(inv.TryTake(PartKind.Thruster));
        inv.Give(PartKind.Thruster, 2);
        Assert.AreEqual(2, inv.Count(PartKind.Thruster));
        Assert.IsFalse(inv.TryTake(PartKind.Thruster, 3));
        Assert.AreEqual(2, inv.Count(PartKind.Thruster), "a refused take changes nothing");
        Assert.IsTrue(inv.TryTake(PartKind.Thruster));
        Assert.AreEqual(1, inv.Count(PartKind.Thruster));
        Assert.AreEqual(1, inv.Total);
    }

    [Test]
    public void Inventory_RaisesChangedOnlyOnChange()
    {
        var inv = new PartInventory();
        int changes = 0;
        inv.Changed += () => changes++;
        inv.TryTake(PartKind.Hull);
        Assert.AreEqual(0, changes);
        inv.Give(PartKind.Hull);
        inv.TryTake(PartKind.Hull);
        Assert.AreEqual(2, changes);
    }

    [Test]
    public void NewGame_Has100CreditsAndNothingElse()
    {
        var state = new PlayerState();
        Assert.AreEqual(100, state.Credits);
        Assert.AreEqual(0, state.Parts.Total);
    }

    [Test]
    public void Buy_PaysFullPriceAndStoresThePart()
    {
        var state = new PlayerState();
        int price = PartShop.BuyPrice(PartKind.Thruster);
        Assert.AreEqual(ShopResult.Ok, PartShop.Buy(state, PartKind.Thruster));
        Assert.AreEqual(100 - price, state.Credits);
        Assert.AreEqual(1, state.Parts.Count(PartKind.Thruster));
    }

    [Test]
    public void Buy_RefusedWhenTooPoor()
    {
        var state = new PlayerState(credits: 1);
        Assert.AreEqual(ShopResult.CannotAfford, PartShop.Buy(state, PartKind.BuilderBay));
        Assert.AreEqual(1, state.Credits);
        Assert.AreEqual(0, state.Parts.Total);
    }

    [Test]
    public void Sell_PaysTheBuyRateAndRefusesWhenNoneOwned()
    {
        var state = new PlayerState();
        Assert.AreEqual(ShopResult.NoneOwned, PartShop.Sell(state, PartKind.Hull));
        Assert.AreEqual(100, state.Credits);
        state.Parts.Give(PartKind.Hull);
        Assert.AreEqual(ShopResult.Ok, PartShop.Sell(state, PartKind.Hull));
        Assert.AreEqual(100 + PartShop.SellValue(PartKind.Hull), state.Credits);
        Assert.AreEqual(0, state.Parts.Count(PartKind.Hull));
    }

    [Test]
    public void Prices_AreWholeCreditsAndSellIsBelowBuy()
    {
        foreach (PartDef def in PartDef.All)
        {
            Assert.GreaterOrEqual(PartShop.BuyPrice(def.Kind), 1);
            Assert.LessOrEqual(PartShop.SellValue(def.Kind), PartShop.BuyPrice(def.Kind));
        }
        Assert.AreEqual(Economy.Credits(PartDef.Of(PartKind.BuilderBay).Price * Economy.StationBuyRate), PartShop.SellValue(PartKind.BuilderBay));
    }

    [Test]
    public void SaveData_RoundTripsThroughJson()
    {
        var state = new PlayerState();
        state.AddCredits(250);
        state.Parts.Give(PartKind.Grinder);
        state.Parts.Give(PartKind.Hull, 4);
        state.GalaxySeed = 123456789012L;

        string json = JsonUtility.ToJson(state.ToData());
        var loaded = new PlayerState();
        loaded.Apply(JsonUtility.FromJson<PlayerData>(json));

        Assert.AreEqual(250 + Economy.StartingCredits, loaded.Credits);
        Assert.AreEqual(1, loaded.Parts.Count(PartKind.Grinder));
        Assert.AreEqual(4, loaded.Parts.Count(PartKind.Hull));
        Assert.AreEqual(123456789012L, loaded.GalaxySeed);

    }

    [Test]
    public void ShipCargoIsKeptBeyondAShrunkenCapacityThroughTheShipSave()
    {
        VesselRecord big = new VesselRecord(1, "Big", StarterFleet.TestVessel());
        ShipPart bay = big.Design.Find(PartKind.StorageBay);
        Assert.IsNotNull(bay);
        big.Parts.Get(bay).SetAmount(Matter.Iron, 800f); // more than the bay holds (500)
        VesselRecord back = ShipsSave.ShipFromData(ShipsSave.ShipToData(big), out _);
        Assert.AreEqual(800f, back.SoloBays().Amount(Matter.Iron), 1e-3f, "what a bay held is kept even when it is over its capacity now");
        Assert.AreEqual(new VesselRecord(1, "x", StarterFleet.TestVessel()).SoloBays().Capacity, back.SoloBays().Capacity, 1e-3f, "the capacity is the design's, not the cargo's");
    }

    [Test]
    public void NewGame_ResetsEverything()
    {
        var state = new PlayerState();
        state.AddCredits(900);
        state.Parts.Give(PartKind.Battery);
        state.NewGame();
        Assert.AreEqual(Economy.StartingCredits, state.Credits);
        Assert.AreEqual(0, state.Parts.Total);
    }

    [Test]
    public void EveryPartCostsItsMaterialsTimesOneStep_SoBuyingToScrapNeverPays()
    {
        foreach (PartDef def in PartDef.All)
        {
            if (!PartRecipes.CanMake(def.Kind)) continue;
            for (int tier = 1; tier <= def.MaxTier; tier++)
            {
                var part = new PartType(def.Kind, tier);
                float matter = 0f;
                foreach (RecipePart p in PartRecipes.For(def.Kind)) matter += p.Share * part.Mass * Economy.BasePrice(p.Matter);
                Assert.AreEqual(matter * 1.2f, def.PriceAt(tier), matter * 1e-3f, part.Name);
                Assert.Less(matter * Economy.StationBuyRate, PartShop.BuyPrice(def.Kind, tier), part.Name + ": bought, scrapped and its matter sold");
            }
        }
    }

    /// <summary>The price of 1 Mass worked out from the elements up, apart from Economy: each step made is x 1.2, a rare material x 10 more.</summary>
    static double FromElements(Matter m)
    {
        if (!MatterInfo.Tradeable(m)) return 0.0; // Organic Goo: worth nothing
        Recipe r = MatterInfo.Group(m) == MatterGroup.Material ? Recipes.For(m) : null;
        if (r == null) return Economy.BasePrice(m); // an element or a natural material (tested against ECONOMY.md's table)
        double sum = 0.0;
        foreach (RecipePart p in r.Parts) sum += p.Share * FromElements(p.Matter);
        bool rare = m == Matter.Moovium || m == Matter.Gravitite || m == Matter.Helium3 || m == Matter.Cryonite || m == Matter.Neutronium || m == Matter.Voidglass;
        return sum * 1.2 * (rare ? 10.0 : 1.0);
    }

    [Test]
    public void EveryChainFromElementsToPartsFollowsTheFormulaAndTheTenTimesRarity()
    {
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            double want = FromElements((Matter)i);
            Assert.AreEqual(want, Economy.BasePrice((Matter)i), want * 1e-4 + 1e-6, ((Matter)i).ToString());
        }
        foreach (PartDef def in PartDef.All)
        {
            if (!PartRecipes.CanMake(def.Kind)) continue;
            double perMass = 0.0, shares = 0.0;
            foreach (RecipePart p in PartRecipes.For(def.Kind)) { perMass += p.Share * FromElements(p.Matter); shares += p.Share; }
            Assert.AreEqual(1.0, shares, 1e-5, def.Name + ": its shares make up its whole Mass");
            for (int tier = 1; tier <= def.MaxTier; tier++)
            {
                double want = perMass * 1.2 * def.MassAt(tier);
                Assert.AreEqual(want, def.PriceAt(tier), want * 1e-3, def.NameAt(tier));
            }
        }
    }

    [Test]
    public void SellingBackWhatYouBoughtLosesAFifth_AndOneStepOfMakingStillLoses()
    {
        foreach (PartDef def in PartDef.All)
        {
            if (!PartRecipes.CanMake(def.Kind)) continue;
            for (int tier = 1; tier <= def.MaxTier; tier++)
                Assert.AreEqual(def.PriceAt(tier) * 0.8f, PartShop.SellValue(def.Kind, tier: tier), 0.51f + def.PriceAt(tier) * 1e-4f, def.NameAt(tier));
        }
        foreach (Matter m in MatterShop.ForSale) Assert.Less(Economy.SellPrice(m), MatterShop.UnitPrice(m), m.ToString());
        Assert.Less(Economy.MadeMarkup * Economy.StationBuyRate, 1f, "one step of making, then selling: 0.96");
    }

    [Test]
    public void TheGeneratorsArePricedForTheirRealMass_AndTheTetherStaysCheap()
    {
        // Their blocks weigh 40 and 30, not 10; they were once priced as if 10, under what their matter is worth.
        Assert.AreEqual(3110, PartShop.BuyPrice(PartKind.FissionGenerator)); // 1,080 Mass x 2.4 x 1.2
        Assert.AreEqual(2131, PartShop.BuyPrice(PartKind.FusionGenerator));  // 810 Mass x 2.192 x 1.2
        Assert.AreEqual(22, PartShop.BuyPrice(PartKind.TowingTether));      // ordinary matter, not ECONOMY.md's Moovium (336)
    }

    [Test]
    public void AStationSellsAtTheFullPriceAndBuysAtEightTenths()
    {
        foreach (Matter m in MatterShop.ForSale)
        {
            Assert.AreEqual(Economy.BasePrice(m), MatterShop.UnitPrice(m), 1e-4f, m.ToString());
            Assert.AreEqual(Economy.BasePrice(m) * 0.8f, Economy.SellPrice(m), 1e-4f, m.ToString());
        }
    }
}
