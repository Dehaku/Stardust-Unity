using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// Tells the web page's loading screen what the game is doing (TemplateData/loading.js in the web template; PERFORMANCE.md, "The loading screen"). Say it right
/// before the work: the page draws it at once, even while that work holds everything else up. Outside a web build, and once the menu has shown, it does nothing.
/// </summary>
public static class LoadingStage
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void StardustWeb_Stage(string name);
    [DllImport("__Internal")] static extern void StardustWeb_Ready();
    static bool over;
#endif

    /// <summary>What starts now, in a few words for the player. The names loading.js knows (GAME) also move its bar.</summary>
    public static void Say(string name)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!over) StardustWeb_Stage(name);
#endif
    }

    /// <summary>The main menu is on the screen: the loading screen goes away.</summary>
    public static void Ready()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (over) return;
        over = true;
        StardustWeb_Ready();
#endif
    }
}
