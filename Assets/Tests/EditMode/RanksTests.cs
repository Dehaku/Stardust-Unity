using NUnit.Framework;

public class RanksTests
{
    [Test]
    public void MassToNext_IsTheGapToTheNextThreshold()
    {
        Assert.AreEqual(5.0, Ranks.MassToNext(5f), 1e-6);                    // Dust to Asteroid at 10
        Assert.AreEqual(100000.0 - 10.0, Ranks.MassToNext(10f), 1e-3);       // Asteroid to Moon at 100,000
        Assert.AreEqual(1e5 - 5e4, Ranks.MassToNext(5e4f), 1.0);              // still Asteroid class: Moon at 100,000
        Assert.AreEqual(1e8 - 5e5, Ranks.MassToNext(5e5f), 1.0);              // Moon class: Planet at 100 million
    }

    [Test]
    public void MassToNext_IsZeroAtTheTopAndNeverNegative()
    {
        Assert.AreEqual(0.0, Ranks.MassToNext(2e11f));
        Assert.AreEqual(10.0, Ranks.MassToNext(-5f), 1e-6);
    }
}
