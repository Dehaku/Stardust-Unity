using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Warp Drive's rules (WarpRules), Organic Goo, and where the Warp Drive is sold.</summary>
public class WarpRulesTests
{
    [Test] public void RangeIsTwentyFiveKmTimesFiveToTheTierLessOne()
    {
        Assert.AreEqual(25000.0, WarpRules.RangeMetres(1), 1e-6);
        Assert.AreEqual(125000.0, WarpRules.RangeMetres(2), 1e-6);
        Assert.AreEqual(625000.0, WarpRules.RangeMetres(3), 1e-6);
        Assert.AreEqual(3125000.0, WarpRules.RangeMetres(4), 1e-3);
        Assert.AreEqual(48828125000.0, WarpRules.RangeMetres(10), 1e-3);
        Assert.AreEqual(WarpRules.RangeMetres(1), WarpRules.RangeMetres(0), "tier clamps up");
        Assert.AreEqual(WarpRules.RangeMetres(10), WarpRules.RangeMetres(99), "tier clamps down");
    }

    [Test] public void TierForIsTheLowestTierThatReaches()
    {
        Assert.AreEqual(1, WarpRules.TierFor(0));
        Assert.AreEqual(1, WarpRules.TierFor(25000));
        Assert.AreEqual(2, WarpRules.TierFor(25001));
        Assert.AreEqual(2, WarpRules.TierFor(125000));
        Assert.AreEqual(3, WarpRules.TierFor(125001));
        Assert.AreEqual(3, WarpRules.TierFor(625000));
        Assert.AreEqual(10, WarpRules.TierFor(WarpRules.RangeMetres(10)));
        Assert.AreEqual(PartDef.TierCount + 1, WarpRules.TierFor(WarpRules.RangeMetres(10) * 2));
        Assert.IsTrue(WarpRules.InRange(125000, 2));
        Assert.IsFalse(WarpRules.InRange(125001, 2));
        Assert.IsTrue(WarpRules.InRange(0, 1));
    }

    [Test] public void StepsCountTheFiveTimesRanges()
    {
        Assert.AreEqual(0.0, WarpRules.Steps(0));
        Assert.AreEqual(0.0, WarpRules.Steps(-5));
        Assert.AreEqual(1.0, WarpRules.Steps(25000), 1e-9);
        Assert.AreEqual(1.0, WarpRules.Steps(1000), 1e-9, "a short warp still costs a whole step");
        Assert.AreEqual(2.0, WarpRules.Steps(125000), 1e-9);
        Assert.AreEqual(3.0, WarpRules.Steps(625000), 1e-9);
        Assert.AreEqual(1.54, WarpRules.Steps(60000), 0.01);
    }

    [Test] public void MassFactorIsTheSquareRootOfMassOverTheReferenceWithAFloor()
    {
        Assert.AreEqual(1.0, WarpRules.MassFactor(WarpRules.ReferenceMass), 1e-9);
        Assert.AreEqual(2.0, WarpRules.MassFactor(WarpRules.ReferenceMass * 4), 1e-9);
        Assert.AreEqual(WarpRules.MinMassFactor, WarpRules.MassFactor(1), 1e-9);
        Assert.AreEqual(WarpRules.MinMassFactor, WarpRules.MassFactor(-10), 1e-9);
    }

    [Test] public void ChargeEnergyAndSecondsFollowTheDesign()
    {
        double mass = WarpRules.ReferenceMass;
        Assert.AreEqual(6000.0, WarpRules.ChargeEnergyKJ(25000, mass), 1e-6);
        Assert.AreEqual(12000.0, WarpRules.ChargeEnergyKJ(125000, mass), 1e-6);
        Assert.AreEqual(24000.0, WarpRules.ChargeEnergyKJ(125000, mass * 4), 1e-6);
        Assert.AreEqual(WarpRules.BrakeEnergyKJ, WarpRules.ChargeEnergyKJ(0, mass));
        Assert.AreEqual(1000f, WarpRules.ChargeRateKW(1));
        Assert.AreEqual(3000f, WarpRules.ChargeRateKW(3));
        Assert.AreEqual(1000f, WarpRules.ChargeRateKW(0), "at least one tier");
        // A tier N drive jumping its full range on a reference ship takes 6 s.
        for (int tier = 1; tier <= PartDef.TierCount; tier++)
            Assert.AreEqual(6.0, WarpRules.ChargeSeconds(WarpRules.RangeMetres(tier), mass, tier), 1e-6, "tier " + tier);
        Assert.AreEqual(WarpRules.BrakeChargeSeconds, WarpRules.ChargeSeconds(0, mass, 1));
        Assert.AreEqual(3.0, WarpRules.ChargeSeconds(25000, mass, 2), 1e-6, "two tier 1 drives share the charge");
    }

