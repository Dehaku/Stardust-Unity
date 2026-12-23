using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// What a web build needs from the browser (Assets/Plugins/WebGL/StardustWeb.jslib): the pointer locked while the right or middle mouse
/// button steers, so turning doesn't stop at the window's edge, and browser shortcuts kept from the browser while the game has focus (in
/// fullscreen all of them, Ctrl+W included; in a window the ones a page may stop, which Ctrl+W, Ctrl+T and Ctrl+N are not). Does nothing
/// anywhere else. It makes itself when the game starts. It also reports memory: HeapMB (the F3 readout shows it) and a browser console
/// line every minute, with the least managed memory in use that minute (what is really held) and what grew (LeakWatch), so an
/// out-of-memory stop can be traced to what grew.
/// </summary>
public sealed class WebShell : MonoBehaviour
{
    /// <summary>
    /// The web page was hidden or is closing (web builds only; never raised elsewhere). A closed tab never quits the game, so whatever is
    /// written only at quit (the world's changed bodies) must be written here too.
    /// </summary>
    public static event System.Action PageHidden;

    /// <summary>The web build's whole memory (WebAssembly heap) in MB; -1 anywhere else.</summary>
    public static int HeapMB
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return StardustWeb_HeapMB();
#else
            return -1;
#endif
        }
    }

    /// <summary>One line on memory: the web heap (web builds) and the managed (C#) heap, used and reserved.</summary>
    public static string MemoryLine()
    {
        long used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 20, reserved = UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20;
        int heap = HeapMB;
        return (heap >= 0 ? $"Memory: heap {heap} MB, " : "Memory: ") + $"managed {used} of {reserved} MB";
    }

    /// <summary>Puts text on the system clipboard (in a web build, the browser's: GUIUtility.systemCopyBuffer stays inside the game there).</summary>
    public static void CopyText(string text)
    {
        GUIUtility.systemCopyBuffer = text ?? "";
#if UNITY_WEBGL && !UNITY_EDITOR
        StardustWeb_Copy(text ?? "");
#endif
    }

    static System.Action<string> pasted;

    /// <summary>
    /// Reads the system clipboard's text and hands it to Done: at once in the editor and desktop builds, a moment later in a web build (the
    /// browser may ask the player first; an empty text when it says no).
    /// </summary>
    public static void ReadClipboard(System.Action<string> done)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        pasted = done;
        StardustWeb_Paste(OnPasted);
#else
        done?.Invoke(GUIUtility.systemCopyBuffer);
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void StardustWeb_Copy(string text);
    [DllImport("__Internal")] static extern void StardustWeb_Paste(System.Action<string> callback);

    [AOT.MonoPInvokeCallback(typeof(System.Action<string>))]
    static void OnPasted(string text)
    {
        System.Action<string> done = pasted;
        pasted = null;
        try { done?.Invoke(text ?? ""); }
        catch (System.Exception e) { Debug.LogWarning($"[Stardust] Reading the clipboard failed: {e.Message}"); }
    }

    [DllImport("__Internal")] static extern int StardustWeb_HeapMB();
    [DllImport("__Internal")] static extern void StardustWeb_OnHide(System.Action callback);

    [AOT.MonoPInvokeCallback(typeof(System.Action))]
    static void OnPageHidden()
    {
        try { PageHidden?.Invoke(); }
        catch (System.Exception e) { Debug.LogWarning($"[Stardust] Saving as the page hid failed: {e.Message}"); }
    }
    [DllImport("__Internal")] static extern void StardustWeb_Init();
    [DllImport("__Internal")] static extern void StardustWeb_SetSteer(bool allowed);
    [DllImport("__Internal")] static extern int StardustGC_InteriorPointers(); // Assets/Scripts/Web/StardustGC.c

    bool steer = true;
    float nextMemoryLog;
    float shownSeen = -1f; // DebugReadout.ShownAt as last seen: a new one means F3 just came up
    long lowest = long.MaxValue; // the least managed memory in use seen since the last line: what is really held, garbage aside
    int collectionsSeen = -1; // garbage collections counted at the last line: with none since, "held" still has garbage in it

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("Web shell");
        DontDestroyOnLoad(go);
        go.AddComponent<WebShell>();
    }

    void Start()
    {
        StardustWeb_Init();
        StardustWeb_OnHide(OnPageHidden);
        // StardustGC.c switched this off before the collector started: without that, big dropped arrays are never freed (PERFORMANCE.md).
        Debug.Log(StardustGC_InteriorPointers() == 0
            ? "[Stardust] Collector: only pointers to the start of a block count (fix on)"
            : "[Stardust] Collector: pointers inside a block count too (fix OFF: big arrays will not be freed)");
        // After a slow frame Unity runs physics steps to catch up, up to this much game time (it was a third of a second: 17 steps). On the web
        // those steps made the next frame slow too, and the hitch fed itself. A tenth of a second (5 steps) lets the game slow down a touch instead.
#if UNITY_WEBGL && !UNITY_EDITOR
        Time.maximumDeltaTime = 0.1f;
#endif
    }

    void Update()
    {
        lowest = System.Math.Min(lowest, UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong());
        // The memory report scans every object (a hitch on the web): only while the F3 readout is up, at once when it comes up, then every minute.
        if (!DebugReadout.Visible) shownSeen = -1f;
        else if (shownSeen != DebugReadout.ShownAt) { shownSeen = DebugReadout.ShownAt; nextMemoryLog = 0f; }
        if (DebugReadout.Visible && Time.unscaledTime >= nextMemoryLog)
        {
            nextMemoryLog = Time.unscaledTime + 60f;
            long held = lowest == long.MaxValue ? 0 : lowest >> 20;
            lowest = long.MaxValue;
            int collections = System.GC.CollectionCount(0);
            string gcs = collectionsSeen < 0 ? "" : $", {collections - collectionsSeen} GCs";
            collectionsSeen = collections;
            AsteroidStreamer streamer = AsteroidStreamer.Active;
            // What a leak would pile up: meshes (collider pieces most of all) and Unity's own native memory.
            long native = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20;
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            HitchLog.Tag("memory line");
            Debug.Log($"[Stardust] {MemoryLine()} (held {held} MB{gcs}); bodies {(streamer != null ? streamer.LiveBodies : 0)} live; meshes {meshes}" +
                      (native > 0 ? $"; native {native} MB" : "") + "\n[Stardust] Growth: " + LeakWatch.Line());
        }
        // Not while the HUD is being arranged: the right button drags panels there.
        bool allowed = !HudArranger.Arranging;
        if (allowed == steer) return;
        steer = allowed;
        StardustWeb_SetSteer(allowed);
    }
#endif
}
