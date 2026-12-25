using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

/// <summary>How a save profile's files stand. Empty (no player.json yet: a new game) and Ok can be played; Outdated and Corrupt can't.</summary>
public enum ProfileStatus { Ok, Outdated, Corrupt, Empty }

/// <summary>A JSON reader and writer (JsonUtility in the game, the same in tests), so the rules here need no engine.</summary>
public interface ISaveJson
{
    /// <summary>The object in the text. Throws when the text isn't JSON of that shape; may return null.</summary>
    T Parse<T>(string json) where T : class;
    string Write(object value);
}

/// <summary>profile.json: the small file in a profile's folder that the profile list reads (name, times and a summary of the game).</summary>
[Serializable]
public sealed class ProfileData
{
    public int version = 1;
    public string name = "";
    /// <summary>When the profile was made, UTC, round-trip format ("o").</summary>
    public string createdUtc = "";
    public string lastPlayedUtc = "";
    public int credits;
    /// <summary>The rank title of the piloted ship, or empty when it isn't known yet.</summary>
    public string rank = "";
    public bool creative;
}

/// <summary>One profile as the list shows it: its id (the folder's name), what profile.json says, and the state of its save files.</summary>
public sealed class ProfileEntry
{
    public string Id = "";
    public string Folder = "";
    public ProfileData Data = new ProfileData();
    public ProfileStatus Status;
    /// <summary>Plain English: what is wrong (Outdated, Corrupt), or empty.</summary>
    public string Reason = "";
    /// <summary>The bytes of its game files (what an export packs): player, ships, world and dug bodies.</summary>
    public long Bytes;
    public bool Playable => Status == ProfileStatus.Ok || Status == ProfileStatus.Empty;
    public string Name => string.IsNullOrWhiteSpace(Data.name) ? Id : Data.name;
    public DateTime LastPlayed => SaveProfiles.ReadTime(Data.lastPlayedUtc, SaveProfiles.ReadTime(Data.createdUtc, DateTime.MinValue));
}

/// <summary>
/// Save profiles: each is a folder, Profiles/&lt;id&gt;/ under the save root, holding that game's player.json, ships.json, world_state.json and
/// world_bodies/ and a small profile.json for the list. Global files (hud_layout.json, ship_catalog.json, the settings) stay in the root. The
/// first run after profiles were added COPIES an old root save into "Profile 1" and leaves the root files as a backup. Nothing here deletes a
/// save: a deleted profile is moved to Profiles/_deleted, a replaced file keeps a .bak, an unreadable one is copied aside first.
/// </summary>
public sealed class SaveProfiles
{
    public const string ProfilesFolder = "Profiles", DeletedFolder = "_deleted", ProfileFile = "profile.json";
    public const string PlayerFile = "player.json", ShipsFile = "ships.json", WorldFile = "world_state.json", WorldFolder = "world_bodies";

    readonly string root;
    readonly ISaveJson json;

    public SaveProfiles(string root, ISaveJson json)
    {
        this.root = root;
        this.json = json;
    }

    public string Root => root;
    public string ProfilesDir => Path.Combine(root, ProfilesFolder);
    public string FolderOf(string id) => Path.Combine(ProfilesDir, id);

    // ------------------------------------------------------------------ time and names

