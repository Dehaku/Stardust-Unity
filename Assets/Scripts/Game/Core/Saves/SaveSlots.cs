using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

/// <summary>Autosaves (made every few minutes) and quicksaves (F5). Each kind has its own slots.</summary>
public enum SlotKind { Auto, Quick }

/// <summary>One autosave or quicksave as the menu lists it.</summary>
public sealed class SaveSlotEntry
{
    public SlotKind Kind;
    public int Number;
    public string Path = "";
    public SaveArchiveManifest Data = new SaveArchiveManifest();
    public ProfileStatus Status;
    /// <summary>Plain English: why it can't be loaded, or empty.</summary>
    public string Reason = "";
    public long Bytes;
    public bool Playable => Status == ProfileStatus.Ok;
    /// <summary>"My game-autosave 2".</summary>
    public string Name => SaveSlots.NameOf(Data.name, Kind, Number);
    public DateTime SavedAt => SaveProfiles.ReadTime(Data.exportedUtc, DateTime.MinValue);
}

/// <summary>
/// The autosave and quicksave slots: five of each, shared by every save, in Profiles/_autosaves. A slot is one .stardust file (SaveArchive): a whole copy of one
/// game at one moment, with a checksum for each file in it, so it can be told from a damaged one and sent to someone like any export. A new one is written beside
/// the slot and read back before it takes the slot, so a crash while saving costs nothing. It takes an empty slot, else a damaged one, else the oldest.
/// </summary>
public sealed class SaveSlots
{
    public const int PerKind = 5;
    public const string FolderName = "_autosaves"; // SaveProfiles.Ids leaves out folders with a leading "_"
    const string StagingPrefix = "_loading-", BeforeSuffix = " (before)";

    readonly SaveProfiles profiles;
    readonly ISaveJson json;
    readonly string workDir;

    /// <summary>
    /// WorkDir: where a slot is written before it is swapped in (null: beside the slots). A web build gives a folder outside the one the browser stores: the
    /// browser copies that one whenever a file in it changes, and found the half-written file gone when it got to it ("could not store the saves", 2026-12-25).
    /// </summary>
    public SaveSlots(SaveProfiles profiles, ISaveJson json, string workDir = null) { this.profiles = profiles; this.json = json; this.workDir = workDir; }

    public string Dir => Path.Combine(profiles.ProfilesDir, FolderName);
    public string PathOf(SlotKind kind, int number) => Path.Combine(Dir, (kind == SlotKind.Auto ? "autosave-" : "quicksave-") + number + SaveArchive.Extension);

    public static string NameOf(string saveName, SlotKind kind, int number) =>
        SaveProfiles.CleanName(saveName) + (kind == SlotKind.Auto ? "-autosave " : "-quicksave ") + number;

    // ------------------------------------------------------------------ the list

    /// <summary>Every filled slot, newest first.</summary>
    public List<SaveSlotEntry> List()
    {
        var list = new List<SaveSlotEntry>();
        foreach (SlotKind kind in new[] { SlotKind.Auto, SlotKind.Quick })
            for (int n = 1; n <= PerKind; n++)
                if (File.Exists(PathOf(kind, n))) list.Add(Inspect(kind, n));
        list.Sort(NewestFirst);
        return list;
    }

    static int NewestFirst(SaveSlotEntry a, SaveSlotEntry b)
    {
        int c = b.Data.sequence.CompareTo(a.Data.sequence); // not the clock: it may have been set back
        return c != 0 ? c : b.SavedAt.CompareTo(a.SavedAt);
    }

