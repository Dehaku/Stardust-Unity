using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Dev Saves (see SaveRoot): an editor switch that points every save at DevSaves/Live in the project folder, so Play tests never touch the
/// real saves, and a stored starting state (DevSaves/Seed) to reset Live to before each test. DevSaves/ is git-ignored.
///  - Use Dev Saves: the switch (off by default; a "DEV SAVES" badge shows in Play while it is on).
///  - Reset Live From Seed: Live becomes a fresh copy of Seed (Live is test data: it is replaced, the Seed and the real saves never are).
///  - Save Live As Seed: the current Live becomes the new Seed (the old Seed is moved to DevSaves/Seed.old-&lt;stamp&gt;).
/// The same as static methods (Use, Reset, Capture, Status) for scripted tests.
/// </summary>
public static class DevSaves
{
    const string Menu = "Stardust/Dev Saves/";

    [MenuItem(Menu + "Use Dev Saves", false, 0)]
    static void Toggle() => Debug.Log("[Stardust] " + Use(!SaveRoot.Dev));

    [MenuItem(Menu + "Use Dev Saves", true)]
    static bool ToggleCheck()
    {
        UnityEditor.Menu.SetChecked(Menu + "Use Dev Saves", SaveRoot.Dev);
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [MenuItem(Menu + "Reset Live From Seed", false, 20)]
    static void ResetMenu() => Debug.Log("[Stardust] " + Reset());

    [MenuItem(Menu + "Save Live As Seed", false, 21)]
    static void CaptureMenu()
    {
        if (EditorUtility.DisplayDialog("Save Live as Seed", "Replace the dev seed with the current DevSaves/Live? (The old seed is kept as Seed.old-<stamp>.)", "Replace", "Cancel"))
            Debug.Log("[Stardust] " + Capture());
    }

    [MenuItem(Menu + "Reset Live From Seed", true)]
    [MenuItem(Menu + "Save Live As Seed", true)]
    static bool NotPlaying() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(Menu + "Open Dev Saves Folder", false, 40)]
    static void Open()
    {
        Directory.CreateDirectory(SaveRoot.DevFolder);
        EditorUtility.RevealInFinder(SaveRoot.DevFolder);
    }

    /// <summary>Turns Dev Saves on or off (not in Play: a running game keeps the folder it started with).</summary>
    public static string Use(bool on)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "Dev Saves can't be switched in Play mode.";
        EditorPrefs.SetBool(SaveRoot.DevPrefKey, on);
        if (on) Directory.CreateDirectory(SaveRoot.DevLive);
        return Status();
    }

    /// <summary>Live becomes a fresh copy of Seed (an empty Live, a new game, when there is no Seed).</summary>
    public static string Reset()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "Stop Play first.";
        string live = SaveRoot.DevLive, seed = SaveRoot.DevSeed;
        if (!Inside(live)) return "Refused: " + live + " isn't inside the project's DevSaves folder.";
        if (Directory.Exists(live)) Directory.Delete(live, true); // test data only: Inside() checked it is DevSaves/Live
        Directory.CreateDirectory(live);
        if (Directory.Exists(seed)) Copy(seed, live);
        return "Dev Saves Live reset from " + (Directory.Exists(seed) ? "the Seed" : "nothing (no Seed yet: a new game)") + ". " + Status();
    }

    /// <summary>The current Live becomes the Seed; the old Seed is moved aside, never deleted.</summary>
    public static string Capture()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "Stop Play first.";
        string live = SaveRoot.DevLive, seed = SaveRoot.DevSeed;
        if (!Directory.Exists(live)) return "There is no DevSaves/Live to keep.";
        if (Directory.Exists(seed)) Directory.Move(seed, seed + ".old-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Copy(live, seed);
        return "Dev Saves Seed replaced by the current Live. " + Status();
    }

    public static string Status() =>
        $"Dev Saves {(SaveRoot.Dev ? "ON" : "off")}; saves go to {SaveRoot.Path}; seed {(Directory.Exists(SaveRoot.DevSeed) ? "present" : "missing")}.";

    static bool Inside(string path)
    {
        string dev = Path.GetFullPath(SaveRoot.DevFolder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(dev, System.StringComparison.OrdinalIgnoreCase);
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (string d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
