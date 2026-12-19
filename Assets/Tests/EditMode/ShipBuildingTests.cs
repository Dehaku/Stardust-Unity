using System.Collections.Generic;
using NUnit.Framework;

public class Rot24Tests
{
    static List<Rot24> All()
    {
        var list = new List<Rot24>();
        for (int i = 0; i < Rot24.Count; i++) list.Add(Rot24.FromIndex(i));
        return list;
    }

    [Test]
    public void ThereAre24DistinctRightHandedTurns()
    {
        var seen = new HashSet<string>();
        foreach (Rot24 r in All())
        {
            Assert.AreEqual(r.ColumnZ, r.ColumnX.Cross(r.ColumnY), $"rotation {r.Index} must be right-handed (no mirrors)");
            Assert.AreEqual(1, r.ColumnX.Abs().X + r.ColumnX.Abs().Y + r.ColumnX.Abs().Z);
            seen.Add($"{r.ColumnX}{r.ColumnY}{r.ColumnZ}");
        }
        Assert.AreEqual(24, seen.Count);
        Assert.AreEqual(Int3.Right, Rot24.Identity.ColumnX);
        Assert.AreEqual(Int3.Forward, Rot24.Identity.Rotate(Int3.Forward));
    }

    [Test]
    public void InverseAndCompositionAgreeWithApplyingTheTurns()
    {
        var probe = new Int3(2, 3, 5);
        foreach (Rot24 a in All())
        {
            Assert.AreEqual(Rot24.Identity, a.Then(a.Inverse));
            Assert.AreEqual(probe, a.Inverse.Rotate(a.Rotate(probe)));
            foreach (Rot24 b in All())
                Assert.AreEqual(b.Rotate(a.Rotate(probe)), a.Then(b).Rotate(probe));
        }
    }

    [Test]
    public void AQuarterTurnAboutZMovesXToY()
    {
        Rot24 r = Rot24.About(Int3.Forward, 1);
        Assert.AreEqual(Int3.Up, r.Rotate(Int3.Right));
        Assert.AreEqual(new Int3(-1, 0, 0), r.Rotate(Int3.Up));
        Assert.AreEqual(Int3.Forward, r.Rotate(Int3.Forward));
        Assert.AreEqual(Rot24.Identity, Rot24.About(Int3.Up, 4));
        Assert.AreEqual(Rot24.About(Int3.Right, -1), Rot24.About(Int3.Right, 3));
    }

    [Test]
    public void RotateAboutTheNormalAndTipTogetherReachAll24()
    {
        // The build ghost's two keys: R turns it about the face normal, T tips it about a perpendicular axis.
        var seen = new HashSet<int> { 0 };
        var queue = new Queue<Rot24>();
        queue.Enqueue(Rot24.Identity);
        Int3 normal = Int3.Up, tip = Int3.Right;
        while (queue.Count > 0)
        {
            Rot24 r = queue.Dequeue();
            foreach (Rot24 next in new[] { r.Turned(normal), r.Turned(tip) })
                if (seen.Add(next.Index)) queue.Enqueue(next);
        }
        Assert.AreEqual(24, seen.Count);
    }

    [Test]
    public void FacingGivesATurnThatPointsZWhereWanted()
    {
        foreach (Int3 dir in new[] { Int3.Right, -Int3.Right, Int3.Up, -Int3.Up, Int3.Forward, -Int3.Forward })
            Assert.AreEqual(dir, Rot24.Facing(dir).Rotate(Int3.Forward));
    }

    [Test]
    public void ASolarPanelTakesThreeFootprintsAndFaces24Ways()
    {
        Int3 size = PartDef.Of(PartKind.SolarGenerator).Size; // 3 x 3 x 1
        Assert.AreEqual(new Int3(3, 3, 1), size);
        var footprints = new Dictionary<Int3, int>();
        var poses = new HashSet<string>();
        foreach (Rot24 r in All())
        {
            Int3 f = r.Footprint(size);
            Assert.AreEqual(9, f.Volume, "always 9 cells");
            footprints[f] = footprints.TryGetValue(f, out int n) ? n + 1 : 1;
            poses.Add($"{f}{r.Rotate(Int3.Forward)}{r.Rotate(Int3.Right)}");
        }
        Assert.AreEqual(3, footprints.Count);
        Assert.AreEqual(8, footprints[new Int3(3, 3, 1)]);
        Assert.AreEqual(8, footprints[new Int3(3, 1, 3)]);
        Assert.AreEqual(8, footprints[new Int3(1, 3, 3)]);
        Assert.AreEqual(24, poses.Count); // every turn is a different way of lying (which way the panel faces, and its spin)
    }
}

