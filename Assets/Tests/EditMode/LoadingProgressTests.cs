using System.Linq;
using NUnit.Framework;

public sealed class LoadingProgressTests
{
    [Test]
    public void TheBarOnlyGoesForward()
    {
        var p = new LoadingProgress(LoadingProgress.Scene, 0);
        p.Say(LoadingProgress.Rocks, 1);
        float at = p.Bar;
        p.Say(LoadingProgress.Charting, 2); // earlier on the bar
        p.Tell("back", 0.1f);
        Assert.AreEqual(at, p.Bar);
        p.Say("Nobody knows this step", 3);
        Assert.AreEqual(at, p.Bar);
        Assert.AreEqual("Nobody knows this step", p.Current);
    }

    [Test]
    public void ItCreepsInsideAStepButNotIntoTheNext()
    {
        var p = new LoadingProgress(LoadingProgress.Scene, 0);
        float at = p.Bar;
        for (int i = 0; i < 5000; i++) p.Tick(0.05f);
        Assert.Greater(p.Bar, at);
        Assert.LessOrEqual(p.Bar, at + LoadingProgress.Creep + 0.001f);
        Assert.AreEqual(p.Bar, p.Shown, 0.01f);
        p.Finish(300);
        for (int i = 0; i < 100; i++) p.Tick(0.05f);
        Assert.AreEqual(1f, p.Shown, 0.01f);
    }

    [Test]
    public void AStepThatComesBackIsOneLineWithItsTimesTogether()
    {
        var p = new LoadingProgress("A", 0);
        p.Say("B", 2);
        p.Say("A", 3);
        p.Say("C", 7);
        CollectionAssert.AreEqual(new[] { "A", "B" }, p.Done.Select(d => d.Name).ToArray());
        Assert.AreEqual(6, p.Done[0].Seconds, 1e-6);
    }

    [Test]
    public void SayingTheSameStepAgainChangesNothing()
    {
        var p = new LoadingProgress("A", 0);
        p.Tell("3 of 5");
        p.Say("A", 4);
        p.Say(null, 4);
        p.Say("", 4);
        Assert.AreEqual("3 of 5", p.Note);
        Assert.AreEqual(0, p.Done.Count);
        p.Say("B", 5);
        Assert.AreEqual("", p.Note);
    }

    [Test]
    public void TheSummaryListsTheStepsInOrderAndLeavesOutTheShortOnes()
    {
        var p = new LoadingProgress("First", 10);
        p.Say("Short", 11.5);
        p.Say("Last", 11.51);
        p.Finish(13.51);
        Assert.AreEqual("Loading the game: 3.5 s. First 1.5, Last 2.0", p.Summary("Loading the game", 13.51));
    }
}
