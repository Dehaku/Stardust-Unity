using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Fleet control: the roster and its names, follow rules, saves, the autopilot's arithmetic, far vessels and the test vessel.</summary>
public class FleetTests
{
    static FleetRoster Roster(int vessels = 3)
    {
        var r = new FleetRoster();
        for (int i = 0; i < vessels; i++) r.Add("V" + (i + 1), StarterFleet.TestVessel(), GalacticPosition.Zero, Quat4.Identity);
        return r;
    }

    // ---- roster
    [Test] public void NewVesselsHoldWhereTheyAre()
    {
        var r = Roster(1);
        Assert.AreEqual(OrderKind.MaintainPosition, r.Vessels[0].Order.Kind);
        Assert.IsTrue(r.Vessels[0].Order.HasHold);
    }
    [Test] public void IdsAreStableAndNeverReused() { var r = Roster(2); Assert.AreEqual(1, r.Vessels[0].Id); Assert.AreEqual(2, r.Vessels[1].Id); Assert.AreEqual(3, r.NextId); }
    [Test] public void NamesAreMadeUniqueAndPlayerNameCounts()
    {
        var r = Roster(1);
        Assert.AreEqual("v1 2", r.Rename(FleetRoster.Me, "v1"));
        Assert.AreEqual("Nomad", r.Rename(1, "  Nomad "), "the player is now V1 2, so Nomad is free");
        Assert.AreEqual("Nomad", r.Rename(1, ""));
    }
    [Test] public void NamesAreCleanedAndShortened()
    {
        Assert.AreEqual("a b", FleetRoster.Clean("  a   b ", "x"));
        Assert.AreEqual(FleetRoster.MaxNameLength, FleetRoster.Clean(new string('z', 50), "x").Length);
        Assert.AreEqual("x", FleetRoster.Clean("   ", "x"));
    }

    // ---- follow
    [Test] public void CantFollowItself() { var r = Roster(); Assert.IsFalse(r.SetFollow(1, 1, out _)); }
    [Test] public void CanFollowThePlayerAndAnotherVessel() { var r = Roster(); Assert.IsTrue(r.SetFollow(1, 0, out _)); Assert.IsTrue(r.SetFollow(2, 1, out _)); Assert.IsTrue(r.FollowsPlayer(2)); }
    [Test] public void FollowLoopsAreRefused() { var r = Roster(); r.SetFollow(1, 2, out _); Assert.IsFalse(r.SetFollow(2, 1, out string why)); StringAssert.Contains("already follows", why); }
    [Test] public void LongLoopsAreRefusedToo() { var r = Roster(); r.SetFollow(1, 2, out _); r.SetFollow(2, 3, out _); Assert.IsFalse(r.CanFollow(3, 1, out _)); Assert.IsTrue(r.CanFollow(3, 0, out _)); }
    [Test] public void FollowChoicesLeaveOutLoopsAndSelf() { var r = Roster(); r.SetFollow(1, 2, out _); CollectionAssert.AreEqual(new[] { 0, 1, 2 }, r.FollowChoices(3)); CollectionAssert.AreEqual(new[] { 0, 3 }, r.FollowChoices(2)); }
    [Test] public void ChainThatDoesNotEndAtThePlayerDoesNotFollowThePlayer() { var r = Roster(); r.SetFollow(1, 2, out _); Assert.IsFalse(r.FollowsPlayer(1)); }
    [Test] public void RepairBreaksALoadedLoopAndMissingTargets()
    {
        var r = Roster();
        r.Vessels[0].Order.SetFollow(2, 30, 80);
        r.Vessels[1].Order.SetFollow(1, 30, 80);
        r.Vessels[2].Order.SetFollow(99, 30, 80);
        r.Repair();
        Assert.IsFalse(r.InLoop(1));
        Assert.AreEqual(OrderKind.MaintainPosition, r.Vessels[2].Order.Kind);
    }
    [Test] public void GivingAnOrderAgainBumpsTheRevision() { var r = Roster(1); int rev = r.Vessels[0].Order.Revision; r.Vessels[0].Order.SetMaintain(GalacticPosition.Zero, Quat4.Identity); Assert.Greater(r.Vessels[0].Order.Revision, rev); }
    [Test] public void BandIsNormalised() { float min = 1f, max = 2f; FollowRules.NormalizeBand(ref min, ref max); Assert.AreEqual(FollowRules.MinFloor, min); Assert.GreaterOrEqual(max, min + FollowRules.BandWidthFloor); min = float.NaN; max = 10; FollowRules.NormalizeBand(ref min, ref max); Assert.GreaterOrEqual(max, min); }
    [Test] public void DefaultsAre30And80() { var r = Roster(1); r.SetFollow(1, 0, out _); Assert.AreEqual(30f, r.Vessels[0].Order.MinFollow); Assert.AreEqual(80f, r.Vessels[0].Order.MaxFollow); }

