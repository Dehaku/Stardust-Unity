using System;
using NUnit.Framework;

/// <summary>The message history behind F1's Messages tab (MessageHistory).</summary>
public class MessageHistoryTests
{
    static readonly DateTime Start = new DateTime(2026, 1, 1, 12, 0, 0);
    static DateTime At(double seconds) => Start.AddSeconds(seconds);

    [Test] public void NewestComesFirstAndOnlyTheLastFiftyAreKept()
    {
        var h = new MessageHistory();
        for (int i = 0; i < MessageHistory.Capacity + 5; i++) h.Add("m" + i, null, MessageKind.Plain, At(i));
        Assert.AreEqual(MessageHistory.Capacity, h.Entries.Count);
        Assert.AreEqual("m54", h.Entries[0].Text);
        Assert.AreEqual("m5", h.Entries[h.Entries.Count - 1].Text);
    }

    [Test] public void ARepeatWithinAFewSecondsIsCounted()
    {
        var h = new MessageHistory();
        h.Add("hot", null, MessageKind.Warning, At(0));
        h.Add("sold", null, MessageKind.Good, At(1));
        h.Add("hot", null, MessageKind.Warning, At(2));
        h.Add("hot", null, MessageKind.Warning, At(3));
        Assert.AreEqual(2, h.Entries.Count);
        Assert.AreEqual("hot", h.Entries[0].Text);
        Assert.AreEqual(3, h.Entries[0].Count);
        h.Add("hot", null, MessageKind.Warning, At(60));
        Assert.AreEqual(3, h.Entries.Count);
        Assert.AreEqual(1, h.Entries[0].Count);
    }

    [Test] public void AStandingWarningIsRecordedOnceUntilItHasBeenGoneAWhile()
    {
        var h = new MessageHistory();
        for (int i = 0; i < 100; i++) h.Standing("grinder", "full", MessageKind.Warning, At(i));
        Assert.AreEqual(1, h.Entries.Count);
        h.Standing("grinder", null, MessageKind.Warning, At(101));
        h.Standing("grinder", "full", MessageKind.Warning, At(200));
        Assert.AreEqual(2, h.Entries.Count);
    }

    [Test] public void KindsAreToldFromTheWords()
    {
        Assert.AreEqual(MessageKind.Good, MessageHistory.Classify("Sold Hull +10 cr"));
        Assert.AreEqual(MessageKind.Warning, MessageHistory.Classify("No radiators"));
        Assert.AreEqual(MessageKind.Warning, MessageHistory.Classify("Too hot, shut down: Drill"));
        Assert.AreEqual(MessageKind.Plain, MessageHistory.Classify("Now flying Nomad"));
        Assert.AreEqual(MessageKind.Plain, MessageHistory.Classify(null));
    }
}
