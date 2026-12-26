using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Building on the ships of a docked group: room beside the others (DockedRoom), one undo order over them (GroupHistory), and which ship is built on (SteadyPick).</summary>
public class DockedBuildTests
{
    static readonly Rot24 Id = Rot24.Identity;
    const int A = 4, B = 7;

    sealed class Stock : IPartSupply
    {
        public int Left = 100;
        public string From;
        public int Count(PartKind kind, int tier = 1) => Left;
        public bool TryTake(PartKind kind, int count = 1, int tier = 1) { if (Left < count) return false; Left -= count; return true; }
        public void Give(PartKind kind, int count = 1, int tier = 1) => Left += count;
        public string Source => From;
    }

    static ShipDesign Hull(params Int3[] cells)
    {
        var d = new ShipDesign();
        foreach (Int3 c in cells) Assert.IsNotNull(d.Place(PartKind.Hull, Id, c));
        return d;
    }

    static void Dock(ShipBuilder a, ShipBuilder b, DockPose bInA)
    {
        var pool = new DronePool();
        pool.Begin();
        pool.Add(A, a.Queue, DockPose.Identity, "Nomad");
        pool.Add(B, b.Queue, bInA, "Clamp 1");
    }

    /// <summary>Two ships of an arm on a hull each, docked face to face: A's arm at (1, 0, 0) faces +X, B's faces its own +Z.</summary>
    static void Pair(out ShipBuilder a, out ShipBuilder b)
    {
        ShipDesign da = Hull(Int3.Zero), db = Hull(Int3.Zero);
        ShipPart armA = da.Place(PartKind.DockingArm, Rot24.Facing(Int3.Right), new Int3(1, 0, 0));
        ShipPart armB = db.Place(PartKind.DockingArm, Id, new Int3(0, 0, 1));
        a = new ShipBuilder(da);
        b = new ShipBuilder(db);
        Rot24 r = DockRules.Candidates(armA.Facing, armB.Facing)[0];
        Dock(a, b, new DockPose(r, DockRules.Offset(armA, armB, r)));
    }

    [Test]
    public void APartMayNotOverlapAShipDockedToThisOne()
    {
        // A fills x 0, B's hull sits at x 2: one free cell between them.
        var a = new ShipBuilder(Hull(Int3.Zero));
        var b = new ShipBuilder(Hull(Int3.Zero));
        Assert.IsTrue(a.CanPlace(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out _), "undocked there is room");
        Dock(a, b, new DockPose(Id, new Vec3(2f, 0f, 0f)));

        Assert.IsTrue(a.CanPlace(PartKind.Hull, Id, new Int3(1, 0, 0), out _), "touching the other ship is fine");
        Assert.IsFalse(a.CanPlace(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out string why));
        Assert.AreEqual("Overlaps Clamp 1's hull", why);
        Assert.IsNull(a.Place(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out _));

        Assert.IsFalse(b.CanPlace(PartKind.Hull, 2, Id, new Int3(-3, 0, 0), out why), "and the other way round");
        Assert.AreEqual("Overlaps Nomad's hull", why);

        a.Queue.LeavePool();
        Assert.IsTrue(a.CanPlace(PartKind.Hull, 2, Id, new Int3(1, 0, 0), out _), "it undocked");
    }

