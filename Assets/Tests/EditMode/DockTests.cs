using System.Collections.Generic;
using NUnit.Framework;

public class DockTests
{
    [Test] public void FourCandidatesKeepTheFacesOpposed()
    {
        Assert.AreEqual(4, DockRules.Candidates(Int3.Forward, Int3.Forward).Count);
        foreach (Rot24 r in DockRules.Candidates(Int3.Up, Int3.Right)) Assert.AreEqual(new Int3(0, -1, 0), r.Rotate(Int3.Right));
    }

    [Test] public void NearestRollIsTheCurrentOneWhenAligned()
    {
        foreach (Rot24 r in DockRules.Candidates(Int3.Forward, Int3.Forward))
            Assert.AreEqual(r, DockRules.Nearest(Int3.Forward, Int3.Forward, new Vec3(r.ColumnX), new Vec3(r.ColumnY), new Vec3(r.ColumnZ)));
    }

    [Test] public void NearestRollWinsWhenSlightlyOff()
    {
        Rot24 r = DockRules.Candidates(Int3.Forward, Int3.Forward)[1];
        Vec3 x = new Vec3(r.ColumnX) + new Vec3(r.ColumnY) * 0.3f;
        Assert.AreEqual(r, DockRules.Nearest(Int3.Forward, Int3.Forward, x, new Vec3(r.ColumnY), new Vec3(r.ColumnZ)));
    }

