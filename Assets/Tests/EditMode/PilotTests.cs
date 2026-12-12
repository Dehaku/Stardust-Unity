using NUnit.Framework;
using UnityEngine;

/// <summary>Flying another ship (Pilot in the Fleet menu): ids that belong to ships, Me, the order a ship gets back, saves, markers, cargo.</summary>
public class PilotTests
{
    static readonly GalacticPosition Here = new GalacticPosition(new Long3(1, 2, 3), new Double3(10, 20, 30));

    /// <summary>Nomad (the ship flown) and vessels V1, V2, V3. Ids: V1 1, V2 2, V3 3, Nomad 4.</summary>
    static FleetRoster Roster()
    {
        var r = new FleetRoster();
        for (int i = 0; i < 3; i++) r.Add("V" + (i + 1), StarterFleet.TestVessel(), Here, Quat4.Identity);
        r.Restore("Nomad", r.NextId);
        r.EnsurePiloted(StarterFleet.TestVessel(), Here, Quat4.Identity);
        return r;
    }

    static ShipsSaveData RoundTrip(ShipsSaveData d) => JsonUtility.FromJson<ShipsSaveData>(JsonUtility.ToJson(d));

    // ---- the roster
    [Test] public void ThePilotedShipIsARecordWithItsOwnIdAndTheListHasTheOthers()
    {
        FleetRoster r = Roster();
        Assert.AreEqual(4, r.PilotedId);
        Assert.AreEqual("Nomad", r.PlayerName);
        Assert.AreEqual(3, r.Vessels.Count);
        Assert.AreEqual(4, r.AllShips().Count);
        Assert.AreEqual(4, r.AllShips()[0].Id, "the one being flown comes first");
        Assert.AreEqual(4, r.Resolve(FleetRoster.Me));
        Assert.AreEqual(2, r.Resolve(2));
    }
    [Test] public void PilotingSwapsTheRecordsAndKeepsIdsAndNames()
    {
        FleetRoster r = Roster();
        VesselRecord left = r.Pilot(2);
        Assert.AreEqual("Nomad", left.Name);
        Assert.AreEqual(2, r.PilotedId);
        Assert.AreEqual("V2", r.PlayerName);
        Assert.AreEqual(4, r.Vessels[1].Id, "Nomad takes V2's place in the list");
        Assert.AreEqual("Nomad", r.Vessels[1].Name);
        Assert.AreEqual(2, r.Resolve(FleetRoster.Me));
        Assert.IsNull(r.Pilot(2), "it is the one flown already");
        Assert.IsNull(r.Pilot(99));
    }
    [Test] public void RenamingMeRenamesTheShipFlown()
    {
        FleetRoster r = Roster();
        Assert.AreEqual("Flagship", r.Rename(FleetRoster.Me, "Flagship"));
        Assert.AreEqual("Flagship", r.Find(4).Name);
        Assert.AreEqual("V1 2", r.Rename(4, "V1"), "names stay unique among all ships");
    }

    // ---- follow: Me and ships by name
    [Test] public void FollowChoicesAreMeThenEveryShipButItself()
    {
        FleetRoster r = Roster();
        CollectionAssert.AreEqual(new[] { FleetRoster.Me, 4, 2, 3 }, r.FollowChoices(1));
        r.Pilot(1);
        CollectionAssert.AreEqual(new[] { FleetRoster.Me, 1, 4, 3 }, r.FollowChoices(2));
    }
    [Test] public void MeFollowsWhicheverShipIsFlownAndANameFollowsThatShip()
    {
        FleetRoster r = Roster();
        Assert.IsTrue(r.SetFollow(1, FleetRoster.Me, out _));
        Assert.IsTrue(r.SetFollow(2, 4, out _)); // by name: Nomad
        Assert.IsTrue(r.FollowsPlayer(1));
        Assert.IsTrue(r.FollowsPlayer(2));
        r.Pilot(3);
        Assert.IsTrue(r.FollowsPlayer(1), "Me follows the new ship");
        Assert.IsFalse(r.FollowsPlayer(2), "Nomad is only a ship now");
        Assert.AreEqual(4, r.Vessels[2].Id);
        Assert.AreEqual(4, r.Find(2).Order.FollowTargetId, "the name still points at Nomad");
        Assert.AreEqual(FleetRoster.Me, r.Find(1).Order.FollowTargetId);
    }
    [Test] public void AChainThroughMeOrTheFlownShipEndsThere()
    {
        FleetRoster r = Roster();
        r.SetFollow(1, 2, out _);
        r.SetFollow(2, FleetRoster.Me, out _);
        Assert.IsTrue(r.FollowsPlayer(1));
        Assert.IsFalse(r.InLoop(1));
        r.Pilot(1); // V1 is flown: its own follow is dormant, so V2 -> Me -> V1 is no loop
        Assert.IsFalse(r.InLoop(2));
        Assert.IsTrue(r.FollowsPlayer(2));
        Assert.AreEqual(-1, r.FollowTarget(1), "the flown ship's order is dormant");
    }
    [Test] public void ALoopThroughNamesIsStillRefused()
    {
        FleetRoster r = Roster();
        Assert.IsTrue(r.SetFollow(1, 2, out _));
        Assert.IsFalse(r.SetFollow(2, 1, out string why));
        StringAssert.Contains("already follows", why);
        Assert.IsTrue(r.SetFollow(4, 1, out why), "the flown ship may be given an order (it acts on it with its Autopilot on)");
    }

