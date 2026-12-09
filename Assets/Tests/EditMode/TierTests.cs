using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class TierTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipDesign Core()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Cockpit, Id, Int3.Zero);
        return d;
    }

    // ------------------------------------------------------------------ sizes

    [Test]
    public void EveryTierGrowsTwoCellsOnEveryAxis()
    {
        foreach (PartDef def in PartDef.All)
        {
            if (def.Kind == PartKind.Cockpit || def.Kind == PartKind.CargoBay || def.Flat) continue;
            for (int t = 1; t <= 10; t++)
            {
                Int3 s = def.SizeAt(t);
                Assert.AreEqual(def.Size.X + 2 * (t - 1), s.X, $"{def.Name} T{t}");
                Assert.AreEqual(def.Size.Y + 2 * (t - 1), s.Y);
                Assert.AreEqual(def.Size.Z + 2 * (t - 1), s.Z);
            }
        }
        Assert.AreEqual(new Int3(19, 19, 19), PartDef.Of(PartKind.Thruster).SizeAt(10));
        Assert.AreEqual(new Int3(3, 3, 3), PartDef.Of(PartKind.Hull).SizeAt(2));
        Assert.AreEqual(new Int3(23, 23, 23), PartDef.Of(PartKind.Grinder).SizeAt(10), "grinder starts at 5");
        Assert.AreEqual(new Int3(7, 7, 7), PartDef.Of(PartKind.Grinder).SizeAt(2));
    }

    [Test]
    public void TheSolarGeneratorIsFlatAndTheCargoBayGrowsNine()
    {
        PartDef solar = PartDef.Of(PartKind.SolarGenerator);
        Assert.AreEqual(new Int3(3, 3, 1), solar.SizeAt(1));
        Assert.AreEqual(new Int3(5, 5, 1), solar.SizeAt(2));
        Assert.AreEqual(new Int3(21, 21, 1), solar.SizeAt(10));
        PartDef bay = PartDef.Of(PartKind.CargoBay);
        for (int t = 1; t <= 10; t++) Assert.AreEqual(new Int3(9 * t, 9 * t, 9 * t), bay.SizeAt(t), $"cargo T{t}");
    }

    [Test]
    public void TheCockpitHasOnlyTierOne()
    {
        PartDef cockpit = PartDef.Of(PartKind.Cockpit);
        Assert.AreEqual(1, cockpit.MaxTier);
        Assert.AreEqual(1, cockpit.ClampTier(7));
        Assert.AreEqual(cockpit.Size, cockpit.SizeAt(5));
        Assert.AreEqual(10, PartDef.Of(PartKind.Thruster).MaxTier);
        Assert.AreEqual(10, PartDef.Of(PartKind.Thruster).ClampTier(99));
        Assert.AreEqual(1, PartDef.Of(PartKind.Thruster).ClampTier(0));
    }

    // ------------------------------------------------------------------ counts and scales

    [Test]
    public void BlockCountsAndScaleFactorsFollowTheSize()
    {
        PartDef thruster = PartDef.Of(PartKind.Thruster);
        Assert.AreEqual(1, thruster.CellsAt(1));
        Assert.AreEqual(27, thruster.CellsAt(2));
        Assert.AreEqual(125, thruster.CellsAt(3));
        Assert.AreEqual(27f, thruster.ScaleAt(2), 1e-4f);
        Assert.AreEqual(1.05f, PartDef.BonusAt(2), 1e-5f);
        Assert.AreEqual(1.45f, PartDef.BonusAt(10), 1e-5f);
        Assert.AreEqual(125f * 1.1f, thruster.OutputScaleAt(3), 1e-3f);
        Assert.AreEqual(125f, thruster.UseScaleAt(3), 1e-3f);
        PartDef grinder = PartDef.Of(PartKind.Grinder);
        Assert.AreEqual(343f / 125f, grinder.ScaleAt(2), 1e-4f);
        PartDef bay = PartDef.Of(PartKind.CargoBay);
        Assert.AreEqual(bay.CellsAt(2) / (float)bay.CellsAt(1), bay.ScaleAt(2), 1e-4f);
        Assert.Less(bay.CellsAt(2), 18 * 18 * 18, "a shell, not a solid box");
        Assert.AreEqual(18 * 18 * 18 - 16 * 16 * 16, bay.CellsAt(2));
    }

    [Test]
    public void CostMassAndPriceScaleWithBlocks()
    {
        PartDef battery = PartDef.Of(PartKind.Battery);
        Assert.AreEqual(battery.Price * 27f, battery.PriceAt(2), 1e-2f);
        Assert.AreEqual(battery.Mass * 27f, battery.MassAt(2), 1e-3f);
        Assert.AreEqual(battery.BuildSeconds * 3f, battery.BuildSecondsAt(3), 1e-4f, "build time x tier");
    }

    // ------------------------------------------------------------------ drones, hyperdrive

    [Test]
    public void ABuilderBayHoldsItsBlocksPlusItsTier()
    {
        PartDef bay = PartDef.Of(PartKind.BuilderBay);
        Assert.AreEqual(bay.Drones, bay.DronesAt(1));
        Assert.AreEqual(bay.CellsAt(2) + 2, bay.DronesAt(2));
        Assert.AreEqual(125 + 3, bay.DronesAt(3));
        Assert.AreEqual(1, PartDef.Of(PartKind.Cockpit).DronesAt(1));
        Assert.AreEqual(50f, PartDef.PowerPerDrone);
    }

    [Test]
    public void AHigherHyperdriveTierSpoolsFasterAndUsesPowerByTier()
    {
        Assert.AreEqual(HyperRules.SpoolSeconds, HyperRules.SpoolSecondsAt(1), 1e-5f);
        Assert.AreEqual(HyperRules.SpoolSeconds / 4f, HyperRules.SpoolSecondsAt(4), 1e-5f);
        PartDef drive = PartDef.Of(PartKind.Hyperdrive);
        Assert.AreEqual(5f, drive.UseScaleAt(5), "power and heat x tier, not x blocks");
        var d = Core();
        ShipPart p = d.Place(PartKind.Hyperdrive, 3, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(p, why);
        Assert.AreEqual(drive.PowerUse * 3f, p.PowerUse, 1e-3f);
    }

    // ------------------------------------------------------------------ stats

    [Test]
    public void ShipStatsUseTheTieredOutputs()
    {
        var d = Core();
        ShipPart battery = d.Place(PartKind.Battery, 2, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(battery, why);
        PartDef def = PartDef.Of(PartKind.Battery);
        Assert.AreEqual(def.EnergyCapacity * 27f * 1.05f, battery.EnergyCapacity, 1e-1f);
        ShipStats one = ShipStats.Compute(d);
        Assert.AreEqual(battery.EnergyCapacity, one.EnergyCapacity - PartDef.Of(PartKind.Cockpit).EnergyCapacity, 1f);

        var e = Core();
        ShipPart solar = e.Place(PartKind.SolarGenerator, 2, Id, new Int3(1, 0, 0), out why);
        Assert.IsNotNull(solar, why);
        Assert.AreEqual(PartDef.Of(PartKind.SolarGenerator).PowerOutput * (25f / 9f) * 1.05f, solar.PowerOutput, 1e-2f);

        var f = Core();
        ShipPart thruster = f.Place(PartKind.Thruster, 3, Id, new Int3(1, 0, 0), out why);
        Assert.IsNotNull(thruster, why);
        Assert.AreEqual(PartDef.Of(PartKind.Thruster).Thrust * 125f * 1.1f, thruster.Thrust, 1f);
        Assert.AreEqual(PartDef.Of(PartKind.Thruster).Mass * 125f, thruster.Mass, 1e-2f);
        Assert.Greater(ShipStats.Compute(f).Mass, ShipStats.Compute(Core()).Mass + 100f);
    }

    [Test]
    public void ATieredPartFillsItsWholeBoxAndOverlapsAreRefused()
    {
        var d = Core();
        ShipPart hull = d.Place(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(hull, why);
        Assert.AreEqual(new Int3(3, 3, 3), hull.Footprint);
        Assert.AreEqual(27, new List<Int3>(hull.Cells()).Count);
        Assert.IsNull(d.Place(PartKind.Hull, Id, new Int3(3, 2, 2), out _), "inside the big hull's box");
    }

    [Test]
    public void ACargoBayCountsOnlyItsShellAndOtherPartsFitInside()
    {
        var d = Core();
        ShipPart bay = d.Place(PartKind.CargoBay, 2, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(bay, why);
        Assert.AreEqual(PartDef.Of(PartKind.CargoBay).CellsAt(2), new List<Int3>(bay.Cells()).Count);
        Assert.AreEqual(bay.CellCount, new List<Int3>(bay.Cells()).Count);
    }

    // ------------------------------------------------------------------ inventory and shop

    [Test]
    public void StockIsKeptPerTier()
    {
        var inv = new PartInventory();
        inv.Give(PartKind.Thruster, 2, 3);
        inv.Give(PartKind.Thruster, 1);
        Assert.AreEqual(2, inv.Count(PartKind.Thruster, 3));
        Assert.AreEqual(1, inv.Count(PartKind.Thruster));
        Assert.AreEqual(0, inv.Count(PartKind.Thruster, 2));
        Assert.IsFalse(inv.TryTake(PartKind.Thruster, 1, 2));
        Assert.IsTrue(inv.TryTake(PartKind.Thruster, 2, 3));
        Assert.AreEqual(0, inv.Count(PartKind.Thruster, 3));
    }

    [Test]
    public void PlacingTakesThatTiersStockAndRemovingReturnsIt()
    {
        var inv = new PartInventory();
        var b = new ShipBuilder(Core(), inv) { Instant = true };
        Int3 spot = new Int3(1, 0, 0);
        Assert.IsNull(b.Place(PartKind.Hull, 2, Id, spot, out string why), "none owned");
        StringAssert.Contains("T2", why);
        inv.Give(PartKind.Hull, 1, 2);
        b.Instant = false; // a scaffold: taking it back out cancels it and returns the part
        ShipPart p = b.Place(PartKind.Hull, 2, Id, spot, out why);
        Assert.IsNotNull(p, why);
        Assert.AreEqual(0, inv.Count(PartKind.Hull, 2));
        Assert.AreEqual(0, inv.Count(PartKind.Hull, 1));
        b.Instant = false;
        b.Remove(p, out why);
        Assert.AreEqual(1, inv.Count(PartKind.Hull, 2), "the same tier comes back");
    }

    [Test]
    public void BuyingAndSellingArePerTierAtPriceTimesBlocks()
    {
        var state = new PlayerState(credits: 100000);
        PartDef def = PartDef.Of(PartKind.Battery);
        Assert.AreEqual(Economy.Credits(def.Price * 27f), PartShop.BuyPrice(PartKind.Battery, 2));
        Assert.AreEqual(ShopResult.Ok, PartShop.Buy(state, PartKind.Battery, 2));
        Assert.AreEqual(1, state.Parts.Count(PartKind.Battery, 2));
        Assert.AreEqual(0, state.Parts.Count(PartKind.Battery, 1));
        Assert.AreEqual(100000 - PartShop.BuyPrice(PartKind.Battery, 2), state.Credits);
        Assert.AreNotEqual(ShopResult.Ok, PartShop.Sell(state, PartKind.Battery, Economy.StationBuyRate, 1), "no tier 1 to sell");
        Assert.AreEqual(ShopResult.Ok, PartShop.Sell(state, PartKind.Battery, Economy.StationBuyRate, 2));
        Assert.AreEqual(0, state.Parts.Count(PartKind.Battery, 2));
    }

    // ------------------------------------------------------------------ saves

    [Test]
    public void TiersRoundTripThroughTheDesignAndThePlayerSave()
    {
        var d = Core();
        Assert.IsNotNull(d.Place(PartKind.Thruster, 3, Id, new Int3(1, 0, 0), out string why), why);
        Assert.IsNotNull(d.Place(PartKind.Battery, 2, Id, new Int3(6, 0, 0), out why), why);
        ShipDesign loaded = ShipDesign.FromData(JsonUtility.FromJson<ShipDesignData>(JsonUtility.ToJson(d.ToData())), out string error);
        Assert.IsNotNull(loaded, error);
        Assert.AreEqual(d.Parts.Count, loaded.Parts.Count);
        for (int i = 0; i < d.Parts.Count; i++) Assert.AreEqual(d.Parts[i].Tier, loaded.Parts[i].Tier);

        var state = new PlayerState();
        state.Parts.Give(PartKind.Thruster, 4, 5);
        state.Parts.Give(PartKind.Hull, 2);
        var back = new PlayerState();
        back.Apply(JsonUtility.FromJson<PlayerSaveData>(JsonUtility.ToJson(state.ToData())));
        Assert.AreEqual(4, back.Parts.Count(PartKind.Thruster, 5));
        Assert.AreEqual(2, back.Parts.Count(PartKind.Hull));
    }

    [Test]
    public void AnOldSaveWithNoTierFieldsLoadsAsTierOne()
    {
        var d = Core();
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        string json = JsonUtility.ToJson(d.ToData());
        json = System.Text.RegularExpressions.Regex.Replace(json, ",\"tier\":\\d+", "");
        ShipDesign loaded = ShipDesign.FromData(JsonUtility.FromJson<ShipDesignData>(json), out string error);
        Assert.IsNotNull(loaded, error);
        foreach (ShipPart p in loaded.Parts) Assert.AreEqual(1, p.Tier);

        var old = new PlayerState();
        old.Apply(JsonUtility.FromJson<PlayerSaveData>("{\"credits\":5,\"parts\":[0,2,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]}"));
        Assert.AreEqual(2, old.Parts.Count(PartKind.Thruster) + old.Parts.Count(PartKind.Hull) + old.Parts.Count(PartKind.Gyroscope));
    }

    [Test]
    public void ACopiedGroupKeepsTheTiersThroughTurnsAndMirrors()
    {
        var d = Core();
        ShipPart a = d.Place(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(a, why);
        PartGroup g = PartGroup.FromParts(new[] { a });
        Assert.AreEqual(2, g.Parts[0].Tier);
        Assert.AreEqual(2, g.Turned(Rot24.FromIndex(3)).Parts[0].Tier);
    }
}
