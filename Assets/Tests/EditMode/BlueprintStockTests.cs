using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Quest stations sell the blueprints and Trade stations none (BlueprintStock, TradeRules, StationBook), and what stations are called (StationNames).</summary>
public class BlueprintStockTests
{
    static List<StockOffer> Quest(long id) => BlueprintStock.Generate(id, id == 0 ? "h:Quest Station" : "g" + id);

    [Test]
    public void TradeStationsNeverSellABlueprintAndKeepThreeLockedSlots()
    {
        for (long id = 0; id <= 2000; id++)
        {
            List<StockOffer> offers = TradeRules.Generate(id, id == 0 ? "h:Trade Station" : "g" + id);
            Assert.IsFalse(offers.Exists(o => o.Kind == StockKind.Blueprint), "station " + id);
            for (int slot = 0; slot < TradeRules.LockedSlots; slot++) Assert.AreEqual(1, offers.FindAll(o => o.Lock == slot).Count, "station " + id + " slot " + slot);
            StockOffer first = offers.Find(o => o.Lock == 0);
            Assert.AreEqual(StockKind.Part, first.Kind);
            Assert.GreaterOrEqual(first.Tier, 3);
        }
    }

    [Test]
    public void EveryQuestStationSellsTheFirstBlueprintsANewPlayerNeeds()
    {
        for (long id = 0; id <= 2000; id++)
        {
            List<StockOffer> offers = Quest(id);
            foreach (PartKind kind in new[] { PartKind.Fabricator, PartKind.Assembler, PartKind.Thruster, PartKind.Battery, PartKind.StorageBay })
                Assert.IsTrue(offers.Exists(o => o.Part == kind && o.Tier == 1 && o.Lock < 0), kind + " at station " + id);
        }
    }

    [Test]
    public void AQuestStationsStockIsRightAndTheSameEveryTime()
    {
        int warp = 0;
        for (long id = 0; id <= 2000; id++)
        {
            List<StockOffer> offers = Quest(id), again = Quest(id);
            Assert.AreEqual(offers.Count, again.Count);
            int open = 0;
            var keys = new HashSet<string>();
            for (int i = 0; i < offers.Count; i++)
            {
                StockOffer o = offers[i];
                Assert.AreEqual(o.Key, again[i].Key);
                Assert.IsTrue(keys.Add(o.Key), "no line twice: " + o.Key);
                Assert.AreEqual(StockKind.Blueprint, o.Kind);
                Assert.IsTrue(PartRecipes.CanMake(o.Part), o.Part + " can be made");
                PartDef def = PartDef.Of(o.Part);
                Assert.IsFalse(def.EngineUnlock || def.Findable || o.Part == PartKind.Cockpit, o.Part + " is never sold");
                Assert.That(o.Tier, Is.InRange(1, def.MaxTier));
                Assert.IsFalse(o.Part == PartKind.Hull && o.Tier <= 3, "a new game owns those");
                if (o.Part == PartKind.WarpDrive) { warp++; Assert.AreEqual(1, o.Tier); Assert.AreNotEqual(0, id, "never at the home station"); }
                if (o.Lock < 0) open++;
            }
            if (id != 0) Assert.That(open, Is.InRange(8, 12), "open lines at station " + id);
            for (int slot = 0; slot < TradeRules.LockedSlots; slot++)
            {
                List<StockOffer> locked = offers.FindAll(o => o.Lock == slot);
                Assert.AreEqual(1, locked.Count, "station " + id + " slot " + slot);
                Assert.AreEqual(BlueprintStock.FirstLockedTier + slot, locked[0].Tier);
            }
        }
        Assert.That(warp / 2000.0, Is.InRange(0.2, 0.3));
    }

