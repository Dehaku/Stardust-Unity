using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The selection box that Ctrl+click grows round whole part footprints, and the parts that lie fully inside it.</summary>
public class SelectionTests
{
    static readonly Rot24 Id = Rot24.Identity;

    /// <summary>What Ctrl+clicking the parts one after another selects (other tests use it to pick groups).</summary>
    public static List<ShipPart> Pick(ShipDesign design, params ShipPart[] clicked)
    {
        SelectionBox box = SelectionBox.None;
        foreach (ShipPart p in clicked) box = box.Including(p);
        return ShipSelection.PartsInside(design, box);
    }

    static ShipPart Place(ShipDesign d, PartKind kind, Rot24 rot, int x, int y = 0, int z = 0)
    {
        ShipPart p = d.Place(kind, rot, new Int3(x, y, z), out string why);
        Assert.IsNotNull(p, why);
        return p;
    }

    [Test]
    public void TheFirstPartSetsTheBoxToItsFootprint()
    {
        var d = new ShipDesign();
        ShipPart hull = Place(d, PartKind.Hull, Id, 4, 5, 6);
        Assert.IsTrue(SelectionBox.None.IsEmpty);
        Assert.IsFalse(SelectionBox.None.Holds(hull), "an empty box holds nothing");
        SelectionBox box = SelectionBox.None.Including(hull);
        Assert.IsFalse(box.IsEmpty);
        Assert.AreEqual(new Int3(4, 5, 6), box.Min);
        Assert.AreEqual(new Int3(5, 6, 7), box.Max);
        Assert.AreEqual(new Int3(1, 1, 1), box.Size);
        Assert.IsTrue(box.Holds(hull));
    }

    [Test]
    public void GrowingByABigPartTakesItsWholeExtent()
    {
        var d = new ShipDesign();
        ShipPart hull = Place(d, PartKind.Hull, Id, 0, 0, 0);
        ShipPart solar = Place(d, PartKind.SolarGenerator, Id, -1, -1, 1); // 3 x 3 x 1 over the hull's +Z face
        SelectionBox box = SelectionBox.None.Including(hull).Including(solar);
        Assert.AreEqual(new Int3(-1, -1, 0), box.Min);
        Assert.AreEqual(new Int3(2, 2, 2), box.Max);
        Assert.IsTrue(box.Holds(solar), "the panel's far corners are inside, not just its origin");
        Assert.AreEqual(2, ShipSelection.PartsInside(d, box).Count);
    }

    [Test]
    public void OnlyPartsEntirelyInsideTheBoxAreSelected()
    {
        var d = new ShipDesign();
        ShipPart a = Place(d, PartKind.Hull, Id, 0), b = Place(d, PartKind.Hull, Id, 1), c = Place(d, PartKind.Hull, Id, 2);
        ShipPart above = Place(d, PartKind.Thruster, Rot24.Facing(Int3.Up), 1, 1);
        List<ShipPart> picked = Pick(d, a, c);
        CollectionAssert.AreEquivalent(new[] { a, b, c }, picked, "the thruster above the row sticks out of the one-cell-tall box");
        Assert.IsFalse(picked.Contains(above));
        picked = Pick(d, a, above);
        Assert.IsFalse(picked.Contains(c), "outside the box");
        Assert.IsTrue(picked.Contains(above));
    }

    [Test]
    public void APartAlreadyInsideLeavesTheBoxAsItIs()
    {
        var d = new ShipDesign();
        ShipPart a = Place(d, PartKind.Hull, Id, 0), b = Place(d, PartKind.Hull, Id, 1), c = Place(d, PartKind.Hull, Id, 2);
        SelectionBox box = SelectionBox.None.Including(a).Including(c);
        Assert.IsTrue(box.Holds(b), "the build mode checks this first and does nothing");
        SelectionBox again = box.Including(b);
        Assert.AreEqual(box.Min, again.Min);
        Assert.AreEqual(box.Max, again.Max);
    }

    [Test]
    public void ARotatedBigPartUsesItsTurnedFootprint()
    {
        var d = new ShipDesign();
        Rot24 flat = Rot24.About(Int3.Right, 1); // 3 x 3 x 1 turned to 3 x 1 x 3
        ShipPart solar = Place(d, PartKind.SolarGenerator, flat, 0, 0, 0);
        Assert.AreEqual(new Int3(3, 1, 3), solar.Footprint);
        SelectionBox box = SelectionBox.None.Including(solar);
        Assert.AreEqual(solar.Origin, box.Min);
        Assert.AreEqual(solar.End, box.Max);
        Assert.AreEqual(new Int3(3, 1, 3), box.Size);
        ShipPart hull = Place(d, PartKind.Hull, Id, 1, 1, 1); // above the panel's middle
        box = box.Including(hull);
        Assert.AreEqual(new Int3(3, 2, 3), box.Size);
    }
}