public class ShipDesignTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipDesign WithHull()
    {
        var d = new ShipDesign();
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, Int3.Zero));
        return d;
    }

    [Test]
    public void TheFirstPartCanGoAnywhereAndFillsItsCells()
    {
        var d = new ShipDesign();
        ShipPart g = d.Place(PartKind.Grinder, Id, new Int3(3, -2, 7));
        Assert.IsNotNull(g);
        Assert.AreEqual(125, new List<Int3>(g.Cells()).Count);
        Assert.AreSame(g, d.PartAt(new Int3(7, 2, 11)));
        Assert.IsNull(d.PartAt(new Int3(8, 2, 11)));
        Assert.AreEqual(new Vec3(5.5f, 0.5f, 9.5f), g.Center);
    }

    [Test]
    public void ANewPartMustTouchAFaceAndMayNotOverlap()
    {
        ShipDesign d = WithHull();
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, Int3.Zero, out string overlap));
        StringAssert.Contains("Overlaps", overlap);
        Assert.IsTrue(d.CanPlace(PartKind.Hull, Id, new Int3(1, 0, 0), out _));
        Assert.IsTrue(d.CanPlace(PartKind.Hull, Id, new Int3(0, 0, -1), out _));
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, new Int3(1, 1, 0), out string edge), "an edge is not a face");
        StringAssert.Contains("face", edge);
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, new Int3(1, 1, 1), out _), "a corner is not a face");
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, new Int3(5, 0, 0), out _));
    }

    [Test]
    public void ABigPartTouchingOnOneCellIsEnoughButOverlapStillCounts()
    {
        ShipDesign d = WithHull();
        // 3 x 3 x 1 flat in z at z = 1: sits on the hull's +Z face with its middle cell over it.
        Int3 origin = ShipDesign.OriginOnFace(new Int3(3, 3, 1), Int3.Zero, Int3.Forward);
        Assert.AreEqual(new Int3(-1, -1, 1), origin);
        Assert.IsTrue(d.CanPlace(PartKind.SolarGenerator, Id, origin, out _));
        // Moved a cell sideways it still touches (an edge cell is over the hull's face)... but sunk into it, it overlaps.
        Assert.IsTrue(d.CanPlace(PartKind.SolarGenerator, Id, new Int3(0, 0, 1), out _));
        Assert.IsFalse(d.CanPlace(PartKind.SolarGenerator, Id, new Int3(-1, -1, 0), out string why));
        StringAssert.Contains("Overlaps", why);
        Assert.IsFalse(d.CanPlace(PartKind.SolarGenerator, Id, new Int3(1, 0, 1), out _), "its cells only meet the hull at an edge");
    }

    [Test]
    public void OriginOnFaceSitsOutsideTheFaceAndCentresOnTheHitCell()
    {
        // Pointing at the +X face of cell (4,2,2) with a 5-wide part: it starts at x 5 and is centred in y and z.
        Assert.AreEqual(new Int3(5, 0, 0), ShipDesign.OriginOnFace(new Int3(5, 5, 5), new Int3(4, 2, 2), Int3.Right));
        // A face pointing in -X: the part ends at the face.
        Assert.AreEqual(new Int3(-5, 0, 0), ShipDesign.OriginOnFace(new Int3(5, 5, 5), new Int3(0, 2, 2), -Int3.Right));
        Assert.AreEqual(new Int3(1, 7, 1), ShipDesign.OriginOnFace(new Int3(3, 1, 3), new Int3(2, 6, 2), Int3.Up));
        Assert.AreEqual(new Int3(2, 3, 2), ShipDesign.OriginOnFace(new Int3(1, 1, 1), new Int3(2, 3, 3), -Int3.Forward));
    }

    [Test]
    public void TheGrinderAndTheTractorAreOnePerShip()
    {
        ShipDesign d = WithHull();
        Assert.IsNotNull(d.Place(PartKind.Grinder, Id, new Int3(1, -2, -2)));
        Assert.IsFalse(d.CanPlace(PartKind.Grinder, Id, new Int3(-6, -2, -2), out string why));
        StringAssert.Contains("Only one", why);
        Assert.IsNotNull(d.Place(PartKind.TowingTether, Id, new Int3(-1, 0, 0)));
        Assert.IsFalse(d.CanPlace(PartKind.TowingTether, Id, new Int3(0, -1, 0), out _));
    }

    [Test]
    public void ThePartsAreStoredWithTheirTurn()
    {
        var d = WithHull();
        Rot24 up = Rot24.Facing(Int3.Up);
        ShipPart t = d.Place(PartKind.Thruster, up, new Int3(1, 0, 0));
        Assert.AreEqual(Int3.Up, t.Facing);
        // A flat panel turned to lie in x-z: its footprint is 3 x 1 x 3.
        ShipPart s = d.Place(PartKind.SolarGenerator, Rot24.About(Int3.Right, 1), new Int3(0, 1, -1));
        Assert.IsNotNull(s);
        Assert.AreEqual(new Int3(3, 1, 3), s.Footprint);
    }

    [Test]
    public void TheLastPartCantBeRemoved()
    {
        ShipDesign d = WithHull();
        Assert.IsFalse(d.CanRemove(d.Parts[0], out string why));
        StringAssert.Contains("last", why);
        Assert.IsFalse(d.Remove(d.Parts[0], out _));
        Assert.AreEqual(1, d.Count);
    }

    [Test]
    public void RemovingAPartThatWouldSplitTheShipIsRefused()
    {
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        Assert.IsFalse(d.CanRemove(b, out string why));
        StringAssert.Contains("split", why);
        Assert.IsTrue(d.CanRemove(a, out _));
        Assert.IsTrue(d.CanRemove(c, out _));
        Assert.IsTrue(d.Remove(c, out _));
        Assert.IsNull(d.PartAt(new Int3(2, 0, 0)));
        Assert.IsTrue(d.CanPlace(PartKind.Hull, Id, new Int3(2, 0, 0), out _), "its cell is free again");
        Assert.IsTrue(d.IsConnected());
    }

    [Test]
    public void ARingCanLoseOnePartButNotTwoNeighbours()
    {
        // A 2 x 2 ring of hulls (in x-y) with a tail: any one of the ring can go, the tail's root cannot.
        var d = new ShipDesign();
        ShipPart a = d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart b = d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipPart c = d.Place(PartKind.Hull, Id, new Int3(1, 1, 0));
        ShipPart e = d.Place(PartKind.Hull, Id, new Int3(0, 1, 0));
        ShipPart tail = d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        Assert.IsTrue(d.CanRemove(c, out _));
        Assert.IsTrue(d.CanRemove(e, out _));
        Assert.IsFalse(d.CanRemove(b, out _), "the tail hangs off b");
        d.Remove(c, out _);
        Assert.IsFalse(d.CanRemove(a, out _), "the ring is open now: e hangs off a");
        Assert.IsTrue(d.CanRemove(e, out _));
        Assert.IsTrue(d.CanRemove(tail, out _));
    }

    [Test]
    public void PartsTouchingOnlyAtAnEdgeAreNotConnected()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 1, 0));
        Assert.IsTrue(d.IsConnected());
        // A hull at (2,2,0) shares only an edge with (1,1,0): it touches nothing by a face.
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, new Int3(2, 2, 0), out _));
    }

    [Test]
    public void ASavedDesignComesBackTheSameWithItsScaffoldsStillScaffolds()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart scaffold = d.Place(PartKind.Hull, Id, new Int3(-1, -1, 0), out _);
        Assert.IsNull(scaffold, "(-1,-1,0) only touches the grinder at an edge");
        scaffold = d.Place(PartKind.Hull, Id, new Int3(5, 3, 0), out _);
        Assert.IsNotNull(scaffold);
        scaffold.Built = false;

        ShipDesignData data = d.ToData();
        Assert.AreEqual(d.Count, data.parts.Count);
        ShipDesign copy = ShipDesign.FromData(data, out string error);
        Assert.IsNull(error);
        Assert.AreEqual(d.Count, copy.Count);
        Assert.IsFalse(copy.PartAt(new Int3(5, 3, 0)).Built, "the scaffold is saved as a scaffold");
        Assert.IsTrue(copy.PartAt(new Int3(0, 0, 0)).Built);
        var a = ShipStats.Compute(StarterShip.Create());
        var b = ShipStats.Compute(copy);
        Assert.AreEqual(a.Mass, b.Mass, 1e-3f);
        Assert.AreEqual(a.Com, b.Com);
        Assert.AreEqual(a.Thrusters.Count, b.Thrusters.Count);
    }

    [Test]
    public void BadSavedDataIsRefusedWithAReason()
    {
        Assert.IsNull(ShipDesign.FromData(null, out string e1)); Assert.IsNotNull(e1);
        Assert.IsNull(ShipDesign.FromData(new ShipDesignData(), out string e2)); Assert.IsNotNull(e2);

        var unknown = new ShipDesignData();
        unknown.parts.Add(new ShipPartData { kind = "Warp drive" });
        Assert.IsNull(ShipDesign.FromData(unknown, out string e3)); StringAssert.Contains("Unknown", e3);

        var overlap = new ShipDesignData();
        overlap.parts.Add(new ShipPartData { kind = "Hull" });
        overlap.parts.Add(new ShipPartData { kind = "Hull" });
        Assert.IsNull(ShipDesign.FromData(overlap, out string e4)); StringAssert.Contains("Overlaps", e4);

        var apart = new ShipDesignData();
        apart.parts.Add(new ShipPartData { kind = "Hull" });
        apart.parts.Add(new ShipPartData { kind = "Hull", x = 4 });
        Assert.IsNull(ShipDesign.FromData(apart, out string e5)); Assert.IsNotNull(e5);

        var badRot = new ShipDesignData();
        badRot.parts.Add(new ShipPartData { kind = "Hull", rot = 99 });
        Assert.IsNull(ShipDesign.FromData(badRot, out string e6)); StringAssert.Contains("orientation", e6);
    }
}