    // ---- the order a ship gets back
    [Test] public void LeavingTheFirstShipHoldsWhereItIs()
    {
        FleetRoster r = Roster();
        Assert.IsFalse(r.Piloted.Order.Given);
        VesselRecord left = r.Pilot(1);
        PilotRules.Leave(r, left, Here);
        Assert.AreEqual(OrderKind.MaintainPosition, left.Order.Kind);
        Assert.IsTrue(left.Order.HasHold);
        Assert.AreEqual(Here, left.Order.HoldPosition);
    }
    [Test] public void AFollowerGetsItsFollowBackAndFollowMeFollowsTheNewShip()
    {
        FleetRoster r = Roster();
        r.SetFollow(1, FleetRoster.Me, out _, 40f, 90f);
        r.Pilot(1);                               // fly V1 (it followed Me)
        VesselRecord left = r.Pilot(2);           // then V2: V1 is left
        PilotRules.Leave(r, left, Here);
        Assert.AreEqual(1, left.Id);
        Assert.AreEqual(OrderKind.Follow, left.Order.Kind);
        Assert.AreEqual(FleetRoster.Me, left.Order.FollowTargetId);
        Assert.AreEqual(40f, left.Order.MinFollow);
        Assert.IsTrue(r.FollowsPlayer(1));
    }
    [Test] public void AFollowThatWouldNowLoopFallsBackToHolding()
    {
        FleetRoster r = Roster();
        r.SetFollow(1, 2, out _);                 // V1 follows V2 by name
        r.Pilot(1);                               // V1 flown (dormant order)
        r.SetFollow(2, 1, out _);                 // V2 follows V1 (the flown one): fine
        VesselRecord left = r.Pilot(3);           // fly V3: V1 is left with Follow V2, V2 follows V1: a loop
        PilotRules.Leave(r, left, Here);
        Assert.AreEqual(OrderKind.MaintainPosition, left.Order.Kind);
        Assert.IsFalse(r.InLoop(1));
    }
    [Test] public void MaintainAndHarvestHoldWhereTheShipWasLeft()
    {
        FleetRoster r = Roster();
        var far = new GalacticPosition(new Long3(9, 9, 9), Double3.Zero);
        r.Find(1).Order.SetMaintain(far, Quat4.Identity);
        r.Find(2).Order.SetHarvest(far, Quat4.Identity);
        r.Find(2).Order.SetUnload(UnloadTarget.Vessel(FleetRoster.Me));
        r.Pilot(1);
        PilotRules.Leave(r, r.Pilot(2), Here);   // V1 is left
        Assert.AreEqual(Here, r.Find(1).Order.HoldPosition);
        PilotRules.Leave(r, r.Pilot(3), Here);   // V2 is left
        Assert.AreEqual(OrderKind.HarvestNearestAsteroids, r.Find(2).Order.Kind);
        Assert.AreEqual(UnloadTarget.Vessel(FleetRoster.Me), r.Find(2).Order.Unload);
    }
    [Test] public void UnloadChoicesStartWithMeAndRepairKeepsMe()
    {
        FleetRoster r = Roster();
        CollectionAssert.AreEqual(new[] { FleetRoster.Me, 4, 2, 3 }, r.OtherVessels(1));
        r.Find(1).Order.SetUnload(UnloadTarget.Vessel(FleetRoster.Me));
        r.Find(2).Order.SetUnload(UnloadTarget.Vessel(77));
        r.Repair();
        Assert.AreEqual(UnloadTarget.Vessel(FleetRoster.Me), r.Find(1).Order.Unload);
        Assert.AreEqual(UnloadTarget.None, r.Find(2).Order.Unload);
    }
    [Test] public void RefusalsSayWhy()
    {
        FleetRoster r = Roster();
        Assert.IsNull(PilotRules.Refusal(r, 1, false));
        Assert.IsNotNull(PilotRules.Refusal(r, 1, true));
        Assert.IsNotNull(PilotRules.Refusal(r, 4, false));
        Assert.IsNotNull(PilotRules.Refusal(r, 99, false));
    }

