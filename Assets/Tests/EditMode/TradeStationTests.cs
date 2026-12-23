using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Trade station limits: the credit pool and its refill, the limited stock, the 3 locked slots, and every way of selling respecting the pool.</summary>
public class TradeStationTests
{
    DateTime clock;
    Func<DateTime> oldNow;

    [SetUp]
    public void SetUp()
    {
        oldNow = StationBook.Now;
        clock = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        StationBook.Now = () => clock;
    }

    [TearDown]
    public void TearDown() => StationBook.Now = oldNow;

    static StationTrade Home() => new StationBook().TradeOf("h:Home", 0);
    static StationTrade Generated(long id) => new StationBook().TradeOf("g" + id, id);

    // ------------------------------------------------------------------ the pool

    [Test]
    public void ThePoolStartsFullAtThePlaceholderSizes()
    {
        Assert.AreEqual(20000, Home().CreditMax);
        Assert.AreEqual(20000, Home().Credits);
        for (long id = 1; id <= 200; id++)
        {
            StationTrade t = Generated(id);
            Assert.GreaterOrEqual(t.CreditMax, TradeRules.MinCreditMax, "id " + id);
            Assert.LessOrEqual(t.CreditMax, TradeRules.MaxCreditMax, "id " + id);
            Assert.AreEqual(Generated(id).CreditMax, t.CreditMax, "the same for an id every time");
        }
    }

    [Test]
    public void ThePoolPaysOutAndRefillsOverAnHourEvenWhileTheGameIsClosed()
    {
        StationTrade t = Home();
        Assert.AreEqual(15000, t.Pay(15000));
        Assert.AreEqual(5000, t.Credits);
        Assert.AreEqual(5000, t.Pay(9999), "only what is left");
        Assert.AreEqual(0, t.Credits);
        clock = clock.AddMinutes(30);
        Assert.AreEqual(10000, t.Credits, 1, "half an hour refills half");
        clock = clock.AddMinutes(45);
        Assert.AreEqual(20000, t.Credits, "never past the maximum by refilling");
        Assert.AreEqual(0.0, t.SecondsUntilFull);
    }

    [Test]
    public void APlayersPurchasesFeedThePool()
    {
        StationTrade t = Home();
        t.Pay(20000);
        t.Earn(3000);
        Assert.AreEqual(3000, t.Credits);
        Assert.AreEqual(7000.0 / 20000.0 * 3600.0, t.SecondsUntilCredits(10000), 1.0);
    }

    // ------------------------------------------------------------------ the stock

