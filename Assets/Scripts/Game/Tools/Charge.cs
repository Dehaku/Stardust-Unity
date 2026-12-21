using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The feel numbers and sounds of the Charge launcher's blasts, set on the ChargeLauncher in the inspector (the blast code reads them from
/// ChargeBlast.Tuning). The pure numbers (radius, cost, fuse, knock) are in ChargeRules.
/// </summary>
[System.Serializable]
public class ChargeTuning
{
    [Tooltip("How fast the chips of a blast leave the surface, in m/s (a chip drifts at 0.5 to 1.4 times this, in a cone round the surface's normal).")]
    [Min(0f)] public float chipSpeed = 5f;
    [Tooltip("A multiplier on how hard a blast shoves the ship (ChargeRules.KnockSpeed: 8 m/s at the edge of a one block blast).")]
    [Min(0f)] public float knockScale = 1f;
    [Tooltip("A multiplier on the camera shake of a blast (ChargeRules.ShakeFor: 0.24 m at the edge of a one block blast).")]
    [Min(0f)] public float shakeScale = 1f;
    [Tooltip("A multiplier on the size and number of the flash, dust, sparks and shockwave of a blast.")]
    [Min(0.1f)] public float effectScale = 1f;
    [Tooltip("How far past the edge of a blast a ship part is still destroyed, in metres (ChargeRules.PartReach).")]
    [Min(0f)] public float partReach = ChargeRules.PartReach;
    [Tooltip("The volume of the beeps of a fuse, and how far they are heard (full volume close, silent at Beep Range).")]
    [Range(0f, 1f)] public float beepVolume = 0.7f;
    [Min(5f)] public float beepRange = 120f;

    [Header("Sound")]
    [Tooltip("The deep boom of a blast (heard in the world, fading with distance; the bigger the blast the lower it is pitched).")]
    public AudioClip boom;
    [Range(0f, 1f)] public float boomVolume = 1f;
    [Tooltip("The pitch of the boom of a one block blast; a bigger blast is lower still.")]
    [Range(0.3f, 1.5f)] public float boomPitch = 0.55f;
    [Tooltip("The thump of a charge leaving the launcher.")]
    public AudioClip launch;
    [Range(0f, 1f)] public float launchVolume = 0.8f;
    [Tooltip("The clunk of a charge sticking to a body.")]
    public AudioClip stick;
    [Range(0f, 1f)] public float stickVolume = 0.7f;
    [Tooltip("The click of a launcher with no explosive charge left (or too hot).")]
    public AudioClip dryClick;
}

/// <summary>
/// A charge launched by the Charge launcher: a visible canister that flies straight (at LaunchSpeed, plus the ship's own velocity) until it
/// meets a body, then sticks to it, parented to it so it rides along with the body whatever it does, and goes off ChargeRules.FuseSeconds
/// later. A lamp on it blinks and it beeps, faster as the time runs out. If the body can't be blasted yet (it is still generating, or edits are
/// being applied) it waits a few seconds, then fizzles. Charges whose blasts overlap go off together (ChargeBlast).
///
/// Floating origin: the charge is a root object while it flies (a shift moves it with everything else) and a child of its body once it has
/// stuck; it keeps no world position between frames, and a trail renderer is shifted by WorldOrigin.
/// </summary>
[DefaultExecutionOrder(5)]
public class Charge : MonoBehaviour
{
    public enum Stage { Flying, Stuck, Spent }

    [Tooltip("The lamp that lights with each beep (an emissive material on a child mesh).")]
    [SerializeField] Renderer lamp;
    [Tooltip("The light that blinks with the lamp.")]
    [SerializeField] Light blinkLight;
    [Tooltip("The trail it leaves in flight.")]
    [SerializeField] TrailRenderer trail;
    [Tooltip("The colour of the lamp when it is lit.")]
    [SerializeField, ColorUsage(false, true)] Color lampColour = new Color(1f, 0.25f, 0.1f) * 4f;
    [Tooltip("How long the lamp stays lit with each beep, in seconds (shorter when the beeps are closer than this).")]
    [SerializeField, Range(0.02f, 0.3f)] float blinkSeconds = 0.09f;

