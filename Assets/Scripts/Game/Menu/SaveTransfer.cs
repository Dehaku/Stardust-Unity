using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Sends a save profile out of the game as one .stardust file (SaveArchive) and takes one in as a new profile.
/// Desktop: an export is written to the Exports folder beside the saves and that folder is opened in Explorer (Finder); an import opens a
/// file window (Windows: the system's Open dialog; elsewhere the Exports folder's sibling, Imports, is read: drop the file there).
/// Web: an export is a browser download, and an import uses the browser's file picker (StardustSaves.jslib), because the web build's saves
/// live in the browser's storage, which no file window can show.
/// Packing happens only here: the game's own saves and loads never zip anything.
/// </summary>
public static class SaveTransfer
{
    public const string ExportsFolder = "Exports", ImportsFolder = "Imports";

    static string SavesRoot => Profiles.Store.Root;
    public static string ExportsDir => Path.Combine(SavesRoot, ExportsFolder);
    public static string ImportsDir => Path.Combine(SavesRoot, ImportsFolder);

    /// <summary>True where an import opens a real file window (or the browser's picker); false where it reads the Imports folder.</summary>
    public static bool HasPicker =>
#if (UNITY_WEBGL && !UNITY_EDITOR) || UNITY_EDITOR || UNITY_STANDALONE_WIN
        true;
#else
        false;
#endif

    /// <summary>Packs the profile and hands it to the player. done gets a line to show (or the reason it failed) and whether it worked.</summary>
    public static void Export(string id, Action<string, bool> done)
    {
        byte[] data;
        string name;
        try
        {
            ProfileEntry entry = Profiles.Store.Inspect(id);
            name = SaveArchive.FileName(entry.Name, DateTime.Now);
            data = Profiles.Store.Export(id, Application.version, DateTime.UtcNow);
        }
        catch (Exception e) { done?.Invoke("Couldn't export: " + e.Message, false); return; }
        HandOver(name, data, done);
    }

    /// <summary>Hands the player a file that is a .stardust file already (an autosave).</summary>
    public static void ExportFile(string path, string saveName, Action<string, bool> done)
    {
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) { done?.Invoke("Couldn't export: " + e.Message, false); return; }
        HandOver(SaveArchive.FileName(saveName, DateTime.Now), data, done);
    }

    static void HandOver(string name, byte[] data, Action<string, bool> done)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try { StardustSaves_Download(name, pin.AddrOfPinnedObject(), data.Length); }
        finally { pin.Free(); }
        done?.Invoke($"Downloading {name} ({SaveArchive.SizeText(data.Length)})", true);
#else
        try
        {
            Directory.CreateDirectory(ExportsDir);
            string path = Path.Combine(ExportsDir, name);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(ExportsDir, Path.GetFileNameWithoutExtension(name) + " (" + n + ")" + SaveArchive.Extension);
            File.WriteAllBytes(path, data);
            OpenFolder(ExportsDir);
            done?.Invoke($"Exported {Path.GetFileName(path)} ({SaveArchive.SizeText(data.Length)}) to the Exports folder", true);
        }
        catch (Exception e) { done?.Invoke("Couldn't export: " + e.Message, false); }
#endif
    }

    static Action<string, bool> importDone;

    /// <summary>Asks the player for a .stardust file and makes a profile from it. done gets a line to show and whether a profile was made.</summary>
    public static void Import(Action<string, bool> done)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        importDone = done;
        StardustSaves_Pick(SaveArchive.Extension + ",.zip", OnPicked); // done is called when a file is chosen; never on a cancel
#elif UNITY_EDITOR
        string path = UnityEditor.EditorUtility.OpenFilePanel("Import a Stardust save", Directory.Exists(ExportsDir) ? ExportsDir : SavesRoot, "stardust");
        if (!string.IsNullOrEmpty(path)) ImportFile(path, done);
#elif UNITY_STANDALONE_WIN
        string path = WindowsOpenDialog("Import a Stardust save", Directory.Exists(ExportsDir) ? ExportsDir : SavesRoot);
        if (!string.IsNullOrEmpty(path)) ImportFile(path, done);
#else
        ImportFromFolder(done);
#endif
    }

    static void ImportFile(string path, Action<string, bool> done)
    {
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) { done?.Invoke("Couldn't read the file: " + e.Message, false); return; }
        Finish(Path.GetFileName(path), data, done);
    }

    static void Finish(string fileName, byte[] data, Action<string, bool> done)
    {
        string problem;
        string id = null;
        try { problem = Profiles.Store.Import(data, DateTime.UtcNow, out id); }
        catch (Exception e) { problem = e.Message; }
        if (problem != null) { done?.Invoke($"Couldn't import {fileName}: {problem}", false); return; }
        ProfileEntry entry = Profiles.Store.Inspect(id);
        done?.Invoke(entry.Playable ? $"Imported \"{entry.Name}\" from {fileName}" : $"Imported \"{entry.Name}\", but it can't be played: {entry.Reason}", true);
    }