    [Test]
    public void StockIsTheSameForAnIdAndHasThreeLockedSlots()
    {
        for (long id = 0; id <= 60; id++)
        {
            List<StockOffer> a = TradeRules.Generate(id, "h:Home"), b = TradeRules.Generate(id, "h:Home");
            Assert.AreEqual(a.Count, b.Count);
            var keys = new HashSet<string>();
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Key, b[i].Key);
                Assert.IsTrue(keys.Add(a[i].Key), "no line twice: " + a[i].Key);
                if (a[i].Kind != StockKind.Matter) Assert.IsFalse(PartDef.Of(a[i].Part).Findable, "found parts are never sold");
            }
            for (int slot = 0; slot < 3; slot++)
                Assert.AreEqual(1, a.FindAll(o => o.Lock == slot).Count, "id " + id + " slot " + slot);
        }
    }

    [Test]
    public void TheHomeStationAlwaysStocksWhatANewPlayerNeeds()
    {
        StationTrade t = Home();
        Assert.IsTrue(t.SellsPart(PartKind.Fabricator, 1));
        Assert.IsTrue(t.SellsPart(PartKind.Assembler, 1));
        Assert.Greater(t.PartsInStock(PartKind.Fabricator, 1), 0);
        Assert.Greater(t.PartsInStock(PartKind.Assembler, 1), 0);
        Assert.IsTrue(t.SellsMatter(Matter.Propellant));
        Assert.Greater(t.MatterInStock(Matter.Propellant), 0);
        foreach (Matter m in new[] { Matter.Hydrogen, Matter.Iron, Matter.Carbon, Matter.Silicon, Matter.Aluminum, Matter.Oxygen })
            Assert.IsTrue(t.SellsMatter(m), m.ToString());
        Assert.IsFalse(t.SellsMatter(Matter.Gold), "a rare element isn't basic stock");
    }

    [Test]
    public void HigherTiersAreOfferedLessOften()
    {
        int t1 = 0, t2 = 0, t4 = 0;
        for (long id = 1; id <= 300; id++)
            foreach (StockOffer o in TradeRules.Generate(id, "g" + id))
            {
                if (o.Kind != StockKind.Part || o.Lock >= 0) continue;
                if (o.Tier == 1) t1++; else if (o.Tier == 2) t2++; else if (o.Tier == 4) t4++;
            }
        Assert.Greater(t1, t2);
        Assert.Greater(t2, t4);
    }

    [Test]
    public void BuyingAPartTakesStockAndRestocksOverTime()
    {
        StationTrade t = Home();
        var state = new PlayerState(credits: 1000000);
        int stock = t.PartsInStock(PartKind.Fabricator, 1);
        Assert.AreEqual(ShopResult.Ok, PartShop.Buy(state, PartKind.Fabricator, 1, t));
        Assert.AreEqual(stock - 1, t.PartsInStock(PartKind.Fabricator, 1));
        Assert.AreEqual(1, state.Parts.Count(PartKind.Fabricator, 1));
        int guard = 0;
        while (PartShop.Buy(state, PartKind.Fabricator, 1, t) == ShopResult.Ok && guard++ < 50) { }
        Assert.AreEqual(0, t.PartsInStock(PartKind.Fabricator, 1));
        Assert.AreEqual(ShopResult.OutOfStock, PartShop.Buy(state, PartKind.Fabricator, 1, t));
        Assert.Greater(t.SecondsToPart(PartKind.Fabricator, 1), 0.0);
        clock = clock.AddMinutes(31);
        Assert.AreEqual(stock, t.PartsInStock(PartKind.Fabricator, 1), "back to full after the restock time");
    }

    [Test]
    public void APartTheStationDoesntSellCantBeBought()
    {
        var state = new PlayerState(credits: 1000000);
        Assert.AreEqual(ShopResult.OutOfStock, PartShop.Buy(state, PartKind.Hyperdrive, 9, Home()));
        Assert.AreEqual(1000000, state.Credits);
    }

    [Test]
    public void ThePartShopPaysFromThePool()
    {
        StationTrade t = Home();
        t.Pay(20000);
        var state = new PlayerState(credits: 0);
        state.Parts.Give(PartKind.Fabricator, 1, 1);
        int value = PartShop.SellValue(PartKind.Fabricator);
        Assert.AreEqual(ShopResult.StationBroke, PartShop.Sell(state, PartKind.Fabricator, Economy.StationBuyRate, 1, t));
        Assert.AreEqual(1, state.Parts.Count(PartKind.Fabricator, 1), "kept");
        t.Earn(value);
        Assert.AreEqual(ShopResult.Ok, PartShop.Sell(state, PartKind.Fabricator, Economy.StationBuyRate, 1, t));
        Assert.AreEqual(value, state.Credits);
        Assert.AreEqual(0, t.Credits);
    }

    [Test]
    public void MatterIsLimitedToStockAndSoldMatterJoinsIt()
    {
        StationTrade t = Home();
        var state = new PlayerState(credits: 10000000);
        var hold = new ShipStorage(100000f);
        int stock = t.MatterInStock(Matter.Iron);
        Assert.AreEqual(ShopResult.Ok, MatterShop.Buy(state, hold, Matter.Iron, stock + 500f, out float bought, trade: t));
        Assert.AreEqual(stock, bought, 1e-3f, "no more than it has");
        Assert.AreEqual(0, t.MatterInStock(Matter.Iron));
        Assert.AreEqual(ShopResult.OutOfStock, MatterShop.Buy(state, hold, Matter.Iron, 10f, out _, trade: t));
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)Matter.Iron] = 40f;
        CargoSale.Sell(amounts, state, Economy.StationBuyRate, t);
        Assert.AreEqual(40, t.MatterInStock(Matter.Iron), "sold matter can be bought back");
        // A big sale of matter in stock stops at the cap.
        var big = new float[ShipStorage.MatterCount];
        big[(int)Matter.Iron] = 100000f;
        CargoSale.Sell(big, state, Economy.StationBuyRate, t);
        Assert.LessOrEqual(t.MatterInStock(Matter.Iron), (int)TradeRules.SoldMatterCap);
    }

    // ------------------------------------------------------------------ selling

    [Test]
    public void ASaleBiggerThanThePoolSellsOnlyWhatThePoolCoversAndKeepsTheRest()
    {
        StationTrade t = Home();
        t.Pay(20000 - 1240);                       // 1,240 cr left
        var state = new PlayerState(credits: 0);
        var cargo = new ShipStorage(10000f);
        cargo.Add(Matter.Gold, 100f);              // 100 x 30 x 0.8 = 2,400
        cargo.Add(Matter.Iron, 700f);              // 560
        SaleReceipt r = state.SellAll(cargo, Economy.StationBuyRate, t);
        Assert.IsTrue(r.PoolShort);
        Assert.AreEqual(1240, r.TotalCredits);
        Assert.AreEqual(1240, state.Credits);
        Assert.AreEqual(2960, r.CreditsAsked);
        Assert.AreEqual(0, t.Credits);
        Assert.AreEqual(Matter.Gold, r.Lines[0].Matter, "the most valuable first");
        Assert.AreEqual(100f - r.Lines[0].Mass, cargo.Amount(Matter.Gold), 0.01f, "what wasn't sold stays");
        Assert.AreEqual(700f, cargo.Amount(Matter.Iron), 0.01f);
        StringAssert.Contains("out of credits: sold 1,240 of 2,960 cr. Refills in", r.ShortNote);
        clock = clock.AddHours(1);
        SaleReceipt again = state.SellAll(cargo, Economy.StationBuyRate, t);
        Assert.IsFalse(again.PoolShort);
        Assert.IsTrue(cargo.IsEmpty);
        Assert.AreEqual(2960, state.Credits, 3);
    }

    [Test]
    public void AnEmptyPoolSellsNothing()
    {
        StationTrade t = Home();
        t.Pay(20000);
        var state = new PlayerState(credits: 0);
        var cargo = new ShipStorage(1000f);
        cargo.Add(Matter.Iron, 100f);
        SaleReceipt r = state.SellAll(cargo, Economy.StationBuyRate, t);
        Assert.IsTrue(r.IsEmpty);
        Assert.IsTrue(r.PoolShort);
        Assert.AreEqual(100f, cargo.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(80, PlayerState.QuoteSellAll(cargo, Economy.StationBuyRate), "unlimited quote");
        Assert.AreEqual(0, PlayerState.QuoteSellAll(cargo, Economy.StationBuyRate, t), "limited by the pool");
    }

    [Test]
    public void ASaleWithoutALedgerIsUnlimitedAsBefore()
    {
        var state = new PlayerState(credits: 0);
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)Matter.Gold] = 100000f;
        SaleReceipt r = CargoSale.Sell(amounts, state);
        Assert.IsFalse(r.PoolShort);
        Assert.AreEqual(2400000, state.Credits);
        Assert.AreEqual(0f, amounts[(int)Matter.Gold]);
    }

    [Test]
    public void ADronesAmountsKeepWhatTheStationCouldntPayFor()
    {
        StationTrade t = Home();
        t.Pay(20000 - 400);
        var state = new PlayerState(credits: 0);
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)Matter.Iron] = 1000f;       // 800 cr
        Assert.AreEqual(400, CargoSale.Quote(amounts, Economy.StationBuyRate, t));
        SaleReceipt r = CargoSale.Sell(amounts, state, Economy.StationBuyRate, t);
        Assert.AreEqual(400, state.Credits);
        Assert.AreEqual(500f, amounts[(int)Matter.Iron], 1f);
        Assert.AreEqual(1000f, amounts[(int)Matter.Iron] + r.TotalMass, 0.05f, "nothing is lost");
    }

    // ------------------------------------------------------------------ locked slots

    [Test]
    public void LockedSlotsRevealOneByOneAsMassIsTraded()
    {
        StationTrade t = Home();
        Assert.AreEqual(0, t.UnlockedSlots);
        StockOffer first = t.LockedOffer(0);
        Assert.IsNotNull(first);
        Assert.AreEqual(5000f, t.MassToUnlock(0), 1e-3f);
        Assert.AreEqual(0, t.Available(first.Key), "locked: not for sale");
        t.AddTraded(1800f);
        Assert.AreEqual(3200f, t.MassToUnlock(0), 1e-3f);
        t.AddTraded(3200f);
        Assert.AreEqual(1, t.UnlockedSlots);
        Assert.Greater(t.Available(first.Key), 0);
        Assert.AreEqual(0, t.Available(t.LockedOffer(1).Key));
        t.AddTraded(20000f);
        Assert.AreEqual(2, t.UnlockedSlots);
        t.AddTraded(75000f);
        Assert.AreEqual(3, t.UnlockedSlots);
        Assert.AreEqual(0f, t.MassToUnlock(2));
    }

    [Test]
    public void SellingAndBuyingBothCountTowardTheLockedSlots()
    {
        StationTrade t = Home();
        var state = new PlayerState(credits: 1000000);
        var cargo = new ShipStorage(10000f);
        cargo.Add(Matter.Iron, 600f);
        state.SellAll(cargo, Economy.StationBuyRate, t);
        Assert.AreEqual(600f, t.TradedMass, 0.01f);
        MatterShop.Buy(state, new ShipStorage(10000f), Matter.Hydrogen, 300f, out float bought, trade: t);
        Assert.AreEqual(600f + bought, t.TradedMass, 0.01f);
    }

    [Test]
    public void ABlueprintIsSoldOnlyWhereTheStationHasIt()
    {
        StationTrade t = new StationBook().BlueprintShopOf("h:Quest", 0);
        var state = new PlayerState(credits: 10000000);
        PartKind kind = PartKind.Fabricator;
        Assert.IsTrue(PartRecipes.CanMake(kind));
        Assert.AreEqual(ShopResult.OutOfStock, state.Blueprints.Buy(state, kind, 1, Home()), "Trade stations sell none");
        Assert.IsTrue(t.SellsBlueprint(kind, 1));
        Assert.AreEqual(ShopResult.Ok, state.Blueprints.Buy(state, kind, 1, t));
        Assert.IsTrue(state.Blueprints.Has(kind, 1));
        Assert.AreEqual(10000000 - Blueprints.Price(kind, 1), state.Credits);
        Assert.AreEqual(ShopResult.OutOfStock, state.Blueprints.Buy(state, kind, 4, t), "not in this station's stock");
    }

    // ------------------------------------------------------------------ saving

    [Test]
    public void TheBookSavesPoolStockAndProgressAndTheClockKeepsRunning()
    {
        var book = new StationBook();
        StationTrade t = book.TradeOf("g42", 42);
        t.Pay(t.CreditMax);
        t.AddTraded(6000f);
        var state = new PlayerState(credits: 100000);
        int before = t.MatterInStock(Matter.Propellant);
        MatterShop.Buy(state, new ShipStorage(10000f), Matter.Propellant, 10f, out float bought, trade: t);
        StationBookData data = book.ToData();
        var again = new StationBook();
        again.Apply(data);
        clock = clock.AddMinutes(30);
        StationTrade u = again.TradeOf("g42", 42);
        int spent = 100000 - state.Credits; // the Propellant bought joined the pool
        Assert.AreEqual(u.CreditMax / 2 + spent, u.Credits, 2, "half an hour after the save, plus what the purchase paid in");
        Assert.AreEqual(6000f + bought, u.TradedMass, 0.01f);
        Assert.AreEqual(1, u.UnlockedSlots);
        Assert.Less(u.MatterInStock(Matter.Propellant), before + 1);
        again.Apply(null);
        Assert.AreEqual(0, again.ToData().trade.Length);
    }

    [Test]
    public void DurationReadsAsShortText()
    {
        Assert.AreEqual("less than a minute", TradeRules.Duration(0));
        Assert.AreEqual("18 min", TradeRules.Duration(18 * 60 - 10));
        Assert.AreEqual("1 h 5 min", TradeRules.Duration(65 * 60));
        Assert.AreEqual("2 h", TradeRules.Duration(7200));
    }
}
