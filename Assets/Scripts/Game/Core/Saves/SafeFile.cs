using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Writing a save file so that a crash, a power cut or a full disk at any moment leaves a whole one. Notes on why each step is here: SAVES.md.
/// </summary>
public static class SafeFile
{
    /// <summary>How many numbers that weren't numbers (NaN, Infinity) were written as 0 since the game started. The game logs it when it goes up.</summary>
    public static int BadNumbers { get; private set; }

    static readonly Regex BadNumber = new Regex(@"(?<=[:,\[]\s*)(NaN|-?Infinity)(?=\s*[,}\]])", RegexOptions.CultureInvariant);

    /// <summary>
    /// Writes a text file: to a temporary file first, forced out to the disk and read back, and only then swapped in, the old one kept as .bak. A damaged old
    /// file never becomes the .bak (it is copied to .broken): that would throw away the last good copy. Throws when it can't, and the old file is then untouched.
    /// </summary>
    public static void WriteText(string path, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("there was nothing to write");
        if (text.IndexOf("NaN", StringComparison.Ordinal) >= 0 || text.IndexOf("Infinity", StringComparison.Ordinal) >= 0)
            text = BadNumber.Replace(text, m => { BadNumbers++; return "0"; }); // one would spread through the game each time it loads
        byte[] bytes = new UTF8Encoding(false).GetBytes(text);
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                Flush(file); // not on a worker thread later: while it holds the file, every reader fails (a profile lost its name that way)
            }
            if (!Same(File.ReadAllBytes(temp), bytes)) throw new IOException("the file reads back differently from what was written");
        }
        catch (Exception) { TryDelete(temp); throw; } // a full disk: give back what the half-written one took
        bool spoiled = Whole(bytes) && File.Exists(path) && !LooksWhole(path);
        if (spoiled && !File.Exists(path + ".broken")) File.Copy(path, path + ".broken");
        SwapIn(temp, path, spoiled ? null : path + ".bak");
    }

    /// <summary>Forces a file's bytes out of the system's cache onto the disk, so the swap that follows never puts an empty file in a good one's place. (A browser has no disk to wait for.)</summary>
    public static void Flush(FileStream file)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        file.Flush();
#else
        file.Flush(true);
#endif
    }

    /// <summary>
    /// Puts a finished file in another's place, in one step where the system can. The one it replaces is kept as Backup (null: not kept). A web build writes the
    /// browser's storage between frames, all files at once, so its steps can't be cut apart.
    /// </summary>
    public static void SwapIn(string temp, string path, string backup)
    {
        if (!File.Exists(path)) { File.Move(temp, path); return; }
#if !(UNITY_WEBGL && !UNITY_EDITOR)
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try { File.Replace(temp, path, backup); return; }
            catch (Exception) { if (!File.Exists(temp)) throw; System.Threading.Thread.Sleep(10); } // a virus scanner or a backup program has it open for a moment
        }
#endif
        if (backup != null) File.Copy(path, backup, true);
        File.Copy(temp, path, true);
        TryDelete(temp);
    }

    /// <summary>Deletes a file nobody needs, and never throws.</summary>
    public static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception) { /* it stays: the next write replaces it */ }
    }

    /// <summary>A quick look at a JSON file: it starts and ends as one. A file cut short, empty or (after a power cut) full of zeros doesn't.</summary>
    public static bool LooksWhole(string path)
    {
        try { return Whole(File.ReadAllBytes(path)); }
        catch (Exception) { return false; }
    }

    static bool Whole(byte[] b)
    {
        int first = 0, last = b.Length - 1;
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) first = 3;
        while (first < b.Length && b[first] <= 32 && b[first] != 0) first++;
        while (last > first && b[last] <= 32 && b[last] != 0) last--;
        return last > first && b[first] == '{' && b[last] == '}';
    }

    static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>Why a file couldn't be written, for the player.</summary>
    public static string Why(Exception e)
    {
        int code = e.HResult & 0xFFFF;
        if (e is IOException && (code == 0x70 || code == 0x27) || (e.Message ?? "").IndexOf("disk full", StringComparison.OrdinalIgnoreCase) >= 0) return "the disk is full";
        if (e is UnauthorizedAccessException) return "the game isn't allowed to write to the save folder";
        if (e is IOException && (code == 0x20 || code == 0x21)) return "another program has the save file open";
        return e.Message;
    }
}

/// <summary>
/// Marks a save profile as being played by this copy of the game (a file held open in its folder), so a second copy doesn't play it too: each would write over the
/// other's saves. The system lets go of it when the game ends, however it ends.
/// </summary>
public sealed class SaveLock : IDisposable
{
    public const string FileName = "in_use.lock";
    FileStream file;

    /// <summary>Takes the folder's lock. Null when another copy of the game has it (taken: true) or it can't be made (taken: false: then play goes on without one).</summary>
    public static SaveLock Take(string folder, out bool taken)
    {
        taken = false;
        try
        {
            var f = new FileStream(Path.Combine(folder, FileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            return new SaveLock { file = f };
        }
        catch (IOException e) { int code = e.HResult & 0xFFFF; taken = code == 0x20 || code == 0x21 || code == 11 || code == 35; return null; } // a sharing violation (Windows, Linux, macOS)
        catch (Exception) { return null; }
    }

    public static bool IsTaken(string folder)
    {
        using (SaveLock mine = Take(folder, out bool taken)) return taken;
    }

    public void Dispose()
    {
        try { file?.Dispose(); } catch (Exception) { /* gone already */ }
        file = null;
    }
}
