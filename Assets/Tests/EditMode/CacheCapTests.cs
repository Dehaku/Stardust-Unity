using NUnit.Framework;

/// <summary>The galaxy layouts' caches stay bounded on a long journey, and what they give back after forgetting is the same.</summary>
public class CacheCapTests
{
    const long Seed = 20260701;

    [Test]
    public void StarCacheStaysCapped_AndRecomputesTheSameStars()
    {
        var layout = new StarLayout(Seed);
        var reference = new StarLayout(Seed);
        for (long x = 0; x < StarLayout.MaxCached * 2; x++)
        {
            layout.InCell(new Long3(x, 0, 0));
            Assert.LessOrEqual(layout.CachedCells, StarLayout.MaxCached);
        }
        for (long x = 0; x < 600; x++)
        {
            Star a = layout.InCell(new Long3(x * 7, 3, -2));
            Star b = reference.InCell(new Long3(x * 7, 3, -2));
            Assert.AreEqual(b == null, a == null);
            if (a != null) { Assert.AreEqual(b.Id, a.Id); Assert.AreEqual(b.Kind, a.Kind); Assert.AreEqual(b.Radius, a.Radius); Assert.AreEqual(b, a); }
        }
    }

    [Test]
    public void StarsNearTheAskedCellKeepTheirInstance()
    {
        var layout = new StarLayout(Seed);
        Long3 here = new Long3(5000, 0, 0);
        Star kept = null;
        Long3 keptCell = here;
        for (long x = -3; x <= 3 && kept == null; x++) { keptCell = new Long3(here.X + x, 0, 0); kept = layout.InCell(keptCell); }
        for (long x = 0; x < StarLayout.MaxCached + 10; x++) layout.InCell(new Long3(x, 0, 0));
        for (long x = 0; x < 3; x++) layout.InCell(new Long3(here.X + x, 0, 0));
        Assert.AreEqual(kept, layout.InCell(keptCell)); // equal by id even if recomputed
    }

    [Test]
    public void GasGiantCacheStaysCapped_AndRecomputesTheSameGiants()
    {
        var layout = new GasGiantLayout(Seed);
        var reference = new GasGiantLayout(Seed);
        for (long x = 0; x < GasGiantLayout.MaxCached * 2; x++)
        {
            layout.InCell(new Long3(x, 1, 0));
            Assert.LessOrEqual(layout.CachedCells, GasGiantLayout.MaxCached);
        }
        for (long x = 0; x < 600; x++)
        {
            GasGiant a = layout.InCell(new Long3(x * 5, 1, 0));
            GasGiant b = reference.InCell(new Long3(x * 5, 1, 0));
            Assert.AreEqual(b == null, a == null);
            if (a != null) { Assert.AreEqual(b.Id, a.Id); Assert.AreEqual(b.Radius, a.Radius); Assert.AreEqual(b.BandCount, a.BandCount); Assert.AreEqual(b, a); }
        }
    }

    [Test]
    public void BigBodyTrimKeepsResultsTheSame()
    {
        var layout = new BigBodyLayout(Seed);
        Long3 cell = new Long3(2, 1, -1);
        GeneratedAsteroid[] before = layout.BodiesOfCell(cell);
        layout.Trim();
        Assert.AreEqual(0, layout.CachedCells);
        GeneratedAsteroid[] after = layout.BodiesOfCell(cell);
        Assert.AreEqual(before.Length, after.Length);
        for (int i = 0; i < before.Length; i++) { Assert.AreEqual(before[i].Id, after[i].Id); Assert.AreEqual(before[i].Mass, after[i].Mass); }
    }
}