    [Test]
    public void TheRoomTakenAgreesWithTheCellsOfTheStarterFleetAsItIsDocked()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out DockLinkData clampLink);
        tugLink.vesselA = clampLink.vesselA = 1; tugLink.vesselB = 3; clampLink.vesselB = 2;
        var graph = new DockGraph();
        graph.Load(new[] { tugLink, clampLink });
        var poses = new Dictionary<int, DockPose>();
        graph.Poses(1, poses);
        var designs = new Dictionary<int, ShipDesign> { { 1, grinder }, { 2, clamp }, { 3, tug } };
        var queues = new Dictionary<int, BuilderQueue>();
        var pool = new DronePool();
        pool.Begin();
        foreach (KeyValuePair<int, ShipDesign> d in designs) pool.Add(d.Key, queues[d.Key] = new BuilderQueue(d.Value), poses[d.Key], "Ship " + d.Key);

        foreach (int self in designs.Keys)
        {
            // Every cell of the others, and the cells in front of every arm, in this ship's own grid.
            var taken = new HashSet<Int3>();
            foreach (KeyValuePair<int, ShipDesign> d in designs)
            {
                DockPose here = poses[self].Inverse.Then(poses[d.Key]);
                foreach (ShipPart p in d.Value.Parts)
                {
                    if (d.Key != self) foreach (Int3 c in p.Cells()) taken.Add(Cell(here, c));
                    if (p.Kind == PartKind.DockingArm) taken.Add(Cell(here, p.Origin + p.Facing));
                }
            }
            int refused = 0;
            for (int x = -8; x <= 8; x++)
            for (int y = -4; y <= 8; y++)
            for (int z = -8; z <= 10; z++)
            {
                var at = new Int3(x, y, z);
                bool clear = DockedRoom.IsClear(queues[self], PartKind.Hull, 1, Id, at, out string why);
                Assert.AreEqual(!taken.Contains(at), clear, $"ship {self}, cell {at}: {why}");
                if (!clear) refused++;
            }
            Assert.Greater(refused, 20);
        }
    }

    static Int3 Cell(DockPose pose, Int3 c)
    {
        Vec3 p = pose.Apply(new Vec3(c) + new Vec3(0.5f, 0.5f, 0.5f));
        return new Int3((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
    }

    [Test]
    public void NothingGoesOnADockingArmsFace()
    {
        Pair(out ShipBuilder a, out ShipBuilder b);
        Assert.IsFalse(a.CanPlace(PartKind.Hull, Id, new Int3(2, 0, 0), out string why), "the partner's arm sits there");
        Assert.AreEqual("Overlaps Clamp 1's docking arm", why);
        Assert.IsTrue(a.CanPlace(PartKind.Hull, Id, new Int3(1, 1, 0), out _), "beside the arm there is room");

        // A free arm on the other ship: reaching round to stand in front of it is refused too.
        Assert.IsNotNull(b.Design.Place(PartKind.DockingArm, Rot24.Facing(Int3.Up), new Int3(0, 1, 0)));
        Assert.IsFalse(b.CanPlace(PartKind.Hull, Id, new Int3(0, 2, 0), out why));
        Assert.AreEqual("Covers a docking arm's face", why);
        DockPose bInA = a.Queue.Pool.Between(B, A);
        Int3 front = Cell(bInA, new Int3(0, 2, 0));
        Assert.IsFalse(DockedRoom.IsClear(a.Queue, PartKind.Hull, 1, Id, front, out why));
        Assert.AreEqual("Covers the face of Clamp 1's docking arm", why);
    }

    [Test]
    public void ABiggerArmOnASmallerOneKeepsItsWholeFaceClear()
    {
        ShipDesign da = Hull(Int3.Zero), db = Hull(Int3.Zero);
        ShipPart armA = da.Place(PartKind.DockingArm, 2, Rot24.Facing(Int3.Right), new Int3(1, -1, -1), out _); // 3 x 3 x 3
        ShipPart armB = db.Place(PartKind.DockingArm, Rot24.Facing(new Int3(-1, 0, 0)), new Int3(-1, 0, 0));
        var a = new ShipBuilder(da);
        var b = new ShipBuilder(db);
        Dock(a, b, new DockPose(Id, DockRules.Offset(armA, armB, Id)));
        Assert.IsFalse(a.CanPlace(PartKind.Hull, Id, new Int3(4, 1, 0), out string why), "beside the partner, but on the arm's face");
        Assert.AreEqual("Covers a docking arm's face", why);
        Assert.IsTrue(a.CanPlace(PartKind.Hull, Id, new Int3(3, 2, 0), out _), "on the arm's side");
    }

    [Test]
    public void GridsHalfACellApartStillKeepClear()
    {
        var a = new ShipBuilder(Hull(Int3.Zero));
        var b = new ShipBuilder(Hull(Int3.Zero));
        Dock(a, b, new DockPose(Id, new Vec3(1f, 0.5f, 0f)));
        Assert.IsFalse(a.CanPlace(PartKind.Hull, Id, new Int3(1, 0, 0), out _));
        Assert.IsTrue(a.CanPlace(PartKind.Hull, Id, new Int3(0, 1, 0), out _));
        Assert.IsFalse(DockedRoom.IsClear(a.Queue, PartKind.Hull, 1, Id, new Int3(1, 1, 0), out _));
        Assert.IsTrue(DockedRoom.IsClear(a.Queue, PartKind.Hull, 1, Id, new Int3(1, 2, 0), out _));
    }

    [Test]
    public void TheInsideOfADockedCargoBayIsFreeAndItsShellIsNot()
    {
        var bay = new ShipDesign();
        ShipPart shell = bay.Place(PartKind.CargoBay, Id, Int3.Zero);
        Assert.IsTrue(CargoGeometry.HasInside(shell));
        var a = new ShipBuilder(Hull(new Int3(0, 0, 0)));
        var b = new ShipBuilder(bay);
        Dock(a, b, new DockPose(Id, new Vec3(1f, 0f, 0f)));
        Assert.IsFalse(DockedRoom.IsClear(a.Queue, PartKind.Hull, 1, Id, new Int3(1, 1, 1), out _), "the shell");
        Assert.IsTrue(DockedRoom.IsClear(a.Queue, PartKind.Hull, 1, Id, new Int3(2, 1, 1), out _), "one cell in");
        Assert.IsFalse(DockedRoom.IsClear(a.Queue, PartKind.Hull, 2, Id, new Int3(0, 1, 1), out _), "through the shell");
    }

    [Test]
    public void DoorCellsAreTheOnesListed()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var bay = new ShipPart(1, PartKind.CargoBay, new Int3(-2, 1, 3), Rot24.FromIndex(i));
            var door = new HashSet<Int3>(CargoGeometry.DoorCells(bay));
            Assert.Greater(door.Count, 0);
            foreach (Int3 c in ShipPart.ShellCells(bay.Origin, bay.Footprint, false)) Assert.AreEqual(door.Contains(c), CargoGeometry.IsDoorCell(bay, c));
        }
    }

    [Test]
    public void APastedGroupKeepsClearOfTheDockedShip()
    {
        var a = new ShipBuilder(Hull(Int3.Zero));
        var b = new ShipBuilder(Hull(Int3.Zero));
        Dock(a, b, new DockPose(Id, new Vec3(3f, 0f, 0f)));
        PartGroup two = PartGroup.FromParts(Hull(Int3.Zero, Int3.Right).Parts);
        PartGroup three = PartGroup.FromParts(Hull(Int3.Zero, Int3.Right, new Int3(2, 0, 0)).Parts);
        Assert.IsTrue(a.CanPaste(two, new Int3(1, 0, 0), out _));
        Assert.IsFalse(a.CanPaste(three, new Int3(1, 0, 0), out string why));
        Assert.AreEqual("Overlaps Clamp 1's hull", why);
        Assert.IsNull(a.Paste(three, new Int3(1, 0, 0), out _));
        Assert.AreEqual(1, a.Design.Count, "nothing was placed");
    }

    [Test]
    public void ARefusalNamesTheHoldThePartWouldComeFrom()
    {
        var own = new ShipBuilder(Hull(Int3.Zero), new Stock { Left = 0 });
        Assert.IsFalse(own.CanPlace(PartKind.Battery, Id, Int3.Right, out string why));
        Assert.AreEqual("None owned: buy at a Trade station", why);
        var other = new ShipBuilder(Hull(Int3.Zero), new Stock { Left = 0, From = "Nomad's hold (crossfeed with Clamp 1 is off)" });
        Assert.IsFalse(other.CanPlace(PartKind.Battery, Id, Int3.Right, out why));
        Assert.AreEqual("No Battery in Nomad's hold (crossfeed with Clamp 1 is off)", why);
        Assert.IsFalse(other.CanPaste(PartGroup.FromParts(Hull(Int3.Zero).Parts), Int3.Right, out why));
        Assert.AreEqual("Need 1 Hull in Nomad's hold (crossfeed with Clamp 1 is off)", why);
    }

    // ------------------------------------------------------------------ undo over the group

    static bool Undo(params ShipBuilder[] ships) => Step(true, ships);
    static bool Redo(params ShipBuilder[] ships) => Step(false, ships);

    static bool Step(bool undo, ShipBuilder[] ships)
    {
        var all = new List<BuildHistory>();
        foreach (ShipBuilder s in ships) all.Add(s.History);
        int at = undo ? GroupHistory.NextUndo(all) : GroupHistory.NextRedo(all);
        if (at < 0) return false;
        Assert.Greater((undo ? all[at].Undo() : all[at].Redo()).Done, 0);
        return true;
    }

    [Test]
    public void UndoAndRedoFollowTheOrderThingsWereDoneInOverTheShips()
    {
        var a = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        var b = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        a.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        b.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        a.Place(PartKind.Hull, Id, new Int3(2, 0, 0), out _);

        Assert.IsTrue(Undo(a, b)); Assert.AreEqual((2, 2), (a.Design.Count, b.Design.Count));
        Assert.IsTrue(Undo(a, b)); Assert.AreEqual((2, 1), (a.Design.Count, b.Design.Count));
        Assert.IsTrue(Undo(a, b)); Assert.AreEqual((1, 1), (a.Design.Count, b.Design.Count));
        Assert.IsFalse(Undo(a, b));

        Assert.IsTrue(Redo(b, a), "whatever the order of the list"); Assert.AreEqual((2, 1), (a.Design.Count, b.Design.Count));
        Assert.IsTrue(Redo(b, a)); Assert.AreEqual((2, 2), (a.Design.Count, b.Design.Count));
        Assert.IsTrue(Redo(b, a)); Assert.AreEqual((3, 2), (a.Design.Count, b.Design.Count));
        Assert.IsFalse(Redo(a, b));
        Assert.IsTrue(Undo(a, b)); Assert.AreEqual((2, 2), (a.Design.Count, b.Design.Count));
    }

    [Test]
    public void SomethingNewOnOneShipEndsTheRedoOfAnother()
    {
        var a = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        var b = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        b.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        Assert.IsTrue(Undo(a, b));
        a.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        Assert.IsFalse(Redo(a, b));
        Assert.AreEqual(1, b.Design.Count);
    }

    [Test]
    public void AShipThatLeftTheGroupIsLeftAlone()
    {
        var a = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        var b = new ShipBuilder(Hull(Int3.Zero)) { Instant = true };
        a.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        b.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out _);
        Assert.IsTrue(Undo(a), "b undocked: the last step on what is left");
        Assert.AreEqual((1, 2), (a.Design.Count, b.Design.Count));
        Assert.IsTrue(Undo(a, b), "back again, its step is still there");
        Assert.AreEqual(1, b.Design.Count);
    }

    // ------------------------------------------------------------------ jobs and pointing

    [Test]
    public void TheGroupsJobsAreCountedTogether()
    {
        var a = new ShipBuilder(Hull(Int3.Zero));
        var b = new ShipBuilder(Hull(Int3.Zero));
        Assert.IsNotNull(a.Design.Place(PartKind.BuilderBay, Id, new Int3(-1, 0, 0)));
        a.Place(PartKind.Hull, Id, new Int3(0, 1, 0), out _);
        Assert.AreEqual((1, 1), (a.Queue.GroupJobs, a.Queue.GroupWaiting));
        Dock(a, b, new DockPose(Id, new Vec3(5f, 0f, 0f)));
        b.Place(PartKind.Hull, Id, new Int3(0, 1, 0), out _);
        Assert.AreEqual((2, 2), (a.Queue.GroupJobs, a.Queue.GroupWaiting));
        a.Queue.TiersOut(out int low, out int high);
        Assert.AreEqual((0, 0), (low, high));
        b.Queue.Update(0.01f, true);
        a.Queue.TiersOut(out low, out high);
        Assert.AreEqual((1, 1), (low, high), "the drone out on b's work is a's");
        Assert.AreEqual(1, a.Queue.GroupWaiting);
    }

    [Test]
    public void AnotherShipTakesOverOnlyAfterAMomentUnderTheCursor()
    {
        var pick = new SteadyPick();
        Assert.IsTrue(pick.Switch(B, false, 0f), "nothing was pointed at before: at once");
        // The ray falling on one ship and the other by turns never gets there.
        for (float t = 1f; t < 2f; t += 0.02f) { Assert.IsFalse(pick.Switch(B, true, t)); pick.Reset(); }
        Assert.IsFalse(pick.Switch(B, true, 3f));
        Assert.IsFalse(pick.Switch(B, true, 3f + SteadyPick.Seconds * 0.5f));
        Assert.IsFalse(pick.Switch(A, true, 3f + SteadyPick.Seconds * 0.9f), "a third ship starts its own wait");
        Assert.IsFalse(pick.Switch(A, true, 3f + SteadyPick.Seconds * 1.5f));
        Assert.IsTrue(pick.Switch(A, true, 3f + SteadyPick.Seconds * 2f));
    }
}
