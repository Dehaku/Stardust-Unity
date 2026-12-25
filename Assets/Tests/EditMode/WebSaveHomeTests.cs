using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>The web build's fixed save folder (older builds' saves are copied in once and left alone) and its settings file.</summary>
public class WebSaveHomeTests
{
    sealed class Json : ISaveJson
    {
        public T Parse<T>(string json) where T : class => JsonUtility.FromJson<T>(json);
        public string Write(object value) => JsonUtility.ToJson(value);
    }

    const string Name = "stardust-test";
    static readonly DateTime Now = new DateTime(2026, 12, 25, 7, 0, 0, DateTimeKind.Utc);
    string mount;

    [SetUp]
    public void SetUp()
    {
        mount = Path.Combine(Path.GetTempPath(), "stardust_web_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mount);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(mount)) Directory.Delete(mount, true);
    }

    string At(params string[] parts) => Path.Combine(mount, Path.Combine(parts));

    void Write(string text, params string[] parts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(parts)));
        File.WriteAllText(At(parts), text);
    }

    void Game(string text, DateTime saved, params string[] folder)
    {
        string at = Path.Combine(folder);
        Write(text, at, "player.json");
        Write("{}", at, "ships.json");
        File.SetLastWriteTimeUtc(At(at, "player.json"), saved);
    }

    [Test]
    public void ANewPlayerGetsAnEmptyFolder()
    {
        string home = WebSaveHome.Open(mount, Name, out string note);
        Assert.AreEqual(At(Name), home);
        Assert.IsNull(note);
        Assert.IsEmpty(Directory.GetFileSystemEntries(home));
    }

    [Test]
    public void AnOlderBuildsSavesAreCopiedAndLeftAlone()
    {
        Game("mine", Now, "abc", "Profiles", "p1");
        Write("voxels", "abc", "Profiles", "p1", "world_bodies", "a.bytes");
        Write("slot", "abc", "Profiles", "_autosaves", "autosave-1.stardust");
        Write("{}", "abc", "hud_layout.json");
        Write("binary", "abc", "PlayerPrefs");

        string home = WebSaveHome.Open(mount, Name, out string note);

        Assert.IsNotNull(note);
        Assert.AreEqual("mine", File.ReadAllText(At(Name, "Profiles", "p1", "player.json")));
        Assert.AreEqual("voxels", File.ReadAllText(At(Name, "Profiles", "p1", "world_bodies", "a.bytes")));
        Assert.AreEqual("slot", File.ReadAllText(At(Name, "Profiles", "_autosaves", "autosave-1.stardust")));
        Assert.IsTrue(File.Exists(Path.Combine(home, "hud_layout.json")));
        Assert.IsFalse(File.Exists(Path.Combine(home, "PlayerPrefs")));
        Assert.IsTrue(File.Exists(At("abc", "Profiles", "p1", "player.json")), "the old folder stays");
        Assert.IsFalse(Directory.Exists(At(Name + ".new")));
    }

    [Test]
    public void OtherGamesFoldersAreIgnored()
    {
        Write("theirs", "other", "Profiles", "p1", "player.json"); // no ships.json: not ours
        Write("theirs", "third", "save.dat");
        string home = WebSaveHome.Open(mount, Name, out string note);
        Assert.IsNull(note);
        Assert.IsEmpty(Directory.GetFileSystemEntries(home));
    }

    [Test]
    public void GamesFromSeveralUploadsAllComeAlong()
    {
        Game("older", Now.AddDays(-3), "abc", "Profiles", "profile-1");
        Write("old", "abc", "hud_layout.json");
        Game("newer", Now, "def", "Profiles", "profile-1");
        Write("new", "def", "hud_layout.json");
        Game("deleted", Now, "abc", "Profiles", "_deleted");

        WebSaveHome.Open(mount, Name, out _);

        Assert.AreEqual("newer", File.ReadAllText(At(Name, "Profiles", "profile-1", "player.json")));
        Assert.AreEqual("older", File.ReadAllText(At(Name, "Profiles", "profile-1-2", "player.json")));
        Assert.AreEqual("new", File.ReadAllText(At(Name, "hud_layout.json")));
        Assert.AreEqual(2, Directory.GetDirectories(At(Name, "Profiles")).Length);
    }

    [Test]
    public void TheCopyHappensOnlyOnce()
    {
        Game("mine", Now, "abc", "Profiles", "p1");
        WebSaveHome.Open(mount, Name, out _);
        File.WriteAllText(At(Name, "Profiles", "p1", "player.json"), "played on");
        Game("later", Now.AddDays(1), "def", "Profiles", "p2");

        WebSaveHome.Open(mount, Name, out string note);

        Assert.IsNull(note);
        Assert.AreEqual("played on", File.ReadAllText(At(Name, "Profiles", "p1", "player.json")));
        Assert.IsFalse(Directory.Exists(At(Name, "Profiles", "p2")));
    }

    [Test]
    public void ACopyCutShortStartsAgain()
    {
        Game("mine", Now, "abc", "Profiles", "p1");
        Game("half", Now.AddDays(1), Name + ".new", "Profiles", "p9");

        WebSaveHome.Open(mount, Name, out _);

        Assert.AreEqual("mine", File.ReadAllText(At(Name, "Profiles", "p1", "player.json")));
        Assert.IsFalse(Directory.Exists(At(Name, "Profiles", "p9")));
        Assert.IsFalse(Directory.Exists(At(Name + ".new")));
    }

    [Test]
    public void SettingsComeBackAsTheyWere()
    {
        string path = At(PrefsFile.FileName);
        var prefs = new PrefsFile(path, new Json());
        Assert.IsFalse(prefs.Has("zoom"));
        prefs.Set("zoom", 0.1f);
        prefs.Set("tab", -3);
        prefs.Set("json", "{\"a\":\"s:\\n\u00e9\"}");
        prefs.Set("empty", "");
        prefs.Set("gone", 1);
        prefs.Delete("gone");
        prefs.Save();
        Assert.IsFalse(prefs.Dirty);

        prefs = new PrefsFile(path, new Json());
        Assert.IsTrue(prefs.TryGet("zoom", out float zoom)); Assert.AreEqual(0.1f, zoom);
        Assert.IsTrue(prefs.TryGet("tab", out int tab)); Assert.AreEqual(-3, tab);
        Assert.IsTrue(prefs.TryGet("json", out string json)); Assert.AreEqual("{\"a\":\"s:\\n\u00e9\"}", json);
        Assert.IsTrue(prefs.TryGet("empty", out string empty)); Assert.AreEqual("", empty);
        Assert.IsFalse(prefs.Has("gone"));
        Assert.IsFalse(prefs.TryGet("tab", out string _), "a number isn't text");
        prefs.Set("tab", -3);
        Assert.IsFalse(prefs.Dirty, "the same value again is no change");
    }

    [Test]
    public void DamagedSettingsFallBackToTheOnesBefore()
    {
        string path = At(PrefsFile.FileName);
        var prefs = new PrefsFile(path, new Json());
        prefs.Set("tab", 1); prefs.Save();
        prefs.Set("tab", 2); prefs.Save();
        File.WriteAllText(path, "{\"version\":1,\"keys\":[\"ta");

        prefs = new PrefsFile(path, new Json());
        Assert.IsTrue(prefs.TryGet("tab", out int tab));
        Assert.AreEqual(1, tab);

        File.Delete(path + ".bak");
        Assert.IsFalse(new PrefsFile(path, new Json()).Has("tab"));
    }
}