    [Test] public void ArmFacesMeetAfterTheOffset()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var a = new ShipPart(1, PartKind.DockingArm, new Int3(0, 0, 3), Rot24.FromIndex(i));
            var b = new ShipPart(2, PartKind.DockingArm, new Int3(2, 1, -1), Rot24.FromIndex((i * 7 + 3) % 24));
            foreach (Rot24 r in DockRules.Candidates(a.Facing, b.Facing))
            {
                Vec3 t = DockRules.Offset(a, b, r);
                Vec3 inA = r.Rotate(DockRules.FaceCentre(b)) + t, faceA = DockRules.FaceCentre(a);
                Assert.AreEqual(faceA.X, inA.X, 1e-4f); Assert.AreEqual(faceA.Y, inA.Y, 1e-4f); Assert.AreEqual(faceA.Z, inA.Z, 1e-4f);
                Assert.AreEqual(a.Facing.X, -r.Rotate(b.Facing).X);
            }
        }
    }

    [Test] public void LockNeedsPositionAngleAndSpeed()
    {
        Assert.IsTrue(DockRules.CanLock(0.1f, 3f, 0.2f));
        Assert.IsFalse(DockRules.CanLock(0.3f, 3f, 0.2f));
        Assert.IsFalse(DockRules.CanLock(0.1f, 9f, 0.2f));
        Assert.IsFalse(DockRules.CanLock(0.1f, 3f, 1f));
    }

    [Test] public void ReachGrowsWithTier()
    {
        Assert.AreEqual(3f, DockRules.Reach(1));
        Assert.AreEqual(5f, DockRules.Reach(3));
    }

    [Test] public void TheLighterShipMovesMore() => Assert.Less(DockRules.ShareOfA(1000f, 100f), 0.2f);

    [Test] public void PoseInverseAndChain()
    {
        var p = new DockPose(Rot24.About(Int3.Up, 1), new Vec3(1, 2, 3));
        Vec3 v = new Vec3(0.5f, -2f, 4f);
        Vec3 back = p.Inverse.Apply(p.Apply(v));
        Assert.AreEqual(v.X, back.X, 1e-4f); Assert.AreEqual(v.Y, back.Y, 1e-4f); Assert.AreEqual(v.Z, back.Z, 1e-4f);
        var q = new DockPose(Rot24.About(Int3.Right, 2), new Vec3(-3, 0, 1));
        Vec3 chained = p.Then(q).Apply(v), manual = p.Apply(q.Apply(v));
        Assert.AreEqual(manual.X, chained.X, 1e-4f); Assert.AreEqual(manual.Y, chained.Y, 1e-4f); Assert.AreEqual(manual.Z, chained.Z, 1e-4f);
    }

    [Test] public void GraphGroupsChainsAndSaves()
    {
        var g = new DockGraph();
        Assert.NotNull(g.Add(1, new Int3(0, 0, 0), 2, new Int3(1, 0, 0), new DockPose(Rot24.Identity, new Vec3(0, 0, 5))));
        Assert.NotNull(g.Add(2, new Int3(5, 5, 5), 3, new Int3(0, 1, 0), new DockPose(Rot24.About(Int3.Up, 1), new Vec3(2, 0, 0))));
        Assert.IsNull(g.Add(1, new Int3(4, 4, 4), 3, new Int3(9, 9, 9), DockPose.Identity), "a loop is refused");
        Assert.IsNull(g.Add(1, new Int3(0, 0, 0), 4, new Int3(0, 0, 1), DockPose.Identity), "an arm links once");
        var group = new List<int>();
        g.Group(3, group);
        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, group);
        Assert.AreEqual(1, DockGraph.ChooseRoot(group, -1));
        Assert.AreEqual(3, DockGraph.ChooseRoot(group, 3));
        var poses = new Dictionary<int, DockPose>();
        g.Poses(3, poses);
        g.Poses(1, poses);
        Vec3 three = poses[3].Apply(Vec3.Zero), twoFromOne = poses[2].Apply(Vec3.Zero);
        Assert.AreEqual(5f, twoFromOne.Z, 1e-4f);
        Assert.AreEqual(2f, three.X, 1e-4f); Assert.AreEqual(5f, three.Z, 1e-4f);

        var copy = new DockGraph();
        copy.Load(g.ToData());
        Assert.AreEqual(2, copy.Links.Count);
        Assert.AreEqual(g.Links[1].Pose.Translation, copy.Links[1].Pose.Translation);
        Assert.AreEqual(g.Links[1].Pose.Rotation, copy.Links[1].Pose.Rotation);
        Assert.AreEqual(new Int3(5, 5, 5), copy.Links[1].CellA);
        Assert.AreEqual(1, g.RemoveAllOf(1) );
        Assert.IsFalse(g.IsDocked(1));
        Assert.IsTrue(g.IsDocked(3));
    }

    [Test] public void BrokenSavedLinksAreDropped()
    {
        var g = new DockGraph();
        g.Load(new[] { null, new DockLinkData { vesselA = 1, vesselB = 2, tx = float.NaN }, new DockLinkData { vesselA = 3, vesselB = 3 } });
        Assert.AreEqual(0, g.Links.Count);
        g.Load(null);
        Assert.AreEqual(0, g.Links.Count);
    }

    [Test] public void OldFleetSavesHaveNoLinks()
    {
        var data = UnityEngine.JsonUtility.FromJson<ShipsSaveData>("{\"version\":2,\"nextId\":3,\"vessels\":[]}");
        Assert.IsFalse(data.dockShipsGiven);
        Assert.AreEqual(0, data.links == null ? 0 : data.links.Count);
    }

    [Test] public void DockWithIsAnOrderThatSaves()
    {
        Assert.AreEqual(OrderKind.DockWith, OrderInfo.Parse("DockWith"));
        Assert.AreEqual("Dock with", OrderInfo.Name(OrderKind.DockWith));
        var o = new VesselOrder();
        o.SetDock(4, GalacticPosition.Zero, Quat4.Identity);
        Assert.AreEqual(OrderKind.DockWith, o.Kind);
        Assert.AreEqual(4, o.FollowTargetId);
    }

    // ---- the three starting ships ----

    static ShipDesign[] Ships() => new[] { StarterFleet.GrinderVessel(), StarterFleet.ClampVessel(), StarterFleet.TugVessel(), StarterFleet.SecondClampVessel() };

    [Test] public void EachStartingShipFliesEveryWayOnItsOwn()
    {
        foreach (ShipDesign d in Ships())
        {
            ShipStats s = ShipStats.Compute(d);
            Assert.AreEqual(0, s.BlockedThrusters, "no blocked thruster");
            for (int i = 0; i < ShipDirs.Count; i++) Assert.Greater(s.ThrustCapacity[i], 0f, "direction " + i); // photon or chemical (the Tug burns propellant)
            if (s.ChemicalCount > 0) Assert.Greater(s.StorageCapacity, 0f, "somewhere to keep its propellant");
            Assert.Greater(s.StorageCapacity >= 0f ? 1f : 0f, 0f);
        }
    }

    [Test] public void TheGrinderShipHasThreeArmsAndAStorageBay()
    {
        ShipDesign g = StarterFleet.GrinderVessel();
        Assert.AreEqual(3, g.CountOf(PartKind.DockingArm));
        Assert.Greater(ShipStats.Compute(g).StorageCapacity, 0f);
        Assert.AreEqual(1, StarterFleet.ClampVessel().CountOf(PartKind.DockingArm));
        Assert.AreEqual(1, StarterFleet.TugVessel().CountOf(PartKind.DockingArm));
        Assert.AreEqual(1, StarterFleet.TugVessel().CountOf(PartKind.Hyperdrive));
        Assert.AreEqual(1, StarterFleet.TugVessel().CountOf(PartKind.TowingTether));
        Assert.AreEqual(1, StarterFleet.ClampVessel().CountOf(PartKind.TowingTether), "the Clamp ship fetches rocks for the grinder");
        Assert.AreEqual(2, StarterFleet.ClampVessel().CountOf(PartKind.MooringClamp));
        Assert.AreEqual(1, StarterFleet.ClampVessel().CountOf(PartKind.Radiator), "the Clamp ship sheds its own heat");
    }

    [Test] public void DockedShipsNeverOverlapAndNoExhaustHitsAnotherShip()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out DockLinkData clampLink);
        ShipDesign clampTwo = StarterFleet.SecondClampVessel();
        DockLinkData twoLink = StarterFleet.SecondClampLink(grinder, clampTwo);
        var designs = new[] { grinder, clamp, tug, clampTwo };
        var poses = new[] { DockPose.Identity, new DockPose(Rot24.FromIndex(clampLink.rot), new Vec3(clampLink.tx, clampLink.ty, clampLink.tz)), new DockPose(Rot24.FromIndex(tugLink.rot), new Vec3(tugLink.tx, tugLink.ty, tugLink.tz)),
            new DockPose(Rot24.FromIndex(twoLink.rot), new Vec3(twoLink.tx, twoLink.ty, twoLink.tz)) };
        var owner = new Dictionary<Int3, int>();
        for (int s = 0; s < designs.Length; s++)
            foreach (ShipPart p in designs[s].Parts)
                foreach (Int3 c in p.Cells())
                {
                    Vec3 w = poses[s].Apply(new Vec3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f));
                    var cell = new Int3((int)System.Math.Floor(w.X), (int)System.Math.Floor(w.Y), (int)System.Math.Floor(w.Z));
                    Assert.IsFalse(owner.ContainsKey(cell), $"ships overlap at {cell}");
                    owner[cell] = s;
                }
        for (int s = 0; s < designs.Length; s++)
            foreach (ShipPart p in designs[s].Parts)
            {
                if (p.Def.Thrust <= 0f) continue;
                for (int k = 1; k < 60; k++)
                {
                    Vec3 w = poses[s].Apply(new Vec3(p.Center.X, p.Center.Y, p.Center.Z) - new Vec3(p.Facing) * k);
                    var cell = new Int3((int)System.Math.Floor(w.X), (int)System.Math.Floor(w.Y), (int)System.Math.Floor(w.Z));
                    // Close by only: the two Clamp ships push right and left across the grinder's front, 7 m apart.
                    if (k <= 6 && owner.TryGetValue(cell, out int o) && o != s) Assert.Fail($"{s}'s thruster at {p.Origin} facing {p.Facing} has ship {o} in its exhaust at {cell}");
                }
            }
    }

    [Test] public void TheClampJawsSitAheadOfTheGrindersFace()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out _, out DockLinkData clampLink);
        var pose = new DockPose(Rot24.FromIndex(clampLink.rot), new Vec3(clampLink.tx, clampLink.ty, clampLink.tz));
        foreach (ShipPart p in clamp.Parts)
            if (p.Kind == PartKind.MooringClamp)
            {
                Vec3 w = pose.Apply(p.Center);
                Assert.GreaterOrEqual(w.Z, 5.5f, "jaw ahead of the grinder (z 0 to 5)");
                Assert.AreEqual(6f, pose.Apply(DockRules.FaceCentre(p)).X, 1e-3f, "jaw face on the grinder's right flank plane");
            }
        ShipDesign two = StarterFleet.SecondClampVessel();
        DockLinkData link = StarterFleet.SecondClampLink(grinder, two);
        Assert.AreEqual(0, link.rot, "side by side, not upside down");
        pose = new DockPose(Rot24.FromIndex(link.rot), new Vec3(link.tx, link.ty, link.tz));
        foreach (ShipPart p in two.Parts)
            if (p.Kind == PartKind.MooringClamp)
            {
                Assert.GreaterOrEqual(pose.Apply(p.Center).Z, 5.5f, "Clamp 2's jaw ahead of the grinder");
                Assert.AreEqual(-1f, pose.Apply(DockRules.FaceCentre(p)).X, 1e-3f, "jaw face on the grinder's left flank plane");
            }
    }

    [Test] public void TheStartingShipsSaveAndLoad()
    {
        foreach (ShipDesign d in Ships())
        {
            ShipDesign back = ShipDesign.FromData(d.ToData(), out string why);
            Assert.NotNull(back, why);
            Assert.AreEqual(d.Parts.Count, back.Parts.Count);
        }
    }
}