public class ShipStatsTests
{
    static readonly Rot24 Id = Rot24.Identity;

    [Test]
    public void OneCellWeighsTenAndIsASolidCube()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, Int3.Zero);
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(10f, s.Mass, 1e-4f);
        Assert.AreEqual(new Vec3(0.5f, 0.5f, 0.5f), s.Com);
        Assert.AreEqual(10f / 6f, s.Inertia[0], 1e-4f); // m a² / 6 for a unit cube: m (1 + 1) / 12
        Assert.AreEqual(10f / 6f, s.Inertia[4], 1e-4f);
        Assert.AreEqual(0f, s.Inertia[1], 1e-5f);
        Assert.AreEqual(1, s.PartCount);
    }

    [Test]
    public void TheGrinderAloneIs1250AndAUniformCube()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Grinder, Id, new Int3(-2, -2, -2));
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1250f, s.Mass, 1e-2f);
        Assert.AreEqual(PartDef.GrinderMass, s.Mass, 1e-2f);
        Assert.AreEqual(new Vec3(0.5f, 0.5f, 0.5f), s.Com);
        float expected = 1250f * (25f + 25f) / 12f; // a cube of side 5
        Assert.AreEqual(expected, s.Inertia[0], 0.05f);
        Assert.AreEqual(expected, s.Inertia[4], 0.05f);
        Assert.AreEqual(expected, s.Inertia[8], 0.05f);
        Assert.AreEqual(expected, s.PrincipalMoments.X, 0.05f);
    }

    [Test]
    public void TwoCellsMoveTheCentreOfMassAndGiveABeamsInertia()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(20f, s.Mass, 1e-4f);
        Assert.AreEqual(new Vec3(1f, 0.5f, 0.5f), s.Com);
        // About x (along the bar) only the cells' own inertia: 2 x 10/6. About y and z: 2 x (10 x 0.5² + 10/6).
        Assert.AreEqual(20f / 6f, s.Inertia[0], 1e-3f);
        Assert.AreEqual(2f * (10f * 0.25f + 10f / 6f), s.Inertia[4], 1e-3f);
        Assert.AreEqual(2f * (10f * 0.25f + 10f / 6f), s.Inertia[8], 1e-3f);
        Assert.AreEqual(20f / 6f, s.InertiaAbout(new Vec3(1, 0, 0)), 1e-3f);
    }

    [Test]
    public void ALShapeHasOffDiagonalInertiaAndPrincipalAxesThatDiagonaliseIt()
    {
        // Cells: a bar of 3 along x plus a cell above its end: the tensor has a product term in x-y.
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(2, 1, 0));
        ShipStats s = ShipStats.Compute(d);
        Assert.Greater(System.Math.Abs(s.Inertia[1]), 1e-3f);
        Vec3[] axes = { s.PrincipalAxisX, s.PrincipalAxisY, s.PrincipalAxisZ };
        float[] moments = { s.PrincipalMoments.X, s.PrincipalMoments.Y, s.PrincipalMoments.Z };
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(1f, axes[i].Magnitude, 1e-4f);
            Vec3 iv = s.TimesInertia(axes[i]);
            Assert.AreEqual(moments[i] * axes[i].X, iv.X, 1e-2f);
            Assert.AreEqual(moments[i] * axes[i].Y, iv.Y, 1e-2f);
            Assert.AreEqual(moments[i] * axes[i].Z, iv.Z, 1e-2f);
        }
        Assert.AreEqual(s.Inertia[0] + s.Inertia[4] + s.Inertia[8], moments[0] + moments[1] + moments[2], 1e-2f); // the trace is the same in any axes
        Assert.AreEqual(1f, s.PrincipalAxisX.Cross(s.PrincipalAxisY).Dot(s.PrincipalAxisZ), 1e-3f); // right-handed
    }

    [Test]
    public void ScaffoldsAddNothingUntilBuilt()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart bay = d.Place(PartKind.StorageBay, Id, new Int3(1, 0, 0));
        bay.Built = false;
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(10f, s.Mass, 1e-4f);
        Assert.AreEqual(0f, s.StorageCapacity);
        bay.Built = true;
        s = ShipStats.Compute(d);
        Assert.AreEqual(20f, s.Mass, 1e-4f);
        Assert.AreEqual(500f, s.StorageCapacity);
    }

    [Test]
    public void CapacityIsTheSumOfTheStorageBaysAndGyroTorqueTheSumOfTheGyros()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        Assert.AreEqual(0f, ShipStats.Compute(d).StorageCapacity);
        d.Place(PartKind.StorageBay, Id, new Int3(1, 0, 0));
        d.Place(PartKind.StorageBay, Id, new Int3(2, 0, 0));
        d.Place(PartKind.Gyroscope, Id, new Int3(0, 1, 0));
        d.Place(PartKind.Gyroscope, Id, new Int3(0, 2, 0));
        d.Place(PartKind.Gyroscope, Id, new Int3(0, 3, 0));
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1000f, s.StorageCapacity);
        Assert.AreEqual(45000f, s.GyroTorque);
        Assert.AreEqual(3, s.GyroCount);
    }

    [Test]
    public void ThrustersPushAlongTheirFacingAndNeedTheCellBehindClear()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        ShipPart t = d.Place(PartKind.Thruster, Rot24.Facing(Int3.Up), new Int3(1, 0, 0)); // pushes up; its nozzle is on the underside
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1, s.Thrusters.Count);
        Assert.AreEqual(Int3.Up, s.Thrusters[0].Direction);
        Assert.IsTrue(s.Thrusters[0].Active);
        Assert.AreEqual(3000f, s.ThrustCapacity[ShipDirs.Index(Int3.Up)]);
        Assert.AreEqual(3000f / 20f, s.MaxAcceleration(ShipDirs.Index(Int3.Up)), 1e-3f);
        Assert.AreEqual(0f, s.MaxAcceleration(ShipDirs.Index(Int3.Forward)));

        // A part under it fills the exhaust cell: it can't fire (and still counts as a thruster, blocked).
        d.Place(PartKind.Hull, Id, new Int3(1, -1, 0));
        s = ShipStats.Compute(d);
        Assert.IsFalse(s.Thrusters[0].Active);
        Assert.AreEqual(1, s.BlockedThrusters);
        Assert.AreEqual(0f, s.ThrustCapacity[ShipDirs.Index(Int3.Up)]);
        Assert.AreEqual(t.Id, s.Thrusters[0].PartId);
    }

    [Test]
    public void AnAxisThatNoThrusterFacesHasNoAcceleration()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, 1));
        ShipStats s = ShipStats.Compute(d);
        // The thruster is in front of the hull and pushes forward: its exhaust cell is the hull's, so it's blocked. Turn it round.
        Assert.AreEqual(1, s.BlockedThrusters);
        var e = new ShipDesign();
        e.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        e.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, -1)); // behind the hull, pushing forward
        s = ShipStats.Compute(e);
        Assert.AreEqual(0, s.BlockedThrusters);
        Assert.Greater(s.MaxAcceleration(ShipDirs.Index(Int3.Forward)), 0f);
        for (int i = 0; i < ShipDirs.Count; i++)
            if (i != ShipDirs.Index(Int3.Forward)) Assert.AreEqual(0f, s.MaxAcceleration(i), 0f, ShipDirs.Name(i));
    }

    [Test]
    public void NoGyroscopesMeansNoTurning()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, Int3.Zero);
        ShipStats s = ShipStats.Compute(d);
        for (int axis = 0; axis < 3; axis++) Assert.AreEqual(0f, s.MaxAngularAcceleration(axis));
        d.Place(PartKind.Gyroscope, Id, new Int3(1, 0, 0));
        s = ShipStats.Compute(d);
        Assert.Greater(s.MaxAngularAcceleration(1), 0f);
        Assert.AreEqual(15000f / s.InertiaAbout(new Vec3(0, 1, 0)), s.MaxAngularAcceleration(1), 1e-3f);
    }
}