    [Test] public void DescribeWritesKilometres()
    {
        Assert.AreEqual("0 km", WarpRules.Describe(0));
        Assert.AreEqual("25 km", WarpRules.Describe(25000));
        Assert.AreEqual("3,125 km", WarpRules.Describe(3125000));
        Assert.AreEqual("1.2 km", WarpRules.Describe(1200));
    }

    // ------------------------------------------------------------------ the part

    [Test] public void TheWarpDriveIsALargeHighHeatElectronicsPartOnTheHyperdrivesPage()
    {
        PartDef d = PartDef.Of(PartKind.WarpDrive);
        Assert.AreEqual(new Int3(5, 5, 5), d.Size);
        Assert.AreEqual(23388f, d.Price, 1f);
        Assert.AreEqual(30f, d.BuildSeconds);
        Assert.AreEqual(PartDef.WarpDrivePowerUse, d.PowerUse);
        Assert.AreEqual(1000f, PartDef.WarpDrivePowerUse);
        Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(PartKind.WarpDrive));
        Assert.AreEqual(PartHeat.HighKW, PartHeat.WorkKW(PartKind.WarpDrive));
        Assert.AreEqual(PalettePages.PageOf(PartKind.Hyperdrive), PalettePages.PageOf(PartKind.WarpDrive));
        Assert.AreEqual((int)PartKind.CryoniteProducer + 1, (int)PartKind.WarpDrive, "appended after the producers: saves store parts by index");
        Assert.AreEqual(5f, d.UseScaleAt(5), "power and heat grow with the tier only");
        Assert.AreEqual(WarpRules.HeatKW(3), PartHeat.WorkKW(PartKind.WarpDrive) * d.UseScaleAt(3), 1e-4f);
        CollectionAssert.AreEquivalent(new[] { Matter.Moovium, Matter.SuperconductorCoil }, RecipeMatter(PartKind.WarpDrive));
        Assert.IsTrue(PartRecipes.CanMake(PartKind.WarpDrive));
    }

    static List<Matter> RecipeMatter(PartKind kind)
    {
        var list = new List<Matter>();
        foreach (RecipePart p in PartRecipes.For(kind)) list.Add(p.Matter);
        return list;
    }

    [Test] public void TheWarpDriveFactsMentionRangeAndGoo()
    {
        string text = PartFacts.Lines(PartKind.WarpDrive, 2);
        StringAssert.Contains("125 km", text);
        StringAssert.Contains("Organic Goo", text);
        StringAssert.Contains("Warp Brake", text);
        StringAssert.Contains("Organic Goo", PartFacts.Lines(PartKind.OozeBeam, 1));
    }

    // ------------------------------------------------------------------ Organic Goo

    [Test] public void ConvertingToGooTakesOnePercentOfEverythingAndKeepsTheMass()
    {
        var store = new ShipStorage(10000f);
        store.Add(Matter.Iron, 1000f);
        store.Add(Matter.Propellant, 500f);
        store.Add(Matter.Gold, 200f);
        store.Add(Matter.OrganicGoo, 100f);
        float used = store.Used;
        float made = WarpRules.ConvertToGoo(store);
        Assert.AreEqual(10f + 5f + 2f, made, 1e-3f);
        Assert.AreEqual(990f, store.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(495f, store.Amount(Matter.Propellant), 1e-3f, "Propellant converts too");
        Assert.AreEqual(198f, store.Amount(Matter.Gold), 1e-3f);
        Assert.AreEqual(117f, store.Amount(Matter.OrganicGoo), 1e-3f, "Goo itself is untouched");
        Assert.AreEqual(used, store.Used, 1e-2f, "Mass is conserved");
        Assert.AreEqual(0f, WarpRules.ConvertToGoo(new ShipStorage(100f)));
        Assert.AreEqual(0f, WarpRules.ConvertToGoo(null));
    }

    [Test] public void ConvertingAFullHoldStillWorks()
    {
        var store = new ShipStorage(100f);
        store.Add(Matter.Iron, 100f);
        Assert.AreEqual(1f, WarpRules.ConvertToGoo(store), 1e-3f);
        Assert.AreEqual(1f, store.Amount(Matter.OrganicGoo), 1e-3f);
    }

    [Test] public void OrganicGooIsUntradeableEverywhere()
    {
        Matter goo = Matter.OrganicGoo;
        Assert.IsFalse(MatterInfo.Tradeable(goo));
        Assert.IsTrue(MatterInfo.Tradeable(Matter.Iron));
        Assert.IsTrue(MatterInfo.Tradeable(Matter.Moovium));
        Assert.AreEqual("Organic Goo", MatterInfo.DisplayName(goo));
        Assert.AreEqual(MatterGroup.Material, MatterInfo.Group(goo));
        Assert.AreEqual((int)Matter.Cryonite + 1, (int)goo, "appended last");
        Assert.AreEqual(0, Economy.SaleValue(goo, 1000f));
        Assert.IsFalse(MatterShop.IsForSale(goo));
        Assert.IsFalse(TradeRules.Stockable(goo));
        Assert.IsFalse(ExchangeRules.CanPayWith(goo));
        CollectionAssert.DoesNotContain((System.Collections.IEnumerable)MatterShop.ForSale, goo);

        // Selling the whole hold leaves the Goo in it.
        var store = new ShipStorage(1000f);
        store.Add(Matter.Iron, 100f);
        store.Add(goo, 50f);
        var player = new PlayerState();
        SaleReceipt receipt = player.SellAll(store);
        Assert.AreEqual(0f, store.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(50f, store.Amount(goo), 1e-3f, "no station buys it");
        foreach (SaleReceipt.Line line in receipt.Lines) Assert.AreNotEqual(goo, line.Matter);
    }

    [Test] public void NoStationEverStocksGoo()
    {
        for (long id = 0; id < 200; id++)
            foreach (StockOffer o in TradeRules.Generate(id, "s" + id))
                if (o.Kind == StockKind.Matter) Assert.AreNotEqual(Matter.OrganicGoo, o.Matter);
    }

    [Test] public void TheArchiveHasAGooPage()
    {
        string sources = string.Join("\n", Archive.Sources(Matter.OrganicGoo));
        StringAssert.Contains("It's terrifying...", sources);
        string uses = string.Join("\n", Archive.Uses(Matter.OrganicGoo));
        StringAssert.Contains("Ooze beam", uses);
        StringAssert.DoesNotContain("Sells for", uses);
    }

    [Test] public void TheOozeBeamNeedsGooAtAShareOfItsRecipe()
    {
        float goo = 0f, total = 0f;
        foreach (RecipePart p in PartRecipes.For(PartKind.OozeBeam)) { total += p.Share; if (p.Matter == Matter.OrganicGoo) goo = p.Share; }
        Assert.AreEqual(0.1f, goo, 1e-5f);
        Assert.AreEqual(1f, total, 1e-4f);
        Assert.AreEqual(0.1f, OozeRules.GooPerBlockPerSecond);
        Assert.AreEqual(0.1f, OozeRules.GooUse(1, 1f), 1e-6f);
        Assert.AreEqual(2.7f, OozeRules.GooUse(27, 1f), 1e-4f);
        Assert.AreEqual(0.5f, OozeRules.GooUse(10, 0.5f), 1e-5f);
        Assert.AreEqual(0f, OozeRules.GooUse(10, -1f));
    }

    // ------------------------------------------------------------------ positions

    [Test] public void StandOffStopsShortOfTheTargetOnTheLine()
    {
        GalacticPosition from = GalacticPosition.Zero;
        GalacticPosition target = GalacticPosition.FromMetres(new Double3(0, 0, 100000));
        GalacticPosition stop = WarpRules.StandOff(from, target, 300.0);
        Assert.AreEqual(300.0, GalacticPosition.Distance(stop, target), 1e-6);
        Assert.AreEqual(99700.0, (stop - from).Z, 1e-6);
        Assert.AreEqual(from, WarpRules.StandOff(from, target, 200000.0), "already closer than the stand-off: stay");
    }

    [Test] public void StandOffWorksAcrossSectors()
    {
        GalacticPosition from = new GalacticPosition(new Long3(0, 0, 0), new Double3(0, 0, 0));
        GalacticPosition target = new GalacticPosition(new Long3(0, 0, 50000000), new Double3(10, 0, 0));
        GalacticPosition stop = WarpRules.StandOff(from, target, 500.0);
        Assert.AreEqual(500.0, GalacticPosition.Distance(stop, target), 1e-3);
    }

    [Test] public void ClearOfPullsAnArrivalBackOutOfALockZone()
    {
        GalacticPosition from = GalacticPosition.Zero;
        var zone = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 50000)), 1000.0, 3000.0, LockKind.Planet);
        var zones = new List<LockZone> { zone };
        GalacticPosition inside = GalacticPosition.FromMetres(new Double3(0, 0, 49000)); // inside the zone (edge is at 46,000)
        Assert.Less(zone.Gap(inside), 0.0);
        GalacticPosition fixedAt = WarpRules.ClearOf(inside, from, zones);
        Assert.GreaterOrEqual(zone.Gap(fixedAt), 0.0);
        Assert.Less(zone.Gap(fixedAt), 50.0, "only just outside");
        Assert.AreEqual(0.0, fixedAt.Offset.X, 1e-6);
        // Outside already: unchanged. No zones: unchanged.
        GalacticPosition outside = GalacticPosition.FromMetres(new Double3(0, 0, 10000));
        Assert.AreEqual(outside, WarpRules.ClearOf(outside, from, zones));
        Assert.AreEqual(inside, WarpRules.ClearOf(inside, from, new List<LockZone>()));
    }

    [Test] public void ClearOfHandlesTwoZonesInARow()
    {
        var zones = new List<LockZone>
        {
            new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 50000)), 1000.0, 3000.0, LockKind.Planet),
            new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 44000)), 500.0, 1000.0, LockKind.Moon),
        };
        GalacticPosition at = WarpRules.ClearOf(GalacticPosition.FromMetres(new Double3(0, 0, 50000)), GalacticPosition.Zero, zones);
        foreach (LockZone z in zones) Assert.GreaterOrEqual(z.Gap(at), 0.0);
    }

    // ------------------------------------------------------------------ shops

    [Test] public void AboutOneStationInFourSellsTheWarpDriveAndNeverTheHome()
    {
        int stocking = 0, total = 400;
        for (long id = 1; id <= total; id++)
        {
            List<StockOffer> offers = TradeRules.Generate(id, "s" + id);
            bool has = false;
            foreach (StockOffer o in offers) if (o.Kind != StockKind.Matter && o.Part == PartKind.WarpDrive) has = true;
            if (has) stocking++;
        }
        Assert.That(stocking / (double)total, Is.InRange(0.18, 0.32), "stations with the Warp Drive: " + stocking + " of " + total);
        foreach (StockOffer o in TradeRules.Generate(0, "home")) Assert.IsFalse(o.Kind != StockKind.Matter && o.Part == PartKind.WarpDrive, "the home station never sells it");
    }

    [Test] public void AStationThatSellsItHasTiersOneToThreeAndTheFirstBlueprint()
    {
        bool found = false;
        for (long id = 1; id <= 100 && !found; id++)
        {
            List<StockOffer> offers = TradeRules.Generate(id, "s" + id);
            var tiers = new HashSet<int>();
            bool blueprint = false;
            foreach (StockOffer o in offers)
            {
                if (o.Kind == StockKind.Matter || o.Part != PartKind.WarpDrive) continue;
                Assert.AreEqual(-1, o.Lock, "open lines");
                if (o.Kind == StockKind.Part) tiers.Add(o.Tier);
                else { Assert.AreEqual(1, o.Tier); blueprint = true; }
            }
            if (tiers.Count == 0) continue;
            found = true;
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, tiers);
            Assert.IsTrue(blueprint);
        }
        Assert.IsTrue(found);
    }

    [Test] public void TheWarpDriveLinesComeLastSoNoOtherLineMoves()
    {
        for (long id = 1; id <= 100; id++)
        {
            List<StockOffer> offers = TradeRules.Generate(id, "s" + id);
            bool seenWarp = false;
            foreach (StockOffer o in offers)
            {
                bool warp = o.Kind != StockKind.Matter && o.Part == PartKind.WarpDrive;
                if (warp) seenWarp = true;
                else if (o.Kind == StockKind.Part && Conversions.IsConverter(o.Part)) continue; // added after it, in their own streams
                else Assert.IsFalse(seenWarp, "an ordinary line after a Warp Drive line");
            }
        }
    }

    [Test] public void TheStockIsTheSameEveryTime()
    {
        List<StockOffer> a = TradeRules.Generate(7, "s7"), b = TradeRules.Generate(7, "s7");
        Assert.AreEqual(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i].Key, b[i].Key);
    }
}
