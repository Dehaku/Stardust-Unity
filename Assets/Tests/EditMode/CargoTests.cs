using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The cargo bay (a hollow box with a door), the mooring clamp's reach and the reinforced hull's immunity: the Core rules.</summary>
public class CargoTests
{
    static readonly Rot24 Id = Rot24.Identity;
    static readonly Int3[] Axes = { Int3.Right, -Int3.Right, Int3.Up, -Int3.Up, Int3.Forward, -Int3.Forward };

    static ShipDesign WithBay(out ShipPart bay, Int3? origin = null)
    {
        var d = new ShipDesign();
        bay = d.Place(PartKind.CargoBay, Id, origin ?? Int3.Zero);
        Assert.IsNotNull(bay);
        return d;
    }

    static List<Int3> CellsOf(ShipPart p) => new List<Int3>(p.Cells());

    // ------------------------------------------------------------------ the hollow part

    [Test]
    public void TheBayIsAShellOf386BlocksAtHalfMass()
    {
        PartDef def = PartDef.Of(PartKind.CargoBay);
        Assert.IsTrue(def.Hollow);
        Assert.AreEqual(9 * 9 * 9 - 7 * 7 * 7, def.Cells);
        Assert.AreEqual(386, def.Cells);
        Assert.AreEqual(5f, def.MassPerBlock);
        Assert.AreEqual(1930f, def.Mass, 1e-3f);
        Assert.AreEqual(10f, def.PowerUse);
        WithBay(out ShipPart bay);
        Assert.AreEqual(386, CellsOf(bay).Count);
    }

