using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Each sound's own volume, set in the project: Assets/Resources/SoundLevels.asset lists sounds by clip name (the file name without its
/// extension, or a ProceduralSounds name), each with a volume from 0 to 1 that the sound is played at times what the game asks for. A
/// sound not listed plays at 1. Use it to turn down one that is too loud without touching code; menu Stardust/Sound Levels lists every
/// sound the game plays. Changes made in the inspector take effect at once, even in Play.
/// </summary>
[CreateAssetMenu(menuName = "Stardust/Sound Levels")]
public class SoundLevels : ScriptableObject
{
    public const string ResourcePath = "SoundLevels";

    [Serializable]
    public class Level
    {
        public string Name;
        [Range(0f, 1f)] public float Volume = 1f;
        [Tooltip("Where it comes from or where it plays (for reading the list; not used by the game).")]
        public string Note;
    }

    public List<Level> Levels = new List<Level>();

    static Dictionary<string, float> map;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => map = null;

    void OnValidate() => map = null;

    /// <summary>The volume set for this clip (1 when it isn't listed). Remembered by clip: reading a clip's name makes a new string, and the looping sounds ask every frame.</summary>
    public static float Of(AudioClip clip)
    {
        if (ReferenceEquals(clip, null)) return 1f;
        if (byClipFor != map || map == null) { byClip.Clear(); byClipFor = null; }
        if (byClipFor != null && byClip.TryGetValue(clip, out float v)) return v;
        if (clip == null) return 1f;
        v = Of(clip.name);
        if (byClipFor != map) { byClip.Clear(); byClipFor = map; } // Of(name) may have just (re)made the map
        byClip[clip] = v;
        return v;
    }
    static readonly Dictionary<AudioClip, float> byClip = new Dictionary<AudioClip, float>();
    static Dictionary<string, float> byClipFor;

    /// <summary>The volume set for the sound with this name (1 when it isn't listed).</summary>
    public static float Of(string name)
    {
        if (string.IsNullOrEmpty(name)) return 1f;
        Dictionary<string, float> m = map;
        if (m == null)
        {
            // loading the asset can call its OnValidate (which clears map), so fill a local and keep it after
            m = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            SoundLevels asset = Resources.Load<SoundLevels>(ResourcePath);
            if (asset != null)
                foreach (Level l in asset.Levels)
                    if (l != null && !string.IsNullOrEmpty(l.Name)) m[l.Name] = Mathf.Clamp01(l.Volume);
            map = m;
        }
        return m.TryGetValue(name, out float v) ? v : 1f;
    }
}
