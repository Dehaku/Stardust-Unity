using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

/// <summary>Autosave and quicksave slots, and the writes and checksums that keep a save from being damaged.</summary>
public class SaveSlotsTests
{
    sealed class Json : ISaveJson
    {
        public T Parse<T>(string json) where T : class => JsonUtility.FromJson<T>(json);
        public string Write(object value) => JsonUtility.ToJson(value);
    }

    static readonly DateTime Now = new DateTime(2026, 12, 24, 14, 15, 0, DateTimeKind.Utc);
    string root;
    SaveProfiles profiles;
    SaveSlots slots;

    [SetUp]
    public void SetUp()
    {
        root = Path.Combine(Path.GetTempPath(), "stardust_slots_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        profiles = new SaveProfiles(root, new Json());
        slots = new SaveSlots(profiles, new Json());
    }

    [TearDown]
    public void TearDown() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    string MakeGame(string name, int credits)
    {
        string id = profiles.Create(name, Now);
        SetGame(id, credits);
        return id;
    }

    void SetGame(string id, int credits)
    {
        string folder = profiles.FolderOf(id);
        SaveProfiles.SafeWrite(Path.Combine(folder, "player.json"), JsonUtility.ToJson(new PlayerData { credits = credits }));
        var ships = new ShipsSaveData();
        ships.ships.Add(new ShipSaveData { id = 1, name = "Nomad" });
        SaveProfiles.SafeWrite(Path.Combine(folder, "ships.json"), JsonUtility.ToJson(ships));
        SaveProfiles.SafeWrite(Path.Combine(folder, "world_state.json"), JsonUtility.ToJson(new WorldSaveData { galaxySeed = 5 }));
        profiles.Touch(id, Now, credits);
        Directory.CreateDirectory(Path.Combine(folder, "world_bodies"));
        File.WriteAllBytes(Path.Combine(folder, "world_bodies", "0_0_0_1.bytes"), Noise(credits));
    }

    [Test]
    public void ASlotCanBePutTogetherInAFolderOfItsOwn() // a web build: the browser copies the save folder while a slot is being written
    {
        string work = Path.Combine(root, "work", "slots");
        slots = new SaveSlots(profiles, new Json(), work);
        string id = MakeGame("MainGame", 700);
        for (int round = 0; round < SaveSlots.PerKind + 1; round++) // the last one takes a slot that is filled
        {
            SetGame(id, 700 + round);
            SaveSlots.Writer writer = slots.Begin(SlotKind.Auto, id, "1.0", Now.AddMinutes(round));
            while (!writer.Step())
                if (Directory.Exists(slots.Dir)) Assert.IsEmpty(Directory.GetFiles(slots.Dir, "*.tmp"));
            Assert.IsEmpty(Directory.GetFiles(work));
        }
        List<SaveSlotEntry> list = slots.List();
        Assert.AreEqual(SaveSlots.PerKind, list.Count);
        Assert.AreEqual(705, list[0].Data.credits);
    }

    [Test]
    public void AProfileKeepsItsNameWhenItsSummaryCantBeRead()
    {
        string id = profiles.Create("Long haul", Now);
        profiles.Touch(id, Now, 5);
        string path = Path.Combine(profiles.FolderOf(id), "profile.json");
        File.WriteAllText(path, "{\"name\":\"Lo");
        profiles.Touch(id, Now, 6);
        Assert.AreEqual("Long haul", profiles.Inspect(id).Name);
        Assert.AreEqual(6, profiles.Inspect(id).Data.credits);
    }

    static byte[] Noise(int seed) { var b = new byte[200000]; new System.Random(seed).NextBytes(b); return b; }

    int Credits(string id) => JsonUtility.FromJson<PlayerData>(File.ReadAllText(Path.Combine(profiles.FolderOf(id), "player.json"))).credits;

    int Save(SlotKind kind, string id, DateTime? at = null)
    {
        SaveSlots.Writer w = slots.Begin(kind, id, "0.19.0", at ?? Now);
        int steps = 0;
        while (!w.Step()) Assert.Less(++steps, 1000);
        return w.Number;
    }

    [Test]
    public void ASlotIsNamedAfterItsSaveAndHoldsAllOfIt()
    {
        string id = MakeGame("My game", 111);
        Assert.AreEqual(1, Save(SlotKind.Auto, id));
        SaveSlotEntry e = slots.List().Single();
        Assert.AreEqual("My game-autosave 1", e.Name);
        Assert.IsTrue(e.Playable, e.Reason);
        Assert.AreEqual(111, e.Data.credits);
        CollectionAssert.AreEquivalent(new[] { "player.json", "ships.json", "world_state.json", "world_bodies/0_0_0_1.bytes" }, e.Data.files.Select(f => f.name));
        Assert.AreEqual(1, profiles.List().Count, "the slots' folder isn't a save");
        Assert.IsEmpty(Directory.GetFiles(slots.Dir, "*.tmp"));
    }

    [Test]
    public void TheOldestGivesItsSlotUpAndTheKindsKeepApart()
    {
        string a = MakeGame("A", 1), b = MakeGame("B", 2);
        for (int i = 1; i <= 5; i++) Assert.AreEqual(i, Save(SlotKind.Auto, i % 2 == 0 ? a : b));
        Assert.AreEqual(1, Save(SlotKind.Quick, a));
        Assert.AreEqual("A-quicksave 1", slots.List()[0].Name, "newest first");
        Assert.AreEqual(1, Save(SlotKind.Auto, a));
        Assert.AreEqual(2, Save(SlotKind.Auto, a, Now.AddYears(-3)), "a clock set back doesn't change which is oldest");
        Assert.AreEqual(3, Save(SlotKind.Auto, a));
        for (int i = 2; i <= 5; i++) Save(SlotKind.Quick, b);
        Assert.AreEqual(1, Save(SlotKind.Quick, b));
        Assert.AreEqual(10, slots.List().Count);
        Assert.AreEqual(5, slots.List().Count(s => s.Kind == SlotKind.Quick));
    }

    [Test]
    public void ADamagedSlotIsShownRefusedAndUsedFirst()
    {
        string id = MakeGame("A", 7);
        for (int i = 0; i < 5; i++) Save(SlotKind.Auto, id);
        string path = slots.PathOf(SlotKind.Auto, 4);
        byte[] cut = File.ReadAllBytes(path).Take(5000).ToArray();
        File.WriteAllBytes(path, cut);
        SaveSlotEntry bad = slots.Inspect(SlotKind.Auto, 4);
        Assert.AreEqual(ProfileStatus.Corrupt, bad.Status);
        Assert.IsNotNull(slots.Load(SlotKind.Auto, 4, Now, out _));
        Assert.AreEqual(4, Save(SlotKind.Auto, id));

        // One changed byte in a dug body: the list can't see it, loading does, and leaves the game alone.
        path = slots.PathOf(SlotKind.Auto, 2);
        byte[] data = File.ReadAllBytes(path);
        data[data.Length / 2] ^= 1;
        File.WriteAllBytes(path, data);
        StringAssert.Contains("damaged", slots.Load(SlotKind.Auto, 2, Now, out string got));
        Assert.IsNull(got);
        Assert.AreEqual(7, Credits(id));
        Assert.AreEqual(1, profiles.List().Count);
    }

    [Test]
    public void AnInterruptedSaveLeavesTheSlotAsItWas()
    {
        string id = MakeGame("A", 10);
        for (int i = 0; i < 5; i++) Save(SlotKind.Auto, id);
        SetGame(id, 20);
        for (int stop = 0; stop < 40; stop++)
        {
            SaveSlots.Writer w = slots.Begin(SlotKind.Auto, id, "", Now); // it would take slot 1
            Assert.AreEqual(1, w.Number);
            bool done = false;
            for (int i = 0; i < stop && !done; i++) done = w.Step();
            if (done) break;
            w.Abandon();
            Assert.AreEqual(10, slots.Inspect(SlotKind.Auto, 1).Data.credits);
            Assert.IsEmpty(Directory.GetFiles(slots.Dir, "*.tmp"));
        }
        File.WriteAllText(slots.PathOf(SlotKind.Auto, 1) + ".tmp", "half"); // the game died: nothing was abandoned
        slots.CleanUp();
        Assert.IsEmpty(Directory.GetFiles(slots.Dir, "*.tmp"));
        Assert.AreEqual(5, slots.List().Count(s => s.Playable));
    }

    [Test]
    public void ADamagedGameIsNeverPutOverAGoodAutosave()
    {
        string id = MakeGame("A", 10);
        Save(SlotKind.Auto, id);
        File.WriteAllText(Path.Combine(profiles.FolderOf(id), "ships.json"), "{\"version\":3,");
        Assert.Throws<InvalidDataException>(() => slots.Begin(SlotKind.Auto, id, "", Now));
    }

    [Test]
    public void LoadingGoesBackAndKeepsHowItWas()
    {
        string id = MakeGame("My game", 100);
        Save(SlotKind.Quick, id);
        SetGame(id, 999);
        profiles.Rename(id, "Renamed since");
        Assert.IsNull(slots.Load(SlotKind.Quick, 1, Now, out string loaded));
        Assert.AreEqual(id, loaded);
        Assert.AreEqual(100, Credits(id));
        Assert.AreEqual("Renamed since", profiles.Inspect(id).Name);
        ProfileEntry before = profiles.List().Single(p => p.Id != id);
        Assert.AreEqual("Renamed since (before)", before.Name);
        Assert.AreEqual(999, Credits(before.Id));
        Assert.IsTrue(before.Playable);

        // Again: the last "before" makes room, moved and not erased.
        SetGame(id, 555);
        Assert.IsNull(slots.Load(SlotKind.Quick, 1, Now, out loaded));
        Assert.AreEqual(2, profiles.List().Count);
        Assert.AreEqual(555, Credits(profiles.List().Single(p => p.Id != id).Id));
        Assert.AreEqual(1, Directory.GetDirectories(Path.Combine(profiles.ProfilesDir, "_deleted")).Length);
    }

    [Test]
    public void ASlotOutlivesItsSave()
    {
        string id = MakeGame("Gone", 42);
        Save(SlotKind.Auto, id);
        profiles.Delete(id, Now);
        Assert.IsNull(slots.Load(SlotKind.Auto, 1, Now, out string loaded));
        Assert.AreEqual(42, Credits(loaded));
        Assert.AreEqual("Gone", profiles.List().Single().Name);
        Assert.IsNotNull(slots.Delete(SlotKind.Auto, 1, Now));
        Assert.IsEmpty(slots.List());
    }

    [Test]
    public void ASlotImportsLikeAnyExport()
    {
        string id = MakeGame("Sent", 5);
        Save(SlotKind.Auto, id);
        Assert.IsNull(profiles.Import(File.ReadAllBytes(slots.PathOf(SlotKind.Auto, 1)), Now, out string made));
        Assert.AreEqual(5, Credits(made));
    }

    [Test]
    public void ADamagedFileNeverBecomesTheBackup()
    {
        string path = Path.Combine(root, "player.json");
        SaveProfiles.SafeWrite(path, "{\"a\":1}");
        SaveProfiles.SafeWrite(path, "{\"a\":2}");
        File.WriteAllBytes(path, new byte[300]); // what a power cut can leave
        SaveProfiles.SafeWrite(path, "{\"a\":3}");
        Assert.AreEqual("{\"a\":3}", File.ReadAllText(path));
        Assert.AreEqual("{\"a\":1}", File.ReadAllText(path + ".bak"));
        Assert.AreEqual(300, new FileInfo(path + ".broken").Length);
        Assert.Throws<InvalidDataException>(() => SaveProfiles.SafeWrite(path, ""));
        Assert.AreEqual("{\"a\":3}", File.ReadAllText(path));
    }

    [Test]
    public void NumbersThatAreNotNumbersAreSavedAsZero()
    {
        string path = Path.Combine(root, "x.json");
        SaveProfiles.SafeWrite(path, "{\"a\":NaN,\"b\":[-Infinity,Infinity,2],\"name\":\"NaN Infinity\"}");
        Assert.AreEqual("{\"a\":0,\"b\":[0,0,2],\"name\":\"NaN Infinity\"}", File.ReadAllText(path));
    }

    [Test]
    public void AMissingFileComesBackFromItsBackup()
    {
        string id = MakeGame("A", 1);
        SetGame(id, 2);
        string folder = profiles.FolderOf(id);
        File.Delete(Path.Combine(folder, "ships.json"));
        File.Delete(Path.Combine(folder, "world_state.json"));
        CollectionAssert.AreEqual(new[] { "ships.json" }, profiles.RestoreBackups(folder, Now));
        Assert.AreEqual(ProfileStatus.Ok, profiles.Inspect(id).Status);
    }

    [Test]
    public void AWorldFromANewerGameIsNotOpened()
    {
        string id = MakeGame("A", 1);
        string world = Path.Combine(profiles.FolderOf(id), "world_state.json");
        File.WriteAllText(world, "{\"galaxySeed\":5}");
        Assert.AreEqual(ProfileStatus.Ok, profiles.Inspect(id).Status, "from before the file had a version");
        File.WriteAllText(world, "{\"version\":99,\"galaxySeed\":5}");
        Assert.AreEqual(ProfileStatus.Outdated, profiles.Inspect(id).Status);
    }

    [Test]
    public void OnlyOneCopyOfTheGamePlaysASave()
    {
        using (SaveLock mine = SaveLock.Take(root, out bool taken))
        {
            Assert.IsNotNull(mine);
            Assert.IsFalse(taken);
            Assert.IsTrue(SaveLock.IsTaken(root));
        }
        Assert.IsFalse(SaveLock.IsTaken(root));
        Assert.IsFalse(File.Exists(Path.Combine(root, SaveLock.FileName)));
    }

    [Test]
    public void TheChecksumIsTheOneZipUses()
    {
        byte[] text = Encoding.ASCII.GetBytes("123456789");
        Assert.AreEqual(0xCBF43926u, Crc32.Of(text));
        byte[] big = Enumerable.Range(0, 1003).Select(i => (byte)(i * 31)).ToArray();
        uint inParts = 0;
        for (int at = 0; at < big.Length; at += 101) inParts = Crc32.Add(inParts, big, at, Math.Min(101, big.Length - at));
        Assert.AreEqual(Crc32.Of(big), inParts);
    }
}
