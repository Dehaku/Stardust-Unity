using System;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using UnityEngine;

public class SaveArchiveTests
{
    sealed class Json : ISaveJson
    {
        public T Parse<T>(string json) where T : class => JsonUtility.FromJson<T>(json);
        public string Write(object value) => JsonUtility.ToJson(value);
    }

    static readonly DateTime Now = new DateTime(2026, 12, 19, 14, 15, 0, DateTimeKind.Utc);
    string root;
    SaveProfiles profiles;

    [SetUp]
    public void SetUp()
    {
        root = Path.Combine(Path.GetTempPath(), "stardust_archive_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        profiles = new SaveProfiles(root, new Json());
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    string MakeGame(string name)
    {
        string id = profiles.Create(name, Now);
        string folder = profiles.FolderOf(id);
        File.WriteAllText(Path.Combine(folder, "player.json"), JsonUtility.ToJson(new PlayerData { version = PlayerData.CurrentVersion, credits = 4321 }));
        var ships = new ShipsSaveData { version = ShipsSaveData.CurrentVersion };
        ships.ships.Add(new ShipSaveData { id = 1, name = "Nomad" });
        File.WriteAllText(Path.Combine(folder, "ships.json"), JsonUtility.ToJson(ships));
        File.WriteAllText(Path.Combine(folder, "world_state.json"), "{\"galaxySeed\":5}");
        Directory.CreateDirectory(Path.Combine(folder, "world_bodies"));
        File.WriteAllBytes(Path.Combine(folder, "world_bodies", "0_0_0_4209.bytes"), new byte[] { 1, 2, 3, 4, 5 });
        File.WriteAllText(Path.Combine(folder, "player.json.bak"), "an old copy");
        return id;
    }

    [Test]
    public void ExportThenImportMakesAnEqualNewProfile()
    {
        string id = MakeGame("Rocks");
        byte[] file = profiles.Export(id, "0.14.0", Now);

        string problem = profiles.Import(file, Now, out string copy);
        Assert.IsNull(problem, problem);
        Assert.AreNotEqual(id, copy);
        ProfileEntry e = profiles.Inspect(copy);
        Assert.AreEqual(ProfileStatus.Ok, e.Status, e.Reason);
        Assert.AreEqual("Rocks (imported)", e.Name, "the name was taken, so the copy says where it came from");
        Assert.AreEqual(4321, e.Data.credits);
        string a = profiles.FolderOf(id), b = profiles.FolderOf(copy);
        foreach (string f in new[] { "player.json", "ships.json", "world_state.json" })
            CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(a, f)), File.ReadAllBytes(Path.Combine(b, f)), f);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(Path.Combine(b, "world_bodies", "0_0_0_4209.bytes")));
        Assert.IsFalse(File.Exists(Path.Combine(b, "player.json.bak")), "backups aren't exported");
        Assert.AreEqual(profiles.Inspect(id).Bytes, e.Bytes);
    }

    [Test]
    public void ImportKeepsTheNameWhenItIsFree()
    {
        string id = MakeGame("Rocks");
        byte[] file = profiles.Export(id, "0.14.0", Now);
        profiles.Delete(id, Now);
        Assert.IsNull(profiles.Import(file, Now, out string copy));
        Assert.AreEqual("Rocks", profiles.Inspect(copy).Name);
    }

    [Test]
    public void ARandomFileIsRefusedAndMakesNoProfile()
    {
        string problem = profiles.Import(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24 }, Now, out string id);
        StringAssert.Contains("isn't a Stardust save", problem);
        Assert.IsNull(id);
        Assert.AreEqual(0, profiles.List().Count);
    }

    [Test]
    public void AZipWithoutAManifestIsRefused()
    {
        byte[] zip = Zip(("player.json", "{}"));
        StringAssert.Contains("stardust_save.json", profiles.Import(zip, Now, out _));
        Assert.AreEqual(0, profiles.List().Count);
    }

    [Test]
    public void UnsafeNamesInAZipAreNeverWritten()
    {
        string manifest = JsonUtility.ToJson(new SaveArchiveManifest { name = "Sneaky" });
        string player = JsonUtility.ToJson(new PlayerData { version = PlayerData.CurrentVersion });
        byte[] zip = Zip((SaveArchive.ManifestName, manifest), ("player.json", player), ("../escape.json", "x"), ("world_bodies/../../x.bytes", "x"),
                         ("/abs.json", "x"), ("hud_layout.json", "x"), ("world_bodies/ok_1.bytes", "fine"));
        Assert.IsNull(profiles.Import(zip, Now, out string id));
        string folder = profiles.FolderOf(id);
        Assert.IsTrue(File.Exists(Path.Combine(folder, "world_bodies", "ok_1.bytes")));
        Assert.IsFalse(File.Exists(Path.Combine(folder, "hud_layout.json")));
        Assert.IsFalse(File.Exists(Path.Combine(profiles.ProfilesDir, "escape.json")));
        Assert.IsFalse(File.Exists(Path.Combine(root, "x.bytes")));
        Assert.IsFalse(SaveArchive.Allowed("world_bodies/../a.bytes"));
        Assert.IsFalse(SaveArchive.Allowed("world_bodies/sub/a.bytes"));
        Assert.IsTrue(SaveArchive.Allowed("world_bodies/1_-1_1_3828.bytes"));
    }

    [Test]
    public void AProfileWithNoGameCantBeExported()
    {
        string id = profiles.Create("Empty", Now);
        Assert.Throws<InvalidOperationException>(() => profiles.Export(id, "0.14.0", Now));
    }

    [Test]
    public void WorkingFoldersArentListedAsProfiles()
    {
        Directory.CreateDirectory(Path.Combine(profiles.ProfilesDir, "_importing"));
        MakeGame("Real");
        Assert.AreEqual(1, profiles.List().Count);
    }

    [Test]
    public void SizesReadPlainly()
    {
        Assert.AreEqual("12 bytes", SaveArchive.SizeText(12));
        Assert.AreEqual("820 KB", SaveArchive.SizeText(820 * 1024));
        Assert.AreEqual("1.3 MB", SaveArchive.SizeText(1363149));
        Assert.AreEqual("24 MB", SaveArchive.SizeText(24L * 1024 * 1024));
        Assert.AreEqual("My game 2026-12-19.stardust", SaveArchive.FileName("My game", Now));
        Assert.AreEqual("a_b 2026-12-19.stardust", SaveArchive.FileName("a/b", Now));
    }

    static byte[] Zip(params (string name, string text)[] entries)
    {
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var (name, text) in entries)
                    using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(text);
            return ms.ToArray();
        }
    }
}
