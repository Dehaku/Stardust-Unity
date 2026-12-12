using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>Milestone 18 step 3: the matter store interface, bays built from designs, the spill and the no-spill rule, network power requesters, saved part states.</summary>
public class M18Step3Tests
{
    static ShipDesign Ship(out ShipPart bay, out ShipPart battery, out ShipPart arm)
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0));
        bay = d.Place(PartKind.StorageBay, Rot24.Identity, new Int3(1, 0, 0));
        d.Place(PartKind.StorageBay, Rot24.Identity, new Int3(2, 0, 0));
        battery = d.Place(PartKind.Battery, Rot24.Identity, new Int3(1, 1, 0));
        arm = d.Place(PartKind.DockingArm, Rot24.Identity, new Int3(0, 1, 0));
        return d;
    }

    // ------------------------------------------------------------------ IMatterStore

    [Test]
    public void ABayNetworkAndAPooledStorageAreBothMatterStores()
    {
        ShipDesign d = Ship(out _, out _, out _);
        var states = new PartStates();
        BayNetwork net = NetworkBuild.SoloBays(1, d, states);
        IMatterStore[] stores = { net, new ShipStorage(2 * PartDef.StorageBayCapacity) };
        foreach (IMatterStore s in stores)
        {
            Assert.AreEqual(2 * PartDef.StorageBayCapacity, s.Capacity, 1e-3f);
            Assert.AreEqual(300f, s.Deposit(Matter.Iron, 300f, new Vec3(1f, 0f, 0f)), 1e-4f);
            Assert.AreEqual(300f, s.Amount(Matter.Iron), 1e-4f);
            Assert.AreEqual(100f, s.Take(Matter.Iron, 100f, new Vec3(1f, 0f, 0f)), 1e-4f);
            Assert.AreEqual(200f, s.Used, 1e-4f);
            Assert.IsFalse(s.IsEmpty);
            Assert.AreEqual(200f, s.Take(Matter.Iron, 999f), 1e-4f);
            Assert.IsTrue(s.IsEmpty);
        }
    }

    [Test]
    public void BaysAreBuiltFromBuiltStorageBaysOnlyAtTheirCentresInTheNetworkFrame()
    {
        ShipDesign d = Ship(out ShipPart bay, out _, out _);
        var states = new PartStates();
        var pose = new DockPose(Rot24.Identity, new Vec3(0f, 0f, 10f));
        var net = new BayNetwork();
        NetworkBuild.AddBays(net, 7, d, states, pose);
        Assert.AreEqual(2, net.Count);
        Assert.AreEqual(PartDef.StorageBayCapacity, net[0].Capacity, 1e-3f);
        Assert.AreEqual(bay.Center.Z + 10f, net[0].Centre.Z, 1e-4f);
        Assert.AreEqual(7, net[0].ShipId);
        bay.Built = false;
        var again = new BayNetwork();
        NetworkBuild.AddBays(again, 7, d, states, DockPose.Identity);
        Assert.AreEqual(1, again.Count, "a scaffold is no bay yet");
    }

    [Test]
    public void ADepositGoesToTheBayNearestTheMachineAndSpillsOverToTheNextShip()
    {
        // two ships docked: ship 1's two bays, ship 2's one bay 10 m along z
        ShipDesign a = Ship(out _, out _, out _), b = Ship(out _, out _, out _);
        PartStates sa = new PartStates(), sb = new PartStates();
        var net = new BayNetwork();
        NetworkBuild.AddBays(net, 1, a, sa, DockPose.Identity);
        NetworkBuild.AddBays(net, 2, b, sb, new DockPose(Rot24.Identity, new Vec3(0f, 0f, 10f)));
        Vec3 from = new Vec3(2.5f, 0.5f, 10.5f); // by ship 2's second bay, in the network's frame
        net.Deposit(Matter.WaterIce, 1200f, from);
        Assert.AreEqual(1000f, NetworkBuild.MatterHeld(sb), 1e-3f, "ship 2's own two bays fill first");
        Assert.AreEqual(200f, NetworkBuild.MatterHeld(sa), 1e-3f, "then the spill goes to ship 1");
    }

    [Test]
    public void ARemovedBayRehomesIntoTheRestOfTheNetworkAndOnlyWhatDoesNotFitIsLeft()
    {
        ShipDesign d = Ship(out ShipPart bay, out _, out _);
        var states = new PartStates();
        PartState gone = states.Get(bay);
        gone.SetAmount(Matter.Iron, 400f);
        gone.SetAmount(Matter.Gold, 50f);
        ShipPart other = d.Parts[2].Kind == PartKind.StorageBay ? d.Parts[2] : null;
        // the network without the removed bay: one bay with 480 of 500 taken
        var rest = new BayNetwork();
        var restState = new PartState();
        restState.SetAmount(Matter.Steel, 480f);
        rest.Add(9, new PartKey(new Int3(2, 0, 0), PartKind.StorageBay), restState, PartDef.StorageBayCapacity, Vec3.Zero);
        float left = NetworkBuild.Rehome(gone, rest, Vec3.Zero);
        Assert.AreEqual(20f, 500f - 480f, 1e-4f);
        Assert.AreEqual(430f, left, 1e-3f, "450 held, 20 fitted");
        Assert.AreEqual(430f, gone.Used, 1e-3f, "what did not fit stays in the removed state, to spill");
        Assert.AreEqual(500f, restState.Used, 1e-3f);
        Assert.IsNotNull(other);
    }

    // ------------------------------------------------------------------ spill

    [Test]
    public void ASpilledBayMakesChipsThatAddUpToExactlyWhatItHeld()
    {
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)Matter.Iron] = 400f;
        amounts[(int)Matter.Gold] = 12.5f;
        amounts[(int)Matter.Propellant] = 0.005f; // too little to be a chip
        var chips = new List<MatterSpill.Chip>();
        var rng = new System.Random(5);
        MatterSpill.Chips(amounts, chips, () => (float)rng.NextDouble());
        float iron = 0f, gold = 0f, other = 0f; int ironChips = 0;
        foreach (MatterSpill.Chip c in chips)
        {
            Assert.GreaterOrEqual(c.Mass, CannonChips.MinMass);
            if (c.Matter == Matter.Iron) { iron += c.Mass; ironChips++; }
            else if (c.Matter == Matter.Gold) gold += c.Mass;
            else other += c.Mass;
        }
        Assert.AreEqual(400f, iron, 0.01f);
        Assert.AreEqual(12.5f, gold, 0.01f);
        Assert.AreEqual(0f, other);
        Assert.That(ironChips, Is.InRange(2, 6), "a few chips, not one rock and not hundreds");
    }

    [Test]
    public void AnEmptyOrMissingBayMakesNoChips()
    {
        var chips = new List<MatterSpill.Chip> { new MatterSpill.Chip() };
        MatterSpill.Chips(null, chips, () => 0.5f);
        Assert.AreEqual(0, chips.Count);
        MatterSpill.Chips(new float[ShipStorage.MatterCount], chips, () => 0.5f);
        Assert.AreEqual(0, chips.Count);
    }

    // ------------------------------------------------------------------ part states and saves

    [Test]
    public void ARemovedPartStateIsHandedBackOnce()
    {
        ShipDesign d = Ship(out ShipPart bay, out _, out _);
        var ps = new PartStates();
        ps.Sync(d);
        ps.Get(bay).SetAmount(Matter.WaterIce, 7f);
        Assert.IsTrue(ps.Remove(PartKey.Of(bay), out PartState s));
        Assert.AreEqual(7f, s.Amount(Matter.WaterIce));
        Assert.IsFalse(ps.Remove(PartKey.Of(bay), out _));
    }

    [Test]
    public void EveryBaysMatterEveryBatterysChargeAndEveryArmsCrossfeedSurviveTheShipSave()
    {
        var r = new VesselRecord(3, "Hauler", Ship(out ShipPart bay, out ShipPart battery, out ShipPart arm));
        r.Parts.Sync(r.Design);
        r.Parts.Get(bay).SetAmount(Matter.Iron, 123.5f);
        r.Parts.Get(bay).SetAmount(Matter.WaterIce, 6f);
        r.Parts.Get(battery).ChargeKJ = 4321f;
        r.Parts.Get(arm).Crossfeed = false;
        string json = JsonUtility.ToJson(ShipsSave.ShipToData(r));
        VesselRecord back = ShipsSave.ShipFromData(JsonUtility.FromJson<ShipSaveData>(json), out _);
        ShipPart bay2 = back.Design.PartAt(bay.Origin), battery2 = back.Design.PartAt(battery.Origin), arm2 = back.Design.PartAt(arm.Origin);
        Assert.AreEqual(123.5f, back.Parts.Get(bay2).Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(6f, back.Parts.Get(bay2).Amount(Matter.WaterIce), 1e-4f);
        Assert.AreEqual(4321f, back.Parts.Get(battery2).ChargeKJ, 1e-3f);
        Assert.IsFalse(back.Parts.Get(arm2).Crossfeed);
        Assert.IsTrue(back.Parts.Get(bay2).Crossfeed);
    }

    [Test]
    public void OwnCargoCountsOnlyTheShipsOwnBays()
    {
        ShipDesign d = Ship(out ShipPart bay, out _, out _);
        var ps = new PartStates();
        ps.Get(bay).SetAmount(Matter.Iron, 70f);
        NetworkBuild.OwnCargo(d, ps, out float used, out float capacity);
        Assert.AreEqual(70f, used, 1e-4f);
        Assert.AreEqual(2 * PartDef.StorageBayCapacity, capacity, 1e-3f);
        Assert.AreEqual(70f, NetworkBuild.MatterHeld(ps), 1e-4f);
    }

    // ------------------------------------------------------------------ power requesters

    [Test]
    public void TwoDrillsOfOneShipEachGetTheirOwnAnswerAndTheirOwnShipIdsDoNotCollide()
    {
        var net = new PowerNetwork();
        var battery = new PartState();
        net.AddBattery(battery, 1000f);
        net.Generation = 0f;
        // ids from ship 4 and ship 5 (see ShipPower.RequesterId): the same part id on two ships is two requesters
        int a = 4 * 65536 + 7, b = 4 * 65536 + 8, c = 5 * 65536 + 7;
        Assert.IsTrue(net.Draw(PowerUser.Drill, a, 100f));
        Assert.IsTrue(net.Draw(PowerUser.Drill, b, 100f));
        Assert.IsTrue(net.Draw(PowerUser.Drill, c, 100f));
        net.Step(0.02f);
        Assert.AreEqual(300f, net.Demand, 1e-3f);
        Assert.AreEqual(PowerState.On, net.StateOf(PowerUser.Drill, a));
        Assert.AreEqual(200f, net.AskedByIds(PowerUser.Drill, 4 * 65536, 4 * 65536 + 0xFFFF), 1e-3f, "ship 4's two drills");
        Assert.AreEqual(100f, net.AskedByIds(PowerUser.Drill, 5 * 65536, 5 * 65536 + 0xFFFF), 1e-3f);
        Assert.AreEqual(PowerState.Idle, net.StateOfIds(PowerUser.Drill, 6 * 65536, 6 * 65536 + 0xFFFF));
        Assert.AreEqual(100f, net.AskedBy(PowerUser.Drill, b), 1e-3f);
    }

    [Test]
    public void ANetworkOfTwoShipsSharesItsBatteriesAndAllItsStoredEnergyIsOneSum()
    {
        var net = new PowerNetwork();
        var b1 = new PartState { ChargeKJ = 4000f }; var b2 = new PartState { ChargeKJ = 1000f };
        net.AddBattery(b1, 10000f); net.AddBattery(b2, 10000f);
        Assert.AreEqual(20000f, net.Capacity, 1e-3f, "capacity is the sum of the batteries");
        Assert.AreEqual(5000f, net.Stored, 1e-3f);
        Assert.IsTrue(net.TrySpend(2500f));
        Assert.AreEqual(2500f, net.Stored, 1e-2f);
        Assert.AreEqual(2000f, b1.ChargeKJ, 1e-2f, "a lump comes out of the batteries in proportion to their charge");
    }

    [Test]
    public void CraftingMachinesTakeAndDepositFromTheirOwnPosition()
    {
        ShipDesign d = Ship(out _, out _, out _);
        var states = new PartStates();
        BayNetwork net = NetworkBuild.SoloBays(1, d, states);
        // bays at x = 1.5 and 2.5: a machine near the second bay loads its output there first
        net.Deposit(Matter.Hydrogen, 10f, new Vec3(2.5f, 0.5f, 0.5f));
        Assert.AreEqual(10f, states.Get(d.PartAt(new Int3(2, 0, 0))).Amount(Matter.Hydrogen), 1e-4f);
        Assert.AreEqual(0f, states.Get(d.PartAt(new Int3(1, 0, 0))).Amount(Matter.Hydrogen));
        Assert.AreEqual(4f, net.Take(Matter.Hydrogen, 4f, new Vec3(1.5f, 0.5f, 0.5f)), 1e-4f);
    }
}