    [Test]
    public void ABlueprintCostsTenTimesThePartAndIsNeverUsedUp()
    {
        StationTrade shop = new StationBook().BlueprintShopOf("h:Quest Station", 0);
        foreach (StockOffer o in shop.Offers) Assert.AreEqual(PartShop.BuyPrice(o.Part, o.Tier) * 10, Blueprints.Price(o.Part, o.Tier));
        var one = new PlayerState(credits: 10000000);
        Assert.AreEqual(ShopResult.Ok, one.Blueprints.Buy(one, PartKind.Battery, 1, shop));
        Assert.AreEqual(ShopResult.NotForSale, one.Blueprints.Buy(one, PartKind.Battery, 1, shop), "owned");
        Assert.IsTrue(shop.SellsBlueprint(PartKind.Battery, 1), "still on the list");
    }

    [Test]
    public void StandingOpensTheLockedBlueprintsAndIsSaved()
    {
        var book = new StationBook();
        StationTrade shop = book.BlueprintShopOf("g42", 42);
        StockOffer locked = shop.LockedOffer(0);
        var state = new PlayerState(credits: 100000000);
        Assert.AreEqual(ShopResult.OutOfStock, state.Blueprints.Buy(state, locked.Part, locked.Tier, shop), "still locked");
        shop.AddTraded(TradeRules.UnlockMass[2]);
        Assert.AreEqual(0, shop.UnlockedSlots, "Mass opens nothing at a Quest station");
        Assert.AreEqual(StandingRules.SlotLevels[0], book.AddStanding("g42", 3));
        Assert.AreEqual(1, shop.UnlockedSlots, "at once");
        var again = new StationBook();
        again.Apply(book.ToData());
        StationTrade back = again.BlueprintShopOf("g42", 42);
        Assert.AreEqual(1, back.UnlockedSlots);
        Assert.AreEqual(ShopResult.Ok, state.Blueprints.Buy(state, locked.Part, locked.Tier, back));
        Assert.AreEqual(0, again.ToData().trade.Length, "a Quest station's shop isn't a Trade station");
        again.Apply(null);
        Assert.AreEqual(0, again.ToData().blueprintShops.Length);
    }

    [Test]
    public void AnOldSavesBlueprintStockVanishesAndTheRestStays()
    {
        var old = new StationBookData
        {
            trade = new[]
            {
                new TradeStationData
                {
                    key = "g7", id = 7, credits = 100, creditTicks = StationBook.Now().Ticks, traded = 6000f,
                    stock = new[] { new TradeStockData { key = TradeRules.BlueprintKey(PartKind.Thruster, 2), qty = 1f }, new TradeStockData { key = TradeRules.MatterKey(Matter.Propellant), qty = 3f, ticks = StationBook.Now().Ticks } },
                },
            },
        };
        var book = new StationBook();
        book.Apply(old);
        StationTrade t = book.TradeOf("g7", 7);
        Assert.IsFalse(t.SellsBlueprint(PartKind.Thruster, 2));
        Assert.AreEqual(1, t.UnlockedSlots);
        foreach (TradeStockData s in t.ToData().stock) Assert.AreNotEqual('b', s.key[0]);
        Assert.IsNull(old.blueprintShops, "a save from before has none, and loads");
        Assert.AreEqual(0, book.BlueprintShopOf("g8", 8).UnlockedSlots);
    }

    [Test]
    public void TheMiningStationIsShownByItsNewNameAndSavedByItsOld()
    {
        Assert.AreEqual("Mining Station", StationNames.Shown("Cargo Station"));
        Assert.AreEqual("Trade Station", StationNames.Shown("Trade Station"));
        Assert.AreEqual("h:Cargo Station", StationBook.StationKey(0, StationNames.Saved("Mining Station")));
        Assert.AreEqual("h:Cargo Station", StationBook.StationKey(0, StationNames.Saved("Cargo Station")));
        Assert.AreEqual("Mining station", StationNames.Kind(StationRole.Cargo));
        Assert.AreEqual("Quest station", StationNames.Kind(StationRole.Quest));
    }
}
