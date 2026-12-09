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

    static FleetSaveData RoundTrip(FleetSaveData d) => JsonUtility.FromJson<FleetSaveData>(JsonUtility.ToJson(d));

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
        Assert.IsFalse(r.SetFollow(4, 1, out why), "the flown ship takes no orders");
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
        FleetRoster b = FleetSave.FromData(RoundTrip(FleetSave.ToData(r)), out string note);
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
        Assert.IsFalse(FleetSave.FromData(RoundTrip(FleetSave.ToData(r)), out _).Piloted.Order.Given);
        Assert.IsTrue(FleetSave.FromData(RoundTrip(FleetSave.ToData(r)), out _).Find(1).Order.Given);
    }
    [Test] public void AnOldSaveShowsEveryMarkerHasNoFlownShipAndReadsTheOldPlayerIdAsMe()
    {
        FleetRoster r = Roster();
        r.SetFollow(1, FleetRoster.Me, out _);
        FleetSaveData d = FleetSave.ToData(r);
        d.version = 1; d.piloted = null; d.playerName = "Old Nomad";
        foreach (VesselSaveData v in d.vessels) v.hideMarker = false;
        FleetRoster b = FleetSave.FromData(RoundTrip(d), out _);
        Assert.IsNull(b.Piloted);
        Assert.AreEqual("Old Nomad", b.PlayerName);
        Assert.AreEqual(FleetRoster.Me, b.Find(1).Order.FollowTargetId);
        Assert.IsTrue(b.Find(1).ShowMarker);
        VesselRecord first = b.EnsurePiloted(StarterFleet.TestVessel(), Here, Quat4.Identity);
        Assert.AreEqual("Old Nomad", first.Name);
        Assert.AreEqual(b.NextId - 1, first.Id);
    }
    [Test] public void TheSwapInProgressFlagIsSaved()
    {
        FleetSaveData d = FleetSave.ToData(Roster());
        d.pendingSwap = true;
        Assert.IsTrue(RoundTrip(d).pendingSwap);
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
}
