using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One-shot sounds in the world, 3D at the place they happen, played from a small fixed pool of sources (no object made per sound).
/// The pool sits under a DontDestroyOnLoad root, which WorldOrigin shifts with everything else; a one-shot is short, so a source never
/// keeps a stale position for long. Volume goes through the same listener volume as every other sound (AudioListener, set by the settings).
/// </summary>
public static class WorldSound
{
    const int PoolSize = 24;
    static AudioSource[] pool;
    static float[] busyUntil;
    static int next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { pool = null; busyUntil = null; next = 0; }

    static void Build()
    {
        var root = new GameObject("World sounds");
        UnityEngine.Object.DontDestroyOnLoad(root);
        pool = new AudioSource[PoolSize];
        busyUntil = new float[PoolSize];
        for (int i = 0; i < PoolSize; i++)
        {
            var go = new GameObject("Sound " + i);
            go.transform.SetParent(root.transform, false);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = 0f;
            s.spread = 0f;
            pool[i] = s;
        }
    }

    /// <summary>
    /// Plays a clip at a Unity world position, full volume out to minDistance and gone by maxDistance (logarithmic fall-off between). The position is used now;
    /// pass a freshly worked-out one (Transform.position, WorldOrigin.ToUnity), never a cached one.
    /// </summary>
    public static void Play(AudioClip clip, Vector3 point, float volume = 1f, float pitch = 1f, float minDistance = ShipSound.MinDistance, float maxDistance = 400f)
    {
        if (clip == null || volume <= 0f) return;
        if (pool == null) Build();
        float now = Time.unscaledTime;
        int pick = -1;
        for (int k = 0; k < PoolSize; k++)
        {
            int i = (next + k) % PoolSize;
            if (pool[i] != null && busyUntil[i] <= now) { pick = i; break; }
        }
        if (pick < 0) // all busy: take the one that finishes first
        {
            float soonest = float.MaxValue;
            for (int i = 0; i < PoolSize; i++) if (pool[i] != null && busyUntil[i] < soonest) { soonest = busyUntil[i]; pick = i; }
            if (pick < 0) return;
        }
        next = (pick + 1) % PoolSize;
        AudioSource s = pool[pick];
        s.Stop();
        s.transform.position = point;
        s.clip = clip;
        s.volume = Mathf.Clamp01(volume);
        s.pitch = Mathf.Max(0.1f, pitch);
        s.minDistance = minDistance;
        s.maxDistance = maxDistance;
        s.Play();
        busyUntil[pick] = now + SoundClips.Length(clip, SoundClips.OneShotFallback) / s.pitch + 0.05f;
    }
}

/// <summary>
/// Sound clips by Resources name ("Audio/GrinderCrunch"): the imported one when the pack is there (Assets/ThirdParty is git-ignored), otherwise
/// the procedural stand-in. Each is found once and kept.
/// </summary>
public static class SoundBank
{
    static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => cache.Clear();

    /// <summary>The clip Resources/Audio/<name> if it exists, else what fallback makes.</summary>
    public static AudioClip Get(string name, Func<AudioClip> fallback)
    {
        if (cache.TryGetValue(name, out AudioClip clip) && clip != null) return clip;
        clip = Resources.Load<AudioClip>("Audio/" + name);
        if (clip == null) clip = fallback();
        else if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        cache[name] = clip;
        return clip;
    }

    public static AudioClip CrashMetal => Get("CrashMetal", () => ProceduralSounds.CrashMetal);
    public static AudioClip CrashRock => Get("CrashRock", () => ProceduralSounds.CrashRock);
    public static AudioClip SliceCrack => Get("SliceCrack", () => ProceduralSounds.SliceCrack);
    public static AudioClip GrinderCrunch => Get("GrinderCrunch", () => ProceduralSounds.GrindCrunchLoop);
    public static AudioClip GrinderCut => Get("GrinderCut", () => ProceduralSounds.GrindCutLoop);
    public static AudioClip ClampLatch => Get("ClampLatch", () => ProceduralSounds.ClampLatch);
    public static AudioClip ClampHiss => Get("ClampHiss", () => ProceduralSounds.ClampHiss);
}
