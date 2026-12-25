using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// The web build's own save folder. Unity's (Application.persistentDataPath) is named after the page's address, and a host like itch.io serves every upload from a
/// new one: the saves were still in the browser, but the game looked in a new, empty folder. This one has the same name wherever the page is.
/// The first time, saves in the folders of older builds are copied in. Those folders are left as they are. Notes: SAVES.md.
/// </summary>
public static class WebSaveHome
{
    /// <summary>Where the browser's storage is in the game's file system (Unity mounts it there before the game starts).</summary>
    public const string Mount = "/idbfs";
    /// <summary>Never change it: every web player's saves are under this name. Unlikely to be another game's, as a host may serve many from one address.</summary>
    public const string FolderName = "stardust-f36e7496";

    /// <summary>
    /// The save folder under the mount, made (and filled from older builds' folders) when it isn't there yet. Throws when that fails, with nothing half made: the
    /// caller plays on from the old folder, and the next start tries again.
    /// </summary>
    public static string Open(string mount, string name, out string note)
    {
        note = null;
        string home = Path.Combine(mount, name);
        if (Directory.Exists(home)) return home;

        var old = new List<(string folder, DateTime played)>();
        foreach (string folder in Directory.GetDirectories(mount))
            if (Path.GetFileName(folder) != name + ".new" && LastPlayed(folder) is DateTime played) old.Add((folder, played));
        if (old.Count == 0) { Directory.CreateDirectory(home); return home; }

        old.Sort((a, b) => b.played.CompareTo(a.played));
        string making = home + ".new"; // the folder gets its name only once everything is in it
        if (Directory.Exists(making)) Directory.Delete(making, true);
        Copy(old[0].folder, making);
        int more = 0;
        string profiles = Path.Combine(making, SaveProfiles.ProfilesFolder);
        for (int i = 1; i < old.Count; i++) // someone who began again after each upload has a game in each
            foreach (string game in Games(old[i].folder))
            {
                string id = Path.GetFileName(game), free = id;
                for (int n = 2; Directory.Exists(Path.Combine(profiles, free)); n++) free = id + "-" + n;
                Copy(game, Path.Combine(profiles, free));
                more++;
            }
        Directory.Move(making, home);
        note = $"the saves of an older build were copied from {old[0].folder}" + (more > 0 ? $", and {more} more from {old.Count - 1} others" : "");
        return home;
    }

    /// <summary>When a Stardust game in this save folder was last saved, or null when there is none (another game's folder, or only settings).</summary>
    static DateTime? LastPlayed(string folder)
    {
        DateTime? last = null;
        if (IsGame(folder)) last = File.GetLastWriteTimeUtc(Path.Combine(folder, SaveProfiles.PlayerFile)); // from before profiles
        foreach (string game in Games(folder))
        {
            DateTime at = File.GetLastWriteTimeUtc(Path.Combine(game, SaveProfiles.PlayerFile));
            if (last == null || at > last) last = at;
        }
        return last;
    }

    static List<string> Games(string folder)
    {
        var games = new List<string>();
        string profiles = Path.Combine(folder, SaveProfiles.ProfilesFolder);
        if (Directory.Exists(profiles))
            foreach (string p in Directory.GetDirectories(profiles))
                if (!Path.GetFileName(p).StartsWith("_", StringComparison.Ordinal) && IsGame(p)) games.Add(p); // not _deleted, _autosaves
        return games;
    }

    static bool IsGame(string folder) => File.Exists(Path.Combine(folder, SaveProfiles.PlayerFile)) && File.Exists(Path.Combine(folder, SaveProfiles.ShipsFile));

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
            if (Path.GetFileName(file) != "PlayerPrefs") File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true); // Unity's own, only read in its own folder
        foreach (string folder in Directory.GetDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
    }
}