    // ---- saving
    [Test] public void TheFlownShipIsSavedWithItsIdNameAndOrderState()
    {
        FleetRoster r = Roster();
        r.SetFollow(1, FleetRoster.Me, out _);
        r.Pilot(2);
        r.Find(1).ShowMarker = false;
        FleetRoster b = ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out string note);
        Assert.IsNull(note);
        Assert.AreEqual(2, b.PilotedId);
        Assert.AreEqual("V2", b.PlayerName);
        Assert.AreEqual(3, b.Vessels.Count);
        Assert.AreEqual(FleetRoster.Me, b.Find(1).Order.FollowTargetId);
        Assert.IsFalse(b.Find(1).ShowMarker);
        Assert.IsTrue(b.Find(3).ShowMarker);
        Assert.AreEqual(r.NextId, b.NextId);
        Assert.AreEqual(r.Piloted.Design.Count, b.Piloted.Design.Count);
    }
    [Test] public void AFreshFirstShipHasNoOrderGivenAndKeepsThatThroughASave()
    {
        FleetRoster r = Roster();
        Assert.IsFalse(ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out _).Piloted.Order.Given);
        Assert.IsTrue(ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out _).Find(1).Order.Given);
    }
    [Test] public void EveryShipKeepsItsCargoChargePartStatesAndCraftingThroughTheSave()
    {
        FleetRoster r = Roster();
        VesselRecord flown = r.Piloted;
        flown.SoloBays().Deposit(Matter.Propellant, 42f, default);
        ShipPart flownBattery = flown.Design.Find(PartKind.Battery);
        Assert.IsNotNull(flownBattery);
        flown.Parts.Get(flownBattery).ChargeKJ = 77f;
        flown.Crafting.SetOn(Matter.Steel, true);
        r.Find(2).SoloBays().Deposit(Matter.Iron, 9f, default);
        r.Find(2).Parts.Get(r.Find(2).Design.Find(PartKind.Battery)).ChargeKJ = 5f;
        FleetRoster b = ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out _);
        Assert.AreEqual(42f, b.Piloted.SoloBays().Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(77f, b.Piloted.Parts.Get(b.Piloted.Design.Find(PartKind.Battery)).ChargeKJ, 1e-4f);
        Assert.IsTrue(b.Piloted.Crafting.IsOn(Matter.Steel));
        Assert.AreEqual(9f, b.Find(2).SoloBays().Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(5f, b.Find(2).Parts.Get(b.Find(2).Design.Find(PartKind.Battery)).ChargeKJ, 1e-4f);
        Assert.IsFalse(b.Find(2).Crafting.IsOn(Matter.Steel), "crafting settings are per ship");
    }
    [Test] public void OnlyAVersion3ShipsSaveLoads()
    {
        ShipsSaveData d = ShipsSave.ToData(Roster());
        string json = JsonUtility.ToJson(d);
        Assert.IsNotNull(SaveV3.LoadShips(json, JsonUtility.FromJson<ShipsSaveData>));
        d.version = 2;
        Assert.IsNull(SaveV3.LoadShips(JsonUtility.ToJson(d), JsonUtility.FromJson<ShipsSaveData>), "an old file starts a new game; it is never converted");
        Assert.IsNull(SaveV3.LoadShips("not json", JsonUtility.FromJson<ShipsSaveData>));
        Assert.IsNull(SaveV3.LoadShips("", JsonUtility.FromJson<ShipsSaveData>));
    }
    [Test] public void ThePilotedShipIsTheOneTheSaveNamesAndSwitchingMovesNoDesign()
    {
        FleetRoster r = Roster();
        ShipDesign before = r.Find(2).Design;
        r.Pilot(2);
        Assert.AreSame(before, r.Piloted.Design, "the record swaps places; its design is the same object");
        FleetRoster b = ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out _);
        Assert.AreEqual(2, b.PilotedId);
        Assert.AreEqual(4, b.AllShips().Count);
    }

    // ---- cargo and the builder drones
    [Test] public void CopyFromMakesTheAmountsTheSameAndKeepsTheCapacity()
    {
        var a = new ShipStorage(100f); a.Add(Matter.Propellant, 40f);
        var b = new ShipStorage(10f); b.Add(Matter.Propellant, 5f);
        b.CopyFrom(a);
        Assert.AreEqual(40f, b.Amount(Matter.Propellant));
        Assert.AreEqual(10f, b.Capacity);
        Assert.AreEqual(100f, a.Capacity);
        a.Take(Matter.Propellant, 40f);
        Assert.AreEqual(40f, b.Amount(Matter.Propellant), "a copy, not a link");
    }
    [Test] public void SettlingTheQueueHandsOverACarriedPartAndDropsTheRest()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0));
        d.Place(PartKind.BuilderBay, Rot24.Identity, new Int3(1, 0, 0));
        ShipPart extra = d.Place(PartKind.Hull, Rot24.Identity, new Int3(2, 0, 0));
        ShipPart scaffold = d.Place(PartKind.Hull, Rot24.Identity, new Int3(-1, 0, 0));
        scaffold.Built = false;
        var q = new BuilderQueue(d);
        int delivered = 0;
        q.Delivered += _ => delivered++;
        q.QueueRemoval(extra);
        q.QueueBuild(scaffold);
        for (float t = 0f; t < 60f && !q.IsCarrying(PartKind.Hull); t += 0.05f) q.Update(0.05f, true);
        Assert.IsTrue(q.IsCarrying(PartKind.Hull), "a drone has the removed part");
        q.Settle();
        Assert.AreEqual(1, delivered);
        Assert.AreEqual(0, q.Jobs.Count);
        Assert.IsFalse(scaffold.Built, "a scaffold stays a scaffold");
    }

    // ---- the test vessel
    [Test] public void TheTenderHasARadiatorAndTheDrillShipStillHasExactlyOne()
    {
        ShipDesign tender = StarterFleet.TestVessel();
        Assert.IsNotNull(tender.Find(PartKind.Radiator));
        int radiators = 0;
        foreach (ShipPart p in StarterFleet.DrillVessel().Parts) if (p.Kind == PartKind.Radiator) radiators++;
        Assert.AreEqual(1, radiators);
    }
    // ---- Autopilot: the flown ship acting on its own order
    [Test] public void TheFlownShipsOrderIsDormantUntilItsAutopilotIsOn()
    {
        FleetRoster r = Roster();
        Assert.IsTrue(r.SetFollow(4, 1, out _));
        Assert.AreEqual(-1, r.FollowTarget(4), "Autopilot off: the player flies it");
        r.Piloted.Autopilot = true;
        Assert.AreEqual(1, r.FollowTarget(4));
        Assert.IsFalse(r.FollowsPlayer(1));
    }
    [Test] public void AutopilotIsRefusedWhenItsFollowWouldLoop()
    {
        FleetRoster r = Roster();
        Assert.IsTrue(r.SetFollow(4, 1, out _));            // the flown ship's (dormant) order: follow V1
        Assert.IsNull(r.AutopilotRefusal());
        Assert.IsTrue(r.SetFollow(1, FleetRoster.Me, out _)); // allowed: Nomad's follow is dormant, so the chain ends at Nomad
        StringAssert.Contains("already follows", r.AutopilotRefusal());
        r.Find(1).Order.SetMaintain(Here, Quat4.Identity);
        Assert.IsNull(r.AutopilotRefusal());
        r.Piloted.Autopilot = true;
        Assert.IsFalse(r.SetFollow(1, FleetRoster.Me, out string why), "with Autopilot on, Nomad's follow of V1 counts");
        StringAssert.Contains("already follows", why);
        Assert.IsTrue(r.SetFollow(2, FleetRoster.Me, out _));
        Assert.IsFalse(r.InLoop(2));
    }
    [Test] public void AutopilotIsSavedWithTheShip()
    {
        FleetRoster r = Roster();
        r.Piloted.Autopilot = true;
        FleetRoster b = ShipsSave.FromData(RoundTrip(ShipsSave.ToData(r)), out _);
        Assert.IsTrue(b.Piloted.Autopilot);
        Assert.IsFalse(b.Find(1).Autopilot);
    }

    // ---- a ship carried by the flown one (docked to it) holds where it was carried to
    [Test] public void ACarriedShipHoldsWhereItWasLeft()
    {
        FleetRoster r = Roster();
        var there = new GalacticPosition(new Long3(1, 2, 3), new Double3(500, 20, 30));
        VesselRecord v = r.Find(1);
        v.Order.SetMaintain(Here, Quat4.Identity);
        PilotRules.Carried(v, there, Quat4.Identity);
        Assert.AreEqual(OrderKind.MaintainPosition, v.Order.Kind);
        Assert.AreEqual(there, v.Order.HoldPosition, "it doesn't fly back to where it was docked");

        VesselRecord h = r.Find(2);
        h.Order.SetHarvest(Here, Quat4.Identity);
        PilotRules.Carried(h, there, Quat4.Identity);
        Assert.AreEqual(OrderKind.HarvestNearestAsteroids, h.Order.Kind, "a harvest goes on from there");
        Assert.AreEqual(there, h.Order.HoldPosition);

        VesselRecord f = r.Find(3);
        Assert.IsTrue(r.SetFollow(3, 1, out _));
        PilotRules.Carried(f, there, Quat4.Identity);
        Assert.AreEqual(OrderKind.Follow, f.Order.Kind, "a follow is kept");
        Assert.AreEqual(1, f.Order.FollowTargetId);
    }
}