public class ThrustAllocatorTests
{
    static readonly Rot24 Id = Rot24.Identity;

    [Test]
    public void ThrottleIsTheWantedForceOverWhatThrustersFacingThatWayCanGive()
    {
        // The two main thrusters give 6,000 N forward. The two photon thrusters beside them take the first 300 N of any forward push,
        // so the chemical thrusters share only what is left: the throttle is (wanted - photon share) over their 6,000 N.
        ShipStats s = ShipStats.Compute(StarterShip.Create());
        var throttles = new float[s.Thrusters.Count];
        int forward = ShipDirs.Index(Int3.Forward);
        float photon = s.PhotonCapacity[forward];
        float chemical = s.ThrustCapacity[forward] - photon;
        Assert.AreEqual(300f, photon);
        Assert.AreEqual(6000f, chemical);

        ThrustAllocator.Allocate(s, new Vec3(0, 0, photon + chemical * 0.5f), throttles);
        for (int i = 0; i < throttles.Length; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            float expected = t.Direction != Int3.Forward ? 0f : t.Photon ? 1f : 0.5f;
            Assert.AreEqual(expected, throttles[i], 1e-5f, "thruster " + i);
        }

        ThrustAllocator.Allocate(s, new Vec3(0, 0, (photon + chemical) * 5f), throttles); // asked for more than there is: full, no more
        for (int i = 0; i < throttles.Length; i++)
            if (s.Thrusters[i].Direction == Int3.Forward) Assert.AreEqual(1f, throttles[i], 1e-5f);
    }

