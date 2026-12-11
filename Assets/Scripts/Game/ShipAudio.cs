using UnityEngine;

/// <summary>
/// The ship's sounds: a grinder loop (volume and pitch follow the harvest rate) and a one-shot bite when grinding starts
/// after a quiet spell, a thruster loop (follows thrust), the tractor's hum (follows the tether's tension) and its reel loop
/// (only while reeling), and one-shots for a latch, a release, a sale or a delivered body, a completed quest, a refused
/// action, the storage filling up and coming into dock range. Every clip is optional: a slot left empty just stays silent.
/// Put it on the ship.
/// </summary>
[RequireComponent(typeof(PlayerShip))]
public class ShipAudio : MonoBehaviour
{
    [Header("Loops")]
    [SerializeField] AudioClip grinderLoop;
    [SerializeField] AudioClip thrusterLoop;
    [Tooltip("Plays while a body is latched; louder and higher as the tether takes more strain.")]
    [SerializeField] AudioClip tractorHum;
    [Tooltip("Plays only while the tether is reeling in or out.")]
    [SerializeField] AudioClip tractorReel;

    [Header("One-shots")]
    [Tooltip("A sale at the Trade station, and a body sold at the Cargo station.")]
    [SerializeField] AudioClip sellChime;
    [Tooltip("A body delivered for a quest.")]
    [SerializeField] AudioClip questChime;
    [SerializeField] AudioClip storageFullBlip;
    [Tooltip("Played when the ship comes into dock range at a speed it can do business at.")]
    [SerializeField] AudioClip dockBlip;
    [Tooltip("Played when the grinder starts biting after being idle.")]
    [SerializeField] AudioClip grinderBite;
    [SerializeField] AudioClip latchClick;
    [SerializeField] AudioClip releaseHiss;
    [Tooltip("A delivery or sale that was refused (a quest not met, a body still scanning, too fast).")]
    [SerializeField] AudioClip errorBlip;

    [Header("Mix")]
    [SerializeField, Range(0f, 1f)] float grinderVolume = 0.5f;
    [Tooltip("Harvest rate (Mass/s) that gives the grinder loop its full volume and top pitch.")]
    [SerializeField, Min(0.1f)] float grinderFullRate = 20f;
    [SerializeField] Vector2 grinderPitch = new Vector2(0.8f, 1.25f);
    [Tooltip("Harvest rate (Mass/s) above which the grinder counts as biting.")]
    [SerializeField, Min(0.01f)] float biteRate = 0.5f;
    [Tooltip("Least time between two bites, in seconds.")]
    [SerializeField, Min(0f)] float biteCooldown = 1.5f;
    [SerializeField, Range(0f, 1f)] float thrusterVolume = 0.4f;
    [SerializeField] Vector2 thrusterPitch = new Vector2(0.85f, 1.3f);
    [SerializeField, Range(0f, 1f)] float tractorVolume = 0.35f;
    [SerializeField] Vector2 tractorPitch = new Vector2(0.8f, 1.4f);
    [SerializeField, Range(0f, 1f)] float reelVolume = 0.45f;
    [Tooltip("How fast the loops follow their targets, per second.")]
    [SerializeField, Range(1f, 30f)] float followSharpness = 8f;
    [SerializeField, Range(0f, 1f)] float oneShotVolume = 0.8f;

    PlayerShip ship;
    TowingTether tractor;
    AudioSource grinderSource, thrusterSource, tractorSource, reelSource, effectSource;
    float grinderLevel, thrusterLevel, tractorLevel, reelLevel, lastBite = -100f;
    bool grinding;

