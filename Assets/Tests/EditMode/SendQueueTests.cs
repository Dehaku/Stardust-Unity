using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The queue of what the Transport bays send by hand: what joins it, and what each launch takes from it (SendQueue, SendPlanner), and drones that carry several matters.</summary>
public class SendQueueTests
{
    static readonly UnloadTarget Shop = UnloadTarget.Station("Trade Station");
    static readonly UnloadTarget Tug = UnloadTarget.Vessel(4);
    const float Rich = 1e6f;

    static float[] Held(params (Matter m, float mass)[] what)
    {
        var held = new float[ShipStorage.MatterCount];
        foreach ((Matter m, float mass) in what) held[(int)m] = mass;
        return held;
    }

    static List<SendPlace> Places(params UnloadTarget[] targets)
    {
        var list = new List<SendPlace>();
        foreach (UnloadTarget t in targets) list.Add(SendPlace.Open(t, 100.0));
        return list;
    }

    static bool Next(SendQueue q, List<SendPlace> places, float[] held, SendLoad load, out SendWait wait, float bays = 100f) =>
        SendPlanner.Next(q, places, held, bays, Rich, Rich, load, out wait);

    /// <summary>Launches: takes the load out of the hold, as a drone does.</summary>
    static void Go(SendQueue q, float[] held, SendLoad load)
    {
        for (int i = 0; i < held.Length; i++) held[i] -= load.Cargo[i];
        q.Sent(load);
    }

    // ---- what joins the queue

    [Test] public void AskingAgainAddsToTheEntryAndNeverMoreThanIsHeld()
    {
        var q = new SendQueue();
        Assert.AreEqual(100f, q.Add(Matter.Iron, Shop, 100f, 250f));
        Assert.AreEqual(100f, q.Add(Matter.Iron, Shop, 100f, 250f));
        Assert.AreEqual(50f, q.Add(Matter.Iron, Shop, 100f, 250f), "the rest");
        Assert.AreEqual(0f, q.Add(Matter.Iron, Shop, 100f, 250f), "all of it is queued");
        Assert.AreEqual(0f, q.Add(Matter.Iron, Tug, 100f, 250f), "to another target too");
        Assert.AreEqual(1, q.Count);
        Assert.AreEqual(250f, q.Entries[0].Amount);
        Assert.AreEqual(0f, q.Add(Matter.Nickel, UnloadTarget.None, 10f, 10f), "nowhere to send it");
    }

    [Test] public void SendAllTakesTheEntrysPlaceAndClaimsTheMatter()
    {
        var q = new SendQueue();
        q.Add(Matter.Iron, Shop, 100f, 250f);
        q.Add(Matter.Nickel, Shop, 40f, 40f);
        q.AddAll(Matter.Iron, Shop);
        Assert.AreEqual(2, q.Count);
        Assert.IsTrue(q.Entries[0].All && q.Entries[0].Matter == Matter.Iron);
        Assert.IsTrue(q.SendsAll(Matter.Iron));
        Assert.AreEqual(0f, q.Spare(Matter.Iron, 250f));
        Assert.AreEqual(250f, q.Waiting(0, Held((Matter.Iron, 250f))));
        q.Remove(Matter.Iron);
        Assert.IsFalse(q.SendsAll(Matter.Iron));
        Assert.AreEqual(1, q.Count);
    }

    // ---- what a launch takes

