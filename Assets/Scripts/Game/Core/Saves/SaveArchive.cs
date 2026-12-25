using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

/// <summary>One file in a .stardust file, as it was when it was packed: a damaged one no longer fits its checksum.</summary>
[Serializable]
public struct SaveArchiveFile
{
    public string name;
    public long bytes;
    /// <summary>Crc32 of the unpacked bytes.</summary>
    public uint crc;
}

/// <summary>stardust_save.json, inside a .stardust file: what it is, from which game version, and the profile's name.</summary>
[Serializable]
public sealed class SaveArchiveManifest
{
    public int format = SaveArchive.FormatVersion;
    /// <summary>The game version that exported it (Application.version).</summary>
    public string game = "";
    public string name = "";
    public string exportedUtc = "";
    /// <summary>Every file in it. Empty in one from before checksums (2026-12-24): it is then read unchecked.</summary>
    public SaveArchiveFile[] files = new SaveArchiveFile[0];

    // Autosaves and quicksaves (SaveSlots) say more, for the menu's list.
    /// <summary>"auto", "quick", or empty for an export.</summary>
    public string kind = "";
    /// <summary>The profile it was made from (its folder's name).</summary>
    public string sourceId = "";
    /// <summary>Goes up with every autosave and quicksave: the lowest is the oldest.</summary>
    public long sequence;
    public int credits;
    public string rank = "";
    public bool creative;
    public int playerVersion, shipsVersion;
}

/// <summary>
/// A save profile packed into one file to send to someone: a .stardust file, which is a zip of the profile's game files (player.json,
/// ships.json, world_state.json, world_bodies/*.bytes) and a stardust_save.json manifest. Backups (.bak, .broken, .before-new-game) and
/// profile.json are left out: an import makes a new profile with its own. Unpacking takes only those names, so a file can't write anywhere
/// else (no paths, no "..") or fill the disk (a size limit), and a profile is only made once the whole file read cleanly.
/// The profile folders stay plain files: packing happens only when exporting and importing, never on the game's own saves and loads.
/// </summary>
public static class SaveArchive
{
    public const string Extension = ".stardust";
    public const string ManifestName = "stardust_save.json";
    public const int FormatVersion = 1;
    /// <summary>The most an import may unpack to, in bytes (a dug moon is a few MB; this is far past any real save).</summary>
    public const long MaxUnpackedBytes = 512L * 1024 * 1024;
    /// <summary>The most files an import may hold (one per dug body, plus three).</summary>
    public const int MaxFiles = 20000;

    internal static readonly string[] TopFiles = { SaveProfiles.PlayerFile, SaveProfiles.ShipsFile, SaveProfiles.WorldFile };

    /// <summary>The bytes a profile's game files take (what an export packs, before packing), or 0 when there are none.</summary>
    public static long GameBytes(string folder)
    {
        long total = 0;
        try
        {
            foreach (string f in TopFiles)
            {
                string p = Path.Combine(folder, f);
                if (File.Exists(p)) total += new FileInfo(p).Length;
            }
            string bodies = Path.Combine(folder, SaveProfiles.WorldFolder);
            if (Directory.Exists(bodies))
                foreach (string p in Directory.GetFiles(bodies, "*.bytes")) total += new FileInfo(p).Length;
        }
        catch (Exception) { /* a size is only shown, never relied on */ }
        return total;
    }

    /// <summary>"1.3 MB", "820 KB", "12 bytes".</summary>
    public static string SizeText(long bytes)
    {
        if (bytes < 1024) return bytes + " bytes";
        if (bytes < 1024 * 1024) return Math.Max(1, (int)Math.Round(bytes / 1024.0)) + " KB";
        double mb = bytes / (1024.0 * 1024.0);
        return (mb < 10 ? mb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : Math.Round(mb).ToString(System.Globalization.CultureInfo.InvariantCulture)) + " MB";
    }

    /// <summary>A file name for an export: the profile's name made safe, and the date ("My game 2026-12-19.stardust").</summary>
    public static string FileName(string profileName, DateTime nowUtc)
    {
        var chars = (SaveProfiles.CleanName(profileName)).ToCharArray();
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
        for (int i = 0; i < chars.Length; i++) if (bad.Contains(chars[i]) || chars[i] < ' ') chars[i] = '_';
        return new string(chars).Trim() + " " + nowUtc.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + Extension;
    }