    /// <summary>Reads what a slot says about itself, and checks its files are all there (their contents are checked when it is loaded).</summary>
    public SaveSlotEntry Inspect(SlotKind kind, int number)
    {
        string path = PathOf(kind, number);
        var e = new SaveSlotEntry { Kind = kind, Number = number, Path = path };
        try
        {
            e.Bytes = new FileInfo(path).Length;
            string problem;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                problem = SaveArchive.Peek(file, json, out SaveArchiveManifest m, out ZipArchive zip);
                zip?.Dispose();
                if (m != null) e.Data = m;
            }
            if (problem != null) { e.Status = ProfileStatus.Corrupt; e.Reason = problem.TrimEnd('.'); }
            else if (e.Data.playerVersion != PlayerData.CurrentVersion || e.Data.shipsVersion != ShipsSaveData.CurrentVersion)
            {
                e.Status = ProfileStatus.Outdated;
                e.Reason = "It was saved by a version of the game with another save format";
            }
        }
        catch (Exception ex) { e.Status = ProfileStatus.Corrupt; e.Reason = "It can't be read: " + SafeFile.Why(ex); }
        return e;
    }

    /// <summary>The slot the next save of this kind goes into, and its place in the order.</summary>
    public int Next(SlotKind kind, out long sequence)
    {
        sequence = 1;
        SaveSlotEntry oldest = null;
        int empty = 0, damaged = 0;
        List<SaveSlotEntry> all = List();
        foreach (SaveSlotEntry e in all) sequence = Math.Max(sequence, e.Data.sequence + 1);
        for (int n = PerKind; n >= 1; n--)
        {
            SaveSlotEntry e = all.Find(x => x.Kind == kind && x.Number == n);
            if (e == null) empty = n;
            else if (e.Status == ProfileStatus.Corrupt) damaged = n;
            else if (oldest == null || NewestFirst(oldest, e) < 0) oldest = e;
        }
        return empty > 0 ? empty : damaged > 0 ? damaged : oldest.Number;
    }

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Starts a save of the profile into its kind's next slot. The three JSON files are read now, so they are of one moment; the dug bodies are copied a bit a
    /// step. Call Step until it returns true. The game must just have been saved, its summary (profile.json) too.
    /// </summary>
    public Writer Begin(SlotKind kind, string profileId, string gameVersion, DateTime nowUtc) =>
        Begin(kind, Next(kind, out long sequence), sequence, profileId, gameVersion, nowUtc);

    /// <summary>The same, with what Next said: it opens every slot (10 ms), so the game asks it on an earlier frame.</summary>
    public Writer Begin(SlotKind kind, int number, long sequence, string profileId, string gameVersion, DateTime nowUtc)
    {
        string folder = profiles.FolderOf(profileId);
        ProfileData source = profiles.ReadData(folder);
        foreach (string f in new[] { SaveProfiles.PlayerFile, SaveProfiles.ShipsFile }) // never put a damaged game over a good autosave
            if (!SafeFile.LooksWhole(Path.Combine(folder, f))) throw new InvalidDataException(f + " is missing or damaged");
        var m = new SaveArchiveManifest
        {
            game = gameVersion ?? "", name = SaveProfiles.CleanName(string.IsNullOrWhiteSpace(source.name) ? profileId : source.name), exportedUtc = SaveProfiles.WriteTime(nowUtc),
            kind = kind == SlotKind.Auto ? "auto" : "quick", sourceId = profileId, sequence = sequence,
            credits = source.credits, rank = source.rank, creative = source.creative,
            playerVersion = PlayerData.CurrentVersion, shipsVersion = ShipsSaveData.CurrentVersion,
        };
        return new Writer(this, kind, number, folder, m);
    }

    /// <summary>Writes one slot, a file a step.</summary>
    public sealed class Writer
    {
        readonly SaveSlots slots;
        readonly string temp, path;
        readonly SaveArchiveManifest manifest;
        readonly List<KeyValuePair<string, byte[]>> top = new List<KeyValuePair<string, byte[]>>();
        readonly string[] bodies;
        FileStream file;
        SaveArchive.Packer packer;
        FileStream check;
        ZipArchive checkZip;
        SaveArchive.Checker checker;
        int next;
        bool copying;

        public SlotKind Kind { get; }
        public int Number { get; }
        public string Name => NameOf(manifest.name, Kind, Number);
        public long Bytes { get; private set; }
        public bool Done { get; private set; }

        internal Writer(SaveSlots slots, SlotKind kind, int number, string folder, SaveArchiveManifest manifest)
        {
            this.slots = slots; this.manifest = manifest;
            Kind = kind; Number = number;
            path = slots.PathOf(kind, number);
            temp = (slots.workDir == null ? path : Path.Combine(slots.workDir, Path.GetFileName(path))) + ".tmp";
            foreach (string f in SaveArchive.TopFiles)
            {
                string p = Path.Combine(folder, f);
                if (File.Exists(p)) top.Add(new KeyValuePair<string, byte[]>(f, File.ReadAllBytes(p)));
            }
            string dir = Path.Combine(folder, SaveProfiles.WorldFolder);
            bodies = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.bytes") : new string[0];
        }

        /// <summary>Does the next bit of work; true once the slot holds the new save. Throws when it can't be written: the slot then still has its old one.</summary>
        public bool Step()
        {
            if (Done) return true;
            try { return Work(); }
            catch (Exception) { Abandon(); throw; }
        }

        bool Work()
        {
            if (packer == null && check == null)
            {
                Directory.CreateDirectory(slots.Dir);
                if (slots.workDir != null) Directory.CreateDirectory(slots.workDir);
                file = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                packer = new SaveArchive.Packer(file);
                return false;
            }
            if (packer != null)
            {
                if (copying) { copying = !packer.StepFile(); return false; }
                if (next < top.Count) { packer.Add(top[next].Key, top[next].Value, CompressionLevel.Fastest); next++; return false; }
                int body = next - top.Count;
                if (body < bodies.Length)
                {
                    next++;
                    if (!File.Exists(bodies[body])) return false; // used up since
                    packer.BeginFile(SaveProfiles.WorldFolder + "/" + Path.GetFileName(bodies[body]), bodies[body]);
                    copying = true;
                    return false;
                }
                packer.Finish(manifest, slots.json);
                packer = null;
                SafeFile.Flush(file);
                file.Dispose();
                file = null;
                check = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read);
                string bad = SaveArchive.Peek(check, slots.json, out _, out checkZip);
                if (bad != null) throw new IOException("it reads back differently from what was written");
                checker = new SaveArchive.Checker(checkZip, manifest.files);
                return false;
            }
            if (!checker.Step()) return false;
            Bytes = check.Length;
            CloseCheck();
            if (slots.workDir == null) SafeFile.SwapIn(temp, path, null);
            else { File.Copy(temp, path, true); SafeFile.TryDelete(temp); } // another file system: a file can't be moved between the two
            return Done = true;
        }

        void CloseCheck()
        {
            checker?.Dispose(); checker = null;
            checkZip?.Dispose(); checkZip = null;
            check?.Dispose(); check = null;
        }

        /// <summary>Stops, leaving the slot as it was.</summary>
        public void Abandon()
        {
            if (Done) return;
            try { packer?.Dispose(); } catch (Exception) { /* a full disk can't take its last bytes either */ }
            packer = null;
            try { file?.Dispose(); } catch (Exception) { /* the same */ }
            file = null;
            CloseCheck();
            SafeFile.TryDelete(temp);
        }
    }

    // ------------------------------------------------------------------ loading and removing

    /// <summary>
    /// Goes back to a slot's save: the game it came from is put back as it was then. How that game is now is kept in the list as "name (before)", so nothing is
    /// lost by loading the wrong one. When the game it came from is gone, it is made again. Everything is unpacked, checked and only then put in place. Returns
    /// null and the profile to play, or what is wrong (and nothing has changed).
    /// </summary>
    public string Load(SlotKind kind, int number, DateTime nowUtc, out string id)
    {
        id = null;
        byte[] data;
        try { data = File.ReadAllBytes(PathOf(kind, number)); }
        catch (Exception e) { return "The save can't be read: " + SafeFile.Why(e); }
        string problem = SaveArchive.Read(data, json, out SaveArchiveManifest m, out Dictionary<string, byte[]> files);
        if (problem != null) return problem;

        string staging = StagingPrefix + SaveProfiles.Stamp(nowUtc);
        for (int n = 2; Directory.Exists(profiles.FolderOf(staging)); n++) staging = StagingPrefix + SaveProfiles.Stamp(nowUtc) + "-" + n;
        string from = profiles.FolderOf(staging);
        try
        {
            SaveProfiles.WriteFiles(from, files);
            ProfileEntry e = profiles.Inspect(staging);
            if (e.Status != ProfileStatus.Ok) { TryDeleteFolder(from); return e.Reason.Length > 0 ? e.Reason + "." : "The save holds no game."; }

            string target = IsFolderName(m.sourceId) ? m.sourceId : SaveProfiles.Slug(m.name); // a folder name, whatever the file says
            var info = new ProfileData { name = SaveProfiles.CleanName(m.name), createdUtc = SaveProfiles.WriteTime(nowUtc) };
            string before = null;
            if (Directory.Exists(profiles.FolderOf(target)))
            {
                ProfileData now = profiles.Inspect(target).Data;
                info.name = now.name; info.createdUtc = now.createdUtc; // it may have been renamed since
                before = target.EndsWith("-before", StringComparison.Ordinal) ? target + "-2" : target + "-before";
                if (Directory.Exists(profiles.FolderOf(before))) profiles.Delete(before, nowUtc); // the last one goes to _deleted
                Directory.Move(profiles.FolderOf(target), profiles.FolderOf(before));
            }
            info.credits = m.credits; info.rank = m.rank; info.creative = m.creative;
            info.lastPlayedUtc = SaveProfiles.WriteTime(nowUtc);
            try
            {
                profiles.WriteData(staging, info);
                Directory.Move(from, profiles.FolderOf(target));
            }
            catch (Exception)
            {
                if (before != null) Directory.Move(profiles.FolderOf(before), profiles.FolderOf(target)); // as it was
                throw;
            }
            if (before != null) profiles.Rename(before, BeforeName(info.name));
            id = target;
            return null;
        }
        catch (Exception e)
        {
            TryDeleteFolder(from);
            return "The save couldn't be put back: " + SafeFile.Why(e) + ".";
        }
    }

    static bool IsFolderName(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 80) return false;
        foreach (char c in id) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-')) return false;
        return true;
    }

    /// <summary>What the game as it was before a slot was loaded is called in the list: "My game (before)".</summary>
    public static string BeforeName(string name)
    {
        if (name.EndsWith(BeforeSuffix, StringComparison.Ordinal)) return name;
        int room = 32 - BeforeSuffix.Length;
        return (name.Length > room ? name.Substring(0, room).Trim() : name) + BeforeSuffix;
    }

    /// <summary>Empties a slot (its file goes to Profiles/_deleted). Returns where it went, or null.</summary>
    public string Delete(SlotKind kind, int number, DateTime nowUtc)
    {
        string from = PathOf(kind, number);
        if (!File.Exists(from)) return null;
        string dir = Path.Combine(profiles.ProfilesDir, SaveProfiles.DeletedFolder);
        Directory.CreateDirectory(dir);
        string start = Path.Combine(dir, Path.GetFileNameWithoutExtension(from) + "-" + SaveProfiles.Stamp(nowUtc)), to = start + SaveArchive.Extension;
        for (int n = 2; File.Exists(to); n++) to = start + "-" + n + SaveArchive.Extension;
        File.Move(from, to);
        return to;
    }

    /// <summary>Clears what an interrupted save or load left: half-written slot files and half-unpacked copies. Both are copies; the originals are elsewhere.</summary>
    public void CleanUp()
    {
        try
        {
            if (Directory.Exists(Dir)) foreach (string f in Directory.GetFiles(Dir, "*.tmp")) SafeFile.TryDelete(f);
            if (Directory.Exists(profiles.ProfilesDir))
                foreach (string d in Directory.GetDirectories(profiles.ProfilesDir))
                    if (Path.GetFileName(d).StartsWith(StagingPrefix, StringComparison.Ordinal)) TryDeleteFolder(d);
        }
        catch (Exception) { /* only tidying */ }
    }

    static void TryDeleteFolder(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception) { /* CleanUp takes it another time */ }
    }
}
