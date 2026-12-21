using UnityEngine;

/// <summary>
/// The ship's sounds: a grinder loop (volume and pitch follow the harvest rate) and a one-shot bite when grinding starts
/// after a quiet spell, a thruster loop (follows thrust), the tractor's hum (follows the tether's tension) and its reel loop
/// (only while reeling), and one-shots for a latch, a release, a sale or a delivered body, a completed quest, a refused
/// action, the storage filling up and coming into dock range. Every clip is optional: a slot left empty just stays silent.
/// Put it on the ship.
/// </summary>
[RequireComponent(typeof(Ship))]
public class ShipAudio : MonoBehaviour
{
    [Header("Loops")]
    [Tooltip("Not used any more: the grinder is a crunching loop layered over a cutting loop (SoundBank GrinderCrunch and GrinderCut, with synthesized stand-ins).")]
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

    Ship ship;
    Player player;
    TowingTether tractor;
    AudioSource crunchSource, cutSource, thrusterSource, tractorSource, reelSource, effectSource, uiSource;
    float grinderLevel, thrusterLevel, tractorLevel, reelLevel, lastBite = -100f;
    bool grinding;

    void Awake()
    {
        // The clips are imported without Preload Audio Data, so the first play of each loaded it there and then (a 30 ms frame, more on the
        // web): loaded now instead, while the ship is being made.
        foreach (AudioClip clip in new[] { grinderLoop, thrusterLoop, tractorHum, tractorReel, sellChime, questChime, storageFullBlip, dockBlip, grinderBite, latchClick, releaseHiss, errorBlip })
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        ship = GetComponent<Ship>();
        tractor = GetComponent<TowingTether>();
        crunchSource = MakeSource("Grinder crunch", true);
        cutSource = MakeSource("Grinder cut", true);
        thrusterSource = MakeSource("Thruster loop", true);
        tractorSource = MakeSource("Tractor hum", true);
        reelSource = MakeSource("Tractor reel", true);
        effectSource = MakeSource("Effects", false);
        uiSource = MakeSource("Interface chimes", false, false); // the player's own feedback (a sale, a refusal): not a sound in the world
    }

    AudioSource MakeSource(string name, bool loop, bool world = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        if (world) ShipSound.Make3D(source); // every ship's sounds are 3D and fade with distance (the chase camera is inside the full-volume range)
        else source.spatialBlend = 0f;
        source.volume = 0f;
        return source;
    }

    void OnEnable()
    {
        ship = ship != null ? ship : GetComponent<Ship>();
        player = Player.Active;
        tractor = tractor != null ? tractor : GetComponent<TowingTether>();
        if (player != null) player.Sold += OnSold;
        if (player != null) player.BodyDelivered += OnBodyDelivered;
        if (player != null) player.QuestCompleted += OnQuestCompleted;
        if (player != null) player.StorageFilled += OnStorageFilled;
        if (player != null) player.DockReady += OnDockReady;
        if (player != null) player.Refused += OnRefused;
        if (tractor != null) { tractor.Attached += OnAttached; tractor.Detached += OnDetached; }
    }

    void OnDisable()
    {
        if (player != null)
        {
            player.Sold -= OnSold;
            player.BodyDelivered -= OnBodyDelivered;
            player.QuestCompleted -= OnQuestCompleted;
            player.StorageFilled -= OnStorageFilled;
            player.DockReady -= OnDockReady;
            player.Refused -= OnRefused;
        }
        if (tractor != null) { tractor.Attached -= OnAttached; tractor.Detached -= OnDetached; }
    }

    void OnSold(SaleReceipt receipt) => PlayOnce(sellChime);
    void OnBodyDelivered(BodyReceipt receipt) => PlayOnce(receipt.Kind == DeliveryKind.Quest ? questChime : sellChime);
    void OnQuestCompleted(BodyReceipt receipt) { } // BodyDelivered already played the quest chime
    void OnStorageFilled() => PlayOnce(storageFullBlip);
    void OnDockReady() => PlayOnce(dockBlip);
    void OnRefused() => PlayOnce(errorBlip);
    void OnAttached(AsteroidBody body) => PlayWorld(latchClick);
    void OnDetached(string reason) => PlayWorld(releaseHiss);

    /// <summary>A chime for the player (only the ship they fly plays it).</summary>
    void PlayOnce(AudioClip clip)
    {
        if (clip != null && uiSource != null && ship != null && ship.IsPiloted) uiSource.PlayOneShot(clip, oneShotVolume);
    }

    /// <summary>A sound of this ship in the world: any ship plays its own, heard where it is.</summary>
    void PlayWorld(AudioClip clip)
    {
        if (clip != null && effectSource != null) effectSource.PlayOneShot(clip, oneShotVolume);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipAudio.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);

        bool piloted = ship.IsPiloted;
        float rate = ship.Grinder != null && ship.Grinder.Working ? ship.Grinder.Rate : 0f; // every ship's grinder is heard where it is
        // A working grinder is always heard (a tier 1 grinder on a slow pass eats well under a tenth of the full rate, which was near silent).
        float grindTarget = ship.Grinder != null && ship.Grinder.Working ? Mathf.Max(0.35f, Mathf.Clamp01(rate / grinderFullRate)) : 0f;
        grinderLevel = Mathf.Lerp(grinderLevel, grindTarget, t);
        // Crumbling rock under a metal cut: both follow how hard it grinds, the cut more steeply (a light pass is mostly crumble).
        Drive(crunchSource, SoundBank.GrinderCrunch, grinderLevel, grinderVolume * 1.5f, grinderPitch);
        Drive(cutSource, SoundBank.GrinderCut, grinderLevel * grinderLevel, grinderVolume * 0.8f, grinderPitch);
        // A bite when grinding starts after being idle (the rate is averaged over a couple of seconds, so "idle" lasts at least that).
        bool biting = rate > biteRate;
        if (biting && !grinding && Time.time - lastBite >= biteCooldown) { PlayWorld(grinderBite); lastBite = Time.time; }
        grinding = biting;

        float thrustTarget = 0f;
        if (TryGetComponent<ShowShip>(out _))
        {
            // A menu vignette's ship: nothing flies it, the script sets the thruster throttles; the sound follows them (heard where the ship is).
            float[] throttles = ship.Assembly.Throttles;
            for (int i = 0; i < throttles.Length; i++) thrustTarget = Mathf.Max(thrustTarget, throttles[i]);
            thrustTarget *= 0.7f;
        }
        else if (!piloted && ship.Flight != null && ship.Assembly != null && !ship.Docked)
        {
            // Flown by its order: the thrusters it really fires.
            float[] throttles = ship.Assembly.Throttles;
            for (int i = 0; i < throttles.Length; i++) thrustTarget = Mathf.Max(thrustTarget, throttles[i]);
            thrustTarget *= 0.7f;
            if (ship.Flight.ThrustDelivered < 0.005f) thrustTarget = 0f;
        }
        else if (piloted && ship.Flight != null)
        {
            thrustTarget = Mathf.Clamp01(ship.Flight.MoveInput.magnitude);
            if (ship.Flight.Boosting && thrustTarget > 0f) thrustTarget = 1f; else thrustTarget *= 0.7f;
            if (ship.Flight.PropellantOut) thrustTarget *= 0.15f; // only the quiet photon thrusters push
            if (ship.Flight.ThrustDelivered < 0.005f) thrustTarget = 0f; // nothing fired (no propellant, no power, all too hot): silence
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
