using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>Save profiles: migration of an old root save, the status of each profile, safe writes and nothing ever deleted.</summary>
public class SaveProfilesTests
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
        root = Path.Combine(Path.GetTempPath(), "stardust_profiles_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        profiles = new SaveProfiles(root, new Json());
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    static string PlayerJson(int version = PlayerData.CurrentVersion) => JsonUtility.ToJson(new PlayerData { version = version, credits = 1234 });

    static string ShipsJson(int version = ShipsSaveData.CurrentVersion)
    {
        var d = new ShipsSaveData { version = version };
        d.ships.Add(new ShipSaveData { id = 1, name = "Nomad" });
        return JsonUtility.ToJson(d);
    }

    void WriteGame(string folder, string player = null, string ships = null)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "player.json"), player ?? PlayerJson());
        File.WriteAllText(Path.Combine(folder, "ships.json"), ships ?? ShipsJson());
    }

    [Test]
    public void MigrationCopiesTheRootSaveAndLeavesItAlone()
    {
        WriteGame(root);
        File.WriteAllText(Path.Combine(root, "world_state.json"), "{\"galaxySeed\":5}");
        Directory.CreateDirectory(Path.Combine(root, "world_bodies", "sub"));
        File.WriteAllText(Path.Combine(root, "world_bodies", "a.bytes"), "voxels");
        File.WriteAllText(Path.Combine(root, "world_bodies", "sub", "b.bytes"), "more");
        File.WriteAllText(Path.Combine(root, "hud_layout.json"), "{}");

        Assert.IsTrue(profiles.NeedsMigration());
        string id = profiles.Migrate("Profile 1", Now);

        string folder = profiles.FolderOf(id);
        Assert.AreEqual(File.ReadAllText(Path.Combine(root, "player.json")), File.ReadAllText(Path.Combine(folder, "player.json")));
        Assert.AreEqual(File.ReadAllText(Path.Combine(root, "ships.json")), File.ReadAllText(Path.Combine(folder, "ships.json")));
        Assert.IsTrue(File.Exists(Path.Combine(folder, "world_state.json")));
        Assert.AreEqual("voxels", File.ReadAllText(Path.Combine(folder, "world_bodies", "a.bytes")));
        Assert.AreEqual("more", File.ReadAllText(Path.Combine(folder, "world_bodies", "sub", "b.bytes")));
        // The root is untouched, and the global file wasn't copied.
        Assert.IsTrue(File.Exists(Path.Combine(root, "player.json")));
        Assert.IsTrue(File.Exists(Path.Combine(root, "ships.json")));
        Assert.IsTrue(File.Exists(Path.Combine(root, "world_bodies", "a.bytes")));
        Assert.IsFalse(File.Exists(Path.Combine(folder, "hud_layout.json")));
        Assert.IsFalse(profiles.NeedsMigration());
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual("Profile 1", e.Name);
        Assert.AreEqual(ProfileStatus.Ok, e.Status);
    }

    [Test]
    public void ADamagedFileIsReplacedByItsBackupAndKept()
    {
        string id = profiles.Create("Test", Now);
        string folder = profiles.FolderOf(id);
        WriteGame(folder);
        string ships = Path.Combine(folder, "ships.json");
        SaveProfiles.SafeWrite(ships, ShipsJson()); // the one before it becomes the .bak
        string cut = ShipsJson().Substring(0, 30);
        File.WriteAllText(ships, cut);
        Assert.AreEqual(ProfileStatus.Corrupt, profiles.Inspect(id).Status);

        CollectionAssert.AreEqual(new[] { "ships.json" }, profiles.RestoreBackups(folder, Now));

        Assert.AreEqual(ProfileStatus.Ok, profiles.Inspect(id).Status);
        Assert.AreEqual(cut, File.ReadAllText(ships + ".broken"));
        Assert.IsEmpty(profiles.RestoreBackups(folder, Now)); // nothing left to do
    }

    [Test]
    public void AReadableFileOfAnotherVersionAndADamagedBackupAreLeftAlone()
    {
        string id = profiles.Create("Test", Now);
        string folder = profiles.FolderOf(id);
        WriteGame(folder, PlayerJson(1), "{ not");
        File.WriteAllText(Path.Combine(folder, "player.json.bak"), PlayerJson());
        File.WriteAllText(Path.Combine(folder, "ships.json.bak"), "");
        Assert.IsEmpty(profiles.RestoreBackups(folder, Now));
        Assert.AreEqual(PlayerJson(1), File.ReadAllText(Path.Combine(folder, "player.json")));
        Assert.AreEqual("{ not", File.ReadAllText(Path.Combine(folder, "ships.json")));
    }

    [Test]
    public void ABodyNeedsASizeAndAMaterialToBeMade()
    {
        var spec = new BodySpec { mass = 10f, spacing = 0.5f, bodySize = 32f, palette = new[] { 0 } };
        Assert.IsTrue(spec.Usable);
        Assert.IsFalse(new BodySpec { spacing = 0.5f, bodySize = 0f, palette = new[] { 0 } }.Usable);
        Assert.IsFalse(new BodySpec { spacing = 0.5f, bodySize = float.NaN, palette = new[] { 0 } }.Usable);
        Assert.IsFalse(new BodySpec { spacing = 0.5f, bodySize = 32f, palette = new int[0] }.Usable);
    }

    [Test]
    public void ADamagedPositionIsStillAPlace()
    {
        GalacticPosition p = new GalacticPositionData { sx = 3, x = double.NaN, y = double.PositiveInfinity, z = 5 }.ToPosition();
        Assert.IsTrue((p - new GalacticPositionData { sx = 3, z = 5 }.ToPosition()).Length < 1e-9);
    }

    [Test]
    public void NoMigrationWithoutARootSaveOrWhenProfilesExist()
    {
        Assert.IsFalse(profiles.NeedsMigration());
        WriteGame(root);
        profiles.Create("Mine", Now);
        Assert.IsFalse(profiles.NeedsMigration());
    }

    [Test]
    public void StatusOk()
    {
        string id = profiles.Create("Good", Now);
        WriteGame(profiles.FolderOf(id));
        File.WriteAllText(Path.Combine(profiles.FolderOf(id), "world_state.json"), "{\"galaxySeed\":9}");
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual(ProfileStatus.Ok, e.Status);
        Assert.IsTrue(e.Playable);
        Assert.AreEqual("", e.Reason);
    }

    [Test]
    public void StatusEmptyForANewProfile()
    {
        ProfileEntry e = profiles.Inspect(profiles.Create("Fresh", Now));
        Assert.AreEqual(ProfileStatus.Empty, e.Status);
        Assert.IsTrue(e.Playable);
    }

    [Test]
    public void StatusOutdatedNamesTheVersions()
    {
        string id = profiles.Create("Old", Now);
        WriteGame(profiles.FolderOf(id), player: PlayerJson(2));
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual(ProfileStatus.Outdated, e.Status);
        Assert.IsFalse(e.Playable);
        Assert.AreEqual("player.json is from save version 2; this game reads version 3", e.Reason);
    }

    [Test]
    public void StatusOutdatedForShips()
    {
        string id = profiles.Create("Old ships", Now);
        WriteGame(profiles.FolderOf(id), ships: ShipsJson(1));
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual(ProfileStatus.Outdated, e.Status);
        StringAssert.StartsWith("ships.json is from save version 1", e.Reason);
    }

    [Test]
    public void StatusCorruptWhenAFileDoesNotParse()
    {
        string id = profiles.Create("Broken", Now);
        WriteGame(profiles.FolderOf(id), ships: "{ \"version\": 3, \"ships\": [ {");
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual(ProfileStatus.Corrupt, e.Status);
        Assert.IsFalse(e.Playable);
        StringAssert.StartsWith("ships.json", e.Reason);
        Assert.IsNotEmpty(e.Reason);
    }

    [Test]
    public void StatusCorruptWhenAFileIsEmptyOrMissing()
    {
        string a = profiles.Create("Empty file", Now);
        WriteGame(profiles.FolderOf(a), player: "");
        Assert.AreEqual(ProfileStatus.Corrupt, profiles.Inspect(a).Status);
        StringAssert.Contains("empty", profiles.Inspect(a).Reason);

        string b = profiles.Create("No ships", Now);
        Directory.CreateDirectory(profiles.FolderOf(b));
        File.WriteAllText(Path.Combine(profiles.FolderOf(b), "player.json"), PlayerJson());
        ProfileEntry e = profiles.Inspect(b);
        Assert.AreEqual(ProfileStatus.Corrupt, e.Status);
        Assert.AreEqual("ships.json is missing", e.Reason);
    }

    [Test]
    public void StatusCorruptWhenTheWorldFileIsBroken()
    {
        string id = profiles.Create("World", Now);
        WriteGame(profiles.FolderOf(id));
        File.WriteAllText(Path.Combine(profiles.FolderOf(id), "world_state.json"), "not json at all");
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual(ProfileStatus.Corrupt, e.Status);
        StringAssert.StartsWith("world_state.json", e.Reason);
    }

    [Test]
    public void CreateGivesEachProfileItsOwnFolder()
    {
        string a = profiles.Create("My Game", Now), b = profiles.Create("My Game", Now), c = profiles.Create("!!!", Now);
        Assert.AreEqual("my-game", a);
        Assert.AreEqual("my-game-2", b);
        Assert.AreEqual("profile", c);
        Assert.AreEqual(3, profiles.List().Count);
        Assert.AreEqual("Profile 1", profiles.DefaultName());
        profiles.Create("Profile 1", Now);
        Assert.AreEqual("Profile 2", profiles.DefaultName());
    }

    [Test]
    public void ListIsNewestPlayedFirst()
    {
        string a = profiles.Create("A", Now), b = profiles.Create("B", Now), c = profiles.Create("C", Now);
        profiles.Touch(b, Now.AddHours(2), credits: 50, rank: "Moon");
        profiles.Touch(a, Now.AddHours(1));
        var list = profiles.List();
        Assert.AreEqual(new[] { b, a, c }, new[] { list[0].Id, list[1].Id, list[2].Id });
        Assert.AreEqual(50, list[0].Data.credits);
        Assert.AreEqual("Moon", list[0].Data.rank);
    }

    [Test]
    public void RenameKeepsTheFolderAndTheSummary()
    {
        string id = profiles.Create("Old name", Now);
        profiles.Touch(id, Now, credits: 77);
        profiles.Rename(id, "  New name  ");
        ProfileEntry e = profiles.Inspect(id);
        Assert.AreEqual("New name", e.Name);
        Assert.AreEqual(id, e.Id);
        Assert.AreEqual(77, e.Data.credits);
    }

    [Test]
    public void DeleteMovesTheFolderAndNeverDeletes()
    {
        string id = profiles.Create("Doomed", Now);
        WriteGame(profiles.FolderOf(id));
        string moved = profiles.Delete(id, Now);
        Assert.IsNotNull(moved);
        Assert.IsFalse(Directory.Exists(profiles.FolderOf(id)));
        Assert.IsTrue(File.Exists(Path.Combine(moved, "player.json")));
        StringAssert.Contains("_deleted", moved);
        Assert.AreEqual(0, profiles.List().Count);
        // The same id can be made again and deleted again without touching the first.
        string again = profiles.Create("Doomed", Now);
        Assert.AreEqual(id, again);
        string moved2 = profiles.Delete(again, Now);
        Assert.AreNotEqual(moved, moved2);
        Assert.IsTrue(Directory.Exists(moved));
    }

    [Test]
    public void SafeWriteKeepsTheOldFileAsBak()
    {
        string path = Path.Combine(root, "x", "player.json");
        SaveProfiles.SafeWrite(path, "one");
        Assert.AreEqual("one", File.ReadAllText(path));
        SaveProfiles.SafeWrite(path, "two");
        Assert.AreEqual("two", File.ReadAllText(path));
        Assert.AreEqual("one", File.ReadAllText(path + ".bak"));
        Assert.IsFalse(File.Exists(path + ".tmp"));
    }

    [Test]
    public void BackupNeverOverwritesAnEarlierCopy()
    {
        string path = Path.Combine(root, "player.json");
        File.WriteAllText(path, "first");
        string a = SaveProfiles.Backup(path, "before-new-game", Now);
        File.WriteAllText(path, "second");
        string b = SaveProfiles.Backup(path, "before-new-game", Now);
        Assert.AreNotEqual(a, b);
        Assert.AreEqual("first", File.ReadAllText(a));
        Assert.AreEqual("second", File.ReadAllText(b));
        Assert.IsNull(SaveProfiles.Backup(Path.Combine(root, "nothing.json"), "x", Now));
    }

    [Test]
    public void MoveAsideTakesAFolderOrFileAwayWithoutLosingIt()
    {
        string dir = Path.Combine(root, "world_bodies");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.bytes"), "v");
        string moved = SaveProfiles.MoveAside(dir, "before-new-game", Now);
        Assert.IsFalse(Directory.Exists(dir));
        Assert.AreEqual("v", File.ReadAllText(Path.Combine(moved, "a.bytes")));
        Assert.IsNull(SaveProfiles.MoveAside(dir, "before-new-game", Now));
    }

    [Test]
    public void SlugAndCleanName()
    {
        Assert.AreEqual("hello-world", SaveProfiles.Slug("  Hello, World!  "));
        Assert.AreEqual("profile", SaveProfiles.Slug(""));
        Assert.AreEqual("Profile", SaveProfiles.CleanName("   "));
        Assert.AreEqual(32, SaveProfiles.CleanName(new string('x', 80)).Length);
        Assert.AreEqual("a b", SaveProfiles.CleanName("a\nb"));
    }
}