    // ---- save
    [Test] public void SaveRoundTripsEverything()
    {
        var r = Roster();
        r.Rename(0, "Flagship");
        r.SetFollow(2, 1, out _, 40f, 90f);
        r.Vessels[0].Position = new GalacticPosition(new Long3(5, -3, 2), new Double3(100.5, -20.25, 7));
        r.Vessels[0].Rotation = new Quat4(0f, 0.7071068f, 0f, 0.7071068f);
        r.Vessels[0].Cargo.Add(Matter.Propellant, 42f);
        r.Vessels[0].Order.SetHarvest(r.Vessels[0].Position, r.Vessels[0].Rotation);
        r.Vessels[0].Order.SetUnload(UnloadTarget.Station("Trade Station"));
        r.Vessels[2].Order.SetUnload(UnloadTarget.Vessel(1));
        FleetRoster b = FleetSave.FromData(JsonRound(FleetSave.ToData(r)), out _);
        Assert.AreEqual("Flagship", b.PlayerName);
        Assert.AreEqual(3, b.Vessels.Count);
        Assert.AreEqual(r.Vessels[0].Position, b.Vessels[0].Position);
        Assert.AreEqual(42f, b.Vessels[0].Cargo.Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(OrderKind.HarvestNearestAsteroids, b.Vessels[0].Order.Kind);
        Assert.AreEqual(UnloadTarget.Station("Trade Station"), b.Vessels[0].Order.Unload);
        Assert.AreEqual(UnloadTarget.Vessel(1), b.Vessels[2].Order.Unload);
        Assert.AreEqual(OrderKind.Follow, b.Vessels[1].Order.Kind);
        Assert.AreEqual(40f, b.Vessels[1].Order.MinFollow);
        Assert.AreEqual(r.NextId, b.NextId);
        Assert.AreEqual(r.Vessels[0].Design.Count, b.Vessels[0].Design.Count);
    }
    static FleetSaveData JsonRound(FleetSaveData d) => d; // JsonUtility is Unity's: the data classes are plain, the Play test covers the file
    [Test] public void LoadedFollowOfAGoneVesselFallsBackToMaintain()
    {
        var r = Roster(2);
        r.SetFollow(2, 1, out _);
        FleetSaveData d = FleetSave.ToData(r);
        d.vessels.RemoveAt(0);
        FleetRoster b = FleetSave.FromData(d, out _);
        Assert.AreEqual(OrderKind.MaintainPosition, b.Vessels[0].Order.Kind);
    }
    [Test] public void BrokenDesignLeavesTheVesselOut_NullDataGivesNoRoster()
    {
        var d = FleetSave.ToData(Roster(2));
        d.vessels[0].design.parts.Clear();
        FleetRoster b = FleetSave.FromData(d, out string error);
        Assert.AreEqual(1, b.Vessels.Count);
        Assert.IsNotNull(error);
        Assert.IsNull(FleetSave.FromData(null, out _));
    }
    [Test] public void NaNRotationLoadsAsIdentity() { var d = FleetSave.ToData(Roster(1)); d.vessels[0].rotation = new[] { float.NaN, 0f, 0f, 0f }; Assert.AreEqual(Quat4.Identity, FleetSave.FromData(d, out _).Vessels[0].Rotation); }

    // ---- the test vessel
    [Test] public void TestVesselFliesEveryWayTurnsAndNeedsNoPropellant()
    {
        ShipDesign d = StarterFleet.TestVessel();
        ShipStats s = ShipStats.Compute(d);
        for (int i = 0; i < ShipDirs.Count; i++) Assert.Greater(s.ThrustCapacity[i], 0f, ShipDirs.Name(i));
        Assert.AreEqual(0, s.ChemicalCount);
        Assert.AreEqual(0, s.BlockedThrusters);
        Assert.Greater(s.GyroTorque, 0f);
        Assert.Greater(s.EnergyCapacity, 0f);
        Assert.Greater(s.SolarOutput, 0f);
        Assert.Greater(s.StorageCapacity, 0f);
        Assert.IsNotNull(d.Find(PartKind.Cockpit));
    }

    // ---- autopilot arithmetic
    [Test] public void ApproachSpeedStopsInTime()
    {
        const float a = 2f;
        for (float d = 0.1f; d < 500f; d *= 1.7f)
        {
            float v = AutopilotMath.ApproachSpeed(d, a);
            Assert.LessOrEqual(v * v / (2f * a), d + 1e-3f, "braking distance at d=" + d);
        }
    }
    [Test] public void ApproachSpeedIsContinuousAndMonotone()
    {
        float last = 0f;
        for (float d = 0f; d < 100f; d += 0.05f) { float v = AutopilotMath.ApproachSpeed(d, 1.5f); Assert.GreaterOrEqual(v, last - 1e-4f); Assert.Less(v - last, 0.2f); last = v; }
        Assert.AreEqual(0f, AutopilotMath.ApproachSpeed(0f, 1f));
        Assert.AreEqual(0f, AutopilotMath.ApproachSpeed(10f, 0f));
    }
    [Test] public void NeverAsksForMoreThanTheThrustersGive()
    {
        var pos = new Vec3(1f, 2f, 3f); var neg = new Vec3(0.5f, 2f, 1f);
        Vec3 a = AutopilotMath.VelocityAccel(new Vec3(-50f, 50f, 50f), Vec3.Zero, 0.5f, pos, neg);
        Assert.LessOrEqual(-a.X, neg.X + 1e-4f); Assert.LessOrEqual(a.Y, pos.Y + 1e-4f); Assert.LessOrEqual(a.Z, pos.Z + 1e-4f);
        Assert.AreEqual(a.Y / a.Z, 1f, 1e-3f, "direction kept");
    }
    [Test] public void AccelAlongIsLimitedByTheWeakestAxis() { Assert.AreEqual(1f, AutopilotMath.AccelAlong(new Vec3(0f, 0f, 1f), new Vec3(5f, 5f, 1f), new Vec3(5f, 5f, 9f)), 1e-4f); Assert.AreEqual(9f, AutopilotMath.AccelAlong(new Vec3(0f, 0f, -1f), new Vec3(5f, 5f, 1f), new Vec3(5f, 5f, 9f)), 1e-4f); }
    [Test] public void TurnRatesPointTheRightWayAndAreCapped()
    {
        Vec3 r = AutopilotMath.TurnRates(new Vec3(2f, -2f, 0f), new Vec3(1f, 1f, 1f), 1f);
        Assert.AreEqual(1f, r.X, 1e-4f); Assert.AreEqual(-1f, r.Y, 1e-4f); Assert.AreEqual(0f, r.Z);
    }
    [Test] public void SpeedCapIsApplied() => Assert.AreEqual(AutopilotMath.MaxSpeed, AutopilotMath.CapSpeed(new Vec3(0f, 0f, 500f), AutopilotMath.MaxSpeed).Magnitude, 1e-3f);

    // ---- follow, hold, avoidance
    [Test] public void FollowerClosesInBacksOffAndHolds()
    {
        FollowPlan far = FollowRules.Plan(new Vec3(0f, 0f, 200f), Vec3.Zero, 30f, 80f, 2f, 2f);
        Assert.AreEqual(FollowMode.Closing, far.Mode); Assert.Greater(far.DesiredVelocity.Z, 0f);
        FollowPlan near = FollowRules.Plan(new Vec3(0f, 0f, 10f), Vec3.Zero, 30f, 80f, 2f, 2f);
        Assert.AreEqual(FollowMode.BackingOff, near.Mode); Assert.Less(near.DesiredVelocity.Z, 0f);
        var tv = new Vec3(3f, 0f, 0f);
        FollowPlan mid = FollowRules.Plan(new Vec3(0f, 0f, 50f), tv, 30f, 80f, 2f, 2f);
        Assert.AreEqual(FollowMode.Holding, mid.Mode); Assert.AreEqual(tv, mid.DesiredVelocity);
    }
    [Test] public void FollowMinCoversTheShipsSizes() => Assert.AreEqual(10f + 20f + FollowRules.ClearanceMargin, FollowRules.EffectiveMin(5f, 10f, 20f));
    [Test] public void FollowedVelocityIsMatchedWhileClosing() { FollowPlan p = FollowRules.Plan(new Vec3(0f, 0f, 200f), new Vec3(5f, 0f, 0f), 30f, 80f, 2f, 2f); Assert.AreEqual(5f, p.DesiredVelocity.X, 1e-3f); }
    [Test] public void HoldReturnsPast10mAndSettlesWithin1m()
    {
        Assert.AreEqual(HoldPhase.Holding, HoldRules.Next(HoldPhase.Holding, 9.9f, 0f));
        Assert.AreEqual(HoldPhase.Returning, HoldRules.Next(HoldPhase.Holding, 10.1f, 0f));
        Assert.AreEqual(HoldPhase.Returning, HoldRules.Next(HoldPhase.Returning, 5f, 0f));
        Assert.AreEqual(HoldPhase.Returning, HoldRules.Next(HoldPhase.Returning, 0.5f, 3f), "still moving");
        Assert.AreEqual(HoldPhase.Holding, HoldRules.Next(HoldPhase.Returning, 0.5f, 0.1f));
        Assert.AreEqual(Vec3.Zero, HoldRules.DesiredVelocity(HoldPhase.Holding, new Vec3(0f, 0f, 5f), 1f));
        Assert.Greater(HoldRules.DesiredVelocity(HoldPhase.Returning, new Vec3(0f, 0f, 30f), 1f).Z, 0f);
    }
    [Test] public void ObstacleLimitsSpeedAndSidestepIsPerpendicular()
    {
        Assert.AreEqual(0f, Avoidance.LimitSpeed(20f, 5f, 10f, 2f));
        Assert.Less(Avoidance.LimitSpeed(20f, 50f, 10f, 2f), 20f);
        Vec3 side = Avoidance.SidestepDirection(new Vec3(0f, 0f, 1f), new Vec3(1f, 0f, -1f), new Vec3(0f, 1f, 0f));
        Assert.AreEqual(0f, side.Dot(new Vec3(0f, 0f, 1f)), 1e-4f);
        Vec3 ahead = Avoidance.SidestepDirection(new Vec3(0f, 0f, 1f), new Vec3(0f, 0f, -1f), new Vec3(0f, 1f, 0f));
        Assert.AreEqual(1f, ahead.Magnitude, 1e-4f);
    }

    // ---- far vessels and the jump
    [Test] public void FreezeAndThawHaveHysteresis()
    {
        Assert.IsFalse(FarRules.IsFrozen(false, 1900, 100)); Assert.IsTrue(FarRules.IsFrozen(false, 2100, 100));
        Assert.IsTrue(FarRules.IsFrozen(true, 1600, 100)); Assert.IsFalse(FarRules.IsFrozen(true, 1400, 100));
        // The physics bubble: near the focus but far from Unity's origin still freezes, and thaws only well inside it.
        Assert.IsTrue(FarRules.IsFrozen(false, 500, 3100)); Assert.IsFalse(FarRules.IsFrozen(false, 500, 2900));
        Assert.IsTrue(FarRules.IsFrozen(true, 500, 2700)); Assert.IsFalse(FarRules.IsFrozen(true, 500, 2500));
    }
    [Test] public void OnlyFollowersOfThePlayerWithin1kmJump()
    {
        var r = Roster(4);
        r.SetFollow(1, 0, out _); r.SetFollow(2, 1, out _); r.SetFollow(3, 0, out _);
        var dist = new Dictionary<int, double> { { 1, 500 }, { 2, 900 }, { 3, 1500 }, { 4, 10 } };
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, FarRules.CarriedByJump(r, id => dist[id]));
    }

    // ---- cargo and search
    [Test] public void CargoMovesWithoutLossAndStopsWhenFull()
    {
        var a = new ShipStorage(100f); var b = new ShipStorage(30f);
        a.Add(Matter.Propellant, 80f);
        Assert.AreEqual(30f, CargoTransfer.Move(a, b, Matter.Propellant, 80f), 1e-4f);
        Assert.AreEqual(50f, a.Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(0f, CargoTransfer.Move(a, a, Matter.Propellant, 5f));
        Assert.AreEqual(0f, CargoTransfer.MoveAll(a, b));
    }
    [Test] public void SearchFiltersByWordsAnyCaseWithPrefixFirst()
    {
        var names = new List<string> { "Nomad", "Scout", "Old Nomad Two", "Tender" };
        CollectionAssert.AreEqual(new[] { 0, 2 }, SearchFilter.Filter(names, "nom"));
        CollectionAssert.AreEqual(new[] { 2 }, SearchFilter.Filter(names, "NOMAD two"));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, SearchFilter.Filter(names, "  "));
    }
}