    static readonly List<Charge> armed = new List<Charge>();
    /// <summary>The charges that have stuck and are counting down.</summary>
    public static IReadOnlyList<Charge> Armed => armed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => armed.Clear();

    Vector3 velocity;
    Rigidbody shooter;
    float travelled;
    float fuse, nextBeep, lit, waited;
    AudioSource beeper;
    MaterialPropertyBlock block;
    Transform host;

    public Stage State { get; private set; }
    /// <summary>The launcher's block count (the blast scales with it).</summary>
    public int Blocks { get; private set; } = 1;
    /// <summary>The seed of the blast's shape (the same seed is the preview's).</summary>
    public ulong Seed { get; private set; }
    /// <summary>What it does when it goes off: a plain blast, a Vein charge or a Seam charge (VeinBlast).</summary>
    public ChargeKind Kind { get; private set; }
    /// <summary>The blast's radius before the body's voxels widen it, in metres.</summary>
    public float NominalRadius => ChargeRules.RadiusFor(Blocks);
    /// <summary>The body it stuck to, when that is an asteroid or other voxel body.</summary>
    public AsteroidBody HostBody { get; private set; }
    /// <summary>The transform it is parented to (null: it stuck to nothing it could ride on).</summary>
    public Transform Host => host;
    /// <summary>Seconds left on the fuse (the full fuse before it sticks).</summary>
    public float FuseLeft => fuse;
    /// <summary>The surface normal it stuck on, in the world (its own up).</summary>
    public Vector3 Normal => transform.up;

    /// <summary>
    /// Launches a charge from a muzzle: Velocity is its full speed in the world (the ship's own plus the launch speed), Shooter the ship's body
    /// (the flight looks through it). Prefab may be null (then a plain ball is made).
    /// </summary>
    public static Charge Launch(Charge prefab, Vector3 position, Vector3 velocity, Rigidbody shooter, int blocks, ulong seed, ChargeKind kind = ChargeKind.Blast)
    {
        // The canister's long axis is its Y: it flies point first, and stands on the surface it sticks to.
        Quaternion facing = Quaternion.FromToRotation(Vector3.up, velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.forward);
        Charge charge = prefab != null ? Instantiate(prefab, position, facing) : Plain(position, facing);
        charge.velocity = velocity;
        charge.shooter = shooter;
        charge.Blocks = Mathf.Max(1, blocks);
        charge.Seed = seed;
        charge.Kind = kind;
        if (kind != ChargeKind.Blast) charge.Tint(kind == ChargeKind.Vein ? new Color(0.35f, 0.85f, 0.45f) : new Color(0.55f, 0.45f, 1f));
        charge.fuse = ChargeRules.FuseSeconds;
        charge.transform.localScale = Vector3.one * Mathf.Pow(charge.Blocks, 1f / 3f);
        if (charge.trail != null) { charge.trail.Clear(); charge.trail.widthMultiplier *= Mathf.Pow(charge.Blocks, 1f / 3f); }
        return charge;
    }