    /// <summary>A UTC time as the files write it.</summary>
    public static string WriteTime(DateTime utc) => utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    public static DateTime ReadTime(string text, DateTime fallback) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t) ? t.ToUniversalTime() : fallback;

    /// <summary>A UTC time for a file name: 20261219-141500.</summary>
    public static string Stamp(DateTime utc) => utc.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>A folder name for a profile name: lower case letters and digits, other runs becoming one dash ("profile" when nothing is left).</summary>
    public static string Slug(string name)
    {
        var sb = new System.Text.StringBuilder();
        bool dash = false;
        foreach (char c in name ?? "")
        {
            if (char.IsLetterOrDigit(c) && c < 128) { if (dash && sb.Length > 0) sb.Append('-'); dash = false; sb.Append(char.ToLowerInvariant(c)); }
            else dash = true;
        }
        string s = sb.ToString();
        return s.Length == 0 ? "profile" : s.Length > 40 ? s.Substring(0, 40) : s;
    }

    // ------------------------------------------------------------------ safe files

    /// <summary>Writes a text file so that there is always a whole one, the last kept as .bak (SafeFile.WriteText). Throws when it can't be written.</summary>
    public static void SafeWrite(string path, string text) => SafeFile.WriteText(path, text);

    /// <summary>
    /// Puts the .bak SafeWrite left back in place of a game file that can't be read (cut short, empty), so one bad write doesn't cost the game. The bad file is
    /// kept as .broken first. So is one that is missing (player, ships). A file that reads, whatever its version, is left alone. Returns the names of the files put back.
    /// </summary>
    public List<string> RestoreBackups(string folder, DateTime nowUtc)
    {
        var restored = new List<string>();
        RestoreBackup<PlayerData>(folder, PlayerFile, nowUtc, restored);
        RestoreBackup<ShipsSaveData>(folder, ShipsFile, nowUtc, restored);
        RestoreBackup<WorldSaveData>(folder, WorldFile, nowUtc, restored);
        return restored;
    }

    void RestoreBackup<T>(string folder, string file, DateTime nowUtc, List<string> restored) where T : class
    {
        try
        {
            string path = Path.Combine(folder, file), bak = path + ".bak";
            bool missing = !File.Exists(path);
            if (missing && file == WorldFile) return; // a game may have none yet, and an old one's must not come back
            if (!File.Exists(bak) || !missing && TryRead(path, out T _) == null || TryRead(bak, out T _) != null) return;
            if (!missing && Backup(path, "broken", nowUtc) == null) return;
            File.Copy(bak, path, true);
            restored.Add(file);
        }
        catch (Exception) { /* the file stays as it was, and is judged as it is */ }
    }

    /// <summary>
    /// Copies a file (when it exists) to path.&lt;tag&gt;, or path.&lt;tag&gt;-&lt;stamp&gt; when that name is taken, so a copy is never overwritten.
    /// Returns the copy's path, or null when there was nothing to copy or it failed.
    /// </summary>
    public static string Backup(string path, string tag, DateTime nowUtc)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string target = path + "." + tag;
            if (File.Exists(target)) target += "-" + Stamp(nowUtc);
            int n = 2;
            while (File.Exists(target)) target = path + "." + tag + "-" + Stamp(nowUtc) + "-" + n++;
            File.Copy(path, target);
            return target;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Moves a file or folder aside to name.&lt;tag&gt;-&lt;stamp&gt; (never over anything). Returns the new path, or null when it wasn't there or failed.</summary>
    public static string MoveAside(string path, string tag, DateTime nowUtc)
    {
        try
        {
            bool isDir = Directory.Exists(path);
            if (!isDir && !File.Exists(path)) return null;
            string target = path + "." + tag + "-" + Stamp(nowUtc);
            int n = 2;
            while (File.Exists(target) || Directory.Exists(target)) target = path + "." + tag + "-" + Stamp(nowUtc) + "-" + n++;
            if (isDir) Directory.Move(path, target); else File.Move(path, target);
            return target;
        }
        catch (Exception) { return null; }
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        foreach (string dir in Directory.GetDirectories(from)) CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    // ------------------------------------------------------------------ the list

    /// <summary>True when profiles were never made and the root holds a save from before them (player.json).</summary>
    public bool NeedsMigration() => !Directory.Exists(ProfilesDir) && File.Exists(Path.Combine(root, PlayerFile));

    /// <summary>
    /// Copies the root's player.json, ships.json, world_state.json and world_bodies/ into a new profile (the root files are left where they
    /// are, as a backup). Returns the new profile's id.
    /// </summary>
    public string Migrate(string name, DateTime nowUtc)
    {
        string id = Create(name, nowUtc);
        string folder = FolderOf(id);
        foreach (string file in new[] { PlayerFile, ShipsFile, WorldFile })
        {
            string from = Path.Combine(root, file);
            if (File.Exists(from)) File.Copy(from, Path.Combine(folder, file), true);
        }
        string bodies = Path.Combine(root, WorldFolder);
        if (Directory.Exists(bodies)) CopyFolder(bodies, Path.Combine(folder, WorldFolder));
        return id;
    }

    /// <summary>The profile ids on disk (folders of Profiles/ except _deleted), in no set order.</summary>
    public List<string> Ids()
    {
        var ids = new List<string>();
        if (!Directory.Exists(ProfilesDir)) return ids;
        foreach (string dir in Directory.GetDirectories(ProfilesDir))
        {
            string id = Path.GetFileName(dir);
            if (!id.StartsWith("_", StringComparison.Ordinal)) ids.Add(id); // _deleted and other working folders aren't profiles
        }
        return ids;
    }

    /// <summary>Every profile, newest played first (ties by name).</summary>
    public List<ProfileEntry> List()
    {
        var list = new List<ProfileEntry>();
        foreach (string id in Ids()) list.Add(Inspect(id));
        list.Sort((a, b) =>
        {
            int c = b.LastPlayed.CompareTo(a.LastPlayed);
            return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
        return list;
    }

    /// <summary>The profile's list entry: profile.json and the state of its save files.</summary>
    public ProfileEntry Inspect(string id)
    {
        string folder = FolderOf(id);
        var entry = new ProfileEntry { Id = id, Folder = folder, Data = ReadData(folder) };
        if (string.IsNullOrWhiteSpace(entry.Data.name)) entry.Data.name = id;
        if (string.IsNullOrEmpty(entry.Data.createdUtc))
        {
            try { entry.Data.createdUtc = WriteTime(Directory.GetCreationTimeUtc(folder)); } catch (Exception) { /* no time */ }
        }
        Judge(entry);
        entry.Bytes = SaveArchive.GameBytes(folder);
        return entry;
    }

    internal ProfileData ReadData(string folder)
    {
        string path = Path.Combine(folder, ProfileFile);
        foreach (string p in new[] { path, path + ".bak" }) // one that can't be read just now must not come back blank: Touch would write the blank name over it
        {
            try
            {
                if (File.Exists(p) && json.Parse<ProfileData>(File.ReadAllText(p)) is ProfileData d) return d;
            }
            catch (Exception) { /* the backup, then; without one only the summary is lost */ }
        }
        return new ProfileData();
    }

    void Judge(ProfileEntry e)
    {
        string player = Path.Combine(e.Folder, PlayerFile), ships = Path.Combine(e.Folder, ShipsFile), world = Path.Combine(e.Folder, WorldFile);
        if (!File.Exists(player))
        {
            if (File.Exists(ships)) Fail(e, ProfileStatus.Corrupt, "player.json is missing, but ships.json is there");
            else e.Status = ProfileStatus.Empty;
            return;
        }
        PlayerData p;
        string problem = TryRead(player, out p);
        if (problem != null) { Fail(e, ProfileStatus.Corrupt, problem); return; }
        if (p.version != PlayerData.CurrentVersion) { Fail(e, ProfileStatus.Outdated, VersionText(PlayerFile, p.version, PlayerData.CurrentVersion)); return; }
        // The list shows the save's own numbers (a copied or never-summarised profile has none of its own yet).
        if (e.Data != null) { e.Data.credits = p.credits; e.Data.creative = p.creative; }
        if (!File.Exists(ships)) { Fail(e, ProfileStatus.Corrupt, "ships.json is missing"); return; }
        ShipsSaveData s;
        problem = TryRead(ships, out s);
        if (problem != null) { Fail(e, ProfileStatus.Corrupt, problem); return; }
        if (s.version != ShipsSaveData.CurrentVersion) { Fail(e, ProfileStatus.Outdated, VersionText(ShipsFile, s.version, ShipsSaveData.CurrentVersion)); return; }
        if (s.ships == null || s.ships.Count == 0) { Fail(e, ProfileStatus.Corrupt, "ships.json holds no ships"); return; }
        if (File.Exists(world))
        {
            problem = TryRead(world, out WorldSaveData w);
            if (problem != null) { Fail(e, ProfileStatus.Corrupt, problem); return; }
            if (w.version > WorldSaveData.CurrentVersion) { Fail(e, ProfileStatus.Outdated, VersionText(WorldFile, w.version, WorldSaveData.CurrentVersion)); return; }
        }
        e.Status = ProfileStatus.Ok;
    }

    static string VersionText(string file, int found, int wanted) =>
        $"{file} is from save version {found}; this game reads version {wanted}";

    static void Fail(ProfileEntry e, ProfileStatus status, string reason) { e.Status = status; e.Reason = reason; }

    /// <summary>Reads and parses a file. Null on success, else what is wrong with it in plain English.</summary>
    string TryRead<T>(string path, out T value) where T : class
    {
        value = null;
        string name = Path.GetFileName(path);
        try
        {
            string text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return name + " is empty";
            value = json.Parse<T>(text);
            return value == null ? name + " isn't a save file" : null;
        }
        catch (Exception ex) { return $"{name} can't be read: {FirstLine(ex.Message)}"; }
    }

    static string FirstLine(string message)
    {
        if (string.IsNullOrEmpty(message)) return "unknown error";
        int nl = message.IndexOfAny(new[] { '\r', '\n' });
        string line = nl >= 0 ? message.Substring(0, nl) : message;
        return line.Length > 120 ? line.Substring(0, 120) + "..." : line;
    }

    // ------------------------------------------------------------------ changes

    /// <summary>"Profile N": the first one not taken by a profile's name.</summary>
    public string DefaultName()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProfileEntry e in List()) names.Add(e.Name);
        for (int n = 1; ; n++) if (!names.Contains("Profile " + n)) return "Profile " + n;
    }

    /// <summary>Makes an empty profile (a new game starts in it) and returns its id (a folder name no other profile has).</summary>
    public string Create(string name, DateTime nowUtc, bool creative = false)
    {
        name = CleanName(name);
        string baseId = Slug(name), id = baseId;
        for (int n = 2; Directory.Exists(FolderOf(id)) || IsDeletedName(id); n++) id = baseId + "-" + n;
        Directory.CreateDirectory(FolderOf(id));
        WriteData(id, new ProfileData { name = name, createdUtc = WriteTime(nowUtc), lastPlayedUtc = WriteTime(nowUtc), creative = creative });
        return id;
    }

    static bool IsDeletedName(string id) => id == DeletedFolder;

    /// <summary>A profile name: trimmed, one line, at most 32 characters, "Profile" when empty.</summary>
    public static string CleanName(string name)
    {
        string s = (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (s.Length > 32) s = s.Substring(0, 32).Trim();
        return s.Length == 0 ? "Profile" : s;
    }

    /// <summary>Writes the profile's profile.json.</summary>
    public void WriteData(string id, ProfileData data) => SafeWrite(Path.Combine(FolderOf(id), ProfileFile), json.Write(data));

    /// <summary>Changes the profile's name (its folder keeps its id).</summary>
    public void Rename(string id, string name)
    {
        ProfileData d = ReadData(FolderOf(id));
        d.name = CleanName(name);
        WriteData(id, d);
    }

    /// <summary>Updates the list's summary of a profile (what the game last saved), and its last-played time.</summary>
    public void Touch(string id, DateTime nowUtc, int? credits = null, string rank = null, bool? creative = null)
    {
        if (!Directory.Exists(FolderOf(id))) return;
        ProfileData d = ReadData(FolderOf(id));
        if (string.IsNullOrEmpty(d.name)) d.name = id;
        if (string.IsNullOrEmpty(d.createdUtc)) d.createdUtc = WriteTime(nowUtc);
        d.lastPlayedUtc = WriteTime(nowUtc);
        if (credits.HasValue) d.credits = credits.Value;
        if (rank != null) d.rank = rank;
        if (creative.HasValue) d.creative = creative.Value;
        SafeWrite(Path.Combine(FolderOf(id), ProfileFile), json.Write(d));
    }

    /// <summary>The profile packed into a .stardust file's bytes (see SaveArchive). Throws when it has no saved game yet.</summary>
    public byte[] Export(string id, string gameVersion, DateTime nowUtc) =>
        SaveArchive.Pack(FolderOf(id), Inspect(id).Name, gameVersion, nowUtc, json);

    /// <summary>
    /// Makes a new profile from a .stardust file's bytes. Returns null and the new profile's id, or what is wrong in plain English (and no
    /// profile is made). The new profile is named as the save was, with " (imported)" when that name is taken. An import from another
    /// version may come in Outdated: the list then shows it greyed out with the reason, like any other.
    /// </summary>
    public string Import(byte[] data, DateTime nowUtc, out string id)
    {
        id = null;
        string problem = SaveArchive.Read(data, json, out SaveArchiveManifest manifest, out Dictionary<string, byte[]> files);
        if (problem != null) return problem;
        string name = SaveProfiles.CleanName(manifest.name);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProfileEntry e in List()) names.Add(e.Name);
        if (names.Contains(name))
        {
            string baseName = CleanName(name.Length > 21 ? name.Substring(0, 21) : name) + " (imported)";
            name = baseName;
            for (int n = 2; names.Contains(name); n++) name = baseName.Substring(0, baseName.Length - 1) + " " + n + ")";
        }
        string made = Create(name, nowUtc);
        try
        {
            WriteFiles(FolderOf(made), files);
        }
        catch (Exception e)
        {
            Delete(made, nowUtc); // half-written: out of the list (moved to _deleted, as every delete is)
            return "The save couldn't be written: " + SafeFile.Why(e);
        }
        id = made;
        return null;
    }

    /// <summary>Writes a save's files (by the names SaveArchive.Read allows) into a folder, player.json last: a save without it is an empty one, not half a one.</summary>
    internal static void WriteFiles(string folder, Dictionary<string, byte[]> files)
    {
        var names = new List<string>(files.Keys);
        names.Remove(PlayerFile);
        names.Add(PlayerFile);
        foreach (string name in names)
        {
            string path = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(files[name], 0, files[name].Length);
                SafeFile.Flush(file);
            }
        }
    }

    /// <summary>Takes a profile out of the list by moving its folder to Profiles/_deleted/&lt;id&gt;-&lt;stamp&gt;. Nothing is deleted. Returns where it went, or null.</summary>
    public string Delete(string id, DateTime nowUtc)
    {
        string from = FolderOf(id);
        if (!Directory.Exists(from)) return null;
        string dir = Path.Combine(ProfilesDir, DeletedFolder);
        Directory.CreateDirectory(dir);
        string to = Path.Combine(dir, id + "-" + Stamp(nowUtc));
        int n = 2;
        while (Directory.Exists(to)) to = Path.Combine(dir, id + "-" + Stamp(nowUtc) + "-" + n++);
        Directory.Move(from, to);
        return to;
    }
}
