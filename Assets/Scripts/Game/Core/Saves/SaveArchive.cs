using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

/// <summary>stardust_save.json, inside a .stardust file: what it is, from which game version, and the profile's name.</summary>
[Serializable]
public sealed class SaveArchiveManifest
{
    public int format = SaveArchive.FormatVersion;
    /// <summary>The game version that exported it (Application.version).</summary>
    public string game = "";
    public string name = "";
    public string exportedUtc = "";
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

    static readonly string[] TopFiles = { SaveProfiles.PlayerFile, SaveProfiles.ShipsFile, SaveProfiles.WorldFile };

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
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                var manifest = new SaveArchiveManifest { game = gameVersion ?? "", name = SaveProfiles.CleanName(profileName), exportedUtc = SaveProfiles.WriteTime(nowUtc) };
                WriteEntry(zip, ManifestName, System.Text.Encoding.UTF8.GetBytes(json.Write(manifest)), CompressionLevel.Optimal);
                foreach (string f in TopFiles)
                {
                    string p = Path.Combine(folder, f);
                    if (File.Exists(p)) WriteEntry(zip, f, File.ReadAllBytes(p), CompressionLevel.Optimal); // JSON packs to a fraction
                }
                string bodies = Path.Combine(folder, SaveProfiles.WorldFolder);
                if (Directory.Exists(bodies))
                {
                    // Body files are already run-length packed (deflate gains about 2%), so they are stored fast.
                    foreach (string p in Directory.GetFiles(bodies, "*.bytes"))
                        WriteEntry(zip, SaveProfiles.WorldFolder + "/" + Path.GetFileName(p), File.ReadAllBytes(p), CompressionLevel.Fastest);
                }
            }
            return output.ToArray();
        }
    }

    static void WriteEntry(ZipArchive zip, string name, byte[] data, CompressionLevel level)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, level);
        using (Stream s = entry.Open()) s.Write(data, 0, data.Length);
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
