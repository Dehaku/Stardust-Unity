using System;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Collects garbage before the web build's heap has to grow. The web collector (Boehm, non-moving) runs rarely on a big heap and grows the
/// heap instead, and a web heap never shrinks: two sessions on 2026-12-21 went from 1 GB to the 4 GB limit that way, with "0 GCs" in most
/// minute lines while the game itself held only about 35 MB (the census). So once managed memory in use has grown by CalmGrowth since the
/// last collection, this collects at a calm moment (a menu open, or the ship nearly still), and at ForceGrowth it collects anyway.
/// A collection's time grows with what is alive, not with the garbage, so they should be short; each one is logged
/// ("[Stardust] Paced GC: ...") and tagged "paced GC" in the hitch lines, to check that. Settings > General can turn it off.
/// Web builds only (the editor's collector behaves differently); scripts can set RunInEditor to try it there.
/// </summary>
public sealed class GcPacer : MonoBehaviour
{
    /// <summary>The General setting "Collect garbage early" (GameSettings keeps it). On by default.</summary>
    public static bool Enabled = true;
    /// <summary>For tests in the editor: run there too.</summary>
    public static bool RunInEditor;

    const long CalmGrowth = 256L << 20, ForceGrowth = 512L << 20;
    const float MinSecondsBetween = 15f;
    const float CalmSpeed = 5f; // m/s: below this the ship is nearly still

    long baseline = -1;
    int collections = -1;
    float lastPaced = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("GC pacer");
        DontDestroyOnLoad(go);
        go.AddComponent<GcPacer>();
    }

    void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (!RunInEditor) return;
#endif
        if (ReadPending()) return;
        long used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        int now = GC.CollectionCount(0);
        if (now != collections || baseline < 0) { collections = now; baseline = used; return; } // after any collection: what survived it
        if (!Enabled || Time.unscaledTime - lastPaced < MinSecondsBetween) return;

        long grown = used - baseline;
        if (grown < CalmGrowth) return;
        if (grown < ForceGrowth && !Calm()) return;

        HitchLog.Tag("paced GC");
        var watch = Stopwatch.StartNew();
        GC.Collect();
        lastPaced = Time.unscaledTime;
        pendingFrom = used;
        pendingForced = grown >= ForceGrowth;
        pendingCount = collections;
        pendingFrames = 0;
        if (GC.CollectionCount(0) != collections) Report(watch.ElapsedMilliseconds, synchronous: true); // the editor and desktop collect at once
        // On the web GC.Collect only asks: the collection runs at the end of the frame, when the stack is empty. Its result is read next frame.
    }

    // A paced collection asked for whose result isn't read yet (-1: none).
    long pendingFrom = -1;
    bool pendingForced;
    int pendingCount, pendingFrames;

    /// <summary>The frame after the web's deferred collection: what it freed, and how long that frame took (the collection is most of it).</summary>
    bool ReadPending()
    {
        if (pendingFrom < 0) return false;
        int now = GC.CollectionCount(0);
        if (now == pendingCount && ++pendingFrames < 10) return true; // not run yet
        Report((long)(Time.unscaledDeltaTime * 1000f), synchronous: false);
        return true;
    }

    void Report(long ms, bool synchronous)
    {
        long after = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        collections = GC.CollectionCount(0);
        baseline = after;
        string time = synchronous ? $"{ms} ms" : collections == pendingCount ? "did not run within 10 frames" : $"frame of {ms} ms";
        Debug.Log($"[Stardust] Paced GC: {time}, managed {pendingFrom >> 20} MB to {after >> 20} MB" + (pendingForced ? " (forced: no calm moment)" : ""));
        pendingFrom = -1;
    }

    static bool Calm()
    {
        if (ShipControls.MenuBlock || CraftingWindow.Showing) return true;
        Ship ship = Pilot.Ship;
        return ship == null || ship.Speed < CalmSpeed;
    }
}
