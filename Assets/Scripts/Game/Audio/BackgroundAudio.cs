using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>What kind of background sound a history entry was.</summary>
public enum BackgroundKind { Ambient, Music }

/// <summary>One background track that has played: what it was called, which pack it came from, its file name, its kind and when it started.</summary>
public sealed class BackgroundEntry
{
    public string Title, Pack, File;
    public BackgroundKind Kind;
    public DateTime Started;
}

/// <summary>
/// Background audio while a game is played. Ambient beds always play, quietly: a random bed (Resources/Audio/Ambience/&lt;name&gt;), and about 8 s before it
/// ends the next random bed (never the same twice in a row) starts and the two crossfade, forever, on two alternating 2D sources. Music is occasional: every
/// N minutes (the General setting, default 12) a random track (Resources/Audio/Music/&lt;name&gt;) fades in over 6 s, plays once and fades out over its last 6 s (if one is still playing when the
/// next is due, the next waits until it has finished plus 30 s); beds duck to 20% while music plays. Clips are loaded before playing and unloaded when
/// finished; a missing clip is skipped. Volume = the setting x SoundLevels.Of(clip) x the fade (the master volume is the AudioListener's). Unscaled time.
/// Starts when the game scene loads; fades out quickly and stops in the main menu.
/// </summary>
public sealed class BackgroundAudio : MonoBehaviour
{
    struct Track { public string Name, Title, Pack; }

    // To add a bed: put the clip at Resources/Audio/Ambience/<Name> and add a line here. Music is the same under Resources/Audio/Music.
    static readonly Track[] Beds =
    {
        new Track { Name = "SciFiDrone06", Title = "Sci-fi drone 6", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "SciFiDrone09", Title = "Sci-fi drone 9", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "SciFiDrone13", Title = "Sci-fi drone 13", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "Crater", Title = "Crater", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "Hangar", Title = "Hangar", Pack = "Space Combat Kit" },
        new Track { Name = "SciFiDrone07", Title = "Sci-fi drone 7", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "SciFiDrone10", Title = "Sci-fi drone 10", Pack = "Sci-Fi Game Sound Effects" },
        new Track { Name = "MysteryCave", Title = "Mystery cave", Pack = "Sci-Fi Game Sound Effects" },
    };

    static readonly Track[] MusicPool =
    {
        new Track { Name = "ExploreTheWorld", Title = "Explore the World", Pack = "Discovery & Exploration Music Batch" },
        new Track { Name = "MidnightShift", Title = "Midnight Shift", Pack = "Industrial Sound FX" },
        new Track { Name = "CalmConfidence", Title = "Calm Confidence", Pack = "Industrial Sound FX" },
        new Track { Name = "ZeroPoint", Title = "Zero Point", Pack = "Dreamstate Logic" },
        new Track { Name = "LivingVoyage", Title = "Living Voyage", Pack = "Kevin MacLeod" },
        new Track { Name = "ImpactLento", Title = "Impact Lento", Pack = "Kevin MacLeod" },
        new Track { Name = "AmbientTruth", Title = "Ambient Truth", Pack = "Komiku" },
        new Track { Name = "FactoryGroove", Title = "Factory Groove", Pack = "Industrial Sound FX" },
        new Track { Name = "AssemblyLineGroove", Title = "Assembly Line Groove", Pack = "Industrial Sound FX" },
        new Track { Name = "FactoryFloorGroove", Title = "Factory Floor Groove", Pack = "Industrial Sound FX" },
        new Track { Name = "TechnoCity", Title = "Techno City", Pack = "Industrial Sound FX" },
    };

    public const float CrossfadeSeconds = 8f, FirstFadeInSeconds = 6f, MusicFadeSeconds = 6f, MusicDuck = 0.2f,
                       LateGapSeconds = 30f, StopFadeSeconds = 1.5f, LoadTimeout = 10f;
    const int HistoryMax = 30;

    /// <summary>The Ambience volume setting, 0 to 1 (GameSettings keeps it; default 0.35).</summary>
    public static float Volume = 0.35f;
    /// <summary>The General setting "Music every", in minutes (default 12; GameSettings keeps it). Read live: a change moves the next track.</summary>
    public static float MusicEveryMinutes = 12f;
    /// <summary>Seconds between music tracks, from the setting.</summary>
    public static float MusicIntervalSeconds => Mathf.Max(1f, MusicEveryMinutes) * 60f;
    /// <summary>The Music volume setting, 0 to 1 (GameSettings keeps it; default 0.6).</summary>
    public static float MusicVolume = 0.6f;

    /// <summary>How deep in a gas giant's storm the listener is, 0 to 1 (SpaceSounds sets it): the beds step back for its wind.</summary>
    public static float Storm;

