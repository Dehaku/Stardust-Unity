using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>Milestone 18 step 1: part states, the bay and power networks, crossfeed grouping, transfers and the version 3 saves.</summary>
public class M18NetworkTests
{
    static BayRef Bay(int ship, int x, PartState s, float cap, float posX) =>
        new BayRef(ship, new PartKey(new Int3(x, 0, 0), PartKind.StorageBay), s, cap, new Vec3(posX, 0, 0));

    // ------------------------------------------------------------------ bays

    [Test]
    public void DepositFillsTheNearestBayFirstAndSpillsToTheNext()
    {
        var far = new PartState(); var near = new PartState(); var mid = new PartState();
        var net = new BayNetwork();
        net.Add(Bay(1, 0, far, 100f, 30f)); net.Add(Bay(1, 1, near, 100f, 1f)); net.Add(Bay(1, 2, mid, 100f, 10f));
        float stored = net.Deposit(Matter.Iron, 150f, Vec3.Zero);
        Assert.AreEqual(150f, stored, 1e-4f);
        Assert.AreEqual(100f, near.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(50f, mid.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(0f, far.Amount(Matter.Iron));
        Assert.AreEqual(150f, net.Used, 1e-4f);
        Assert.AreEqual(150f, net.Free, 1e-4f);
        Assert.AreEqual(300f, net.Capacity);
        Assert.AreEqual(150f, net.Deposit(Matter.Gold, 999f, Vec3.Zero), 1e-4f, "only the room is stored");
        Assert.IsTrue(net.IsFull);
    }

    [Test]
    public void DepositMeasuresFromTheGivenPosition()
    {
        var a = new PartState(); var b = new PartState();
        var net = new BayNetwork();
        net.Add(Bay(1, 0, a, 100f, 0f)); net.Add(Bay(2, 0, b, 100f, 50f));
        net.Deposit(Matter.Iron, 10f, new Vec3(49f, 0, 0));
        Assert.AreEqual(10f, b.Amount(Matter.Iron));
        Assert.AreEqual(0f, a.Amount(Matter.Iron));
    }

    [Test]
    public void TakeEmptiesTheNearestBayHoldingTheMatterFirst()
    {
        var near = new PartState(); var far = new PartState();
        near.SetAmount(Matter.Iron, 10f); far.SetAmount(Matter.Iron, 40f); far.SetAmount(Matter.Gold, 5f);
        var net = new BayNetwork();
        net.Add(Bay(1, 0, far, 100f, 20f)); net.Add(Bay(1, 1, near, 100f, 1f));
        Assert.AreEqual(25f, net.Take(Matter.Iron, 25f, Vec3.Zero), 1e-4f);
        Assert.AreEqual(0f, near.Amount(Matter.Iron));
        Assert.AreEqual(25f, far.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(25f, net.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(25f, net.Take(Matter.Iron, 100f), 1e-4f, "list order, and no more than is held");
        Assert.AreEqual(0f, net.Take(Matter.Copper, 5f));
    }

    [Test]
    public void LoweringABaysCapacityNeverDeletesMatter()
    {
        var s = new PartState(); s.SetAmount(Matter.Iron, 80f);
        var net = new BayNetwork();
        net.Add(Bay(1, 0, s, 50f, 0f));
        Assert.AreEqual(0f, net.Free);
        Assert.AreEqual(80f, net.Used);
        Assert.AreEqual(0f, net.Deposit(Matter.Iron, 10f, Vec3.Zero));
        Assert.AreEqual(80f, s.Amount(Matter.Iron));
        Assert.IsTrue(net.IsFull);
    }

    [Test]
    public void TheNetworkIsAHarvestSink()
    {
        var s = new PartState();
        var net = new BayNetwork { DefaultFrom = Vec3.Zero };
        net.Add(Bay(1, 0, s, 100f, 0f));
        IHarvestSink sink = net;
        Assert.AreEqual(100f, sink.FreeCapacity);
        Assert.AreEqual(60f, sink.Deposit(Matter.Iron, 60f));
        Assert.IsFalse(sink.IsFull);
    }

    // ------------------------------------------------------------------ power

    static PowerNetwork Net(float generation, params PartState[] batteries)
    {
        var n = new PowerNetwork { Generation = generation };
        foreach (PartState b in batteries) n.AddBattery(b, 1000f);
        return n;
    }

    [Test]
    public void TwoDrillsOnOneShipBothGetPower()
    {
        var net = Net(500f, new PartState());
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(net.Draw(PowerUser.Drill, 1, 100f));
            Assert.IsTrue(net.Draw(PowerUser.Drill, 2, 100f), "the second drill asks for its own power");
            net.Step(0.02f);
        }
        Assert.AreEqual(200f, net.Consumption, 1e-3f);
        Assert.AreEqual(200f, net.AskedBy(PowerUser.Drill), 1e-3f);
        Assert.AreEqual(PowerState.On, net.StateOf(PowerUser.Drill, 2));
    }

    [Test]
    public void ARequesterAsksOncePerStep()
    {
        var net = Net(100f);
        Assert.IsTrue(net.Draw(PowerUser.Drill, 1, 80f));
        Assert.IsTrue(net.Draw(PowerUser.Drill, 1, 80f), "same answer, not charged twice");
        Assert.IsFalse(net.Draw(PowerUser.Drill, 2, 80f), "the second requester is judged on what is left");
        net.Step(0.02f);
        Assert.AreEqual(80f, net.Consumption, 1e-3f);
        Assert.AreEqual(160f, net.Demand, 1e-3f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WhenPowerIsShortTheLowerPrioritiesGoOffFirst(bool lowestFirst)
    {
        var net = Net(120f);
        var order = lowestFirst
            ? new[] { PowerUser.BuilderBays, PowerUser.Grinder, PowerUser.TowingTether, PowerUser.Gyroscopes }
            : new[] { PowerUser.Gyroscopes, PowerUser.TowingTether, PowerUser.Grinder, PowerUser.BuilderBays };
        var result = new Dictionary<PowerUser, bool>();
        for (int step = 0; step < 4; step++)
        {
            foreach (PowerUser u in order) result[u] = net.Draw(u, 0, u == PowerUser.Gyroscopes ? 10f : 100f);
            net.Step(0.02f);
        }
        Assert.IsTrue(result[PowerUser.Gyroscopes]);
        Assert.IsTrue(result[PowerUser.TowingTether]);
        Assert.IsFalse(result[PowerUser.Grinder]);
        Assert.IsFalse(result[PowerUser.BuilderBays]);
        Assert.AreEqual(PowerState.Short, net.StateOf(PowerUser.Grinder));
        Assert.AreEqual(PowerState.Idle, net.StateOf(PowerUser.Drill));
        Assert.AreEqual(310f, net.Demand, 1e-3f);
        Assert.AreEqual(110f, net.Consumption, 1e-3f);
    }

    [Test]
    public void ADeficitDrainsBatteriesInProportionToTheirCharge()
    {
        var a = new PartState { ChargeKJ = 800f }; var b = new PartState { ChargeKJ = 200f };
        var net = Net(0f, a, b);
        Assert.AreEqual(1000f, net.Stored, 1e-3f);
        Assert.IsTrue(net.Draw(PowerUser.Grinder, 0, 100f));
        net.Step(1f); // 100 kJ out
        Assert.AreEqual(720f, a.ChargeKJ, 1e-2f);
        Assert.AreEqual(180f, b.ChargeKJ, 1e-2f);
    }

    [Test]
    public void ASurplusChargesBatteriesInProportionToTheirFreeRoom()
    {
        var a = new PartState { ChargeKJ = 0f }; var b = new PartState { ChargeKJ = 800f }; // room 1000 and 200
        var net = Net(120f, a, b);
        net.Step(1f);
        Assert.AreEqual(100f, a.ChargeKJ, 1e-2f);
        Assert.AreEqual(820f, b.ChargeKJ, 1e-2f);
        for (int i = 0; i < 50; i++) { net = Net(120f, a, b); net.Step(1f); }
        Assert.AreEqual(1000f, a.ChargeKJ, 1e-2f);
        Assert.AreEqual(1000f, b.ChargeKJ, 1e-2f);
    }

    [Test]
    public void ANewBatteryStartsFullAndASwitchedOffOrShutDownBatteryKeepsItsCharge()
    {
        var fresh = new PartState();
        var off = new PartState { ChargeKJ = 400f, On = false };
        var hot = new PartState { ChargeKJ = 300f };
        var live = new PartState { ChargeKJ = 500f };
        var net = new PowerNetwork { Generation = 0f };
        net.AddBattery(fresh, 1000f); net.AddBattery(off, 1000f); net.AddBattery(hot, 1000f, shutDown: true); net.AddBattery(live, 1000f);
        Assert.AreEqual(1000f, fresh.ChargeKJ);
        Assert.AreEqual(2000f, net.Capacity);
        Assert.AreEqual(1500f, net.Stored, 1e-3f);
        Assert.AreEqual(0.75f, net.Fraction, 1e-4f);
        Assert.IsTrue(net.Draw(PowerUser.Grinder, 0, 300f));
        net.Step(1f);
        Assert.AreEqual(400f, off.ChargeKJ, "untouched");
        Assert.AreEqual(300f, hot.ChargeKJ, "untouched");
        Assert.AreEqual(1500f - 300f, fresh.ChargeKJ + live.ChargeKJ, 1e-2f);
    }

    [Test]
    public void AUserThatWasOffNeedsAStoreBeforeItRestartsAndTrySpendTakesALump()
    {
        var dry = new PartState { ChargeKJ = 0f };
        var net = Net(0f, dry);
        Assert.IsFalse(net.Draw(PowerUser.Drill, 1, 100f));
        net.Step(0.02f);
        var full = new PartState { ChargeKJ = 1000f };
        net = Net(0f, full);
        Assert.IsTrue(net.Draw(PowerUser.Drill, 1, 100f), "1000 kJ covers 2 s of 100 kW");
        Assert.IsTrue(net.TrySpend(400f));
        Assert.AreEqual(600f, full.ChargeKJ, 1e-3f);
        Assert.IsFalse(net.TrySpend(700f));
        Assert.AreEqual(600f, full.ChargeKJ, 1e-3f);
    }

    // ------------------------------------------------------------------ docking networks

    static DockGraph Chain(out PartStates a, out PartStates b, out PartStates c)
    {
        var g = new DockGraph();
        g.Add(1, new Int3(0, 0, 0), 2, new Int3(5, 0, 0), DockPose.Identity);   // A.arm0 - B.arm5
        g.Add(2, new Int3(9, 0, 0), 3, new Int3(0, 0, 0), DockPose.Identity);   // B.arm9 - C.arm0
        a = new PartStates(); b = new PartStates(); c = new PartStates();
        a.Get(new PartKey(new Int3(0, 0, 0), PartKind.DockingArm));
        b.Get(new PartKey(new Int3(5, 0, 0), PartKind.DockingArm));
        b.Get(new PartKey(new Int3(9, 0, 0), PartKind.DockingArm));
        c.Get(new PartKey(new Int3(0, 0, 0), PartKind.DockingArm));
        return g;
    }

    [Test]
    public void ACrossfeedOffOnEitherArmSplitsTheChain()
    {
        DockGraph g = Chain(out PartStates a, out PartStates b, out PartStates c);
        var by = new Dictionary<int, PartStates> { { 1, a }, { 2, b }, { 3, c } };
        ShipNetworks.StatesOf states = id => by[id];
        var ships = new List<int> { 1, 2, 3 };

        Assert.AreEqual(1, ShipNetworks.Groups(g, ships, states).Count, "everything on: one network");

        c.Get(new PartKey(new Int3(0, 0, 0), PartKind.DockingArm)).Crossfeed = false; // one arm of B-C is off
        List<List<int>> groups = ShipNetworks.Groups(g, ships, states);
        Assert.AreEqual(2, groups.Count);
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, groups[0]);
        CollectionAssert.AreEquivalent(new[] { 3 }, groups[1]);

        var net = new List<int>();
        ShipNetworks.NetworkOf(g, 3, states, net);
        CollectionAssert.AreEqual(new[] { 3 }, net);
    }

    [Test]
    public void AShipWithNoLinksIsItsOwnNetworkAndTransfersIgnoreCrossfeed()
    {
        DockGraph g = Chain(out PartStates a, out PartStates b, out PartStates c);
        b.Get(new PartKey(new Int3(9, 0, 0), PartKind.DockingArm)).Crossfeed = false;
        ShipNetworks.StatesOf states = id => id == 1 ? a : id == 2 ? b : id == 3 ? c : null;
        var ships = new List<int> { 1, 2, 3, 4 };
        Assert.AreEqual(3, ShipNetworks.Groups(g, ships, states).Count, "{1,2} {3} {4}");
        Assert.IsTrue(ShipNetworks.CanTransfer(g, 1, 3), "docked in one group, crossfeed or not");
        Assert.IsTrue(ShipNetworks.CanTransfer(g, 2, 2));
        Assert.IsFalse(ShipNetworks.CanTransfer(g, 1, 4));
    }

    // ------------------------------------------------------------------ transfers

    [Test]
    public void AMatterTransferRunsAtItsRateAndStopsWhenTheSourceIsEmpty()
    {
        var from = new PartState(); var to = new PartState();
        from.SetAmount(Matter.Iron, 60f);
        var t = Transfer.OfMatter(from, to, 500f, Matter.Iron);
        Assert.AreEqual(25f, t.Step(1f), 1e-4f);
        Assert.IsFalse(t.Done);
        t.Step(1f);
        Assert.AreEqual(10f, t.Step(1f), 1e-4f);
        Assert.IsTrue(t.Done);
        Assert.AreEqual(60f, to.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(0f, from.Amount(Matter.Iron));
    }

    [Test]
    public void AMatterTransferStopsWhenTheDestinationIsFull()
    {
        var from = new PartState(); var to = new PartState();
        from.SetAmount(Matter.Iron, 100f); from.SetAmount(Matter.Gold, 100f);
        to.SetAmount(Matter.Copper, 90f);
        var t = Transfer.OfAllMatter(from, to, 100f);
        t.Step(1f);
        Assert.IsTrue(t.Done);
        Assert.AreEqual(10f, to.Amount(Matter.Iron), 1e-3f, "kinds move in Matter order");
        Assert.AreEqual(0f, to.Amount(Matter.Gold));
        Assert.AreEqual(100f, to.Used, 1e-3f);
        Assert.AreEqual(190f, from.Used, 1e-3f);
    }

    [Test]
    public void AChargeTransferMovesAtTheChargeRateAndStopsWhenFull()
    {
        var from = new PartState { ChargeKJ = 800f }; var to = new PartState { ChargeKJ = 100f };
        var t = Transfer.OfCharge(from, 1000f, to, 1000f);
        Assert.AreEqual(500f, t.Step(1f), 1e-3f);
        Assert.AreEqual(300f, from.ChargeKJ, 1e-3f);
        Assert.AreEqual(600f, to.ChargeKJ, 1e-3f);
        Assert.IsFalse(t.Done);
        t.Step(1f);
        Assert.AreEqual(0f, from.ChargeKJ, 1e-3f);
        Assert.AreEqual(900f, to.ChargeKJ, 1e-3f);
        Assert.IsTrue(t.Done);
        Assert.AreEqual(0f, t.Step(1f));
    }

    // ------------------------------------------------------------------ part states

    static ShipDesign TwoBays(out ShipPart bay2)
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0));
        d.Place(PartKind.StorageBay, Rot24.Identity, new Int3(1, 0, 0));
        bay2 = d.Place(PartKind.Battery, Rot24.Identity, new Int3(1, 1, 0));
        return d;
    }

    [Test]
    public void SyncAddsNewPartsAndReturnsTheStatesOfRemovedOnes()
    {
        ShipDesign d = TwoBays(out ShipPart battery);
        var ps = new PartStates();
        ps.Sync(d);
        Assert.AreEqual(3, ps.Count);
        ps.Get(battery).ChargeKJ = 123f;
        d.RemoveParts(new[] { battery });
        var removed = new List<KeyValuePair<PartKey, PartState>>();
        ps.Sync(d, removed);
        Assert.AreEqual(2, ps.Count);
        Assert.AreEqual(1, removed.Count);
        Assert.AreEqual(PartKind.Battery, removed[0].Key.Kind);
        Assert.AreEqual(123f, removed[0].Value.ChargeKJ);
    }

    [Test]
    public void PartKeysAreStableAcrossAReload()
    {
        ShipDesign d = TwoBays(out ShipPart battery);
        ShipDesign again = ShipDesign.FromData(d.ToData(), out _);
        Assert.AreEqual(PartKey.Of(battery), PartKey.Of(again.Find(PartKind.Battery)));
    }

    [Test]
    public void APartStateSurvivesASaveRoundTripWithSparseMatter()
    {
        var ps = new PartStates();
        var bay = new PartKey(new Int3(1, 0, 0), PartKind.StorageBay);
        var bat = new PartKey(new Int3(1, 1, 0), PartKind.Battery);
        PartState s = ps.Get(bay);
        s.SetAmount(Matter.Gold, 12.5f); s.SetAmount(Matter.BuilderDrone, 3f); s.DoorOpen = true;
        PartState b = ps.Get(bat);
        b.ChargeKJ = 456f; b.On = false; b.Crossfeed = false;

        string json = JsonUtility.ToJson(new ShipSaveData { parts = ps.ToData() });
        StringAssert.Contains("Gold", json);
        StringAssert.DoesNotContain("Iron", json, "matter is saved sparse, by name");
        var back = new PartStates();
        back.FromData(JsonUtility.FromJson<ShipSaveData>(json).parts);

        Assert.AreEqual(2, back.Count);
        Assert.IsTrue(back.TryGet(bay, out PartState s2));
        Assert.AreEqual(12.5f, s2.Amount(Matter.Gold), 1e-4f);
        Assert.AreEqual(3f, s2.Amount(Matter.BuilderDrone), 1e-4f);
        Assert.AreEqual(0f, s2.Amount(Matter.Iron));
        Assert.IsTrue(s2.DoorOpen);
        Assert.IsTrue(back.TryGet(bat, out PartState b2));
        Assert.AreEqual(456f, b2.ChargeKJ);
        Assert.IsFalse(b2.On);
        Assert.IsFalse(b2.Crossfeed);
        Assert.IsNull(b2.Matter);
    }

    [Test]
    public void BrokenPartStatesAreSkipped()
    {
        var ps = new PartStates();
        ps.FromData(new[]
        {
            null,
            new PartStateData { kind = "NoSuchPart" },
            new PartStateData { kind = "Battery", chargeKJ = float.NaN, matter = new[] { new MatterAmountData { matter = "Unobtainium", amount = 5f } } },
        });
        Assert.AreEqual(1, ps.Count);
        Assert.IsTrue(ps.TryGet(new PartKey(Int3.Zero, PartKind.Battery), out PartState s));
        Assert.Less(s.ChargeKJ, 0f);
        Assert.IsNull(s.Matter);
    }

    // ------------------------------------------------------------------ saves v3

    [Test]
    public void TheV3LoadersReadVersion3AndGiveNullForAnythingElse()
    {
        var ships = new ShipsSaveData { nextId = 7, pilotedId = 3, dockShipsGiven = true };
        ships.ships.Add(new ShipSaveData { id = 3, name = "Home", design = new ShipDesignData() });
        string json = JsonUtility.ToJson(ships);
        ShipsSaveData ok = SaveV3.LoadShips(json, JsonUtility.FromJson<ShipsSaveData>);
        Assert.NotNull(ok);
        Assert.AreEqual(3, ok.version);
        Assert.AreEqual(7, ok.nextId);
        Assert.AreEqual("Home", ok.ships[0].name);

        Assert.IsNull(SaveV3.LoadShips(json.Replace("\"version\":3", "\"version\":2"), JsonUtility.FromJson<ShipsSaveData>));
        Assert.IsNull(SaveV3.LoadShips("{\"version\":2,\"vessels\":[]}", JsonUtility.FromJson<ShipsSaveData>), "an old fleet.json is version 2");
        Assert.IsNull(SaveV3.LoadShips("not json at all {{{", JsonUtility.FromJson<ShipsSaveData>));
        Assert.IsNull(SaveV3.LoadShips("", JsonUtility.FromJson<ShipsSaveData>));
        Assert.IsNull(SaveV3.LoadShips(null, JsonUtility.FromJson<ShipsSaveData>));

        string player = JsonUtility.ToJson(new PlayerData { credits = 50, galaxySeed = 99, creative = true });
        PlayerData p = SaveV3.LoadPlayer(player, JsonUtility.FromJson<PlayerData>);
        Assert.AreEqual(50, p.credits);
        Assert.AreEqual(99L, p.galaxySeed);
        Assert.IsNull(SaveV3.LoadPlayer(player.Replace("\"version\":3", "\"version\":2"), JsonUtility.FromJson<PlayerData>));
        Assert.IsNull(SaveV3.LoadPlayer("<<garbage>>", JsonUtility.FromJson<PlayerData>));
    }
}
