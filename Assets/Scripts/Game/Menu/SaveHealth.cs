using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// Whether saving works. A save that can't be written (a full disk, a folder the game may not write to, a browser out of room) used to leave only a console line:
/// the player went on for hours and lost it all. Every writer reports here; the first failure is said on screen, and again every two minutes until it works.
/// In a web build it also watches the browser: files the game writes are only in memory until the browser has stored them (StardustSaves.jslib).
/// </summary>
public static class SaveHealth
{
    const float RemindSeconds = 120f;

    static readonly HashSet<string> failing = new HashSet<string>();
    static float nextReminder;
    static int badNumbers;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { failing.Clear(); nextReminder = 0f; badNumbers = SafeFile.BadNumbers; watching = false; nextLook = nextRetry = 0f; }

    /// <summary>Something couldn't be saved (what: "player", "ships", "world"...).</summary>
    public static void Failed(string what, Exception e)
    {
        Debug.LogWarning($"[Stardust] Couldn't save ({what}): {e}");
        Say(what, SafeFile.Why(e));
    }

    static void Say(string what, string why)
    {
        bool first = failing.Count == 0;
        failing.Add(what);
        if (!first && Time.realtimeSinceStartup < nextReminder) return;
        nextReminder = Time.realtimeSinceStartup + RemindSeconds;
        Profiles.Warn($"Your game is not being saved: {why}. Export your save from the main menu, or free some room.");
    }

    /// <summary>It was saved.</summary>
    public static void Fine(string what)
    {
        if (SafeFile.BadNumbers != badNumbers)
        {
            Debug.LogError($"[Stardust] {SafeFile.BadNumbers - badNumbers} numbers in the {what} save weren't numbers (NaN or Infinity). They were saved as 0.");
            badNumbers = SafeFile.BadNumbers;
        }
        if (failing.Count == 0 || !failing.Remove(what) || failing.Count > 0) return;
        Profiles.Warn("Your game is being saved again.");
    }

    static bool watching;
    static float nextLook, nextRetry;

    /// <summary>Looks at the browser's storage now and then (the Autosaver calls it every frame; nothing to do outside a web build).</summary>
    public static void Watch()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!watching) { watching = true; StardustSaves_Watch(); }
        if (Time.realtimeSinceStartup < nextLook) return;
        nextLook = Time.realtimeSinceStartup + 2f;
        int state = StardustSaves_State();
        if (state == 0) Fine("browser");
        else if (state >= 2)
        {
            Say("browser", state == 2 ? "the browser has no room left for it" : "the browser couldn't store it");
            if (Time.realtimeSinceStartup >= nextRetry) { nextRetry = Time.realtimeSinceStartup + 20f; StardustSaves_Retry(); }
        }
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void StardustSaves_Watch();
    [DllImport("__Internal")] static extern int StardustSaves_State();
    [DllImport("__Internal")] static extern void StardustSaves_Retry();
#endif
}