    [Test] public void SmallAmountsForOneTargetLeaveTogetherInQueueOrder()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 30f), (Matter.Nickel, 20f), (Matter.Carbon, 10f));
        q.Add(Matter.Nickel, Shop, 100f, 20f);
        q.Add(Matter.Iron, Shop, 100f, 30f);
        q.Add(Matter.Carbon, Shop, 100f, 10f);
        var load = new SendLoad();
        Assert.IsTrue(Next(q, Places(Shop), held, load, out SendWait wait));
        Assert.AreEqual(SendBlock.None, wait.Why);
        Assert.AreEqual(60f, load.Mass, 1e-3f);
        Assert.AreEqual(3, load.Shares.Count);
        Assert.AreEqual(q.Entries[0].Id, load.Shares[0].EntryId);
        Assert.AreEqual(TransportRules.CostKJ(100.0, 60f, 100f), load.CostKJ, 1e-3f, "one launch, paid by its total Mass");
        Go(q, held, load);
        Assert.AreEqual(0, q.Count);
    }

    [Test] public void WhatDoesNotFitIsSplitAndGoesFirstNextTime()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 70f), (Matter.Nickel, 60f), (Matter.Carbon, 60f));
        q.Add(Matter.Iron, Shop, 100f, 70f);
        q.Add(Matter.Nickel, Shop, 100f, 60f);
        q.Add(Matter.Carbon, Shop, 100f, 60f);
        var load = new SendLoad();
        Assert.IsTrue(Next(q, Places(Shop), held, load, out _));
        Assert.AreEqual(70f, load.Cargo[(int)Matter.Iron], 1e-3f);
        Assert.AreEqual(30f, load.Cargo[(int)Matter.Nickel], 1e-3f);
        Assert.AreEqual(0f, load.Cargo[(int)Matter.Carbon]);
        Go(q, held, load);
        Assert.AreEqual(Matter.Nickel, q.Entries[0].Matter);
        Assert.AreEqual(30f, q.Entries[0].Amount, 1e-3f);
        Assert.IsTrue(Next(q, Places(Shop), held, load, out _));
        Assert.AreEqual(30f, load.Cargo[(int)Matter.Nickel], 1e-3f);
        Assert.AreEqual(60f, load.Cargo[(int)Matter.Carbon], 1e-3f);
        Go(q, held, load);
        Assert.AreEqual(0, q.Count);
    }

    [Test] public void SendAllGoesOnUntilNoneIsLeft()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 250f), (Matter.Nickel, 30f));
        q.AddAll(Matter.Iron, Shop);
        q.Add(Matter.Nickel, Shop, 100f, 30f);
        var load = new SendLoad();
        var masses = new List<float>();
        while (q.Count > 0 && masses.Count < 9) { Assert.IsTrue(Next(q, Places(Shop), held, load, out _)); masses.Add(load.Mass); Go(q, held, load); }
        CollectionAssert.AreEqual(new[] { 100f, 100f, 80f }, masses, "the last one takes the Nickel along");
    }

    [Test] public void EachTargetHasItsOwnLaunchTheFirstQueuedFirst()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 20f), (Matter.Nickel, 20f), (Matter.Carbon, 20f));
        q.Add(Matter.Iron, Tug, 100f, 20f);
        q.Add(Matter.Nickel, Shop, 100f, 20f);
        q.Add(Matter.Carbon, Tug, 100f, 20f);
        var load = new SendLoad();
        Assert.IsTrue(Next(q, Places(Shop, Tug), held, load, out _));
        Assert.AreEqual(Tug, load.To);
        Assert.AreEqual(40f, load.Mass, 1e-3f);
        Go(q, held, load);
        Assert.IsTrue(Next(q, Places(Shop, Tug), held, load, out _));
        Assert.AreEqual(Shop, load.To);
        Assert.AreEqual(20f, load.Mass, 1e-3f);
    }

    [Test] public void AnEntryKeepsItsMatterFromALaterSendAll()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 120f));
        q.Add(Matter.Iron, Tug, 100f, 120f);
        q.AddAll(Matter.Iron, Shop);
        List<SendPlace> places = Places(Shop, Tug);
        places[1] = new SendPlace { To = Tug, Metres = 100.0, Room = 0f, Credits = -1 }; // full
        var load = new SendLoad();
        Assert.IsTrue(Next(q, places, held, load, out SendWait wait));
        Assert.AreEqual(Shop, load.To);
        Assert.AreEqual(20f, load.Mass, 1e-3f, "only what the first entry leaves");
        Assert.AreEqual(SendBlock.Full, wait.Why, "and it says the first one waits");
        Assert.AreEqual(Tug, wait.For);
    }

    // ---- targets that can't take it

    [Test] public void AFullShipIsWaitedForAndAPartOfALoadGoesWhereThereIsRoom()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 80f));
        q.Add(Matter.Iron, Tug, 100f, 80f);
        List<SendPlace> places = Places(Tug);
        var load = new SendLoad();
        SendPlace p = places[0];
        p.Room = 3f; places[0] = p;
        Assert.IsFalse(Next(q, places, held, load, out SendWait wait), "no drone for a crumb of room");
        Assert.AreEqual(SendBlock.Full, wait.Why);
        StringAssert.Contains("Tug 1", wait.Text("Tug 1"));
        Assert.AreEqual(0f, load.Mass);
        p.Room = 50f; places[0] = p;
        Assert.IsTrue(Next(q, places, held, load, out _));
        Assert.AreEqual(50f, load.Mass, 1e-3f);
        Go(q, held, load);
        Assert.AreEqual(30f, q.Entries[0].Amount, 1e-3f);
        held[(int)Matter.Iron] = q.Entries[0].Amount = 2f;
        p.Room = 3f; places[0] = p;
        Assert.IsTrue(Next(q, places, held, load, out _), "all that waits fits");
    }

    [Test] public void AGoneTargetIsPassedOverAndItsEntriesCanBeDropped()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 20f), (Matter.Nickel, 20f));
        q.Add(Matter.Iron, Tug, 100f, 20f);
        q.Add(Matter.Nickel, Shop, 100f, 20f);
        var load = new SendLoad();
        Assert.IsTrue(Next(q, Places(Shop), held, load, out _));
        Assert.AreEqual(Shop, load.To);
        Assert.IsFalse(Next(q, Places(), held, load, out SendWait wait));
        Assert.AreEqual(SendBlock.None, wait.Why);
        q.Remove(Tug);
        Assert.AreEqual(1, q.Count);
        Assert.AreEqual(Matter.Nickel, q.Entries[0].Matter);
    }

    [Test] public void AStationWithoutCreditsIsWaitedForAndGooWaitsForTheVault()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Gold, 50f), (Matter.OrganicGoo, 10f));
        q.Add(Matter.Gold, Shop, 100f, 50f);
        List<SendPlace> places = Places(Shop);
        SendPlace p = places[0];
        p.Credits = 0; places[0] = p;
        var load = new SendLoad();
        Assert.IsFalse(Next(q, places, held, load, out SendWait wait));
        Assert.AreEqual(SendBlock.NoCredits, wait.Why);
        p.Credits = SendPlanner.MinPay; places[0] = p;
        Assert.IsTrue(Next(q, places, held, load, out _));

        q.Clear();
        q.Add(Matter.OrganicGoo, UnloadTarget.Engine, 100f, 10f);
        places = Places(UnloadTarget.Engine);
        p = places[0]; p.TradeOnly = true; places[0] = p;
        Assert.IsFalse(Next(q, places, held, load, out wait));
        Assert.AreEqual(SendBlock.VaultFull, wait.Why);
    }

    [Test] public void TooLittleChargeHoldsTheQueueButTooFarIsPassedOver()
    {
        var q = new SendQueue();
        float[] held = Held((Matter.Iron, 100f), (Matter.Nickel, 10f));
        q.Add(Matter.Iron, Tug, 100f, 100f);
        q.Add(Matter.Nickel, Shop, 100f, 10f);
        var places = new List<SendPlace> { SendPlace.Open(Tug, 600.0), SendPlace.Open(Shop, 100.0) }; // 200 kJ and 10 kJ
        var load = new SendLoad();
        Assert.IsFalse(SendPlanner.Next(q, places, held, 100f, 50f, 1000f, load, out SendWait wait));
        Assert.AreEqual(SendBlock.Charge, wait.Why);
        Assert.AreEqual(200f, wait.NeedKJ, 0.1f);
        Assert.IsTrue(SendPlanner.Next(q, places, held, 100f, 50f, 150f, load, out wait), "no battery could pay for the first: the second goes");
        Assert.AreEqual(Shop, load.To);
        Assert.AreEqual(SendBlock.TooFar, wait.Why);
        Assert.IsFalse(SendPlanner.Next(q, places, held, 100f, 0f, 0f, load, out wait));
        Assert.AreEqual(SendBlock.NoBattery, wait.Why);
    }

    // ---- amounts that run out

    [Test] public void AnEntryWhoseMatterIsUsedUpDropsOut()
    {
        var q = new SendQueue();
        q.Add(Matter.Iron, Shop, 100f, 100f);
        q.Add(Matter.Nickel, Shop, 100f, 100f);
        float[] held = Held((Matter.Nickel, 40f)); // a Factory used the Iron and some Nickel
        Assert.AreEqual((int)Matter.Iron, q.RemoveRunOut(held));
        Assert.AreEqual(-1, q.RemoveRunOut(held));
        var load = new SendLoad();
        Assert.IsTrue(Next(q, Places(Shop), held, load, out _));
        Assert.AreEqual(40f, load.Mass, 1e-3f);
        Go(q, held, load);
        Assert.AreEqual(0, q.Count, "it gave all there was: it doesn't wait for more");
    }

    [Test] public void TwoQueuesBecomeOneWhenShipsShareAHold()
    {
        var a = new SendQueue(); var b = new SendQueue();
        a.Add(Matter.Iron, Shop, 50f, 100f);
        b.Add(Matter.Nickel, Shop, 20f, 100f);
        b.Add(Matter.Iron, Shop, 30f, 100f);
        a.Absorb(b);
        Assert.AreEqual(0, b.Count);
        Assert.AreEqual(2, a.Count);
        Assert.AreEqual(80f, a.Entries[0].Amount);
        Assert.AreNotEqual(a.Entries[0].Id, a.Entries[1].Id);
    }

    // ---- drones with several matters

    [Test] public void ADroneTakesTheseAmountsOrWhatThereIs()
    {
        var hold = new ShipStorage(1000f);
        hold.Add(Matter.Iron, 100f);
        hold.Add(Matter.Nickel, 15f);
        var drone = new TransportDrone { Id = 1, FromId = 3, To = Shop, Position = GalacticPosition.Zero };
        Assert.AreEqual(75f, drone.LoadThese(hold, Held((Matter.Iron, 60f), (Matter.Nickel, 40f))), 1e-3f, "15 Nickel is all there is");
        Assert.AreEqual(40f, hold.Used, 1e-3f);
        TransportDrone copy = TransportDrone.FromData(drone.ToData());
        CollectionAssert.AreEqual(drone.Cargo, copy.Cargo);
    }

    [Test] public void SeveralMattersGoThroughTheSaveFile()
    {
        var drone = new TransportDrone { Id = 1, FromId = 3, To = Shop, Position = GalacticPosition.Zero };
        drone.Cargo[(int)Matter.Iron] = 60f; drone.Cargo[(int)Matter.Nickel] = 15f;
        TransportDrone back = TransportDrone.FromData(UnityEngine.JsonUtility.FromJson<TransportDroneData>(UnityEngine.JsonUtility.ToJson(drone.ToData())));
        CollectionAssert.AreEqual(drone.Cargo, back.Cargo);
        Assert.AreEqual(Shop, back.To);
    }

    [Test] public void ADroneOfOneMatterFromAnOlderSaveLoads()
    {
        // As the game wrote it before drones combined matters (and with fewer kinds of matter than now).
        const string old = "{\"id\":7,\"from\":3,\"toKind\":\"Station\",\"toStation\":\"Trade Station\",\"toVessel\":-1,\"position\":{},\"returning\":false,\"age\":2.5,\"tier\":1,\"cargo\":[0.0,42.5,0.0]}";
        TransportDrone back = TransportDrone.FromData(UnityEngine.JsonUtility.FromJson<TransportDroneData>(old));
        Assert.AreEqual(3, back.FromId);
        Assert.AreEqual(Shop, back.To);
        Assert.AreEqual(42.5f, back.Cargo[1]);
        Assert.AreEqual(42.5f, back.Mass);
        Assert.AreEqual(ShipStorage.MatterCount, back.Cargo.Length);
    }

    [Test] public void AnOlderDronesShortCargoListIsRead()
    {
        TransportDroneData d = new TransportDrone { FromId = 3, To = Shop, Position = GalacticPosition.Zero }.ToData();
        d.cargo = new[] { 0f, 42.5f };
        Assert.AreEqual(42.5f, TransportDrone.FromData(d).Mass);
    }

    [Test] public void ACargoIsNamedBiggestFirst()
    {
        float[] cargo = Held((Matter.Iron, 60f), (Matter.Nickel, 1200f), (Matter.Carbon, 60f));
        string iron = MatterInfo.DisplayName(Matter.Iron), nickel = MatterInfo.DisplayName(Matter.Nickel), carbon = MatterInfo.DisplayName(Matter.Carbon);
        string first = Matter.Iron < Matter.Carbon ? iron : carbon, second = Matter.Iron < Matter.Carbon ? carbon : iron;
        Assert.AreEqual("1,200 " + nickel + ", 60 " + first + " +1", CargoText.Mix(cargo));
        Assert.AreEqual("1,320 Mass (1,200 " + nickel + ", 60 " + first + ", 60 " + second + ")", CargoText.Total(cargo));
        Assert.AreEqual("12.5 " + iron, CargoText.Total(Held((Matter.Iron, 12.5f))));
        Assert.AreEqual("empty", CargoText.Mix(Held()));
    }
}
