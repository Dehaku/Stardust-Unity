using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>JsonUtility as the save-profile rules' JSON reader and writer.</summary>
public sealed class UnityJson : ISaveJson
{
    public T Parse<T>(string json) where T : class => JsonUtility.FromJson<T>(json);
    public string Write(object value) => JsonUtility.ToJson(value, true);
}

/// <summary>
/// The save profile the game plays (see SaveProfiles for the folders and rules). Everything per-game goes through Folder / FilePath: player.json,
/// ships.json, world_state.json and world_bodies/. The profile in use is remembered in Prefs ("Stardust.Profile"); the main menu picks one
/// with Select before it loads the game, and a game started straight from the scene (the editor) uses the last one, migrating an old root save
/// into "Profile 1" the first time. It also carries what the menu hands to the new game (creative mode) and the warnings the game shows as toasts
/// (an unreadable file that was copied aside).
/// </summary>
public static class Profiles
{
    const string PrefKey = "Stardust.Profile";
    /// <summary>How often the list's summary (credits, rank) is written while the game saves.</summary>
    const float SummarySeconds = 20f;

    static SaveProfiles store;
    static SaveSlots slots;
    static SaveLock held;
    static string current;
    static bool pendingCreative;
    static StartKind? pendingStart;
    static readonly List<string> warnings = new List<string>();
    static int summaryCredits;
    static string summaryRank;
    static bool summaryCreative, summaryDirty;
    static float summaryStamp = float.NegativeInfinity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        store = null; slots = null; current = null; Release(); Application.quitting -= Release; Application.quitting += Release; pendingCreative = false; pendingStart = null; warnings.Clear();
        summaryDirty = false; summaryStamp = float.NegativeInfinity;
    }

    public static SaveProfiles Store => store ?? (store = new SaveProfiles(SaveRoot.Path, new UnityJson()));

    /// <summary>The autosave and quicksave slots.</summary>
    public static SaveSlots Slots => slots ?? (slots = new SaveSlots(Store, new UnityJson(), SlotWorkDir));

    /// <summary>Where a slot is put together: on the web, out of the folder the browser stores (SaveSlots says why).</summary>
    static string SlotWorkDir =>
#if UNITY_WEBGL && !UNITY_EDITOR
        "/tmp/stardust-slots";
#else
        null;
#endif

    /// <summary>
    /// The game being played is marked as in use while it is (SaveLock), so a second copy of the game doesn't play it too. Not on the web, where the page itself sees to
    /// it (index.html). The menu lets go of it.
    /// </summary>
    public static void Hold()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        Release();
        held = SaveLock.Take(Folder, out bool taken);
        if (taken) Warn("This game is open in another copy of Stardust too. Close one of them: each saves over the other.");
