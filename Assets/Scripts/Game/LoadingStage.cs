using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// Tells the loading screen that is up what the game is doing. Say it right before the work. On the web that is the page's own screen (TemplateData/loading.js in
/// the web template; PERFORMANCE.md, "The loading screen"): it is up from the start until the main menu shows, opens again for each game, and draws at once,
/// even while the work holds everything else up. Elsewhere it is the one the game draws (LoadingScreen), which moves on between frames. With none up, it does nothing.
/// </summary>
public static class LoadingStage
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int StardustWeb_LoadingOpen(string what, string first);
    [DllImport("__Internal")] static extern void StardustWeb_Stage(string name, float place);
    [DllImport("__Internal")] static extern void StardustWeb_LoadingNote(string note, float bar);
    [DllImport("__Internal")] static extern void StardustWeb_Ready();
    static bool page = true; // the page's screen is up
#endif

    /// <summary>What starts now, in a few words for the player. LoadingProgress has the steps' places on the bar.</summary>
    public static void Say(string name)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (page) { StardustWeb_Stage(name, LoadingProgress.PlaceOf(name)); return; }
#endif
        LoadingScreen.Progress?.Say(name, Time.realtimeSinceStartupAsDouble);
    }

    /// <summary>How far the current step is: a line ("12 of 40 asteroids"), and the bar's place (below 0: as it is).</summary>
    public static void Tell(string note, float bar = -1f)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (page) { StardustWeb_LoadingNote(note, bar); return; }
#endif
        LoadingScreen.Progress?.Tell(note, bar);
    }

    /// <summary>Opens the page's screen again (LoadingScreen calls it). False when there is none to open: the game draws its own.</summary>
    public static bool OpenPage(string what, string first)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return page = StardustWeb_LoadingOpen(what, first) != 0;
#else
        return false;
#endif
    }

    /// <summary>What was being loaded is on the screen: the loading screen goes away.</summary>
    public static void Ready()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (page) { page = false; StardustWeb_Ready(); }
#endif
        LoadingScreen.Close();
    }
}
