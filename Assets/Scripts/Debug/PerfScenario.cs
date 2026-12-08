using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Frame-time test for a moon or planet loading and being hit (not part of the game). Add it to an object in Play and call Begin("planet") or
/// Begin("moon"), then read Report when Done. It parks the ship outside the body's unload range, waits, jumps it to just inside the load
/// range (the body becomes a live voxel body), watches the frames for Load Seconds, then puts the ship a short way off and flies it into the
/// surface at Impact Speed, watching for the hit. For each stretch it reports the frame times and the slowest frames with the profiler markers
/// that took the time (FrameBreakdown), and keeps PerfTrace notes on. No script eval runs while it measures, so the frames are the game's own.
/// </summary>
public class PerfScenario : MonoBehaviour
{
    public float LoadGap = 1900f, ImpactGap = 400f, ImpactSpeed = 60f, LoadSeconds = 12f, ImpactSeconds = 12f;
    public bool Done { get; private set; }
    public string Report { get; private set; } = "running";

    FrameBreakdown breakdown;
    readonly List<float> frames = new List<float>();
    bool recording;

    /// <summary>Starts the scenario for a "planet" or a "moon" (the heaviest in range).</summary>
    public static PerfScenario Begin(string kind)
    {
        var go = new GameObject("PerfScenario");
        var s = go.AddComponent<PerfScenario>();
        s.StartCoroutine(s.Run(kind == "planet"));
        return s;
    }

    bool watchingImpact, hit;

    void Update()
    {
        if (recording) frames.Add(Time.unscaledDeltaTime * 1000f);
        if (watchingImpact && !hit && PlayerShip.Active.GetComponent<Rigidbody>().linearVelocity.magnitude < ImpactSpeed * 0.5f)
        {
            hit = true;
            PerfTrace.Note("IMPACT");
        }
    }

    IEnumerator Run(bool planet)
    {
        breakdown = gameObject.AddComponent<FrameBreakdown>();
        breakdown.Threshold = 30f;
        var sb = new StringBuilder();
        PerfTrace.On = true;

        sb.AppendLine(GalaxyDebug.JumpToBigBody(planet, 3300f, 0, true));
        yield return new WaitForSecondsRealtime(5f); // settle: whatever was live unloads
        StopRecording();

        PerfTrace.Clear();
        float t0 = Time.unscaledTime;
        StartRecording(); // the loading stretch
        sb.AppendLine(GalaxyDebug.JumpToBigBody(planet, LoadGap, 0, true));
        yield return new WaitForSecondsRealtime(LoadSeconds);
        sb.AppendLine("== load ==" + Summary());
        sb.Append(breakdown.Report);
        sb.AppendLine("-- trace --");
        sb.Append(PerfTrace.Dump(t0, 200));

        // The hit: from ImpactGap away at ImpactSpeed, heading straight in.
        PerfTrace.Clear();
        t0 = Time.unscaledTime;
        sb.AppendLine(GalaxyDebug.JumpToBigBody(planet, ImpactGap, 0, true));
        StartRecording();
        hit = false;
        watchingImpact = true;
        PlayerShip.Active.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * ImpactSpeed;
        yield return new WaitForSecondsRealtime(ImpactSeconds);
        sb.AppendLine("== impact ==" + Summary());
        sb.Append(breakdown.Report);
        sb.AppendLine("-- trace --");
        sb.Append(PerfTrace.Dump(t0, 60));
        watchingImpact = false;
        PlayerShip.Active.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;

        PerfTrace.On = false;
        Report = sb.ToString();
        Done = true;
    }

    void StartRecording() { frames.Clear(); breakdown.Clear(); recording = true; }
    void StopRecording() => recording = false;

    string Summary()
    {
        recording = false;
        if (frames.Count == 0) return " no frames";
        var sorted = new List<float>(frames);
        sorted.Sort();
        int over33 = 0, over50 = 0, over100 = 0;
        foreach (float f in frames) { if (f > 33f) over33++; if (f > 50f) over50++; if (f > 100f) over100++; }
        return $" {frames.Count} frames, median {sorted[sorted.Count / 2]:0.0} ms, p99 {sorted[(int)(sorted.Count * 0.99f)]:0.0}, worst {sorted[sorted.Count - 1]:0}; over 33 ms: {over33}, over 50: {over50}, over 100: {over100}";
    }
}