    static Charge Plain(Vector3 position, Quaternion rotation)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Charge";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetPositionAndRotation(position, rotation);
        go.transform.localScale = Vector3.one * 0.4f;
        return go.AddComponent<Charge>();
    }

    void Awake()
    {
        block = new MaterialPropertyBlock();
        beeper = gameObject.AddComponent<AudioSource>();
        beeper.playOnAwake = false;
        beeper.spatialBlend = 1f;
        beeper.rolloffMode = AudioRolloffMode.Logarithmic;
        beeper.minDistance = 6f;
        beeper.maxDistance = 200f;
        beeper.dopplerLevel = 0f;
        SetLamp(false);
    }

    void OnDestroy() => armed.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (State == Stage.Flying) Fly(dt);
        else if (State == Stage.Stuck) CountDown(dt);
    }

    void Fly(float dt)
    {
        Vector3 from = transform.position;
        Vector3 step = velocity * dt;
        float length = step.magnitude;
        if (length < 1e-5f) return;

        if (BodyRaycast.Raycast(new Ray(from, step / length), length, shooter, out BodyHit hit))
        {
            Stick(hit, step / length);
            return;
        }
        transform.position = from + step;
        travelled += length;
        if (travelled >= ChargeRules.FlightRange) Destroy(gameObject); // lost in the dark
    }

    void Stick(BodyHit hit, Vector3 direction)
    {
        Vector3 normal = hit.normal.sqrMagnitude > 1e-6f ? hit.normal.normalized : -direction;
        if (Vector3.Dot(normal, direction) > 0f) normal = -normal; // the surface faces the way it came from
        host = hit.body != null ? hit.body.transform : hit.rigidbody != null ? hit.rigidbody.transform : hit.collider != null ? hit.collider.transform : null;
        HostBody = hit.body;
        transform.SetPositionAndRotation(hit.point + normal * 0.02f, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        if (host != null) transform.SetParent(host, true);
        State = Stage.Stuck;
        velocity = Vector3.zero;
        if (trail != null) trail.emitting = false;
        armed.Add(this);
        nextBeep = 0.35f;
        ChargeFx.PlayAt(ChargeBlast.Tuning.stick, transform.position, ChargeBlast.Tuning.stickVolume, Random.Range(0.9f, 1.1f), 20f, 200f);
    }

    void CountDown(float dt)
    {
        fuse -= dt;
        if (lit > 0f)
        {
            lit -= dt;
            if (lit <= 0f) SetLamp(false);
        }

        if (fuse > 0f)
        {
            nextBeep -= dt;
            if (nextBeep <= 0f)
            {
                float interval = ChargeRules.BeepInterval(fuse);
                nextBeep = interval;
                Beep(interval);
            }
            return;
        }

        // The fuse is out. A body that is still being edited has to settle first.
        fuse = 0f;
        SetLamp(true);
        if (ChargeBlast.TryDetonate(this)) return;
        waited += dt;
        if (waited >= ChargeRules.SettleWaitSeconds) ChargeBlast.Fizzle(this);
    }

    void Beep(float interval)
    {
        float closeness = 1f - Mathf.Clamp01(fuse / ChargeRules.FuseSeconds);
        beeper.pitch = Mathf.Lerp(0.9f, 1.9f, closeness);
        beeper.volume = ChargeBlast.Tuning.beepVolume;
        beeper.maxDistance = ChargeBlast.Tuning.beepRange;
        beeper.PlayOneShot(ChargeFx.Beep());
        lit = Mathf.Min(blinkSeconds, interval * 0.6f);
        SetLamp(true);
    }

    void SetLamp(bool on)
    {
        if (blinkLight != null) blinkLight.enabled = on;
        if (lamp == null) return;
        block ??= new MaterialPropertyBlock();
        lamp.GetPropertyBlock(block);
        block.SetColor("_EmissionColor", on ? lampColour : Color.black);
        lamp.SetPropertyBlock(block);
    }

    /// <summary>Paints the canister (a Vein charge is green, a Seam charge violet), leaving the lamp alone.</summary>
    void Tint(Color colour)
    {
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", colour);
        tint.SetColor("_Color", colour);
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (r != lamp && !(r is TrailRenderer) && r.name == "Canister") r.SetPropertyBlock(tint);
    }

    /// <summary>Removes the charge (its blast has happened, or it fizzled).</summary>
    public void Spend()
    {
        State = Stage.Spent;
        armed.Remove(this);
        Destroy(gameObject);
    }
}
