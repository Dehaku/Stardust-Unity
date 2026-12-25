using UnityEngine;

/// <summary>
/// The loops that belong to places in space: the nearest station's hum, the nearest comet's frost (heard within CometRange only: the user, 2026-12-25),
/// and a gas giant's stormy wind with long thunder at random moments, louder and clearer the deeper you are. Where things are is worked out each frame from
/// their galactic positions, so a floating-origin shift changes nothing. Made with every game scene (GameHud), so nothing of one game is left for the next.
/// </summary>
public sealed class SpaceSounds : MonoBehaviour
{
    /// <summary>Metres from a comet at which it can no longer be heard, and within which it is at its loudest.</summary>
    public const float CometRange = 500f, CometNear = 80f;
    const float StationNear = 60f, StationRange = 600f;
    const float ThunderEvery = 26f;

    AudioSource station, comet, wind, thunder;
    AudioLowPassFilter windFilter, thunderFilter;
    float windLevel, nextThunder = -1f, nextLook, giantDepth;
    GasGiant giant;

    void Start()
    {
        GameSounds.Prepare();
        station = Make("Station hum", 1f, StationNear, StationRange);
        comet = Make("Comet", 1f, CometNear, CometRange);
        wind = Make("Gas giant wind", 0f, 1f, 2f);
        thunder = Make("Gas giant thunder", 0f, 1f, 2f);
        thunder.loop = false;
        windFilter = wind.gameObject.AddComponent<AudioLowPassFilter>();
        thunderFilter = thunder.gameObject.AddComponent<AudioLowPassFilter>();
        windFilter.enabled = thunderFilter.enabled = false;
    }

    AudioSource Make(string name, float spatial, float near, float far)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = true;
        s.volume = 0f;
        s.spatialBlend = spatial;
        s.rolloffMode = AudioRolloffMode.Linear; // silent at the far distance, not just quiet
        s.minDistance = near;
        s.maxDistance = far;
        s.dopplerLevel = 0f;
        return s;
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 ear = cam.transform.position;

        Station near = Station.Nearest(ear, out float distance);
        bool hum = near != null && distance < StationRange;
        if (hum) station.transform.position = near.MarkerPosition;
        // Falls off faster than a straight line, so a station across the yard stays in the background.
        Loop(station, GameSounds.StationNear, hum ? Mathf.Lerp(0.25f, 1f, 1f - Mathf.InverseLerp(StationNear, StationRange * 0.5f, distance)) : 0f, 1f);

        Comets(ear);
        Giant(WorldOrigin.ToGalactic(ear));
    }

    void Comets(Vector3 ear)
    {
        var comets = CometSpawner.All;
        float best = CometRange, seen = 0f;
        Vector3 at = default;
        for (int i = 0; i < comets.Count; i++)
        {
            Vector3 p = WorldOrigin.ToUnity(comets[i].Position);
            float d = Vector3.Distance(p, ear);
            if (d >= best) continue;
            best = d; at = p; seen = (float)comets[i].Visibility;
        }
        if (seen > 0f) comet.transform.position = at;
        Loop(comet, GameSounds.CometPass, seen, 1f);
    }

    // ------------------------------------------------------------------ gas giants

    void Giant(GalacticPosition ear)
    {
        float now = Time.time;
        if (now >= nextLook || nextLook > now + 5f) { nextLook = now + 1f; giant = Envelopes.NearestGasGiant(ear); }
        giantDepth = giant != null ? DepthAt(GasGiantAtmosphere.Altitude(giant, ear - giant.Centre)) : -1f;
        float want = giantDepth < 0f ? 0f : LevelAt(giantDepth);
        windLevel = Mathf.MoveTowards(windLevel, want, Time.deltaTime * 0.5f);
        float setting = BackgroundAudio.Volume * 1.4f; // it belongs with the ambience, but a storm should win over it
        Loop(wind, GameSounds.GiantWind, windLevel * setting, 1f);
        BackgroundAudio.Storm = windLevel;
        bool muffled = windLevel > 0.001f;
        if (windFilter.enabled != muffled) windFilter.enabled = thunderFilter.enabled = muffled;
        if (muffled) windFilter.cutoffFrequency = CutoffAt(Mathf.Max(0f, giantDepth));

        if (giantDepth < 0f) { nextThunder = -1f; return; }
        if (nextThunder < 0f) nextThunder = now + Random.Range(4f, ThunderEvery);
        if (now < nextThunder || thunder.isPlaying) return;
        nextThunder = now + Random.Range(0.35f, 1.7f) * ThunderEvery * Mathf.Lerp(1.6f, 0.8f, giantDepth); // more of it further in
        AudioClip clip = GameSounds.Clip(GameSounds.GiantThunder);
        if (clip == null) return;
        float strength = Random.Range(0.45f, 1f);
        thunder.clip = clip;
        thunder.panStereo = Random.Range(-0.7f, 0.7f);
        thunder.pitch = Random.Range(0.82f, 1.1f);
        thunder.volume = Mathf.Clamp01(strength * LevelAt(giantDepth) * setting * 1.6f) * SoundLevels.Of(clip);
        thunderFilter.cutoffFrequency = Mathf.Min(CutoffAt(giantDepth), Mathf.Lerp(900f, 9000f, strength)); // a weak one is a far one
        thunder.Play();
        Juice.Lightning(strength * giantDepth);
    }

    /// <summary>0 at the atmosphere's edge, 1 at the soft floor; -1 outside.</summary>
    static float DepthAt(double altitude) =>
        altitude >= GasGiant.AtmosphereHeight ? -1f
        : Mathf.Clamp01((float)((GasGiant.AtmosphereHeight - altitude) / (GasGiant.AtmosphereHeight + GasGiantAtmosphere.FloorDepth)));

    static float LevelAt(float depth) => Mathf.Lerp(0.2f, 1f, depth);
    static float CutoffAt(float depth) => Mathf.Lerp(600f, 22000f, depth * depth);

    void OnDestroy() => BackgroundAudio.Storm = 0f;

    static void Loop(AudioSource s, string name, float level, float pitch)
    {
        if (level <= 0.001f) { if (s.isPlaying) s.Pause(); return; }
        AudioClip clip = GameSounds.Clip(name);
        if (clip == null) return;
        if (s.clip != clip) s.clip = clip;
        s.pitch = pitch;
        s.volume = Mathf.Clamp01(level) * SoundLevels.Of(clip);
        if (!s.isPlaying) s.Play();
    }
}