    static readonly List<BackgroundEntry> history = new List<BackgroundEntry>();
    /// <summary>Beds and music that have started, newest first, at most 30.</summary>
    public static IReadOnlyList<BackgroundEntry> History => history;
    /// <summary>The title of the newest ambient bed playing, or null.</summary>
    public static string NowPlayingAmbient => instance != null && instance.newest != null ? instance.newest.Track.Title : null;
    /// <summary>The pack of the newest ambient bed playing, or null.</summary>
    public static string NowPlayingAmbientPack => instance != null && instance.newest != null ? instance.newest.Track.Pack : null;
    /// <summary>The title of the music playing now, or null.</summary>
    public static string NowPlayingMusic => instance != null && instance.music.Playing ? instance.music.Track.Title : null;
    /// <summary>The pack of the music playing now, or null.</summary>
    public static string NowPlayingMusicPack => instance != null && instance.music.Playing ? instance.music.Track.Pack : null;
    /// <summary>Seconds until the next music track starts (0 while one plays or loads).</summary>
    public static float MusicIn => instance != null && instance.active && instance.music.State == VState.Idle ? Mathf.Max(0f, instance.musicDue - Time.unscaledTime) : 0f;
    /// <summary>The audio is running (a game is being played).</summary>
    public static bool Running => instance != null && instance.active;

    /// <summary>For testing: starts the next music track now (if none is playing).</summary>
    public static void PlayMusicNow()
    {
        if (instance != null && instance.active && instance.music.State == VState.Idle) instance.musicDue = Time.unscaledTime;
    }

    enum VState { Idle, Loading, Playing }

    sealed class Voice
    {
        public AudioSource Src;
        public AudioClip Clip;
        public Track Track;
        public int Index;
        public VState State;
        public float LoadStart, PlayedAt, FadeIn, FadeOut, Gain;
        /// <summary>Seconds into the clip, counted here: the web build can't read AudioSource.time of a compressed clip (it warns every frame
        /// and the time doesn't move, so the fades and crossfades never came).</summary>
        public float Position;
        public bool Playing => State == VState.Playing;
        public float Remaining => Clip != null ? Clip.length - Position : 0f;
        public bool Ended => State == VState.Playing && !Src.isPlaying && !AudioListener.pause && Time.unscaledTime - PlayedAt > 0.3f;

        public void Load(int index, Track t, AudioClip c, float fadeIn, float fadeOut)
        {
            Index = index; Track = t; Clip = c; FadeIn = fadeIn; FadeOut = fadeOut; Gain = 0f;
            if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            LoadStart = Time.unscaledTime;
            State = VState.Loading;
        }

        public bool Ready => Clip != null && Clip.loadState == AudioDataLoadState.Loaded;
        public bool Failed => Clip == null || Clip.loadState == AudioDataLoadState.Failed || Time.unscaledTime - LoadStart > LoadTimeout;

        public void Play()
        {
            Src.clip = Clip; Src.volume = 0f; Gain = 0f; Position = 0f;
            Src.Play();
            PlayedAt = Time.unscaledTime;
            State = VState.Playing;
        }

        public void UpdateFade()
        {
            if (Src.isPlaying && !AudioListener.pause) Position += Time.unscaledDeltaTime * Src.pitch;
            float t = Position, len = Clip != null ? Clip.length : 0f;
            float f = FadeIn > 0f ? Mathf.Clamp01(t / FadeIn) : 1f;
            if (len > 0f && FadeOut > 0f) f = Mathf.Min(f, Mathf.Clamp01((len - t) / FadeOut));
            Gain = f;
        }

        public void SetVolume(float setting, float extra)
        {
            Src.volume = Mathf.Clamp01(setting) * SoundLevels.Of(Clip) * Gain * extra;
        }

        public void Release()
        {
            Src.Stop(); Src.clip = null;
            if (Clip != null) Clip.UnloadAudioData();
            Clip = null; State = VState.Idle; Gain = 0f;
        }
    }

