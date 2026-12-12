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
}
