using UnityEngine;

/// <summary>
/// A clip's length without asking a clip that isn't loaded yet. In a web build the browser decodes sounds in the background, and until it
/// has, a clip's length reads 0 (and the console warns): a one-shot sound timed by it would be removed before it is heard.
/// </summary>
public static class SoundClips
{
    /// <summary>Clip's length in seconds once it is loaded; until then Fallback (and its loading is started, if it wasn't).</summary>
    public static float Length(AudioClip clip, float fallback)
    {
        if (clip == null) return fallback;
        AudioDataLoadState state = clip.loadState;
        if (state == AudioDataLoadState.Loaded) return clip.length;
        if (state == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        return fallback;
    }

    /// <summary>
    /// Long enough for any one-shot sound (impacts, blasts) to finish, used while its clip is still loading: the temporary object holding it
    /// then waits this long before removing itself.
    /// </summary>
    public const float OneShotFallback = 6f;
}