    static BackgroundAudio instance;
    Voice[] beds;
    Voice music, newest, loadingBed;
    bool active, stopping, firstBed;
    float stopStart, stopK = 1f, duck = 1f, bedRetry, musicDue, musicFrom, seenInterval;
    int lastBed = -1, lastMusic = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; history.Clear(); Storm = 0f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        LoadingStage.Say("Setting up sound and music");
        var go = new GameObject("BackgroundAudio");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<BackgroundAudio>();
    }

    Voice MakeVoice()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false; s.loop = false; s.spatialBlend = 0f; s.ignoreListenerPause = false;
        return new Voice { Src = s };
    }

    void Awake()
    {
        beds = new[] { MakeVoice(), MakeVoice() };
        music = MakeVoice();
    }

    static bool InGame => SceneManager.GetActiveScene().name == SceneFlow.GameScene;

    void Update()
    {
        bool game = InGame;
        if (game && !active) { active = true; Restart(); }
        else if (!game && active) { active = false; stopping = true; stopStart = Time.unscaledTime; }

        float now = Time.unscaledTime;
        if (stopping)
        {
            stopK = 1f - (now - stopStart) / StopFadeSeconds;
            if (stopK <= 0f) { ReleaseAll(); stopping = false; return; }
        }

        float interval = MusicIntervalSeconds;
        if (!Mathf.Approximately(interval, seenInterval))
        {
            // The setting changed: the next track is due that long after the last schedule point (unless it is already waiting on a late gap).
            if (seenInterval > 0f && music.State == VState.Idle) musicDue = musicFrom + interval;
            seenInterval = interval;
        }
        if (active) { UpdateBeds(now); UpdateMusic(now); }

        duck = Mathf.MoveTowards(duck, music.Playing ? MusicDuck : 1f, Time.unscaledDeltaTime * (1f - MusicDuck) / 3f);
        float k = stopping ? stopK : 1f;
        foreach (Voice b in beds) Tick(b, Volume, duck * k * (1f - 0.85f * Mathf.Clamp01(Storm)));
        if (Tick(music, MusicVolume, k)) musicDue = Mathf.Max(musicDue, now + LateGapSeconds); // finished: the next is due no sooner than 30 s on
        if (newest != null && newest.State != VState.Playing) newest = null;
    }

    /// <summary>Updates one voice; true when it just finished playing.</summary>
    bool Tick(Voice v, float setting, float extra)
    {
        if (v.State == VState.Playing)
        {
            if (v.Ended) { v.Release(); return true; }
            v.UpdateFade();
            v.SetVolume(setting, extra);
        }
        else if (v.State == VState.Loading && (stopping || !active)) v.Release();
        return false;
    }

    void Restart()
    {
        ReleaseAll();
        stopping = false; stopK = 1f; duck = 1f;
        lastBed = -1; lastMusic = -1;
        firstBed = true; bedRetry = 0f;
        musicFrom = Time.unscaledTime; seenInterval = MusicIntervalSeconds;
        musicDue = musicFrom + seenInterval;
    }

    void ReleaseAll()
    {
        foreach (Voice b in beds) if (b.State != VState.Idle) b.Release();
        if (music.State != VState.Idle) music.Release();
        newest = null; loadingBed = null;
    }

    static AudioClip LoadClip(string folder, Track t) { return Resources.Load<AudioClip>(folder + t.Name); }

    /// <summary>A random pool index other than <paramref name="last"/> whose clip exists (the last one only if nothing else does), or -1.</summary>
    static int Pick(Track[] pool, string folder, int last, out AudioClip clip)
    {
        var options = new List<int>();
        for (int i = 0; i < pool.Length; i++)
            if (i != last && LoadClip(folder, pool[i]) != null) options.Add(i);
        if (options.Count == 0 && last >= 0 && LoadClip(folder, pool[last]) != null) options.Add(last);
        clip = null;
        if (options.Count == 0) return -1;
        int pick = options[UnityEngine.Random.Range(0, options.Count)];
        clip = LoadClip(folder, pool[pick]);
        return pick;
    }

    void AddHistory(Track t, BackgroundKind kind)
    {
        history.Insert(0, new BackgroundEntry { Title = t.Title, Pack = t.Pack, File = t.Name, Kind = kind, Started = DateTime.Now });
        if (history.Count > HistoryMax) history.RemoveRange(HistoryMax, history.Count - HistoryMax);
    }

    Voice IdleBed()
    {
        foreach (Voice b in beds) if (b.State == VState.Idle) return b;
        return null;
    }

    void UpdateBeds(float now)
    {
        if (stopping) return;
        if (loadingBed != null)
        {
            Voice v = loadingBed;
            if (v.State != VState.Loading) loadingBed = null;
            else if (v.Failed) { v.Release(); loadingBed = null; bedRetry = now + 5f; }
            else if (v.Ready && (newest == null || newest.Remaining <= CrossfadeSeconds))
            {
                v.Play();
                AddHistory(v.Track, BackgroundKind.Ambient);
                lastBed = v.Index;
                newest = v; loadingBed = null; firstBed = false;
            }
            return;
        }
        // Nothing loading: start choosing the next bed when there is none, or the newest is about to end (a little early, to leave time to load).
        if (now < bedRetry) return;
        if (newest != null && newest.Remaining > CrossfadeSeconds + 4f) return;
        Voice idle = IdleBed();
        if (idle == null) return;
        AudioClip clip;
        int i = Pick(Beds, "Audio/Ambience/", lastBed, out clip);
        if (i < 0) { bedRetry = now + 10f; return; } // nothing to play yet
        idle.Load(i, Beds[i], clip, firstBed ? FirstFadeInSeconds : CrossfadeSeconds, CrossfadeSeconds);
        loadingBed = idle;
    }

    void UpdateMusic(float now)
    {
        if (stopping) return;
        switch (music.State)
        {
            case VState.Idle:
                if (now < musicDue) break;
                AudioClip clip;
                int i = Pick(MusicPool, "Audio/Music/", lastMusic, out clip);
                if (i < 0) { musicDue = now + 60f; break; }
                music.Load(i, MusicPool[i], clip, MusicFadeSeconds, MusicFadeSeconds);
                break;
            case VState.Loading:
                if (music.Failed) { music.Release(); musicDue = now + 60f; }
                else if (music.Ready)
                {
                    music.Play();
                    AddHistory(music.Track, BackgroundKind.Music);
                    lastMusic = music.Index;
                    musicFrom = now; musicDue = now + MusicIntervalSeconds;
                }
                break;
            case VState.Playing:
                break;
        }
    }
}