    [Test]
    public void OnlyTheShellFillsCellsAndThePartsContainsAgrees()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        Assert.IsTrue(bay.Contains(new Int3(0, 4, 4)));
        Assert.IsTrue(bay.Contains(new Int3(8, 8, 8)));
        Assert.IsFalse(bay.Contains(new Int3(1, 1, 1)));
        Assert.IsTrue(bay.InHollow(new Int3(1, 1, 1)));
        Assert.IsTrue(bay.InBox(new Int3(4, 4, 4)));
        Assert.IsNull(d.PartAt(new Int3(4, 4, 4)));
        Assert.IsFalse(d.IsOccupied(new Int3(7, 7, 7)));
        Assert.AreSame(bay, d.PartAt(new Int3(8, 8, 8)));
    }

    [Test]
    public void PartsCanSitInsideTheEmptyInsideAndTouchTheShell()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        ShipPart corner = d.Place(PartKind.Hull, Id, new Int3(1, 1, 1), out string why);
        Assert.IsNotNull(corner, why);
        ShipPart wall = d.Place(PartKind.Battery, Id, new Int3(4, 1, 4));
        Assert.IsNotNull(wall);
        ShipPart stack = d.Place(PartKind.Hull, Id, new Int3(4, 2, 4)); // touches the part below it
        Assert.IsNotNull(stack);
        Assert.AreSame(corner, d.PartAt(new Int3(1, 1, 1)));
        Assert.IsTrue(d.IsConnected());
        Assert.AreEqual(4, d.Count);
    }

    [Test]
    public void AFloatingPartInTheMiddleOfTheInsideIsRefused()
    {
        ShipDesign d = WithBay(out _);
        Assert.IsNull(d.Place(PartKind.Hull, Id, new Int3(4, 4, 4), out string why));
        StringAssert.Contains("touch", why);
    }

    [Test]
    public void APartOverlappingTheShellIsRefused()
    {
        ShipDesign d = WithBay(out _);
        Assert.IsFalse(d.CanPlace(PartKind.Hull, Id, new Int3(0, 4, 4), out string why));
        StringAssert.Contains("Overlaps the cargo bay", why);
        Assert.IsFalse(d.CanPlace(PartKind.Grinder, Id, new Int3(2, 2, 2), out why)); // it fits inside but floats, touching no wall
        StringAssert.Contains("touch", why);
        Assert.IsFalse(d.CanPlace(PartKind.Grinder, Id, new Int3(-1, 1, 1), out why)); // one cell into the wall
        StringAssert.Contains("Overlaps", why);
    }

    [Test]
    public void APartThatJustFitsInsideTheInsideIsAllowed()
    {
        ShipDesign d = WithBay(out _);
        Assert.IsTrue(d.CanPlace(PartKind.Grinder, Id, new Int3(1, 1, 1), out string why), why); // a 5 cube in the 7 cube, against three walls
        Assert.IsTrue(d.CanPlace(PartKind.Refinery, Id, new Int3(3, 3, 3), out why), why);      // against the far walls
    }

    [Test]
    public void AShipOutsideTheBayAttachesToItsWalls()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(-1, 4, 4)));
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(9, 4, 4)));
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(4, 4, 9)));
        Assert.IsTrue(d.IsConnected());
        Assert.AreSame(bay, d.PartAt(new Int3(0, 4, 4)));
    }

    [Test]
    public void ARemovalThatWouldCutTheInsideOffFromTheOutsideIsRefused()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        ShipPart inside = d.Place(PartKind.Hull, Id, new Int3(1, 1, 1));
        ShipPart outside = d.Place(PartKind.Hull, Id, new Int3(-1, 4, 4));
        Assert.IsFalse(d.CanRemove(bay, out string why));
        StringAssert.Contains("split", why);
        Assert.IsTrue(d.CanRemove(inside, out _));
        Assert.IsTrue(d.CanRemove(outside, out _));
        Assert.IsTrue(d.Remove(inside, out _));
        Assert.IsNull(d.PartAt(new Int3(1, 1, 1)));
    }

    [Test]
    public void RemovingTheBayFreesItsCellsAndTheInside()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        Assert.IsNotNull(d.Place(PartKind.Hull, Id, new Int3(-1, 4, 4)));
        Assert.IsTrue(d.Remove(bay, out string why), why);
        Assert.IsFalse(d.IsOccupied(new Int3(0, 4, 4)));
        Assert.IsFalse(d.IsOccupied(new Int3(8, 8, 8)));
        Assert.AreEqual(1, d.Count);
    }

    [Test]
    public void ADamagedBayWithPartsInsideBreaksIntoPiecesByFaceContact()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        ShipPart inside = d.Place(PartKind.Hull, Id, new Int3(1, 1, 1));
        List<List<ShipPart>> groups = d.ConnectedGroupsWithout(new[] { bay });
        Assert.AreEqual(1, groups.Count);
        Assert.AreSame(inside, groups[0][0]);
    }

    // ------------------------------------------------------------------ mass and centre of mass

    [Test]
    public void TheShellsMassAndCentreOfMassAreThoseOfAHollowBox()
    {
        ShipDesign d = WithBay(out _, new Int3(2, -3, 5));
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1930f, s.Mass, 1e-2f);
        Assert.AreEqual(386, s.CellCount);
        Assert.AreEqual(6.5f, s.Com.X, 1e-3f);
        Assert.AreEqual(1.5f, s.Com.Y, 1e-3f);
        Assert.AreEqual(9.5f, s.Com.Z, 1e-3f);
        Assert.AreEqual(s.PrincipalMoments.X, s.PrincipalMoments.Y, 1e-1f * s.PrincipalMoments.X); // a cube: the same turning about every axis
    }

    [Test]
    public void APartInsideMovesTheCentreOfMassTowardsIt()
    {
        ShipDesign d = WithBay(out _);
        d.Place(PartKind.Battery, Id, new Int3(1, 1, 1)); // a 10 Mass block at the cell centre (1.5, 1.5, 1.5)
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1940f, s.Mass, 1e-2f);
        float expected = (1930f * 4.5f + 10f * 1.5f) / 1940f;
        Assert.AreEqual(expected, s.Com.X, 1e-3f);
        Assert.AreEqual(expected, s.Com.Y, 1e-3f);
        Assert.AreEqual(expected, s.Com.Z, 1e-3f);
    }

    [Test]
    public void ABodyCarriedInTheBayAddsItsMassAndMovesTheCentreOfMass()
    {
        ShipDesign d = WithBay(out ShipPart bay);
        ShipStats empty = ShipStats.Compute(d);
        var loads = new List<CarriedLoad> { new CarriedLoad(1000f, new Vec3(6.5f, 4.5f, 4.5f), 1.5f) };
        ShipStats full = ShipStats.Compute(d, loads);
        Assert.AreEqual(0f, empty.CarriedMass);
        Assert.AreEqual(1000f, full.CarriedMass, 1e-3f);
        Assert.AreEqual(empty.Mass + 1000f, full.Mass, 1e-2f);
        Assert.AreEqual((1930f * 4.5f + 1000f * 6.5f) / 2930f, full.Com.X, 1e-3f);
        Assert.AreEqual(4.5f, full.Com.Y, 1e-3f);
        Assert.Greater(full.PrincipalMoments.X + full.PrincipalMoments.Y + full.PrincipalMoments.Z,
            empty.PrincipalMoments.X + empty.PrincipalMoments.Y + empty.PrincipalMoments.Z);
        Assert.IsTrue(CargoGeometry.InInner(bay, loads[0].Centre));
    }

    [Test]
    public void ABoxLoadAddsItsMassAndItsOwnBoxInertiaAndMovesTheCentreOfMass()
    {
        ShipDesign d = WithBay(out _);
        ShipStats plain = ShipStats.Compute(d);
        var centre = new Vec3(4.5f, 4.5f, 4.5f);
        var box = new List<CarriedLoad> { CarriedLoad.Box(600f, centre, new Vec3(3f, 3f, 3f)) };
        ShipStats full = ShipStats.Compute(d, box);
        Assert.AreEqual(600f, full.CarriedMass, 1e-3f);
        Assert.AreEqual(plain.Mass + 600f, full.Mass, 1e-2f);
        // a load at the centre of mass adds only its own box inertia: m/12 (b² + c²) = 600/12 * 18 = 900 on each axis
        float before = plain.PrincipalMoments.X + plain.PrincipalMoments.Y + plain.PrincipalMoments.Z;
        float after = full.PrincipalMoments.X + full.PrincipalMoments.Y + full.PrincipalMoments.Z;
        Assert.AreEqual(2700f, after - before, 1f);
        // off to one side it also adds the parallel-axis term and shifts the centre of mass
        ShipStats side = ShipStats.Compute(d, new List<CarriedLoad> { CarriedLoad.Box(600f, new Vec3(8.5f, 4.5f, 4.5f), new Vec3(3f, 3f, 3f)) });
        Assert.Greater(side.Com.X, plain.Com.X);
        Assert.AreEqual(plain.Mass + 600f, side.Mass, 1e-2f);
    }

    [Test]
    public void ALoadWithNoMassChangesNothingAndTwoLoadsAdd()
    {
        ShipDesign d = WithBay(out _);
        ShipStats plain = ShipStats.Compute(d);
        ShipStats none = ShipStats.Compute(d, new List<CarriedLoad> { new CarriedLoad(0f, new Vec3(1f, 1f, 1f), 1f) });
        Assert.AreEqual(plain.Mass, none.Mass, 1e-3f);
        ShipStats two = ShipStats.Compute(d, new List<CarriedLoad> { new CarriedLoad(200f, new Vec3(3f, 4.5f, 4.5f), 1f), new CarriedLoad(300f, new Vec3(6f, 4.5f, 4.5f), 1f) });
        Assert.AreEqual(500f, two.CarriedMass, 1e-3f);
        Assert.AreEqual(plain.Mass + 500f, two.Mass, 1e-2f);
    }

    // ------------------------------------------------------------------ the inner box

    [Test]
    public void ABodysCentreIsInsideOnlyInTheEmptyInside()
    {
        WithBay(out ShipPart bay, new Int3(10, 20, 30));
        Assert.IsTrue(CargoGeometry.HasInside(bay));
        Assert.AreEqual(new Vec3(11f, 21f, 31f), CargoGeometry.InnerMin(bay));
        Assert.AreEqual(new Vec3(18f, 28f, 38f), CargoGeometry.InnerMax(bay));
        Assert.AreEqual(new Vec3(7f, 7f, 7f), CargoGeometry.InnerSize(bay));
        Assert.IsTrue(CargoGeometry.InInner(bay, new Vec3(14.5f, 24.5f, 34.5f)));
        Assert.IsTrue(CargoGeometry.InInner(bay, new Vec3(11.2f, 27.9f, 31.1f)));
        Assert.IsFalse(CargoGeometry.InInner(bay, new Vec3(10.5f, 24.5f, 34.5f)), "in the wall");
        Assert.IsFalse(CargoGeometry.InInner(bay, new Vec3(14.5f, 24.5f, 38.6f)), "in the door");
        Assert.IsFalse(CargoGeometry.InInner(bay, new Vec3(14.5f, 24.5f, 41f)), "outside");
        Assert.IsFalse(CargoGeometry.InInner(bay, new Vec3(0f, 0f, 0f)));
    }

    [Test]
    public void TheInnerBoxIsTheSameForEveryTurnAndAPartWithNoInsideHasNone()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var d = new ShipDesign();
            ShipPart bay = d.Place(PartKind.CargoBay, Rot24.FromIndex(i), new Int3(-4, 2, 7));
            Assert.AreEqual(new Vec3(7f, 7f, 7f), CargoGeometry.InnerSize(bay));
            Assert.IsTrue(CargoGeometry.InInner(bay, bay.Center), $"turn {i}");
            Assert.AreEqual(bay.Center, CargoGeometry.InnerCentre(bay));
        }
        var h = new ShipDesign();
        ShipPart hull = h.Place(PartKind.Hull, Id, Int3.Zero);
        Assert.IsFalse(CargoGeometry.HasInside(hull));
        Assert.IsFalse(CargoGeometry.InInner(hull, hull.Center));
        Assert.AreEqual(0, new List<Int3>(CargoGeometry.DoorCells(hull)).Count);
    }

    // ------------------------------------------------------------------ the door

    [Test]
    public void TheDoorIsTheFacingFaceForEveryTurn()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var d = new ShipDesign();
            ShipPart bay = d.Place(PartKind.CargoBay, Rot24.FromIndex(i), new Int3(3, -5, 1));
            Int3 facing = bay.Facing;
            int axis = CargoGeometry.DoorAxis(bay);
            Assert.AreEqual(1, facing.Abs().Dot(Int3.One), $"turn {i}: facing is an axis");
            Assert.AreEqual(facing[axis], CargoGeometry.DoorSign(bay), $"turn {i}");

            var cells = new List<Int3>(CargoGeometry.DoorCells(bay));
            Assert.AreEqual(49, cells.Count, $"turn {i}: 7 x 7");
            var seen = new HashSet<Int3>();
            foreach (Int3 c in cells)
            {
                Assert.IsTrue(seen.Add(c), $"turn {i}: no cell twice");
                Assert.IsTrue(bay.Contains(c), $"turn {i}: a door cell {c} is a shell cell");
                Assert.AreEqual(CargoGeometry.DoorLayer(bay), c[axis]);
                Vec3 offset = new Vec3(c) + new Vec3(0.5f, 0.5f, 0.5f) - bay.Center;
                Assert.AreEqual(4f, offset.Dot(new Vec3(facing)), 1e-4f, $"turn {i}: on the facing side");
                for (int a = 0; a < 3; a++) if (a != axis) Assert.LessOrEqual(System.Math.Abs(offset[a]), 3f + 1e-4f, $"turn {i}: inside the rim");
            }
        }
    }

    [Test]
    public void TheDoorFaceAtZeroTurnIsTheHighZLayer()
    {
        WithBay(out ShipPart bay, Int3.Zero);
        Assert.AreEqual(2, CargoGeometry.DoorAxis(bay));
        Assert.AreEqual(8, CargoGeometry.DoorLayer(bay));
        Assert.IsTrue(new List<Int3>(CargoGeometry.DoorCells(bay)).Contains(new Int3(4, 4, 8)));
        Assert.IsFalse(new List<Int3>(CargoGeometry.DoorCells(bay)).Contains(new Int3(0, 4, 8)), "the rim is wall, not door");
        Assert.AreEqual(new Vec3(4.5f, 4.5f, 8.5f), CargoGeometry.DoorCentre(bay));
        Assert.AreEqual(new Vec3(7f, 7f, 1f), CargoGeometry.DoorSize(bay));

        var d = new ShipDesign();
        ShipPart back = d.Place(PartKind.CargoBay, Rot24.Facing(-Int3.Forward), Int3.Zero);
        Assert.AreEqual(0, CargoGeometry.DoorLayer(back));
        Assert.AreEqual(new Vec3(4.5f, 4.5f, 0.5f), CargoGeometry.DoorCentre(back));
        ShipPart up = new ShipDesign().Place(PartKind.CargoBay, Rot24.Facing(Int3.Up), Int3.Zero);
        Assert.AreEqual(1, CargoGeometry.DoorAxis(up));
        Assert.AreEqual(new Vec3(7f, 1f, 7f), CargoGeometry.DoorSize(up));
    }

    [Test]
    public void TheDoorOpensAndClosesInASecondAndOnlyCollidesWhenShut()
    {
        var door = new CargoDoor();
        Assert.AreEqual(DoorState.Closed, door.State);
        Assert.IsTrue(door.Collides);
        door.Set(true);
        Assert.IsFalse(door.Collides, "none the moment it is told to open");
        Assert.AreEqual(DoorState.Opening, door.State);
        door.Step(0.5f);
        Assert.AreEqual(0.5f, door.Open, 1e-4f);
        Assert.IsTrue(door.Moving);
        door.Step(0.6f);
        Assert.AreEqual(1f, door.Open);
        Assert.AreEqual(DoorState.Open, door.State);
        Assert.IsFalse(door.Moving);
        Assert.IsFalse(door.Collides);

        door.Set(false);
        Assert.AreEqual(DoorState.Closing, door.State);
        Assert.IsFalse(door.Step(0.9f));
        Assert.IsFalse(door.Collides, "still moving");
        Assert.IsTrue(door.Step(0.2f), "it reports the step it shut on");
        Assert.AreEqual(DoorState.Closed, door.State);
        Assert.IsTrue(door.Collides);
        Assert.IsFalse(door.Step(1f), "already shut: nothing more to report");
    }

    [Test]
    public void ADoorTurnedBackMidwayGoesFromWhereItIs()
    {
        var door = new CargoDoor();
        door.Set(true);
        door.Step(0.3f);
        door.Set(false);
        Assert.AreEqual(DoorState.Closing, door.State);
        door.Step(0.1f);
        Assert.AreEqual(0.2f, door.Open, 1e-4f);
        door.Set(true); // a body in the way: open straight away
        door.Step(0.1f);
        Assert.AreEqual(0.3f, door.Open, 1e-4f);
        Assert.AreEqual(DoorState.Opening, door.State);
        door.Step(0f);
        Assert.AreEqual(0.3f, door.Open, 1e-4f);
    }

    // ------------------------------------------------------------------ the clamp

    [Test]
    public void TheClampChecksAShortBoxOutOfItsFacingFace()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var d = new ShipDesign();
            ShipPart clamp = d.Place(PartKind.MooringClamp, Rot24.FromIndex(i), new Int3(5, 6, 7));
            CargoGeometry.ClampProbe(clamp, out Vec3 centre, out Vec3 half);
            Vec3 facing = new Vec3(clamp.Facing);
            float middle = (centre - clamp.Center).Dot(facing); // out along the facing
            float halfAlong = half.X * System.Math.Abs(facing.X) + half.Y * System.Math.Abs(facing.Y) + half.Z * System.Math.Abs(facing.Z);
            float nearEdge = middle - halfAlong, farEdge = middle + halfAlong;
            Assert.AreEqual(0.5f, nearEdge, 1e-4f, $"turn {i}: starts at the face");
            Assert.AreEqual(0.5f + CargoGeometry.ClampReach, farEdge, 1e-4f, $"turn {i}: reaches a short way");
            float across = 0f;
            for (int a = 0; a < 3; a++) if (facing[a] == 0f) across = half[a];
            Assert.AreEqual(0.5f, across, 1e-4f, "as wide as the clamp");
        }
    }

    [Test]
    public void TheClampAndBayDrawTenKilowatts()
    {
        Assert.AreEqual(10f, PartDef.Of(PartKind.MooringClamp).PowerUse);
        Assert.AreEqual(10f, PartDef.Of(PartKind.CargoBay).PowerUse);
        Assert.AreEqual(1, PartDef.Of(PartKind.MooringClamp).Size.Volume);
    }

    // ------------------------------------------------------------------ the clamp's guide beam

    [Test]
    public void TheGuideBeamStartsAtTheFacingFaceAndPointsOutOfItForEveryTurn()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var d = new ShipDesign();
            ShipPart clamp = d.Place(PartKind.MooringClamp, Rot24.FromIndex(i), new Int3(5, 6, 7));
            Vec3 facing = new Vec3(clamp.Facing);
            Assert.AreEqual(facing, ClampBeam.Direction(clamp), $"turn {i}");
            Assert.AreEqual(1f, ClampBeam.Direction(clamp).Magnitude, 1e-5f);
            Assert.AreEqual(ClampBeam.FaceOffset, (ClampBeam.Origin(clamp) - clamp.Center).Dot(facing), 1e-5f, $"turn {i}: starts on the face");
            CargoGeometry.ClampProbe(clamp, out Vec3 centre, out Vec3 half);
            float probeNear = (centre - clamp.Center).Dot(facing) - (half.X * System.Math.Abs(facing.X) + half.Y * System.Math.Abs(facing.Y) + half.Z * System.Math.Abs(facing.Z));
            Assert.AreEqual(probeNear, ClampBeam.FaceOffset, 1e-4f, $"turn {i}: where the grab reach starts");
        }
    }

    [Test]
    public void TheGuideBeamIsAboutEightMetresAndStopsAtWhatItHits()
    {
        Assert.AreEqual(8f, ClampBeam.MaxLength);
        Assert.AreEqual(8f, ClampBeam.Length(false, 0f), "nothing hit: full length");
        Assert.AreEqual(3.2f, ClampBeam.Length(true, 3.2f), 1e-6f, "stops at the hit");
        Assert.AreEqual(0f, ClampBeam.Length(true, -1f), "never behind the face");
        Assert.AreEqual(8f, ClampBeam.Length(true, 50f), "never past the end");
        Assert.AreEqual(8f, ClampBeam.Length(true, float.NaN), "a bad number gives the full length, not a broken line");
    }

    [Test]
    public void TheGuideBeamIsGreenInGrabReachYellowGreenBeyondAndAmberOrNeutralOtherwise()
    {
        Assert.AreEqual(ClampBeamTint.Clear, ClampBeam.Tint(false, false, 8f));
        Assert.AreEqual(ClampBeamTint.Clear, ClampBeam.Tint(false, true, 1f), "a stale body flag with no hit still reads as nothing");
        Assert.AreEqual(ClampBeamTint.Other, ClampBeam.Tint(true, false, 0.3f), "a station or part is not something to grab, near or far");
        Assert.AreEqual(ClampBeamTint.Other, ClampBeam.Tint(true, false, 6f));
        Assert.AreEqual(ClampBeamTint.BodyNear, ClampBeam.Tint(true, true, 0f));
        Assert.AreEqual(ClampBeamTint.BodyNear, ClampBeam.Tint(true, true, CargoGeometry.ClampReach), "right at the edge of the reach still grabs");
        Assert.AreEqual(ClampBeamTint.BodyFar, ClampBeam.Tint(true, true, CargoGeometry.ClampReach + 0.01f));
        Assert.AreEqual(ClampBeamTint.BodyFar, ClampBeam.Tint(true, true, 7.9f));
        Assert.IsTrue(ClampBeam.InGrabReach(0.5f));
        Assert.IsFalse(ClampBeam.InGrabReach(2f));
    }

    // ------------------------------------------------------------------ which body to deliver

    static DeliveryCandidate Cand(int id, bool held, float distance) => new DeliveryCandidate { Id = id, Held = held, Distance = distance };

    static List<int> Order(params DeliveryCandidate[] candidates)
    {
        var list = new List<DeliveryCandidate>(candidates);
        DeliveryPick.Order(list);
        var ids = new List<int>();
        foreach (DeliveryCandidate c in list) ids.Add(c.Id);
        return ids;
    }

    [Test]
    public void AHeldBodyIsPreferredToANearerLooseOne()
    {
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, Order(Cand(0, false, 3f), Cand(1, false, 9f), Cand(2, true, 40f)));
    }

    [Test]
    public void AmongBodiesOfTheSameKindTheNearestToTheShipComesFirst()
    {
        CollectionAssert.AreEqual(new[] { 1, 2, 0 }, Order(Cand(0, false, 30f), Cand(1, false, 5f), Cand(2, false, 12f)));
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, Order(Cand(0, true, 20f), Cand(1, true, 25f), Cand(2, true, 1f)));
    }

    [Test]
    public void EqualCandidatesKeepAStableOrderByIdWhateverTheListOrder()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, Order(Cand(2, false, 5f), Cand(0, false, 5f), Cand(1, false, 5f)));
        CollectionAssert.AreEqual(new[] { 0, 1 }, Order(Cand(1, true, 5f), Cand(0, true, 5f)));
    }

    [Test]
    public void OrderingNoCandidatesOrOneIsHarmless()
    {
        CollectionAssert.IsEmpty(Order());
        CollectionAssert.AreEqual(new[] { 7 }, Order(Cand(7, false, 100f)));
    }

    [Test]
    public void ThePreferenceIsATotalOrder()
    {
        DeliveryCandidate a = Cand(0, true, 4f), b = Cand(1, false, 1f), c = Cand(2, false, 1f);
        Assert.Less(DeliveryPick.Compare(a, b), 0);
        Assert.Greater(DeliveryPick.Compare(b, a), 0);
        Assert.Less(DeliveryPick.Compare(b, c), 0);
        Assert.Greater(DeliveryPick.Compare(c, b), 0);
        Assert.AreEqual(0, DeliveryPick.Compare(a, a));
    }

    // ------------------------------------------------------------------ the reinforced hull

    [Test]
    public void OnlyTheReinforcedHullAndCargoBayAreImmuneToCollisionDamage()
    {
        foreach (PartDef def in PartDef.All)
            Assert.AreEqual(def.Kind != PartKind.ReinforcedHull && def.Kind != PartKind.CargoBay, ShipDamageRules.CanBeDestroyed(def.Kind), def.Name);
    }

    [Test]
    public void ABayCanBePlacedAroundAPartAlreadyInsideIt()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(3, 0, 0)); // inside a bay at -4, against its +X wall
        Assert.IsTrue(d.CanPlace(PartKind.CargoBay, Rot24.Identity, new Int3(-4, -4, -4), out string why), why);
    }

    [Test]
    public void ABayAroundAPartThatTouchesNoWallDoesNotTouchTheShip()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0)); // in the middle of the bay's inside
        Assert.IsFalse(d.CanPlace(PartKind.CargoBay, Rot24.Identity, new Int3(-4, -4, -4), out string why));
        StringAssert.Contains("touch", why);
    }

    [Test]
    public void ACopiedBayHasOnlyItsShellAsCells()
    {
        var p = new GroupPart(PartKind.CargoBay, Rot24.Identity, new Int3(0, 0, 0));
        int count = 0;
        foreach (Int3 c in p.Cells()) count++;
        Assert.AreEqual(PartDef.Of(PartKind.CargoBay).Cells, count);
    }

    [Test]
    public void DoorsOpenAndCloseInTheirOwnTimes_AndATurnBackKeepsTheSoundInStep()
    {
        var door = new CargoDoor();
        door.SetTimes(6.3f, 2.3f); // the open and close sounds' lengths
        door.Set(true);
        for (int i = 0; i < 300; i++) door.Step(0.02f); // 6 s: not quite open
        Assert.IsFalse(door.IsOpen);
        Assert.AreEqual(6f / 6.3f, door.TravelDone, 1e-3f);
        for (int i = 0; i < 20; i++) door.Step(0.02f);
        Assert.IsTrue(door.IsOpen);

        door.Set(false);
        bool closed = false;
        int steps = 0;
        while (!closed && steps < 1000) { closed = door.Step(0.02f); steps++; }
        Assert.AreEqual(2.3f, steps * 0.02f, 0.021f, "closes in the close sound's length");

        // Turned back half way through opening: the close sound starts half way through, so it ends as the door shuts.
        door.Set(true);
        for (int i = 0; i < 158; i++) door.Step(0.02f); // about half of 6.3 s
        door.Set(false);
        Assert.AreEqual(1f - door.Open, door.TravelDone, 1e-6f);
        Assert.AreEqual(0.5f, door.TravelDone, 0.01f);
    }
}
