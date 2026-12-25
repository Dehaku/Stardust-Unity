using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sounds the user picked in the Noise Library (2026-12-25), by name: Resources/Audio/&lt;name&gt;, from store packs that are git-ignored, so each
/// may be missing (it is then silent). NOISELIBRARY.md lists where each came from. At plays one in the world, Interface one the player hears wherever
/// they look. Each one's volume is in SoundLevels.asset. The Runner keeps the 2D sources, loads the clips a few frames apart when a game starts (they
/// import without preloaded data, so a first play would stutter), and carries the loops that belong to places: SpaceSounds.
/// </summary>
public static class GameSounds
{
    public const string OozeBeam = "OozeBeam", TractorBeam = "TractorBeam", Scoop = "Scoop", GrinderJam = "GrinderJam", Anchor = "Anchor",
        MachineLoop = "MachineLoop", CraftDone = "CraftDone", PartBuilt = "PartBuilt", Dock = "Dock", DockHiss = "DockHiss", Undock = "Undock",
        PartLost = "PartLost", DroneArrive = "DroneArrive", DroneLaunch = "DroneLaunch", LowPower = "LowPower", Overheat = "Overheat",
        FlareWarning = "FlareWarning", FlareStrike = "FlareStrike", SunStage = "SunStage", GoalDone = "GoalDone", Bought = "Bought",
        WindowOpen = "WindowOpen", EngineSection = "EngineSection", StationNear = "StationNear", CometPass = "CometPass",
        FusionConverter = "FusionConverter", FissionConverter = "FissionConverter", GiantWind = "GiantWind", GiantThunder = "GiantThunder";

    static readonly string[] all =
    {
        WindowOpen, Dock, DockHiss, Undock, Bought, GoalDone, CraftDone, PartBuilt, LowPower, Overheat, Anchor, GrinderJam, DroneLaunch, DroneArrive,
        PartLost, MachineLoop, TractorBeam, OozeBeam, Scoop, StationNear, CometPass, FlareWarning, FlareStrike, SunStage, EngineSection,
        FusionConverter, FissionConverter, GiantWind, GiantThunder,
    };

    static Runner runner;
    static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { runner = null; lastPlayed.Clear(); }

    /// <summary>The clip, or null when its pack isn't there.</summary>
    public static AudioClip Clip(string name) => SoundBank.Get(name, null);

    /// <summary>One-shot at a Unity world position, worked out now (WorldSound.Play).</summary>
    public static void At(string name, Vector3 point, float volume = 1f, float pitch = 1f, float near = 40f, float far = 600f) =>
        WorldSound.Play(Clip(name), point, volume, pitch, near, far);

    /// <summary>
    /// One-shot in the player's ear, not in the world. Cut: stops it after that many seconds, fading over the last 0.4 (0 plays all of it). The same sound
    /// again within Gap seconds is left out.
    /// </summary>
    public static void Interface(string name, float volume = 1f, float cut = 0f, float gap = 0.12f, float pitch = 1f)
    {
        AudioClip clip = Clip(name);
        if (clip == null) return;
        float now = Time.unscaledTime;
        if (lastPlayed.TryGetValue(name, out float last) && now - last < gap && now >= last) return;
        lastPlayed[name] = now;
        Run().Play(clip, volume * SoundLevels.Of(clip), cut, pitch);
    }

    static Runner Run()
    {
        if (runner != null) return runner;
        var go = new GameObject("Game sounds");
        Object.DontDestroyOnLoad(go);
        return runner = go.AddComponent<Runner>();
    }

    /// <summary>A game is starting: its sounds are loaded over the next seconds.</summary>
    public static void Prepare() => Run().Load();

    sealed class Runner : MonoBehaviour
    {
        const int Voices = 6;
        const float CutFade = 0.4f;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly float[] volumes = new float[Voices], ends = new float[Voices];
        int toLoad = -1;

        public void Load() { if (toLoad < 0) toLoad = 0; }

        void Awake()
        {
            for (int i = 0; i < Voices; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }
        }

        public void Play(AudioClip clip, float volume, float cut, float pitch)
        {
            int pick = 0;
            float soonest = float.MaxValue;
            for (int i = 0; i < Voices; i++)
            {
                if (!voices[i].isPlaying) { pick = i; break; }
                if (ends[i] < soonest) { soonest = ends[i]; pick = i; }
            }
            AudioSource s = voices[pick];
            s.Stop();
            s.clip = clip;
            s.volume = volumes[pick] = Mathf.Clamp01(volume);
            s.pitch = pitch;
            s.Play();
            float length = SoundClips.Length(clip, SoundClips.OneShotFallback) / pitch;
            ends[pick] = Time.unscaledTime + (cut > 0f ? Mathf.Min(cut, length) : length + 1f);
        }

        void Update()
        {
            if (toLoad >= 0 && toLoad < all.Length && Time.frameCount % 5 == 0) Clip(all[toLoad++]);
            float now = Time.unscaledTime;
            for (int i = 0; i < Voices; i++)
            {
                if (voices[i].clip == null || !voices[i].isPlaying) continue;
                float left = ends[i] - now;
                if (left <= 0f) { voices[i].Stop(); voices[i].clip = null; }
                else voices[i].volume = volumes[i] * Mathf.Clamp01(left / CutFade);
            }
        }
    }
}
