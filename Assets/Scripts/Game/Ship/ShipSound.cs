using UnityEngine;

/// <summary>
/// How every ship sound is set up (milestone 18, the user's decision): all of a ship's sounds, the flown ship's included, are 3D and fade with
/// distance from the listener (the camera). Full volume out to MinDistance (the chase camera sits 10 to 30 m from the ship, so the flown ship sounds
/// as loud as it always did), then the volume falls off with distance (logarithmic) and is gone by MaxDistance. No Doppler: a floating-origin shift moves
/// the listener and the sources together, and the audio engine would read that as speed.
/// </summary>
public static class ShipSound
{
    /// <summary>Metres within which a ship's sound is at full volume.</summary>
    public const float MinDistance = 32f;
    /// <summary>Metres beyond which a ship's sound is silent.</summary>
    public const float MaxDistance = 400f;

    /// <summary>Makes the source a 3D ship sound.</summary>
    public static AudioSource Make3D(AudioSource source)
    {
        if (source == null) return null;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = MinDistance;
        source.maxDistance = MaxDistance;
        source.dopplerLevel = 0f;
        source.spread = 0f;
        return source;
    }

    /// <summary>True when the source is set up as a 3D ship sound (for checks).</summary>
    public static bool Is3D(AudioSource source) => source != null && source.spatialBlend >= 0.999f && source.rolloffMode == AudioRolloffMode.Logarithmic && source.minDistance >= MinDistance - 0.01f && source.maxDistance >= 100f;
}
