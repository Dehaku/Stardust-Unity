using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Celestial Engine as a place to send cargo to: what goes into the vault, what is handed over, and the saved target (EngineDropOff, UnloadKind.Engine).</summary>
public class EngineDropOffTests
{
    static EngineProject CampOnly()
    {
        var p = new EngineProject();
        p.Finish(EngineSection.SurveyCamp);
        return p;
    }

    static EngineProject AllDone()
    {
        var p = new EngineProject();
        foreach (EngineSectionDef d in EngineRules.Sections) p.Finish(d.Section);
        return p;
    }

    static float[] Cargo(params (Matter matter, float mass)[] held)
    {
        var c = new float[MatterInfo.Count];
        foreach ((Matter matter, float mass) in held) c[(int)matter] = mass;
        return c;
    }

    [Test]
    public void ItIsOfferedOnceTheCampStands()
    {
        Assert.IsFalse(EngineDropOff.Offered(null));
        Assert.IsFalse(EngineDropOff.Offered(new EngineProject()));
        Assert.IsTrue(EngineDropOff.Offered(CampOnly()));
        float[] cargo = Cargo((Matter.Iron, 50f));
        Assert.AreEqual(0.0, EngineDropOff.Deliver(new EngineProject(), cargo).Taken);
        Assert.AreEqual(50f, cargo[(int)Matter.Iron], "nothing is lost");
    }

    [Test]
    public void WithNoVaultItIsHandedOverForPay()
    {
        EngineProject p = CampOnly();
        Assert.AreEqual(0.0, p.Vault.Room);
        Assert.AreEqual("Celestial Engine (hand over)", EngineDropOff.Label(p));
        float[] cargo = Cargo((Matter.Iron, 80f));
        EngineDrop quote = EngineDropOff.Quote(p, cargo);
        Assert.AreEqual(80f, cargo[(int)Matter.Iron], "a quote takes nothing");
        EngineDrop drop = EngineDropOff.Deliver(p, cargo);
        Assert.AreEqual(80.0, drop.HandedOver, 0.01);
        Assert.AreEqual(0.0, drop.Stored);
        Assert.Greater(drop.Credits, 0);
        Assert.AreEqual(quote.Credits, drop.Credits, 1);
        Assert.AreEqual(0f, cargo[(int)Matter.Iron]);
    }

    [Test]
    public void TheVaultFillsFirstAndTheRestIsHandedOver()
    {
        EngineProject p = AllDone();
        Assert.AreEqual("Celestial Engine (vault)", EngineDropOff.Label(p));
        p.Vault.Add(Matter.Copper, p.Vault.FreeRoom - 30.0);
        float[] cargo = Cargo((Matter.Iron, 100f));
        EngineDrop quote = EngineDropOff.Quote(p, cargo), drop = EngineDropOff.Deliver(p, cargo);
        Assert.AreEqual(30.0, drop.Stored, 0.01);
        Assert.AreEqual(quote.Stored, drop.Stored, 0.01);
        Assert.AreEqual(70.0, drop.HandedOver, 0.01);
        Assert.AreEqual(30.0, p.Vault.Held(Matter.Iron), 0.01);
        StringAssert.Contains("planet vault and handed over", EngineDropOff.Describe(drop));
    }

    [Test]
    public void OrganicGooNeedsRoomInTheVault()
    {
        EngineProject p = AllDone();
        float[] goo = Cargo((Matter.OrganicGoo, 20f));
        Assert.AreEqual(20.0, EngineDropOff.Deliver(p, goo).Stored, 0.01);
        p.Vault.Add(Matter.Copper, p.Vault.FreeRoom);
        goo = Cargo((Matter.OrganicGoo, 20f));
        Assert.IsFalse(EngineDropOff.Takes(p, Matter.OrganicGoo));
        Assert.IsTrue(EngineDropOff.Takes(p, Matter.Iron));
        Assert.AreEqual(0.0, EngineDropOff.Deliver(p, goo).Taken);
        Assert.AreEqual(20f, goo[(int)Matter.OrganicGoo], "it stays on the drone");
    }

    [Test]
    public void AShipsHoldIsEmptiedButForWhatIsNotTaken()
    {
        EngineProject p = CampOnly();
        var hold = new ShipStorage(1000f);
        hold.Add(Matter.Iron, 60f);
        hold.Add(Matter.OrganicGoo, 10f);
        Assert.IsTrue(EngineDropOff.TakesAny(p, hold));
        EngineDrop drop = EngineDropOff.Deliver(p, hold);
        Assert.AreEqual(60.0, drop.HandedOver, 0.01);
        Assert.AreEqual(0f, hold.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(10f, hold.Amount(Matter.OrganicGoo), 1e-3f);
        Assert.IsFalse(EngineDropOff.TakesAny(p, hold), "only goo left: the vessel waits");
    }

    [Test]
    public void TheTargetSavesAndLoadsByNameAndOldSavesStillDo()
    {
        foreach (UnloadTarget t in new[] { UnloadTarget.None, UnloadTarget.Vessel(3), UnloadTarget.Station("Trade Station"), UnloadTarget.Engine })
        {
            Assert.AreEqual(t, UnloadTarget.FromSave(t.Kind.ToString(), t.VesselId, t.StationName));
            if (t.Kind == UnloadKind.None) continue; // a drone always has somewhere to go
            var drone = new TransportDrone { Id = 1, FromId = 2, To = t, Position = GalacticPosition.Zero, Tier = 1 };
            drone.Cargo[(int)Matter.Iron] = 5f;
            Assert.AreEqual(t, TransportDrone.FromData(drone.ToData()).To);
        }
        Assert.AreEqual(UnloadTarget.None, UnloadTarget.FromSave(null, -1, null));
        Assert.AreEqual(UnloadTarget.None, UnloadTarget.FromSave("Moonbase", -1, ""), "a kind this version doesn't know");
        Assert.AreNotEqual(UnloadTarget.None, UnloadTarget.Engine);
    }

    [Test]
    public void AHarvestOrderKeepsIt()
    {
        var v = new VesselRecord(5, "Drill 1", StarterFleet.DrillVessel());
        v.Order.SetHarvest(GalacticPosition.Zero, Quat4.Identity);
        v.Order.SetUnload(UnloadTarget.Engine);
        ShipSaveData d = ShipsSave.ShipToData(v);
        Assert.AreEqual("Engine", d.unloadKind);
        Assert.AreEqual(UnloadTarget.Engine, ShipsSave.ShipFromData(d, out _).Order.Unload);
    }
}
