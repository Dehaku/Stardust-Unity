using System.Collections.Generic;
using NUnit.Framework;

public class PaletteTests
{
    [Test]
    public void EveryPartIsOnExactlyOnePage()
    {
        var seen = new HashSet<PartKind>();
        for (int p = 0; p < PalettePages.Count; p++)
            foreach (PartKind kind in PalettePages.Get(p).Kinds)
                Assert.IsTrue(seen.Add(kind), kind + " is on two pages");
        Assert.AreEqual(PartDef.All.Count, seen.Count);
    }

    [Test]
    public void NoPageHoldsMoreThanTenParts()
    {
        for (int p = 0; p < PalettePages.Count; p++)
            Assert.LessOrEqual(PalettePages.Get(p).Kinds.Count, PalettePages.PageSize);
    }

    [Test]
    public void PageOfFindsTheKindsPage()
    {
        for (int p = 0; p < PalettePages.Count; p++)
            foreach (PartKind kind in PalettePages.Get(p).Kinds)
                Assert.AreEqual(p, PalettePages.PageOf(kind));
    }

    [Test]
    public void KeysPickPartsInPageOrderAndEmptyKeysPickNothing()
    {
        Assert.IsTrue(PalettePages.TryKindAt(0, 0, out PartKind first));
        Assert.AreEqual(PartKind.Hull, first);
        Assert.IsTrue(PalettePages.TryKindAt(0, 9, out PartKind last));
        Assert.AreEqual(PartKind.DockingArm, last, "the Structure page is full: ten parts");
        Assert.IsFalse(PalettePages.TryKindAt(0, 10, out _));
        Assert.IsFalse(PalettePages.TryKindAt(0, -1, out _));
    }

    [Test]
    public void PagesWrapAround()
    {
        Assert.AreEqual(PalettePages.Count - 1, PalettePages.Wrap(-1));
        Assert.AreEqual(0, PalettePages.Wrap(PalettePages.Count));
    }

    [Test]
    public void TheTenthKeyIsZero()
    {
        Assert.AreEqual(1, PalettePages.KeyLabel(0));
        Assert.AreEqual(9, PalettePages.KeyLabel(8));
        Assert.AreEqual(0, PalettePages.KeyLabel(9));
    }
}
