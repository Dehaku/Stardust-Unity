using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Copy and paste as the player uses it: the grab part, nudging, turning about it, the starting place and mirroring.</summary>
public class PasteTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipPart Place(ShipDesign d, PartKind kind, Rot24 rot, int x, int y = 0, int z = 0)
    {
        ShipPart p = d.Place(kind, rot, new Int3(x, y, z), out string why);
        Assert.IsNotNull(p, why);
        return p;
    }

    static ShipPart Hull(ShipDesign d, int x, int y = 0, int z = 0) => Place(d, PartKind.Hull, Id, x, y, z);

    /// <summary>A row of hulls along +X from x 0 to x 4 (cells 0..4), so the ship spans X from 0 to 5.</summary>
    static ShipDesign Spine()
    {
        var d = new ShipDesign();
        for (int x = 0; x < 5; x++) Hull(d, x);
        return d;
    }

    // ------------------------------------------------------------------ the anchor

    [Test]
    public void CopyStoresTheGrabPartsOffsetInTheGroup()
    {
        ShipDesign d = Spine();
        ShipPart a = d.PartAt(new Int3(1, 0, 0)), b = d.PartAt(new Int3(2, 0, 0)), c = d.PartAt(new Int3(3, 0, 0));
        PartGroup g = PartGroup.FromParts(new[] { a, b, c }, b, out Int3 lowest);
        Assert.AreEqual(new Int3(1, 0, 0), lowest);
        Assert.AreEqual(new Int3(1, 0, 0), g.AnchorCell, "the middle hull is one cell in from the group's corner");
        Assert.AreEqual(PartKind.Hull, g.Anchor.Kind);
        Assert.AreEqual(new Int3(1, 0, 0), g.Anchor.Origin);
    }

    [Test]
    public void WithoutAGrabPartTheLowestOneHoldsTheGroup()
    {
        ShipDesign d = Spine();
        ShipPart high = d.PartAt(new Int3(3, 0, 0)), low = d.PartAt(new Int3(2, 0, 0));
        PartGroup g = PartGroup.FromParts(new[] { high, low });
        Assert.AreEqual(Int3.Zero, g.AnchorCell);
        Assert.AreEqual(Int3.Zero, g.Anchor.Origin);
        Assert.AreSame(low, ShipSelection.Lowest(new[] { high, low }));
    }

    [Test]
    public void TheGrabPartIsTheOneUnderTheCursorThenTheNearestThenTheLowest()
    {
        ShipDesign d = Spine();
        ShipPart a = d.PartAt(new Int3(0, 0, 0)), b = d.PartAt(new Int3(1, 0, 0)), c = d.PartAt(new Int3(2, 0, 0)), outside = d.PartAt(new Int3(4, 0, 0));
        var selected = new List<ShipPart> { b, c, a };
        Assert.AreSame(c, ShipSelection.AnchorCandidate(selected, c, true, new Vec3(0f, 0f, 0f)), "under the cursor wins");
        Assert.AreSame(c, ShipSelection.AnchorCandidate(selected, outside, true, new Vec3(3.2f, 0.5f, 0.5f)), "an unselected part under the cursor: nearest to the hit point");
        Assert.AreSame(a, ShipSelection.AnchorCandidate(selected, null, false, Vec3.Zero), "nothing hit: the lowest origin");
        Assert.IsNull(ShipSelection.AnchorCandidate(new List<ShipPart>(), null, false, Vec3.Zero));
    }

    [Test]
    public void TurningKeepsTheGrabCellWhereItWasOnTheShip()
    {
        var d = new ShipDesign();
        ShipPart hull = Hull(d, 0);
        ShipPart gyro = Place(d, PartKind.Gyroscope, Id, 1);
        ShipPart tall = Hull(d, 1, 1);
        ShipPart solar = Place(d, PartKind.SolarGenerator, Id, 2, -1, 0); // 3 x 3 x 1: a part bigger than a cell
        foreach (ShipPart grab in new[] { hull, gyro, tall, solar })
        {
            PartGroup g = PartGroup.FromParts(new[] { hull, gyro, tall, solar }, grab, out _);
            var origin = new Int3(7, 2, -4);
            Int3 anchorCellOnShip = origin + g.AnchorCell;
            foreach (Int3 axis in new[] { Int3.Right, Int3.Up, Int3.Forward, new Int3(0, -1, 0) })
            {
                PartGroup turned = g.Turned(Rot24.About(axis, 1));
                Int3 turnedOrigin = g.OriginKeepingAnchor(origin, turned);
                Assert.AreEqual(anchorCellOnShip, turnedOrigin + turned.AnchorCell, $"turn about {axis}");
                Assert.IsTrue(new List<Int3>(turned.Anchor.Cells()).Contains(turned.AnchorCell), "the grab cell is still a cell of the grab part");
                Assert.AreEqual(g.Anchor.Kind, turned.Anchor.Kind);
            }
        }
    }

    // ------------------------------------------------------------------ where the ghost starts

    [Test]
    public void TheGhostStartsToTheCamerasRightThenLeftThenUp()
    {
        PasteAxes axes = PasteAxes.Identity;
        var source = new Int3(2, 0, 0);
        var size = new Int3(3, 1, 1);
        Assert.AreEqual(new Int3(5, 0, 0), PasteLayout.InPlaceOrigin(source, size, axes, o => true), "right, by the group's own width");
        Assert.AreEqual(new Int3(-1, 0, 0), PasteLayout.InPlaceOrigin(source, size, axes, o => o.X < 2), "right doesn't fit: left");
        Assert.AreEqual(new Int3(2, 1, 0), PasteLayout.InPlaceOrigin(source, size, axes, o => o.Y > 0), "neither side fits: up, by the group's height");
        Assert.AreEqual(source, PasteLayout.InPlaceOrigin(source, size, axes, o => false), "nothing fits: in place");
    }

    [Test]
    public void TheStartingSideFollowsTheCamera()
    {
        // Looking along -X (from the ship's +X side) the screen's right is the ship's +Z.
        PasteAxes axes = PasteAxes.From(new Vec3(0f, 0f, 1f), new Vec3(-1f, 0f, 0f), new Vec3(0f, 1f, 0f));
        Assert.AreEqual(Int3.Forward, axes.Right);
        Assert.AreEqual(new Int3(-1, 0, 0), axes.Forward);
        Assert.AreEqual(Int3.Up, axes.Up);
        Assert.AreEqual(new Int3(0, 0, 4), PasteLayout.InPlaceOrigin(Int3.Zero, new Int3(2, 1, 4), axes, o => true));
    }

    [Test]
    public void LookingDownTheThreeAxesAreStillDifferent()
    {
        // From above: right is +X, forward points down (-Y), up on screen is the ship's +Z.
        PasteAxes axes = PasteAxes.From(new Vec3(1f, 0.1f, 0f), new Vec3(0f, -1f, 0.2f), new Vec3(0f, 0.2f, 1f));
        Assert.AreEqual(Int3.Right, axes.Right);
        Assert.AreEqual(new Int3(0, -1, 0), axes.Forward);
        Assert.AreEqual(Int3.Forward, axes.Up);
    }

    // ------------------------------------------------------------------ nudging

    [Test]
    public void ANudgeMovesTheGhostOneCellAlongTheCameraAxis()
    {
        PasteAxes axes = PasteAxes.From(new Vec3(0f, 0f, 1f), new Vec3(-1f, 0f, 0f), new Vec3(0f, 1f, 0f));
        var origin = new Int3(3, 3, 3);
        Assert.AreEqual(new Int3(3, 3, 4), PasteLayout.Nudge(origin, axes, 1, 0, 0), "right");
        Assert.AreEqual(new Int3(3, 3, 2), PasteLayout.Nudge(origin, axes, -1, 0, 0), "left");
        Assert.AreEqual(new Int3(2, 3, 3), PasteLayout.Nudge(origin, axes, 0, 1, 0), "forward");
        Assert.AreEqual(new Int3(4, 3, 3), PasteLayout.Nudge(origin, axes, 0, -1, 0), "back");
        Assert.AreEqual(new Int3(3, 4, 3), PasteLayout.Nudge(origin, axes, 0, 0, 1), "up");
        Assert.AreEqual(new Int3(3, 2, 3), PasteLayout.Nudge(origin, axes, 0, 0, -1), "down");
    }

    // ------------------------------------------------------------------ mirroring

    static bool SameGroup(PartGroup a, PartGroup b)
    {
        if (a.Count != b.Count || a.Size != b.Size || a.AnchorCell != b.AnchorCell || a.Anchor.Origin != b.Anchor.Origin) return false;
        for (int i = 0; i < a.Count; i++)
        {
            GroupPart p = a.Parts[i], q = b.Parts[i];
            if (p.Kind != q.Kind || p.Rotation != q.Rotation || p.Origin != q.Origin) return false;
        }
        return true;
    }

    static PartGroup Mixed(out ShipDesign design)
    {
        design = Spine();
        ShipPart thruster = Place(design, PartKind.Thruster, Rot24.Facing(Int3.Right), 0, 1);
        ShipPart gyro = Place(design, PartKind.Gyroscope, Rot24.Identity.Turned(Int3.Up).Turned(Int3.Forward), 1, 1);
        ShipPart solar = Place(design, PartKind.SolarGenerator, Rot24.Facing(Int3.Up), 1, 2, -1); // a wide flat panel turned to face up
        ShipPart hull = design.PartAt(new Int3(0, 0, 0));
        return PartGroup.FromParts(new[] { thruster, gyro, solar, hull }, gyro, out _);
    }

    [Test]
    public void MirroringTwiceGivesTheGroupBack()
    {
        PartGroup g = Mixed(out _);
        PartGroup mirrored = g.Mirrored();
        Assert.IsFalse(SameGroup(g, mirrored), "a mirror image is not the same group");
        Assert.IsTrue(SameGroup(g, mirrored.Mirrored()));

        var origin = new Int3(2, 1, 3);
        Assert.AreEqual(origin, mirrored.MirroredOrigin(g.MirroredOrigin(origin, 0, 5), 0, 5));
        for (int i = 0; i < Rot24.Count; i++) Assert.AreEqual(Rot24.FromIndex(i), Rot24.FromIndex(i).Mirrored().Mirrored());
    }

    [Test]
    public void AMirroredThrusterFacesTheMirroredWay()
    {
        var d = new ShipDesign();
        ShipPart left = Place(d, PartKind.Thruster, Rot24.Facing(Int3.Right), 0);
        PartGroup g = PartGroup.FromParts(new[] { left }).Mirrored();
        Assert.AreEqual(new Int3(-1, 0, 0), g.Parts[0].Rotation.ColumnZ, "it pushed along +X and now pushes along -X");

        for (int i = 0; i < Rot24.Count; i++)
        {
            Rot24 r = Rot24.FromIndex(i), m = r.Mirrored();
            Assert.AreEqual(-r.ColumnZ.X, m.ColumnZ.X, $"#{i}: facing flips in X");
            Assert.AreEqual(r.ColumnZ.Y, m.ColumnZ.Y);
            Assert.AreEqual(r.ColumnZ.Z, m.ColumnZ.Z);
            Assert.AreEqual(-r.ColumnY.X, m.ColumnY.X, $"#{i}: up flips in X");
            Assert.AreEqual(r.ColumnY.Y, m.ColumnY.Y);
            Assert.AreEqual(r.ColumnY.Z, m.ColumnY.Z);
        }
    }

    [Test]
    public void AFacingAlongTheMirrorPlaneIsUnchanged()
    {
        Rot24 back = Rot24.Facing(new Int3(0, 0, -1));
        Assert.AreEqual(new Int3(0, 0, -1), back.Mirrored().ColumnZ, "a facing along the mirror plane is unchanged");
    }

    [Test]
    public void TheMirroredPlaceIsAcrossTheCentreOfTheShipsExtent()
    {
        // The ship spans X 0 to 5 (cells 0..4): the plane is at x = 2.5.
        ShipDesign d = Spine();
        PasteLayout.RangeX(d, out int min, out int max);
        Assert.AreEqual(0, min);
        Assert.AreEqual(5, max);

        ShipPart hull = Hull(d, 0, 1);
        PartGroup one = PartGroup.FromParts(new[] { hull });
        Assert.AreEqual(new Int3(4, 1, 0), one.MirroredOrigin(new Int3(0, 1, 0), min, max), "cell 0 and cell 4 are mirror images");
        Assert.AreEqual(new Int3(2, 1, 0), one.MirroredOrigin(new Int3(2, 1, 0), min, max), "the middle cell stays");

        PartGroup three = PartGroup.FromParts(new[] { d.PartAt(new Int3(1, 0, 0)), d.PartAt(new Int3(2, 0, 0)), d.PartAt(new Int3(3, 0, 0)) });
        Assert.AreEqual(new Int3(3, 0, 0), three.MirroredOrigin(new Int3(-1, 0, 0), min, max), "a 3-wide group at x -1..1 goes to x 3..5");
    }

    [Test]
    public void ALeftWingMirroredLandsOnTheRight()
    {
        ShipDesign d = Spine();
        ShipPart wing = Place(d, PartKind.Thruster, Rot24.Facing(Int3.Right), 0, 1); // on the left end, pushing right
        PartGroup g = PartGroup.FromParts(new[] { wing });
        PasteLayout.RangeX(d, out int min, out int max);
        PartGroup mirrored = g.Mirrored();
        Int3 origin = g.MirroredOrigin(new Int3(0, 1, 0), min, max);
        Assert.AreEqual(new Int3(4, 1, 0), origin);
        Assert.IsTrue(mirrored.CanPlace(d, null, origin, out string why), why);
        Assert.AreEqual(new Int3(-1, 0, 0), mirrored.Parts[0].Rotation.ColumnZ);
    }
}
