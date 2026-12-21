using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sound of a scan (SensorArray.FireScan through ScanPulses): a deep sonar ping ("Deep sonar, long tail") where the ship's wave starts, and a softer, higher echo of the same clip AT each
/// body that answers, timed to the moment the wave reaches it. At most MaxEchoes per scan (the nearest), so a dense field doesn't roar. An echo
/// keeps its place as a GalacticPosition, or local to the body it follows, and works out its Unity position when it plays.
/// </summary>
public class ScanSounds : MonoBehaviour
{
    struct Echo
    {
        public float Due, Radius;
        public int Scan;
        public GalacticPosition At;
        public Transform Follow;
        public Vector3 Local;
    }

    const int MaxEchoes = 10;
    static ScanSounds instance;
    static int scanId;
    readonly List<Echo> echoes = new List<Echo>();
    float lastEcho;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; scanId = 0; }

    static ScanSounds Instance
    {
        get
        {
            if (instance == null) instance = new GameObject("Scan sounds").AddComponent<ScanSounds>();
            return instance;
        }
    }

    /// <summary>The ship's ping, where the scan starts (heard where that is).</summary>
    public static void Ping(GalacticPosition at)
    {
        scanId++;
        WorldSound.Play(ProceduralSounds.Library("SonarDeep"), WorldOrigin.ToUnity(at), 0.9f, 1f, 50f, 600f);
    }

    /// <summary>An echo from a body, Delay seconds from now.</summary>
    public static void Echoed(GalacticPosition at, Transform follow, Vector3 local, float radius, float delay)
    {
        ScanSounds s = Instance;
        s.echoes.Add(new Echo { Due = Time.time + delay, Radius = radius, Scan = scanId, At = at, Follow = follow, Local = local });
        int count = 0, farthest = -1;
        for (int i = 0; i < s.echoes.Count; i++)
        {
            if (s.echoes[i].Scan != scanId) continue;
            count++;
            if (farthest < 0 || s.echoes[i].Due > s.echoes[farthest].Due) farthest = i;
        }
        if (count > MaxEchoes) s.echoes.RemoveAt(farthest);
    }

    void Update()
    {
        float now = Time.time;
        for (int i = echoes.Count - 1; i >= 0; i--)
        {
            Echo e = echoes[i];
            if (now < e.Due) continue;
            echoes.RemoveAt(i);
            if (now - e.Due > 0.5f || now - lastEcho < 0.05f) continue; // late (a hitch) or a pile-up: skip
            lastEcho = now;
            Vector3 at = e.Follow != null ? e.Follow.TransformPoint(e.Local) : WorldOrigin.ToUnity(e.At);
            float pitch = Mathf.Clamp(1.5f / Mathf.Pow(Mathf.Max(e.Radius, 1f), 0.12f), 0.8f, 1.5f) * Random.Range(0.95f, 1.05f);
            WorldSound.Play(ProceduralSounds.Library("SonarDeep"), at, 0.4f, pitch * 1.3f, 80f, 2500f); // the same clip, softer and higher
        }
    }
}
