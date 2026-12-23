using NUnit.Framework;

/// <summary>The F1 changelog's file format (Changelog.Parse) and the shipped Resources/Changelog.txt.</summary>
public class ChangelogTests
{
    const string Sample = "// a note\r\n- before any version\r\n# 0.2.0 | 2026-12-04\r\n- Two\r\n-   \r\n\r\n# 0.1.0 | 2026-11-27\n- One\n- Also one\n# 0.0.1\n";

    [Test] public void VersionsComeInTheOrderWrittenWithTheirChanges()
    {
        var entries = Changelog.Parse(Sample);
        Assert.AreEqual(3, entries.Count);
        Assert.AreEqual("0.2.0", entries[0].Version);
        Assert.AreEqual("2026-12-04", entries[0].Date);
        CollectionAssert.AreEqual(new[] { "Two" }, entries[0].Changes);
        CollectionAssert.AreEqual(new[] { "One", "Also one" }, entries[1].Changes);
        Assert.AreEqual("0.0.1", entries[2].Version);
        Assert.AreEqual("", entries[2].Date);
    }

    [Test] public void NotesBlankLinesAndStrayChangesAreSkipped()
    {
        Assert.AreEqual(0, Changelog.Parse("// only notes\n\n- stray\n").Count);
        Assert.AreEqual(0, Changelog.Parse(null).Count);
    }

    [Test] public void DatesReadAsDayMonthYear()
    {
        Assert.AreEqual("13 Dec 2026", Changelog.DateLabel("2026-12-13"));
        Assert.AreEqual("soon", Changelog.DateLabel("soon"));
    }

    [Test] public void AFirstRunMarksNothing()
    {
        var news = Changelog.NewSince(Changelog.Parse("# 0.2.0\n- Two\n# 0.1.0\n- One\n"), "");
        CollectionAssert.AreEqual(new[] { false, false }, news.Versions);
        CollectionAssert.AreEqual(new[] { false }, news.Lines[0]);
    }

    [Test] public void LinesAddedToASeenVersionAndNewVersionsAreMarked()
    {
        string seen = Changelog.Snapshot(Changelog.Parse("# 0.9.0\n- One\n# 0.8.0\n- Old\n# 0.7.0\n- Older\n"));
        var news = Changelog.NewSince(Changelog.Parse("# 0.10.0\n- Big\n# 0.9.0\n- Added\n- One\n# 0.8.0\n- Old\n# 0.7.0\n- Older\n"), seen);
        CollectionAssert.AreEqual(new[] { true, false, false, false }, news.Versions);
        CollectionAssert.AreEqual(new[] { true }, news.Lines[0]);
        CollectionAssert.AreEqual(new[] { true, false }, news.Lines[1]);
        CollectionAssert.AreEqual(new[] { false }, news.Lines[2]);
        CollectionAssert.AreEqual(new[] { false }, news.Lines[3]); // older than what a snapshot remembers
    }

    [Test] public void LineHashesDoNotChangeBetweenRuns()
    {
        Assert.AreEqual(0x811c9dc5u, Changelog.LineHash(""));
        Assert.AreEqual(0xe40c292cu, Changelog.LineHash("a"));
    }

    [Test] public void TheShippedChangelogHasEveryVersionNewestFirst()
    {
        string text = System.IO.File.ReadAllText("Assets/Resources/Changelog.txt");
        var entries = Changelog.Parse(text);
        Assert.Greater(entries.Count, 1);
        Assert.AreEqual(UnityEngine.Application.version, entries[0].Version, "the top version is not Player Settings' version");
        for (int i = 0; i < entries.Count; i++)
        {
            Assert.IsNotEmpty(entries[i].Changes, entries[i].Version + " has no changes");
            if (i > 0) Assert.Less(string.CompareOrdinal(entries[i].Date, entries[i - 1].Date), 1, entries[i].Version + " is newer than the one above it");
        }
    }
}