    [Test]
    public void AForceAskedForBackwardsFiresTheBackThrustersNotTheMainOnes()
    {
        ShipStats s = ShipStats.Compute(StarterShip.Create());
        var throttles = new float[s.Thrusters.Count];
        ThrustAllocator.Allocate(s, new Vec3(0, 0, -1000f), throttles);
        for (int i = 0; i < throttles.Length; i++)
        {
            bool back = s.Thrusters[i].Direction == -Int3.Forward;
            Assert.AreEqual(back ? 1000f / 6000f : 0f, throttles[i], 1e-5f);
        }
        Vec3 force = ThrustAllocator.Force(s, throttles);
        Assert.AreEqual(-1000f, force.Z, 1e-2f);
        Assert.AreEqual(0f, force.X, 1e-3f);
        Assert.AreEqual(0f, force.Y, 1e-3f);
    }

    [Test]
    public void ADiagonalWantIsSharedOutPerDirection()
    {
        ShipStats s = ShipStats.Compute(StarterShip.Create());
        var throttles = new float[s.Thrusters.Count];
        ThrustAllocator.Allocate(s, new Vec3(1500f, 3000f, 6000f), throttles); // right 1500 of 6000, up 3000 of 6000, forward 6000 of 6000
        Vec3 force = ThrustAllocator.Force(s, throttles);
        Assert.AreEqual(1500f, force.X, 1e-2f);
        Assert.AreEqual(3000f, force.Y, 1e-2f);
        Assert.AreEqual(6000f, force.Z, 1e-2f);
    }