#if !UNITY_WEBGL && !UNITY_EDITOR && !UNITY_STANDALONE_WIN
    /// <summary>Without a file window: imports every .stardust file in the Imports folder (each is then moved into Imports/done), or opens the folder to drop one in.</summary>
    static void ImportFromFolder(Action<string, bool> done)
    {
        try
        {
            Directory.CreateDirectory(ImportsDir);
            string[] files = Directory.GetFiles(ImportsDir, "*" + SaveArchive.Extension);
            if (files.Length == 0)
            {
                OpenFolder(ImportsDir);
                done?.Invoke("Put a .stardust file in the Imports folder (now open), then press Import again", false);
                return;
            }
            string doneDir = Path.Combine(ImportsDir, "done");
            Directory.CreateDirectory(doneDir);
            foreach (string f in files)
            {
                ImportFile(f, done);
                string to = Path.Combine(doneDir, Path.GetFileName(f));
                for (int n = 2; File.Exists(to); n++) to = Path.Combine(doneDir, Path.GetFileNameWithoutExtension(f) + " (" + n + ")" + SaveArchive.Extension);
                File.Move(f, to);
            }
        }
        catch (Exception e) { done?.Invoke("Couldn't import: " + e.Message, false); }
    }
#endif

    /// <summary>Opens a folder in Explorer (Finder, the file manager). Not in the web build.</summary>
    public static void OpenFolder(string dir)
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            Directory.CreateDirectory(dir);
            Application.OpenURL(new Uri(dir).AbsoluteUri); // file:///C:/... opens a folder window on Windows, macOS and Linux
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't open the folder: {e.Message}"); }
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    delegate void PickedFile(IntPtr name, IntPtr data, int length);
    [DllImport("__Internal")] static extern void StardustSaves_Download(string name, IntPtr data, int length);
    [DllImport("__Internal")] static extern void StardustSaves_Pick(string accept, PickedFile callback);

    [AOT.MonoPInvokeCallback(typeof(PickedFile))]
    static void OnPicked(IntPtr name, IntPtr data, int length)
    {
        Action<string, bool> done = importDone;
        try
        {
            string fileName = Marshal.PtrToStringAnsi(name) ?? "the file"; // UTF-8 names read as Latin-1 at worst: only shown
            var bytes = new byte[Math.Max(0, length)];
            if (length > 0) Marshal.Copy(data, bytes, 0, length);
            Finish(fileName, bytes, done);
        }
        catch (Exception e) { done?.Invoke("Couldn't import: " + e.Message, false); }
    }
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    // The system's Open dialog (comdlg32): no library needed. It blocks the game while it is open, like any modal window.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner, hInstance;
        public string lpstrFilter, lpstrCustomFilter;
        public int nMaxCustFilter, nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public string lpstrFileTitle;
        public int nMaxFileTitle;
        public string lpstrInitialDir, lpstrTitle;
        public int Flags;
        public short nFileOffset, nFileExtension;
        public string lpstrDefExt;
        public IntPtr lCustData, lpfnHook;
        public string lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved, FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetOpenFileNameW(ref OpenFileName ofn);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();

    static string WindowsOpenDialog(string title, string initialDir)
    {
        const int MaxChars = 4096;
        IntPtr buffer = Marshal.AllocHGlobal(MaxChars * 2);
        try
        {
            Marshal.Copy(new byte[MaxChars * 2], 0, buffer, MaxChars * 2);
            var ofn = new OpenFileName
            {
                lStructSize = Marshal.SizeOf(typeof(OpenFileName)),
                hwndOwner = GetActiveWindow(),
                lpstrFilter = "Stardust saves (*.stardust)\0*.stardust\0All files (*.*)\0*.*\0\0",
                nFilterIndex = 1,
                lpstrFile = buffer,
                nMaxFile = MaxChars,
                lpstrInitialDir = initialDir,
                lpstrTitle = title,
                Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008, // EXPLORER | FILEMUSTEXIST | PATHMUSTEXIST | NOCHANGEDIR
                lpstrDefExt = "stardust",
            };
            return GetOpenFileNameW(ref ofn) ? Marshal.PtrToStringUni(buffer) : null;
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] The Open window failed: {e.Message}"); return null; }
        finally { Marshal.FreeHGlobal(buffer); }
    }
#endif
}
