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
    public void PageOfFindsTheKindsPage()
    {
        for (int p = 0; p < PalettePages.Count; p++)
            foreach (PartKind kind in PalettePages.Get(p).Kinds)
                Assert.AreEqual(p, PalettePages.PageOf(kind));
    }

    [Test]
    public void PagesWrapAround()
    {
        Assert.AreEqual(PalettePages.Count - 1, PalettePages.Wrap(-1));
        Assert.AreEqual(0, PalettePages.Wrap(PalettePages.Count));
    }

    [Test]
    public void APageCanHoldMoreThanTenParts()
    {
        Assert.Greater(PalettePages.Get(PalettePages.PageOf(PartKind.Thruster)).Kinds.Count, 10, "Flight and power: eleven parts");
    }
}
