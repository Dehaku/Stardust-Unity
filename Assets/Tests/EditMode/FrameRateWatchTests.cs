using NUnit.Framework;

public class FrameRateWatchTests
{
    /// <summary>Plays Seconds at Fps; true if the watch said "too slow" in them.</summary>
    static bool Play(FrameRateWatch watch, float seconds, float fps)
    {
        bool slow = false;
        int frames = (int)System.Math.Round(seconds * fps);
        for (int i = 0; i < frames; i++) slow |= watch.Frame(1f / fps);
        return slow;
    }

    [Test]
    public void AFewSlowSecondsInARowAreTooSlowAndItSaysSoOnce()
    {
        var watch = new FrameRateWatch();
        Assert.IsFalse(Play(watch, 20f, 60f));
        Assert.IsFalse(Play(watch, 2f, 24f));
        Assert.IsTrue(Play(watch, 6f, 24f));
        Assert.IsTrue(watch.Over);
        Assert.IsFalse(Play(watch, 20f, 24f));
    }

    [TestCase(35f)] // playable: the user drew the line at 30 (2026-12-25)
    [TestCase(59.2f)] // a healthy web build on a 60 Hz screen
    [TestCase(60f)]
    [TestCase(144f)]
    public void AHealthyGameIsLeftAlone(float fps)
    {
        var watch = new FrameRateWatch();
        Assert.IsFalse(Play(watch, 130f, fps));
        Assert.IsTrue(watch.Over);
    }

    [TestCase(27f)]
    [TestCase(20f)]
    [TestCase(5f)]
    public void ASlowGameIsCaughtWithinSeconds(float fps) => Assert.IsTrue(Play(new FrameRateWatch(), 15f, fps));

    [Test]
    public void ShortDipsWithGoodSecondsBetweenDontCount()
    {
        var watch = new FrameRateWatch();
        for (int i = 0; i < 10; i++)
        {
            Assert.IsFalse(Play(watch, 2f, 24f));
            Assert.IsFalse(Play(watch, 3f, 60f));
        }
    }

    [Test]
    public void OneLongFrameDoesntCount()
    {
        var watch = new FrameRateWatch();
        for (int i = 0; i < 8; i++)
        {
            Assert.IsFalse(Play(watch, 5f, 60f));
            Assert.IsFalse(watch.Frame(0.4f));
        }
    }

    [Test]
    public void TheTimeRightAfterLoadingOrBeingAwayIsNotJudged()
    {
        var watch = new FrameRateWatch();
        Assert.IsFalse(Play(watch, 4.5f, 20f));
        Assert.IsFalse(Play(watch, 10f, 60f));
        Assert.IsFalse(Play(watch, 2.5f, 24f));
        Assert.IsFalse(watch.Frame(30f)); // the page was hidden
        Assert.IsFalse(Play(watch, 4.5f, 20f));
        watch.Interrupt();
        Assert.IsFalse(Play(watch, 4.5f, 20f));
        Assert.IsFalse(watch.Over);
    }

    [Test]
    public void ItStopsWatchingAfterTwoMinutes()
    {
        var watch = new FrameRateWatch();
        Assert.IsFalse(Play(watch, 121f, 60f));
        Assert.IsTrue(watch.Over);
        Assert.IsFalse(Play(watch, 30f, 20f));
    }
}