    /// <summary>Packs a profile folder's game files into a .stardust file's bytes. Throws when there is no player.json to pack.</summary>
    public static byte[] Pack(string folder, string profileName, string gameVersion, DateTime nowUtc, ISaveJson json)
    {
        if (!File.Exists(Path.Combine(folder, SaveProfiles.PlayerFile))) throw new InvalidOperationException("This profile has no saved game yet.");
        using (var output = new MemoryStream())
        {
            using (var pack = new Packer(output))
            {
                foreach (string f in TopFiles)
                {
                    string p = Path.Combine(folder, f);
                    if (File.Exists(p)) pack.Add(f, File.ReadAllBytes(p), CompressionLevel.Optimal); // JSON packs to a fraction
                }
                string bodies = Path.Combine(folder, SaveProfiles.WorldFolder);
                if (Directory.Exists(bodies))
                    foreach (string p in Directory.GetFiles(bodies, "*.bytes")) pack.AddFile(SaveProfiles.WorldFolder + "/" + Path.GetFileName(p), p);
                pack.Finish(new SaveArchiveManifest { game = gameVersion ?? "", name = SaveProfiles.CleanName(profileName), exportedUtc = SaveProfiles.WriteTime(nowUtc) }, json);
            }
            return output.ToArray();
        }
    }

    /// <summary>Packs files into a .stardust file one at a time, noting each one's size and checksum for the manifest, which goes in last.</summary>
    public sealed class Packer : IDisposable
    {
        ZipArchive zip;
        readonly List<SaveArchiveFile> files = new List<SaveArchiveFile>();
        byte[] buffer;

        public Packer(Stream output) { zip = new ZipArchive(output, ZipArchiveMode.Create, true); }

        public void Add(string name, byte[] data, CompressionLevel level)
        {
            using (Stream s = zip.CreateEntry(name, level).Open()) s.Write(data, 0, data.Length);
            files.Add(new SaveArchiveFile { name = name, bytes = data.Length, crc = Crc32.Of(data) });
        }

        FileStream from;
        Stream to;
        SaveArchiveFile adding;

        public void AddFile(string name, string path)
        {
            BeginFile(name, path);
            while (!StepFile()) { }
        }

        /// <summary>
        /// Starts copying a dug body's file in: call StepFile until it returns true. (It is run-length packed already, but Unity's zip writer deflates whatever level
        /// it is asked for, a few ms for every 100 KB, so a big one is too much for one frame.)
        /// </summary>
        public void BeginFile(string name, string path)
        {
            from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // it can still be replaced: this copy stays of the old one
            to = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
            adding = new SaveArchiveFile { name = name };
        }

        /// <summary>Copies the next 64 KB.</summary>
        public bool StepFile()
        {
            if (buffer == null) buffer = new byte[65536];
            int n = from.Read(buffer, 0, buffer.Length);
            if (n > 0)
            {
                to.Write(buffer, 0, n);
                adding.crc = Crc32.Add(adding.crc, buffer, 0, n);
                adding.bytes += n;
                return false;
            }
            CloseFile();
            files.Add(adding);
            return true;
        }

        void CloseFile()
        {
            from?.Dispose(); from = null;
            Stream s = to; to = null; s?.Dispose();
        }

        public void Finish(SaveArchiveManifest manifest, ISaveJson json)
        {
            manifest.files = files.ToArray();
            byte[] m = System.Text.Encoding.UTF8.GetBytes(json.Write(manifest));
            using (Stream s = zip.CreateEntry(ManifestName, CompressionLevel.Fastest).Open()) s.Write(m, 0, m.Length);
            Dispose();
        }

        public void Dispose()
        {
            try { CloseFile(); }
            finally { ZipArchive z = zip; zip = null; z?.Dispose(); }
        }
    }

    /// <summary>
    /// Opens a .stardust file and reads its manifest alone, checking that every file it lists is there at its size. Null when it is fine (the caller closes Zip),
    /// else what is wrong.
    /// </summary>
    public static string Peek(Stream file, ISaveJson json, out SaveArchiveManifest manifest, out ZipArchive zip)
    {
        manifest = null;
        zip = null;
        try
        {
            zip = new ZipArchive(file, ZipArchiveMode.Read, true);
            ZipArchiveEntry m = zip.GetEntry(ManifestName);
            if (m == null) return "The file isn't a Stardust save (it has no " + ManifestName + ").";
            manifest = json.Parse<SaveArchiveManifest>(System.Text.Encoding.UTF8.GetString(ReadAll(m)));
            if (manifest == null) return "The save's " + ManifestName + " can't be read.";
            if (manifest.files == null) manifest.files = new SaveArchiveFile[0];
            foreach (SaveArchiveFile f in manifest.files)
            {
                ZipArchiveEntry e = zip.GetEntry(f.name);
                if (e == null || e.Length != f.bytes) return "The file is damaged: " + f.name + " isn't whole.";
            }
            return null;
        }
        catch (Exception) { return "The file is damaged."; }
    }