    void Awake()
    {
        ship = GetComponent<PlayerShip>();
        tractor = GetComponent<TowingTether>();
        grinderSource = MakeSource("Grinder loop", true);
        thrusterSource = MakeSource("Thruster loop", true);
        tractorSource = MakeSource("Tractor hum", true);
        reelSource = MakeSource("Tractor reel", true);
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
        tractor = tractor != null ? tractor : GetComponent<TowingTether>();
        ship.Sold += OnSold;
        ship.BodyDelivered += OnBodyDelivered;
        ship.QuestCompleted += OnQuestCompleted;
        ship.StorageFilled += OnStorageFilled;
        ship.DockReady += OnDockReady;
        ship.Refused += OnRefused;
        if (tractor != null) { tractor.Attached += OnAttached; tractor.Detached += OnDetached; }
    }

    void OnDisable()
    {
        if (ship != null)
        {
            ship.Sold -= OnSold;
            ship.BodyDelivered -= OnBodyDelivered;
            ship.QuestCompleted -= OnQuestCompleted;
            ship.StorageFilled -= OnStorageFilled;
            ship.DockReady -= OnDockReady;
            ship.Refused -= OnRefused;
        }
        if (tractor != null) { tractor.Attached -= OnAttached; tractor.Detached -= OnDetached; }
    }

    void OnSold(SaleReceipt receipt) => PlayOnce(sellChime);
    void OnBodyDelivered(BodyReceipt receipt) => PlayOnce(receipt.Kind == DeliveryKind.Quest ? questChime : sellChime);
    void OnQuestCompleted(BodyReceipt receipt) { } // BodyDelivered already played the quest chime
    void OnStorageFilled() => PlayOnce(storageFullBlip);
    void OnDockReady() => PlayOnce(dockBlip);
    void OnRefused() => PlayOnce(errorBlip);
    void OnAttached(AsteroidBody body) => PlayOnce(latchClick);
    void OnDetached(string reason) => PlayOnce(releaseHiss);

    void PlayOnce(AudioClip clip)
    {
        if (clip != null && effectSource != null) effectSource.PlayOneShot(clip, oneShotVolume);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipAudio.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);

        float rate = ship.Grinder != null && ship.Grinder.Working ? ship.Grinder.Rate : 0f;
        float grindTarget = Mathf.Clamp01(rate / grinderFullRate);
        grinderLevel = Mathf.Lerp(grinderLevel, grindTarget, t);
        Drive(grinderSource, grinderLoop, grinderLevel, grinderVolume, grinderPitch);
        // A bite when grinding starts after being idle (the rate is averaged over a couple of seconds, so "idle" lasts at least that).
        bool biting = rate > biteRate;
        if (biting && !grinding && Time.time - lastBite >= biteCooldown) { PlayOnce(grinderBite); lastBite = Time.time; }
        grinding = biting;

        float thrustTarget = 0f;
        if (ship.Pilot != null)
        {
            thrustTarget = Mathf.Clamp01(ship.Pilot.MoveInput.magnitude);
            if (ship.Pilot.Boosting && thrustTarget > 0f) thrustTarget = 1f; else thrustTarget *= 0.7f;
            if (ship.Pilot.PropellantOut) thrustTarget *= 0.15f; // only the quiet photon thrusters push
            if (ship.Pilot.ThrustDelivered < 0.005f) thrustTarget = 0f; // nothing fired (no propellant, no power, all too hot): silence
        }
        thrusterLevel = Mathf.Lerp(thrusterLevel, thrustTarget, t);
        Drive(thrusterSource, thrusterLoop, thrusterLevel, thrusterVolume, thrusterPitch);

        bool latched = tractor != null && tractor.Latched;
        float humTarget = latched ? 0.3f + 0.7f * tractor.Tension : 0f;
        tractorLevel = Mathf.Lerp(tractorLevel, humTarget, t);
        Drive(tractorSource, tractorHum, tractorLevel, tractorVolume, tractorPitch);

        reelLevel = Mathf.Lerp(reelLevel, tractor != null && tractor.Reeling ? 1f : 0f, t);
        Drive(reelSource, tractorReel, reelLevel, reelVolume, Vector2.one);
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
