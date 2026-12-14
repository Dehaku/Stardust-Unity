using NUnit.Framework;
using UnityEngine;

/// <summary>The Ship catalog: a ship goes in as a blueprint (settings and order kept, cargo and this game's ship ids left out) and travels as text.</summary>
public class ShipCatalogTests
{
    static VesselRecord Hauler(out ShipPart bay, out ShipPart battery, out ShipPart arm)
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0));
        bay = d.Place(PartKind.StorageBay, Rot24.Identity, new Int3(1, 0, 0));
        battery = d.Place(PartKind.Battery, Rot24.Identity, new Int3(0, 1, 0));
        arm = d.Place(PartKind.DockingArm, Rot24.Identity, new Int3(0, 0, 1));
        Assert.IsNotNull(bay); Assert.IsNotNull(battery); Assert.IsNotNull(arm);
        var r = new VesselRecord(5, "Hauler", d) { ShowMarker = false, Autopilot = true };
        r.Parts.Sync(r.Design);
        return r;
    }

    [Test]
    public void ABlueprintKeepsSettingsAndLeavesTheCargoBehind()
    {
        VesselRecord r = Hauler(out ShipPart bay, out ShipPart battery, out ShipPart arm);
        r.Parts.Get(bay).SetAmount(Matter.Iron, 120f);
        r.Parts.Get(bay).AddParts(new PartType(PartKind.Hull, 1), 4);
        r.Parts.Get(battery).ChargeKJ = 999f;
        r.Parts.Get(battery).On = false;
        r.Parts.Get(arm).Crossfeed = false;
        battery.Built = false; // a scaffold still: the blueprint has it built
        r.Order.SetHarvest(GalacticPosition.Zero, Quat4.Identity);
        r.Order.SetUnload(UnloadTarget.Station("Trade Station"));
        r.Order.SetTransportAbove(250f);

        CatalogShipData e = ShipCatalog.FromShip(ShipsSave.ShipToData(r), "  My   hauler ", "2026-12-13 10:00");
        Assert.AreEqual("My hauler", e.name);
        VesselRecord back = ShipCatalog.ToRecord(e, 42, "Copy", GalacticPosition.Zero, Quat4.Identity, out string why);
        Assert.IsNotNull(back, why);
        Assert.AreEqual(42, back.Id);
        Assert.AreEqual(4, back.Design.Parts.Count);
        foreach (ShipPart p in back.Design.Parts) Assert.IsTrue(p.Built, p.Kind + " is built");
        ShipPart bay2 = back.Design.PartAt(bay.Origin), battery2 = back.Design.PartAt(battery.Origin), arm2 = back.Design.PartAt(arm.Origin);
        Assert.AreEqual(0f, back.Parts.Get(bay2).Amount(Matter.Iron), "no matter");
        Assert.IsFalse(back.Parts.Get(bay2).HoldsAnyMatter);
        Assert.AreEqual(-1f, back.Parts.Get(battery2).ChargeKJ, "no saved charge: it starts full");
        Assert.IsFalse(back.Parts.Get(battery2).On, "switched off stays off");
        Assert.IsFalse(back.Parts.Get(arm2).Crossfeed, "crossfeed off stays off");
        Assert.IsFalse(back.ShowMarker);
        Assert.IsTrue(back.Autopilot);
        Assert.AreEqual(OrderKind.HarvestNearestAsteroids, back.Order.Kind);
        Assert.AreEqual(UnloadKind.Station, back.Order.Unload.Kind);
        Assert.AreEqual("Trade Station", back.Order.Unload.StationName);
        Assert.AreEqual(250f, back.Order.TransportAbove, 1e-4f);
    }

    [Test]
    public void OrdersThatNameAShipOfThisGameBecomeHoldPosition()
    {
        VesselRecord r = Hauler(out _, out _, out _);
        r.Order.SetFollow(3, 40f, 90f);
        CatalogShipData e = ShipCatalog.FromShip(ShipsSave.ShipToData(r), "Follower", "");
        VesselRecord back = ShipCatalog.ToRecord(e, 1, "F", GalacticPosition.Zero, Quat4.Identity, out _);
        Assert.AreEqual(OrderKind.MaintainPosition, back.Order.Kind);
        Assert.AreEqual(40f, back.Order.MinFollow, 1e-4f, "the follow band is a setting: kept");
        Assert.AreEqual(90f, back.Order.MaxFollow, 1e-4f);

        r.Order.SetHarvest(GalacticPosition.Zero, Quat4.Identity);
        r.Order.SetUnload(UnloadTarget.Vessel(3));
        e = ShipCatalog.FromShip(ShipsSave.ShipToData(r), "Miner", "");
        back = ShipCatalog.ToRecord(e, 1, "M", GalacticPosition.Zero, Quat4.Identity, out _);
        Assert.AreEqual(OrderKind.HarvestNearestAsteroids, back.Order.Kind);
        Assert.AreEqual(UnloadKind.None, back.Order.Unload.Kind, "unloading at a ship of this game is dropped");
    }

    [Test]
    public void AShipTravelsAsTextAndComesBackTheSame()
    {
        VesselRecord r = Hauler(out ShipPart bay, out _, out _);
        CatalogShipData e = ShipCatalog.FromShip(ShipsSave.ShipToData(r), "Hauler", "");
        string text = ShipCatalog.Encode(JsonUtility.ToJson(e));
        StringAssert.StartsWith(ShipCatalog.TextPrefix, text);
        Assert.IsFalse(text.Contains("\n"));

        // Pasted wrapped, with junk in front.
        string pasted = "here you go: " + text.Substring(0, 30) + "\r\n  " + text.Substring(30);
        string json = ShipCatalog.Decode(pasted, out string why);
        Assert.IsNotNull(json, why);
        CatalogShipData read = ShipCatalog.Check(JsonUtility.FromJson<CatalogShipData>(json), out why);
        Assert.IsNotNull(read, why);
        Assert.AreEqual("Hauler", read.name);
        Assert.AreEqual(4, ShipCatalog.PartCount(read));
        VesselRecord back = ShipCatalog.ToRecord(read, 9, "Hauler 2", GalacticPosition.Zero, Quat4.Identity, out why);
        Assert.IsNotNull(back, why);
        Assert.AreEqual(PartKind.StorageBay, back.Design.PartAt(bay.Origin).Kind);
    }

    [Test]
    public void BadTextIsRefusedWithAReason()
    {
        Assert.IsNull(ShipCatalog.Decode("", out string why)); Assert.IsNotEmpty(why);
        Assert.IsNull(ShipCatalog.Decode("hello", out why)); StringAssert.Contains("isn't a ship", why);
        Assert.IsNull(ShipCatalog.Decode("STARDUST-SHIP-9:abc", out why)); StringAssert.Contains("newer", why);
        Assert.IsNull(ShipCatalog.Decode(ShipCatalog.TextPrefix + "%%%not base64", out why)); StringAssert.Contains("cut short", why);
        string empty = ShipCatalog.Decode(ShipCatalog.Encode("{}"), out why);
        Assert.IsNull(ShipCatalog.Check(JsonUtility.FromJson<CatalogShipData>(empty), out why)); StringAssert.Contains("no ship", why);
    }

    [Test]
    public void TheBillCountsEachPartKindAndTier()
    {
        VesselRecord r = Hauler(out _, out _, out _);
        CatalogShipData e = ShipCatalog.FromShip(ShipsSave.ShipToData(r), "Hauler", "");
        var bill = ShipCatalog.Bill(e);
        Assert.AreEqual(4, bill.Count);
        int total = 0; foreach (var b in bill) total += b.count;
        Assert.AreEqual(4, total);
    }
}
