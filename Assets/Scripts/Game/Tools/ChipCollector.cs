using UnityEngine;

/// <summary>
/// Collects chips into the cargo at the Grinder. A chip that comes into the grinder's harvest zone (or touches the face of the grinder just
/// behind it) is swallowed: its Mass goes into the ship's storage according to what it is made of, and it slides into the grinder and is gone.
/// Chips in the funnel in front of the zone (a few metres out, a little wider than the zone) are drawn gently toward its middle, so you
/// can sweep a spray of chips up by flying through it with the grinder first, without towing each one.
///
/// It works only while the grinder is built and has power, and only while the cargo has room: a chip that does not fit stays where it is.
/// Everything is measured in the ship's physics pose (the way the tractor does it), because the chips are bodies and the ship's drawn pose
/// is up to a step of travel from where its colliders are.
/// </summary>
public class ChipCollector : MonoBehaviour
{
    [Header("Pickup")]
    [Tooltip("How far outside the harvest zone's box a chip still counts as in it, in metres. It also covers the grinder's own face just behind the zone, where chips pile up.")]
    [SerializeField, Range(0f, 2f)] float pickupMargin = 0.7f;

    [Header("Suction")]
    [Tooltip("How far in front of the zone the funnel reaches, in metres. 0 turns the suction off: chips must be towed or pushed in.")]
    [SerializeField, Range(0f, 15f)] float suctionReach = 6f;
    [Tooltip("How much wider than the zone the funnel is on each side, in metres.")]
    [SerializeField, Range(0f, 5f)] float suctionSideMargin = 1.5f;
    [Tooltip("The speed chips are drawn in at, relative to the ship, in m/s.")]
    [SerializeField, Range(0.5f, 10f)] float suctionSpeed = 3f;
    [Tooltip("The strongest the pull is, in m/s squared.")]
    [SerializeField, Range(1f, 50f)] float suctionAcceleration = 12f;

    [Header("Sound")]
    [Tooltip("A soft click as a chip goes in. Empty: silent.")]
    [SerializeField] AudioClip pickupClip;
    [SerializeField, Range(0f, 1f)] float pickupVolume = 0.25f;
    [Tooltip("The least time between two clicks, in seconds, so a handful of chips going in together is one sound.")]
    [SerializeField, Min(0f)] float pickupGap = 0.07f;

    /// <summary>The Mass of chips collected since play started (for tests and readouts).</summary>
    public float TotalCollected { get; private set; }

    Grinder grinder;
    Rigidbody shipBody;
    AudioSource source;
    float lastClick = -10f;

    void Awake()
    {
        grinder = GetComponent<Grinder>();
        shipBody = GetComponent<Rigidbody>();
        var go = new GameObject("Chip pickup");
        go.transform.SetParent(transform, false);
        source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        ShipSound.Make3D(source);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ChipCollector.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        var all = ChipBody.All;
        if (all.Count == 0 || grinder == null || !grinder.enabled || !grinder.Powered || grinder.Sink == null || shipBody == null) return;
        Transform zone = grinder.HarvestZone;
        if (zone == null) return;
        IHarvestSink sink = grinder.Sink;

        // The zone's pose in the ship's physics frame (the grinder part can sit anywhere, turned any way).
        Quaternion rotation = shipBody.rotation;
        Quaternion zoneRotation = rotation * (Quaternion.Inverse(transform.rotation) * zone.rotation);
        Vector3 zonePosition = shipBody.position + rotation * transform.InverseTransformPoint(zone.position);
        Quaternion inverse = Quaternion.Inverse(zoneRotation);
        Vector3 half = zone.lossyScale * 0.5f;

        for (int i = all.Count - 1; i >= 0; i--)
        {
            ChipBody chip = all[i];
            if (chip == null || chip.Collected || chip.Body == null) continue;
            Vector3 local = inverse * (chip.Body.position - zonePosition); // x, y across the zone, z along its depth
            float grow = pickupMargin + chip.transform.localScale.x * 0.5f;

            bool across = Mathf.Abs(local.x) < half.x + grow && Mathf.Abs(local.y) < half.y + grow;
            if (across && local.z > -half.z - grow && local.z < half.z + grow)
            {
                if (sink.FreeCapacity >= chip.Mass) Collect(chip, sink, zone);
                continue;
            }

            if (suctionReach <= 0f || sink.IsFull || sink.FreeCapacity < chip.Mass) continue;
            bool funnel = Mathf.Abs(local.x) < half.x + suctionSideMargin && Mathf.Abs(local.y) < half.y + suctionSideMargin &&
                          local.z >= half.z && local.z < half.z + suctionReach;
            if (!funnel) continue;
            Vector3 toward = zonePosition - chip.Body.position;
            float distance = toward.magnitude;
            if (distance < 1e-3f) continue;
            Vector3 target = shipBody.GetPointVelocity(chip.Body.position) + toward / distance * Mathf.Min(suctionSpeed, distance * 2f);
            Vector3 accel = Vector3.ClampMagnitude((target - chip.Body.linearVelocity) * 4f, suctionAcceleration);
            chip.Body.AddForce(accel, ForceMode.Acceleration);
        }
    }

    Ship owner; // the ship this collector is on (for the harvest strip)

    void Collect(ChipBody chip, IHarvestSink sink, Transform zone)
    {
        CannonMakeup makeup = chip.Makeup;
        float taken = 0f;
        Vec3 from = shipBody != null ? transform.InverseTransformPoint(zone.position).ToVec3() : Vec3.Zero; // ship-local: the nearest bay with room takes it
        for (int k = 0; k < makeup.Count; k++)
        {
            float mass = chip.Mass * makeup.Share(k);
            float took = sink is IMatterStore store ? store.Deposit(makeup.Kind(k), mass, from) : sink.Deposit(makeup.Kind(k), mass);
            HarvestLog.Record(owner ??= GetComponentInParent<Ship>(), makeup.Kind(k), took); // the HUD's harvest strip
            taken += took;
        }
        TotalCollected += taken;
        chip.Swallow(zone);
        if (pickupClip != null && Time.time - lastClick >= pickupGap)
        {
            lastClick = Time.time;
            source.pitch = Random.Range(0.9f, 1.25f);
            source.PlayOneShot(pickupClip, pickupVolume);
        }
    }
}