#endif
    }

    public static void Release() { held?.Dispose(); held = null; }

    /// <summary>Another copy of the game is playing this profile.</summary>
    public static bool InUse(string id) => SaveLock.IsTaken(Store.FolderOf(id));

    /// <summary>The id of the profile the game plays (made, migrated or chosen on first use).</summary>
    public static string CurrentId { get { Ensure(); return current; } }

    /// <summary>The folder of the profile the game plays.</summary>
    public static string Folder { get { Ensure(); return current.Length == 0 ? Store.Root : Store.FolderOf(current); } }

    /// <summary>A per-game file of the current profile.</summary>
    public static string FilePath(string file) => Path.Combine(Folder, file);

    /// <summary>Copies a save from before profiles into "Profile 1" when there is one and no profiles yet (the menu calls this before listing).</summary>
    public static void MigrateIfNeeded()
    {
        try { if (Store.NeedsMigration()) Ensure(); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't copy the old save into a profile: {e.Message}"); }
    }

    /// <summary>Puts back the last good copy of any game file that can't be read, in every profile (the menu calls this before listing).</summary>
    public static void RepairAll()
    {
        try { foreach (string id in Store.Ids()) Repair(Store.FolderOf(id)); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't check the saves: {e.Message}"); }
    }

    static void Repair(string folder)
    {
        foreach (string file in Store.RestoreBackups(folder, DateTime.UtcNow))
            Warn($"{file} was damaged, so the copy from the save before it is used. The damaged file was kept beside it.");
    }

    static void Ensure()
    {
        if (current != null) return;
        try
        {
            if (Store.NeedsMigration())
            {
                current = Store.Migrate("Profile 1", DateTime.UtcNow);
                Debug.Log($"[Stardust] Your save was copied into the profile \"Profile 1\" ({Store.FolderOf(current)}). The old files stay where they were as a backup.");
            }
            else
            {
                string wanted = Prefs.GetString(SaveRoot.Key(PrefKey), "");
                List<ProfileEntry> list = Store.List();
                if (wanted.Length > 0 && Directory.Exists(Store.FolderOf(wanted))) current = wanted;
                else if (list.Count > 0) current = list[0].Id;
                else current = Store.Create("Profile 1", DateTime.UtcNow);
            }
            Prefs.SetString(SaveRoot.Key(PrefKey), current);
            Prefs.Save();
            Repair(Store.FolderOf(current)); // Play pressed in the game scene: no menu has looked
        }
        catch (Exception e)
        {
            // The profile folders can't be made (a read-only disk): play from the root, as before profiles, rather than not at all.
            Debug.LogError($"[Stardust] Couldn't set up save profiles: {e.Message}");
            current = "";
        }
    }

    /// <summary>The profile the game will play from now on (the main menu calls this before it loads the game).</summary>
    public static void Select(string id)
    {
        current = id;
        Prefs.SetString(SaveRoot.Key(PrefKey), id);
        Prefs.Save();
        Repair(Store.FolderOf(id)); // again: a file can go bad between the list and Play
        try { Store.Touch(id, DateTime.UtcNow); } catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't update the profile: {e.Message}"); }
    }

    /// <summary>Makes a profile for a new game and returns its id. Creative mode is handed to the game when it starts.</summary>
    public static string CreateProfile(string name, bool creative, StartKind start)
    {
        string id = Store.Create(name, DateTime.UtcNow, creative);
        pendingCreative = creative;
        pendingStart = start;
        return id;
    }

    /// <summary>The New Game page's Start choice, once; null when the menu gave none (Play pressed in the editor, an imported save).</summary>
    public static StartKind? TakePendingStart()
    {
        StartKind? value = pendingStart;
        pendingStart = null;
        return value;
    }

    /// <summary>True once when the new game should start in creative mode (the New Game page's switch).</summary>
    public static bool TakePendingCreative()
    {
        bool value = pendingCreative;
        pendingCreative = false;
        return value;
    }

    /// <summary>Removes the profile from the list (moved to Profiles/_deleted, never deleted). The current one can't be removed while it is played.</summary>
    public static bool DeleteProfile(string id)
    {
        try { return Store.Delete(id, DateTime.UtcNow) != null; }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't remove the profile: {e.Message}"); return false; }
    }

    // ------------------------------------------------------------------ warnings

    /// <summary>A warning for the player to see once the game is running (the HUD isn't there yet while the saves load).</summary>
    public static void Warn(string text)
    {
        Debug.LogWarning("[Stardust] " + text);
        if (!warnings.Contains(text)) warnings.Add(text);
    }

    public static bool HasWarnings => warnings.Count > 0;

    /// <summary>Takes the warnings gathered so far (they are shown once).</summary>
    public static List<string> TakeWarnings()
    {
        var copy = new List<string>(warnings);
        warnings.Clear();
        return copy;
    }

    /// <summary>
    /// A per-game file that exists but can't be used: copies it to &lt;name&gt;.broken-&lt;stamp&gt; before anything can save over it, and warns.
    /// </summary>
    public static void KeepBroken(string path, string why)
    {
        string copy = SaveProfiles.Backup(path, "broken", DateTime.UtcNow);
        string name = Path.GetFileName(path);
        Warn(copy != null
            ? $"{name} couldn't be used ({why}). A copy was kept as {Path.GetFileName(copy)}; this game starts new."
            : $"{name} couldn't be used ({why}), and keeping a copy failed.");
    }

    /// <summary>
    /// A new game is about to replace this profile's game: its per-game files are copied to .before-new-game first (the world's bodies are
    /// moved aside by WorldStore.DeleteAll).
    /// </summary>
    public static void BackupBeforeNewGame()
    {
        DateTime now = DateTime.UtcNow;
        foreach (string file in new[] { SaveProfiles.PlayerFile, SaveProfiles.ShipsFile, SaveProfiles.WorldFile })
            SaveProfiles.Backup(FilePath(file), "before-new-game", now);
    }

    // ------------------------------------------------------------------ the list's summary

    /// <summary>The game saved: what the profile list shows (credits, rank) is written now and then, and at the end (Flush).</summary>
    public static void NoteSave(int credits, string rank, bool creative)
    {
        summaryCredits = credits; summaryRank = rank; summaryCreative = creative; summaryDirty = true;
        if (Time.realtimeSinceStartup - summaryStamp >= SummarySeconds) Flush();
    }

    /// <summary>Writes the summary if it changed.</summary>
    public static void Flush()
    {
        if (!summaryDirty || string.IsNullOrEmpty(current)) return;
        summaryDirty = false;
        summaryStamp = Time.realtimeSinceStartup;
        try { Store.Touch(current, DateTime.UtcNow, summaryCredits, summaryRank, summaryCreative); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't update the profile's summary: {e.Message}"); }
    }
}