    [Test]
    public void NothingFacingTheWantedWayGivesNoThrust()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, -1)); // only a forward thruster
        ShipStats s = ShipStats.Compute(d);
        var throttles = new float[1];
        ThrustAllocator.Allocate(s, new Vec3(-5000f, 0, 0), throttles); // wants left
        Assert.AreEqual(0f, throttles[0]);
        ThrustAllocator.Allocate(s, new Vec3(0, 0, -5000f), throttles); // wants back
        Assert.AreEqual(0f, throttles[0]);
        ThrustAllocator.Allocate(s, new Vec3(0, 0, 100f), throttles);
        Assert.Greater(throttles[0], 0f);
    }

    [Test]
    public void ABlockedThrusterGetsNoThrottleAndTheOthersShareTheLoad()
    {
        ShipDesign d = StarterShip.Create();
        // Fill the cell behind one of the two main thrusters (their exhaust is at z -4).
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(1, 2, -4)));
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1, s.BlockedThrusters);
        int forward = ShipDirs.Index(Int3.Forward);
        float photon = s.PhotonCapacity[forward];
        Assert.AreEqual(3000f, s.ThrustCapacity[forward] - photon); // one chemical thruster left
        var throttles = new float[s.Thrusters.Count];
        ThrustAllocator.Allocate(s, new Vec3(0, 0, photon + 1500f), throttles); // the photon thrusters take their 300 N, the chemical one the rest
        int firing = 0;
        for (int i = 0; i < throttles.Length; i++)
        {
            if (!s.Thrusters[i].Active) Assert.AreEqual(0f, throttles[i]);
            ThrusterSpec t = s.Thrusters[i];
            if (t.Direction == Int3.Forward && t.Active && !t.Photon) { Assert.AreEqual(0.5f, throttles[i], 1e-5f); firing++; }
        }
        Assert.AreEqual(1, firing);
    }

    [Test]
    public void OffCentreThrustSpinsTheShip()
    {
        // A bar with a thruster at one end, on the side: its push doesn't pass through the centre of mass.
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        d.Place(PartKind.Hull, Id, new Int3(2, 0, 0));
        d.Place(PartKind.Thruster, Rot24.Facing(Int3.Forward), new Int3(2, 0, -1)); // behind the right-hand end, pushing forward
        ShipStats s = ShipStats.Compute(d);
        var throttles = new float[] { 1f };
        Vec3 torque = ThrustAllocator.Torque(s, throttles);
        // The thruster sits 0.75 m to the right of the centre of mass and pushes forward: it yaws the ship (-0.75 x 3,000 about Y).
        Assert.Less(torque.Y, -1000f);
        Assert.AreEqual(0f, torque.X, 1e-2f);
        Assert.AreEqual(0f, torque.Z, 1e-2f);
    }
}

