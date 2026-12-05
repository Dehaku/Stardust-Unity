using UnityEngine;

/// <summary>
/// The ship's sounds: a grinder loop (volume and pitch follow the harvest rate), a thruster loop (follows thrust), and
/// one-shots for a sale, the storage filling up and coming into dock range. Every clip is optional: a slot left empty
/// just stays silent. Put it on the ship.
/// </summary>
[RequireComponent(typeof(PlayerShip))]
public class ShipAudio : MonoBehaviour
{
    [Header("Loops")]
    [SerializeField] AudioClip grinderLoop;
    [SerializeField] AudioClip thrusterLoop;

    [Header("One-shots")]
    [SerializeField] AudioClip sellChime;
    [SerializeField] AudioClip storageFullBlip;
    [Tooltip("Played when the ship comes into dock range at a speed it can sell at.")]
    [SerializeField] AudioClip dockBlip;

    [Header("Mix")]
    [SerializeField, Range(0f, 1f)] float grinderVolume = 0.5f;
    [Tooltip("Harvest rate (Mass/s) that gives the grinder loop its full volume and top pitch.")]
    [SerializeField, Min(0.1f)] float grinderFullRate = 20f;
    [SerializeField] Vector2 grinderPitch = new Vector2(0.8f, 1.25f);
    [SerializeField, Range(0f, 1f)] float thrusterVolume = 0.4f;
    [SerializeField] Vector2 thrusterPitch = new Vector2(0.85f, 1.3f);
    [Tooltip("How fast the loops follow their targets, per second.")]
    [SerializeField, Range(1f, 30f)] float followSharpness = 8f;
    [SerializeField, Range(0f, 1f)] float oneShotVolume = 0.8f;

    PlayerShip ship;
    AudioSource grinderSource, thrusterSource, effectSource;
    float grinderLevel, thrusterLevel;

    void Awake()
    {
        ship = GetComponent<PlayerShip>();
        grinderSource = MakeSource("Grinder loop", true);
        thrusterSource = MakeSource("Thruster loop", true);
        effectSource = MakeSource("Effects", false);
    }

    AudioSource MakeSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f; // the ship's own sounds: heard in the cockpit, whatever the camera does
        source.volume = 0f;
        return source;
    }

    void OnEnable()
    {
        ship = ship != null ? ship : GetComponent<PlayerShip>();
        ship.Sold += OnSold;
        ship.StorageFilled += OnStorageFilled;
        ship.DockReady += OnDockReady;
    }

    void OnDisable()
    {
        if (ship == null) return;
        ship.Sold -= OnSold;
        ship.StorageFilled -= OnStorageFilled;
        ship.DockReady -= OnDockReady;
    }

    void OnSold(SaleReceipt receipt) => PlayOnce(sellChime);
    void OnStorageFilled() => PlayOnce(storageFullBlip);
    void OnDockReady() => PlayOnce(dockBlip);

    void PlayOnce(AudioClip clip)
    {
        if (clip != null && effectSource != null) effectSource.PlayOneShot(clip, oneShotVolume);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipAudio.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);

        float grindTarget = ship.Grinder != null ? Mathf.Clamp01(ship.Grinder.Rate / grinderFullRate) : 0f;
        grinderLevel = Mathf.Lerp(grinderLevel, grindTarget, t);
        Drive(grinderSource, grinderLoop, grinderLevel, grinderVolume, grinderPitch);

        float thrustTarget = 0f;
        if (ship.Pilot != null)
        {
            thrustTarget = Mathf.Clamp01(ship.Pilot.MoveInput.magnitude);
            if (ship.Pilot.Boosting && thrustTarget > 0f) thrustTarget = 1f; else thrustTarget *= 0.7f;
        }
        thrusterLevel = Mathf.Lerp(thrusterLevel, thrustTarget, t);
        Drive(thrusterSource, thrusterLoop, thrusterLevel, thrusterVolume, thrusterPitch);
    }

    /// <summary>Runs a loop at a level (0 to 1); a loop with no clip stays off, and one that's silent is paused.</summary>
    static void Drive(AudioSource source, AudioClip clip, float level, float volume, Vector2 pitch)
    {
        if (source == null) return;
        if (clip == null)
        {
            if (source.isPlaying) source.Stop();
            source.clip = null;
            return;
        }
        if (source.clip != clip) { source.Stop(); source.clip = clip; }
        source.volume = level * volume;
        source.pitch = Mathf.Lerp(pitch.x, pitch.y, level);
        if (level > 0.01f) { if (!source.isPlaying) source.Play(); }
        else if (source.isPlaying) source.Pause();
    }
}
