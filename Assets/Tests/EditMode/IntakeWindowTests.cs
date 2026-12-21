using NUnit.Framework;

public class IntakeWindowTests
{
    [Test]
    public void Empty_HasNothing()
    {
        var w = new IntakeWindow(5);
        Assert.IsFalse(w.Any(10.0));
        Assert.AreEqual(0f, w.Total(2, 10.0));
        Assert.AreEqual(0f, w.PerSecond(2, 10.0));
    }

    [Test]
    public void Totals_SumWithinTheMinute_AndKeepMattersApart()
    {
        var w = new IntakeWindow(5);
        w.Add(1, 2f, 100.2); w.Add(1, 3f, 130.7); w.Add(3, 1f, 131.0);
        Assert.AreEqual(5f, w.Total(1, 140.0), 1e-4f);
        Assert.AreEqual(1f, w.Total(3, 140.0), 1e-4f);
        Assert.AreEqual(0f, w.Total(0, 140.0));
        Assert.IsTrue(w.Any(140.0));
    }

    [Test]
    public void OldIntake_FallsOutAfterSixtySeconds()
    {
        var w = new IntakeWindow(3);
        w.Add(0, 4f, 100.0);
        Assert.AreEqual(4f, w.Total(0, 159.9), 1e-4f);
        Assert.AreEqual(0f, w.Total(0, 160.0), 1e-4f);
        Assert.IsFalse(w.Any(200.0));
    }

    [Test]
    public void RingReuse_ClearsTheStaleSecond()
    {
        var w = new IntakeWindow(3);
        w.Add(0, 4f, 100.0);
        w.Add(1, 1f, 160.5); // same bucket, a minute later
        Assert.AreEqual(0f, w.Total(0, 160.5), 1e-4f);
        Assert.AreEqual(1f, w.Total(1, 160.5), 1e-4f);
    }

    [Test]
    public void PerSecond_UsesElapsedTimeUntilTheWindowFills()
    {
        var w = new IntakeWindow(2);
        w.Add(0, 10f, 100.0);
        Assert.AreEqual(5f, w.PerSecond(0, 102.0), 1e-4f);   // 10 over 2 s
        Assert.AreEqual(10f, w.PerSecond(0, 100.2), 1e-4f);  // at least 1 s
        w.Add(0, 50f, 159.0);
        Assert.AreEqual(60f / 59.5f, w.PerSecond(0, 159.5), 1e-4f); // 60 over the 59.5 s since the first intake
    }

    [Test]
    public void Signature_ChangesWithTheSetOfMatters()
    {
        var w = new IntakeWindow(4);
        int none = w.Signature(10.0);
        w.Add(2, 1f, 10.0);
        int one = w.Signature(10.0);
        w.Add(3, 1f, 10.0);
        Assert.AreNotEqual(none, one);
        Assert.AreNotEqual(one, w.Signature(10.0));
        Assert.AreEqual(none, w.Signature(100.0));
    }

    [Test]
    public void IgnoresBadInput()
    {
        var w = new IntakeWindow(2);
        w.Add(-1, 1f, 5.0); w.Add(2, 1f, 5.0); w.Add(0, -3f, 5.0);
        Assert.IsFalse(w.Any(5.0));
    }
}