public class StarterShipTests
{
    [Test]
    public void TheStarterShipIsValidAndConnected()
    {
        ShipDesign d = StarterShip.Create();
        Assert.IsTrue(d.IsConnected());
        Assert.AreEqual(1, d.CountOf(PartKind.Grinder));
        Assert.AreEqual(1, d.CountOf(PartKind.TowingTether));
        Assert.AreEqual(1, d.CountOf(PartKind.StorageBay));
        Assert.AreEqual(2, d.CountOf(PartKind.Battery));
        Assert.AreEqual(1, d.CountOf(PartKind.SolarGenerator));
        Assert.AreEqual(1, d.CountOf(PartKind.Gyroscope));
        Assert.AreEqual(1, d.CountOf(PartKind.BuilderBay));
        Assert.AreEqual(1, d.CountOf(PartKind.Cockpit));
        Assert.AreEqual(12, d.CountOf(PartKind.Thruster));
        Assert.AreEqual(2, d.CountOf(PartKind.Radiator));
        Assert.AreEqual(2, d.CountOf(PartKind.PhotonThruster));
        Assert.AreEqual(1, d.CountOf(PartKind.Fabricator));
        Assert.AreEqual(1, d.CountOf(PartKind.Electrolysis));
        // Every cell belongs to exactly one part (no overlap): the cell count is the sum of the sizes.
        int cells = 0;
        foreach (ShipPart p in d.Parts) cells += p.Def.Cells;
        Assert.AreEqual(125 + 1 + 1 + 2 + 2 + 9 + 1 + 1 + 1 + 1 + 12 + 6, cells); // grinder, storage bay, gyro, 2 hull, 2 batteries, solar, tractor, builder bay, cockpit, 12 thrusters, the milestone 7 kit
    }