    /// <summary>Reads files in an archive back, 64 KB a step, and throws when one isn't what was packed.</summary>
    public sealed class Checker : IDisposable
    {
        readonly ZipArchive zip;
        readonly SaveArchiveFile[] files;
        readonly byte[] buffer = new byte[65536];
        Stream s;
        int next;
        uint crc;
        long total;

        public Checker(ZipArchive zip, SaveArchiveFile[] files) { this.zip = zip; this.files = files; }

        /// <summary>True once every file has been read.</summary>
        public bool Step()
        {
            if (next >= files.Length) return true;
            SaveArchiveFile f = files[next];
            if (s == null)
            {
                s = (zip.GetEntry(f.name) ?? throw new IOException(f.name + " isn't in it")).Open();
                crc = 0; total = 0;
            }
            int n = s.Read(buffer, 0, buffer.Length);
            if (n > 0) { crc = Crc32.Add(crc, buffer, 0, n); total += n; return false; }
            s.Dispose(); s = null;
            if (total != f.bytes || crc != f.crc) throw new IOException(f.name + " reads back differently from what was written");
            next++;
            return false;
        }

        public void Dispose() { s?.Dispose(); s = null; }
    }

    /// <summary>
    /// Reads a .stardust file into memory: its manifest and its files by name (only the names a save has). Null on success, else what is
    /// wrong in plain English.
    /// </summary>
    public static string Read(byte[] data, ISaveJson json, out SaveArchiveManifest manifest, out Dictionary<string, byte[]> files)
    {
        manifest = null;
        files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (data == null || data.Length < 22) return "The file is empty or isn't a Stardust save.";
        try
        {
            using (var input = new MemoryStream(data, false))
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > MaxFiles) return "The file holds too many files to be a save.";
                long total = 0;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith("/")) continue; // a folder entry
                    if (!Allowed(name)) continue; // anything else in the zip is ignored, never written
                    total += entry.Length;
                    if (entry.Length > MaxUnpackedBytes || total > MaxUnpackedBytes) return "The file unpacks to more than a save could be.";
                    files[name] = ReadAll(entry);
                }
            }
        }
        catch (InvalidDataException) { return "The file isn't a Stardust save (it isn't a zip, or it is damaged)."; }
        catch (Exception e) { return "The file can't be read: " + e.Message; }

        if (!files.TryGetValue(ManifestName, out byte[] m)) return "The file isn't a Stardust save (it has no " + ManifestName + ").";
        try { manifest = json.Parse<SaveArchiveManifest>(System.Text.Encoding.UTF8.GetString(m)); }
        catch (Exception) { manifest = null; }
        if (manifest == null) return "The save's " + ManifestName + " can't be read.";
        if (manifest.format > FormatVersion) return $"The save was exported by a newer version of the game (format {manifest.format}; this one reads {FormatVersion}).";
        if (!files.ContainsKey(SaveProfiles.PlayerFile)) return "The save has no player.json.";
        if (manifest.files != null)
            foreach (SaveArchiveFile f in manifest.files) // zip has checksums of its own, but the reader here doesn't look at them
                if (!files.TryGetValue(f.name ?? "", out byte[] got) || got.Length != f.bytes || Crc32.Of(got) != f.crc) return $"The file is damaged: {f.name} isn't as it was saved.";
        files.Remove(ManifestName);
        return null;
    }

    /// <summary>True for the names a save's files have: the three top files and world_bodies/&lt;name&gt;.bytes, and the manifest.</summary>
    public static bool Allowed(string name)
    {
        if (name == ManifestName) return true;
        foreach (string f in TopFiles) if (name == f) return true;
        string prefix = SaveProfiles.WorldFolder + "/";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".bytes", StringComparison.Ordinal)) return false;
        string file = name.Substring(prefix.Length);
        if (file.Length < 7 || file.Length > 120 || file.Contains("/") || file.Contains("..")) return false;
        foreach (char c in file) if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return false;
        return true;
    }

    static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using (Stream s = entry.Open())
        using (var copy = new MemoryStream(entry.Length > 0 && entry.Length < int.MaxValue ? (int)entry.Length : 0))
        {
            var buffer = new byte[81920];
            long total = 0;
            int n;
            while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += n;
                if (total > MaxUnpackedBytes) throw new InvalidDataException("too big");
                copy.Write(buffer, 0, n);
            }
            return copy.ToArray();
        }
    }
}
