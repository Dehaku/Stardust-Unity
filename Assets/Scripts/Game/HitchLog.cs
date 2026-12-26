using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Finds what the long frames have in common, in any build (the web build included, where the profiler can't be used). The heavy jobs (a body
/// made, switched off or destroyed, a scan, a save, an origin shift...) Tag the frame they run in; a frame of HitchMs or more is kept with
/// its tags, the garbage collections and the physics steps that ran in it. Once a minute, when there were any, the browser console (or the
/// editor's) gets one line: how many, the worst few with their tags, and how often each tag was there. A hitch with no tag was something not
/// tagged (rendering, the engine): that is worth knowing too. The windows open then are named as well ("window: Crafting"). It makes itself when the game starts.
/// </summary>
[DefaultExecutionOrder(-32000)]
public sealed class HitchLog : MonoBehaviour
{
    public const float HitchMs = 50f;
    const float ReportSeconds = 60f;
    const int KeepHitches = 300, TagRing = 256;

    struct Hitch { public float Ms; public int Frame; public string Tags; }

    static readonly (int frame, string tag)[] ring = new (int, string)[TagRing];
    static int ringAt;
    static int fixedFrame = -1, fixedSteps, lastStepsFrame = -1, lastSteps;

    readonly List<Hitch> hitches = new List<Hitch>();
    readonly List<string> scratch = new List<string>();
    readonly Dictionary<string, int> tagCounts = new Dictionary<string, int>();
    readonly StringBuilder sb = new StringBuilder(512);
    int lastGc;
    float nextReport;

    /// <summary>Notes that Tag happened this frame (a constant string, so it costs nothing to make).</summary>
    public static void Tag(string tag)
    {
        ring[ringAt] = (Time.frameCount, tag);
        ringAt = (ringAt + 1) % TagRing;
    }

    /// <summary>The last report's line ("" before the first), for the F3 readout.</summary>
    public static string LastLine { get; private set; } = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        System.Array.Clear(ring, 0, ring.Length);
        ringAt = 0;
        fixedFrame = lastStepsFrame = -1;
        fixedSteps = lastSteps = 0;
        LastLine = "";
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        var go = new GameObject("Hitch Log");
        DontDestroyOnLoad(go);
        go.AddComponent<HitchLog>();
    }

    void Start()
    {
        lastGc = System.GC.CollectionCount(0);
        nextReport = Time.unscaledTime + ReportSeconds;
    }

    void FixedUpdate()
    {
        int frame = Time.frameCount;
        if (frame != fixedFrame) { lastStepsFrame = fixedFrame; lastSteps = fixedSteps; fixedFrame = frame; fixedSteps = 0; }
        fixedSteps++;
    }

    void Update()
    {
        // This frame began now: unscaledDeltaTime is how long the last one took. Its tags were made with its frame number.
        int frame = Time.frameCount - 1;
        float ms = Time.unscaledDeltaTime * 1000f;
        int gc = System.GC.CollectionCount(0);
        int steps = fixedFrame == frame ? fixedSteps : lastStepsFrame == frame ? lastSteps : 0;
        if (ms >= HitchMs && Time.frameCount > 60)
        {
            scratch.Clear();
            for (int i = 0; i < TagRing; i++) if (ring[i].frame == frame && ring[i].tag != null) scratch.Add(ring[i].tag);
            if (gc != lastGc) scratch.Add("GC");
            if (steps > 2) scratch.Add(steps + " physics steps");
            if (scratch.Count == 0) scratch.Add("nothing tagged");
            WindowFrame.AddOpenTags(scratch);
            if (HoldDrawer.IsOpen) scratch.Add("window: Hold");
            if (PartPanels.AnyOpen) scratch.Add("window: part panel");
            if (hitches.Count >= KeepHitches) hitches.RemoveAt(0);
            hitches.Add(new Hitch { Ms = ms, Frame = frame, Tags = Join(scratch) });
        }
        lastGc = gc;

        if (Time.unscaledTime >= nextReport)
        {
            nextReport = Time.unscaledTime + ReportSeconds;
            if (hitches.Count > 0) Report();
        }
    }

    string Join(List<string> tags)
    {
        tags.Sort(System.StringComparer.Ordinal);
        sb.Clear();
        for (int i = 0; i < tags.Count; i++)
        {
            int same = 1;
            while (i + 1 < tags.Count && tags[i + 1] == tags[i]) { same++; i++; }
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(tags[i]);
            if (same > 1) sb.Append(" x").Append(same);
        }
        return sb.ToString();
    }

    void Report()
    {
        tagCounts.Clear();
        foreach (Hitch h in hitches)
            foreach (string part in h.Tags.Split(new[] { ", " }, System.StringSplitOptions.None))
            {
                int x = part.LastIndexOf(" x", System.StringComparison.Ordinal);
                string tag = x > 0 && int.TryParse(part.Substring(x + 2), out _) ? part.Substring(0, x) : part;
                tagCounts[tag] = tagCounts.TryGetValue(tag, out int n) ? n + 1 : 1;
            }
        hitches.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        var line = new StringBuilder(512);
        line.Append($"[Stardust] Hitches: {hitches.Count} frames of {HitchMs:0} ms or more in the last minute. Worst: ");
        for (int i = 0; i < hitches.Count && i < 5; i++)
            line.Append(i > 0 ? "; " : "").Append($"{hitches[i].Ms:0} ms ({hitches[i].Tags})");
        line.Append(". In how many: ");
        var counts = new List<KeyValuePair<string, int>>(tagCounts);
        counts.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < counts.Count && i < 10; i++) line.Append(i > 0 ? ", " : "").Append($"{counts[i].Key} {counts[i].Value}");
        LastLine = $"Hitches last minute: {hitches.Count}, worst {hitches[0].Ms:0} ms ({hitches[0].Tags})";
        Debug.Log(line.ToString());
        hitches.Clear();
    }
}