    [Test]
    public void TheStarterShipHasNoOverlapAndRebuildsFromItsParts()
    {
        ShipDesign d = StarterShip.Create();
        var seen = new HashSet<Int3>();
        foreach (ShipPart p in d.Parts)
            foreach (Int3 c in p.Cells()) Assert.IsTrue(seen.Add(c), $"{c} is filled twice");
        // Placing the same parts again, in order, onto a fresh design must work (they were placed that way).
        var again = new ShipDesign();
        foreach (ShipPart p in d.Parts) Assert.IsNotNull(again.Place(p.Kind, p.Rotation, p.Origin, out string why), why);
    }

    [Test]
    public void TheStarterShipFliesLikeTheOldRig()
    {
        ShipStats s = ShipStats.Compute(StarterShip.Create());
        Assert.AreEqual(1620f, s.Mass, 1e-2f); // two batteries
        Assert.IsTrue(s.HasGrinder);
        Assert.IsTrue(s.HasTether);
        Assert.AreEqual(0, s.BlockedThrusters);
        Assert.AreEqual(500f, s.StorageCapacity);
        Assert.AreEqual(15000f, s.GyroTorque);
        for (int i = 0; i < ShipDirs.Count; i++)
        {
            float a = s.MaxAcceleration(i);
            Assert.That(a, Is.InRange(3.5f, 4.5f), ShipDirs.Name(i)); // about 4 m/s² every way, like the old rig's thrust
        }
        for (int axis = 0; axis < 3; axis++)
        {
            float degrees = s.MaxAngularAcceleration(axis) * 57.29578f;
            Assert.That(degrees, Is.InRange(80f, 200f), "axis " + axis);
        }
    }

    [Test]
    public void TheStarterShipFliesStraightEveryWay()
    {
        ShipStats s = ShipStats.Compute(StarterShip.Create());
        var throttles = new float[s.Thrusters.Count];
        for (int dir = 0; dir < ShipDirs.Count; dir++)
        {
            Vec3 wanted = new Vec3(ShipDirs.Vector(dir)) * s.ThrustCapacity[dir]; // flat out that way
            ThrustAllocator.Allocate(s, wanted, throttles);
            Vec3 torque = ThrustAllocator.Torque(s, throttles);
            Vec3 force = ThrustAllocator.Force(s, throttles);
            Assert.AreEqual(s.ThrustCapacity[dir], force.Dot(new Vec3(ShipDirs.Vector(dir))), 1e-2f, ShipDirs.Name(dir));
            // The leftover spin is a small part of what the gyroscope can hold against (15,000 N m).
            Assert.Less(torque.Magnitude, 1500f, "firing " + ShipDirs.Name(dir) + ": " + torque);
        }
        // The centre of mass sits inside the grinder block, near its middle.
        Assert.That(s.Com.X, Is.InRange(2.4f, 2.6f));
        Assert.That(s.Com.Y, Is.InRange(2.3f, 2.8f));
        Assert.That(s.Com.Z, Is.InRange(1.5f, 2.6f));
    }

    [Test]
    public void TheStarterShipCanLoseItsGrinderOnlyIfItStaysOnePiece()
    {
        ShipDesign d = StarterShip.Create();
        ShipPart grinder = d.Find(PartKind.Grinder);
        // The grinder is what holds the thrusters on its flanks to the cluster behind it.
        Assert.IsFalse(d.CanRemove(grinder, out string why));
        StringAssert.Contains("split", why);
        // A main thruster at the back is a leaf.
        foreach (ShipPart p in d.Parts)
            if (p.Kind == PartKind.Thruster && p.Origin.Z == -3) Assert.IsTrue(d.CanRemove(p, out _));
    }
}
