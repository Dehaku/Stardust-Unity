using System.Collections.Generic;
using System.Text;
using Fraktalia.VoxelGen;
using TMPro;
using UnityEngine;

/// <summary>
/// Prototype grinder (IDEAS.md / PARTS.md). Rock inside the harvest zone is taken in bites: each cubic metre of
/// visible rock gives up Mass per second equal to the tier (a full voxel lasts 10 / tier seconds whatever its size)
/// times the grinder's rate multiplier, but the hold fills in steps: a bite every ~0.5 s (up to 1 s with a slow drum)
/// carries what that time's rate gives (GrinderRules), with sparks, a small camera kick and a pulse in the grinder's
/// loop sound. The Mass is split between the kinds of matter in the body's palette by the voxel's shares.
///
/// The drum (DrumSpeed 0..1) spins up over 15 s while rock is in the zone and stops in 3 s when it isn't, the part is
/// off or it jams. The rate scales with it: at full speed, with the body held still (welded by clamps or latched by a
/// tractor, see BodyHolds), it is 3x the old rate; a body that isn't held gets 20% of that; a body moving faster than
/// 1.5 m/s against the grinder jams it and nothing is taken. Contact speed comes from Rigidbody velocities.
///
/// Only density above the surface level counts as Mass: that's what the mesh and the collider are built
/// from. Density below it keeps melting at the same pace (so the hull shrinks smoothly) but gives nothing.
///
/// Size follows the tier rule in IDEAS.md: 5 blocks wide at tier 1, 2 more per tier (23 at tier 10).
/// The harvest zone is as wide as the grinder and Zone Depth blocks deep.
/// </summary>
public class Grinder : MonoBehaviour, IPartPanelSource
{
    [Header("Grinder")]
    [Tooltip("Sets the size (5 wide at tier 1, +2 per tier) and the speed: each cubic metre of rock in the zone gives up this much Mass per second.")]
    [SerializeField, Range(1, 10)] int tier = 1;
    [Tooltip("Seconds between zone checks (is a body touching, is it held, how fast does it move). The harvest itself comes in bites (GrinderRules.BiteSeconds).")]
    [SerializeField, Range(0.05f, 1f)] float stepInterval = 0.2f;
    [Tooltip("Depth of the harvest zone in front of the grinder, in blocks (metres).")]
    [SerializeField, Range(1f, 4f)] float zoneDepth = 2f;

    [Tooltip("On: the grinder sets the Rigidbody's Mass from its size (a solid cube, 10 per block), as the prototype does. Off: whoever owns the ship's Mass (the ship's parts) sets it.")]
    [SerializeField] bool setsMass = true;

    [Header("Parts (resized by tier)")]
    [Tooltip("The harvest zone: a unit cube scaled to the zone size. Its blue +Z axis points away from the grinder.")]
    [SerializeField] Transform harvestZone;
    [SerializeField] Transform body;
    [SerializeField] Transform trimTop, trimBottom, trimLeft, trimRight;

    [Header("Work area")]
    [Tooltip("When a body touches the zone but no rock shows inside it, melt its nearest rock voxels instead. Toggled with N while piloting.")]
    [SerializeField] bool nearestFallback = true;
    [Tooltip("How far in front of the zone ColliderBaker keeps bodies' collider pieces switched on (the tractor holds a body against the face), in metres.")]
    [SerializeField, Range(0f, 10f), UnityEngine.Serialization.FormerlySerializedAs("feedReach")] float workReach = 3f;

    [Header("Readout")]
    [SerializeField] TMP_Text readout;
    [SerializeField] Renderer zoneRenderer;
    [Tooltip("The original look's objects (the block and its trim), hidden while the new look is shown.")]
    [SerializeField] GameObject[] originalLook;
    [Tooltip("The new look (made by Stardust/Build New Part Looks), modelled 5 m wide.")]
    [SerializeField] Transform newLook;
    [Tooltip("The new look's hot throat: glows like the original's face strip.")]
    [SerializeField] Renderer newZone;
    [SerializeField] Color zoneIdleColor = new Color(1f, 0.45f, 0.1f, 0.08f);
    [SerializeField] Color zoneGrindingColor = new Color(1f, 0.55f, 0.1f, 0.35f);

    [Header("Composition readout")]
    [Tooltip("Text beside the grinder listing what the body being ground is made of.")]
    [SerializeField] TMP_Text compositionReadout;
    [Tooltip("Composition readout updates per second. Lower is cheaper; the numbers come from the body's ledger, so even 30 is light.")]
    [SerializeField, Range(0.5f, 30f)] float compositionTickRate = 4f;
    [Tooltip("Seconds the composition stays up after grinding stops.")]
    [SerializeField, Range(0f, 10f)] float compositionLinger = 3f;

    const int SurfaceLevel = AsteroidBody.SurfaceLevel;
    const float FullVoxelSecondsAtTier1 = 10f; // 10 Mass per m³ melting at 1 Mass per m³ per second
    const float RateWindow = 2f;               // seconds the Mass/s readout averages over
    const float BlockMass = 10f;               // Mass of one 1 m block of grinder, for the Rigidbody
    const float BehindFace = 0.5f;             // metres behind the zone (into the grinder's face) that still get ground
    const float TouchMargin = 0.25f;          // metres around the zone a collider may be and still count as touching it
    const float FallbackDepth = 0.25f;        // metres of rock across the zone's face the fallback melts as, per the normal rate
    const float FallbackHold = 0.5f;          // seconds after rock last showed in the zone during which a body gets no fallback

    readonly float[] harvested = new float[ShipStorage.MatterCount]; // indexed by Matter
    readonly float[] delivered = new float[ShipStorage.MatterCount]; // how much of harvested the sink has been given
    IHarvestSink sink;
    readonly float[] shareScratch = new float[AsteroidOres.MaxSlots];
    readonly float[] takenPerSlot = new float[AsteroidOres.MaxSlots];
    readonly List<int> compositionOrder = new List<int>();
    readonly StringBuilder compositionText = new StringBuilder(512);
    readonly Queue<(float time, float mass)> recent = new Queue<(float, float)>();
    readonly Dictionary<VoxelGenerator, float> pendingTime = new Dictionary<VoxelGenerator, float>();
    // One list for every grinder, rebuilt at most once a second (a scene search per grinder per second added up with many ships).
    static readonly List<VoxelGenerator> generators = new List<VoxelGenerator>();
    static float generatorStamp = -100f;
    static readonly List<Grinder> allGrinders = new List<Grinder>();
    /// <summary>Every enabled grinder (VoxelLod counts them as viewers).</summary>
    public static IReadOnlyList<Grinder> All => allGrinders;
    readonly List<Vector3> zoneVoxels = new List<Vector3>();
    readonly List<float> zoneShares = new List<float>();
    readonly List<(float distance, Vector3 centre)> nearest = new List<(float, Vector3)>();
    readonly List<(VoxelGenerator generator, float time)> fallbackChunks = new List<(VoxelGenerator, float)>();
    readonly Dictionary<Object, float> unpaid = new Dictionary<Object, float>(); // body -> visible Mass melted off it less what its sample points were worth (see MeltZone)
    readonly float[] goneScratch = new float[AsteroidOres.MaxSlots];
    readonly Dictionary<Object, float> rockSeen = new Dictionary<Object, float>(); // body (or loose chunk) -> when rock last showed in the zone
    readonly List<Object> staleKeys = new List<Object>();
    const int MaxPointsPerAxis = 32;          // most sample points along each zone axis (see MeltZone)
    // MeltZone's corner cache, in the chunk's voxel indices: density (-1 = not read yet, NaN = can't be read now), the
    // density to melt, and the ore mix.
    float[] cornerDensity = new float[0], cornerRemove = new float[0], cornerOre = new float[0];
    bool[] cornerOreRead = new bool[0];
    readonly float[] pointWeight = new float[8];
    readonly int[] pointCorner = new int[8];
    readonly Vector3Int[] pointCoord = new Vector3Int[8];
    VoxelGenerator readChunk;
    AsteroidBody readOwner;
    int readWidth, readDepth;
    float readVoxelSize, zoneRockVolume, rockFill;
    readonly Collider[] touchOverlaps = new Collider[64];
    bool meltChanged;
    Vector3 meltMin, meltMax;
    float lastFallbackTime = -100f;
    /// <summary>Grinding steps that used the nearest-voxel fallback (since play started).</summary>
    public int FallbackSteps { get; private set; }
    readonly StringBuilder text = new StringBuilder(256);

    float probeTimer, biteTimer, drumSeconds, glow, compositionTimer, lastGrindTime = -100f;
    float contactUntil = -1f;
    bool contactNow;
    GrindState contactState = GrindState.Held, stateNow = GrindState.Held;
    Rigidbody moverMine;
    ParticleSystem sparks;
    Color dust;
    float dustReadAt = -1f;
    const float ContactHold = 0.5f;            // seconds a contact counts after it was last seen
    const float IdleBiteSeconds = 1f;          // with no contact, a check (a bite of nothing) this often notices rock the colliders miss
    const string LooseWarning = "Body not held: grinding at 20%. Hold it with clamps or the tractor beam.";
    const string MovingWarning = "Body sliding against the grinder: grinding at 20%. Hold it still.";
    const string JamWarning = "Grinder jammed: the body is moving too fast";
    int voxelsInZone, appliedTier = -1;
    string currentTarget;
    AsteroidBody compositionBody;
    MaterialPropertyBlock zoneBlock;
    Rigidbody ownBody;

    /// <summary>
    /// Whether the grinder has electricity to work. On by default; a ship's power system (ShipPower) sets it each physics step. Off: it
    /// harvests nothing (it still notices a body in its zone, so the power system knows it wants to run).
    /// </summary>
    public bool Powered { get; set; } = true;
    /// <summary>True while a body is within the harvest zone's reach (as of the last step): the grinder is, or would be, working.</summary>
    public bool BodyInZone { get; private set; }
    /// <summary>The drum's speed, 0 (stopped) to 1 (full). The harvest rate scales with it; it climbs over 15 s while rock is in the zone.</summary>
    public float DrumSpeed { get; private set; }
    /// <summary>Sets the drum turning at a speed (0 to 1) at once: a menu scene opens on a grinder already at work. With no rock in the zone it runs down as usual.</summary>
    public void StartDrum(float speed) => DrumSpeed = Mathf.Clamp01(speed);
    /// <summary>1 right after a bite, falling to 0 over a quarter second: the grinder's loop sound pulses with it.</summary>
    public float BitePulse { get; private set; }
    /// <summary>The state of the body in contact: held still, loose (not held, or still moving) or jammed (too fast). Held when nothing touches.</summary>
    public GrindState ContactState => Time.time < contactUntil ? contactState : GrindState.Held;
    /// <summary>
    /// The on-screen warning while this grinder works a body that is not held (or jams), else null. The strings are constants: no garbage.
    /// </summary>
    public string HudWarning
    {
        get
        {
            if (!enabled || !SwitchedOn || !Powered || Time.time >= contactUntil) return null;
            return contactState == GrindState.Jammed ? JamWarning : contactState == GrindState.Loose ? LooseWarning : contactState == GrindState.Moving ? MovingWarning : null;
        }
    }
    /// <summary>
    /// True while the grinder is really harvesting: it took Mass in a step in the last WorkHold seconds. The ship's power draw, heat, sound and
    /// glow follow this, not BodyInZone (rock in reach but nothing to take: out of the zone, the cargo full, nothing but air). While unpowered
    /// with a body in the zone it stays as it was, so a brown-out doesn't flicker the draw on and off.
    /// </summary>
    public bool Working => enabled && SwitchedOn && Time.time < workUntil;
    /// <summary>The grinder part's On/Off switch (the ship's power system sets it each step). Off: it harvests nothing and is not working.</summary>
    public bool SwitchedOn { get; set; } = true;
    /// <summary>How long Working lasts after the last Mass taken, in seconds.</summary>
    public const float WorkHold = 0.3f;
    float workUntil = -1f;

    /// <summary>Whether the grinder sets the Rigidbody's Mass itself (the default). Off when the ship's parts own it.</summary>
    public bool SetsMass { get => setsMass; set => setsMass = value; }
    public int Tier { get => tier; set { tier = Mathf.Clamp(value, 1, 10); ApplyTierSize(); } }
    /// <summary>Width in blocks (metres): 5 at tier 1, +2 per tier.</summary>
    public int Width => WidthForTier(tier);
    public static int WidthForTier(int t) => 5 + 2 * (Mathf.Clamp(t, 1, 10) - 1);
    public float Harvested(Matter matter) => harvested[(int)matter];
    public float TotalHarvested { get { float t = 0f; foreach (float h in harvested) t += h; return t; } }
    public float Rate { get; private set; }

    /// <summary>Where on the ship (ship-local metres) what it harvests comes in: the grinder part's centre. A hold with several bays fills the nearest first.</summary>
    public Vec3 SinkFrom { get; set; }

    /// <summary>
    /// Optional: where harvested matter goes (the ship's storage). With one, each step first asks how much room it has
    /// and melts only what fits (nothing once it's full), then hands over the matter it took. Null: as before, matter
    /// just adds up in the totals. Setting it doesn't pass on anything harvested earlier.
    /// </summary>
    public IHarvestSink Sink
    {
        get => sink;
        set { sink = value; System.Array.Copy(harvested, delivered, harvested.Length); }
    }

    [ContextMenu("Reset Totals")]
    public void ResetTotals()
    {
        System.Array.Clear(harvested, 0, harvested.Length);
        System.Array.Clear(delivered, 0, delivered.Length);
        recent.Clear();
    }

    void OnEnable() { if (!allGrinders.Contains(this)) allGrinders.Add(this); }
    void OnDisable() { allGrinders.Remove(this); DrumSpeed = 0f; drumSeconds = 0f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { allGrinders.Clear(); generators.Clear(); generatorStamp = -100f; sparkMaterial = null; }

    /// <summary>Lists the chunks of every body once a second, for all grinders together (the bodies' own registry; a scene with none falls back to a search).</summary>
    static void RefreshGenerators()
    {
        if (generatorStamp <= Time.time && Time.time - generatorStamp < 1f) return;
        generatorStamp = Time.time;
        generators.Clear();
        if (AsteroidBody.All.Count > 0)
        {
            foreach (AsteroidBody body in AsteroidBody.All)
                if (body != null) foreach (VoxelGenerator chunk in body.Chunks) if (chunk != null) generators.Add(chunk);
        }
        else generators.AddRange(FindObjectsByType<VoxelGenerator>());
    }

    void Awake()
    {
        ownBody = GetComponent<Rigidbody>();
        ApplyTierSize();
        // The signs over the drum are saved in the scene with TextMeshPro's default font: they get the UI's.
        TMP_FontAsset font = UiSkin.Font(UiWeight.Bold);
        if (font == null) return;
        if (readout != null) readout.font = font;
        if (compositionReadout != null) compositionReadout.font = font;
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        // Resizing transforms from OnValidate directly upsets Unity; do it right after.
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) ApplyTierSize(); };
#endif
    }

    /// <summary>Scales the body, zone and trim to the tier's width and (unless Sets Mass is off) sets the Rigidbody's mass.</summary>
    public void ApplyTierSize()
    {
        float w = Width;
        appliedTier = tier;
        if (body != null) body.localScale = Vector3.one * w;
        if (newLook != null) newLook.localScale = Vector3.one * (w / 5f);
        if (harvestZone != null)
        {
            harvestZone.localScale = new Vector3(w, w, zoneDepth);
            harvestZone.localPosition = new Vector3(0f, 0f, (w + zoneDepth) * 0.5f);
        }
        float half = w * 0.5f, front = w * 0.5f - 0.05f;
        SetTrim(trimTop, new Vector3(0f, half, front), new Vector3(w + 0.3f, 0.3f, 0.3f));
        SetTrim(trimBottom, new Vector3(0f, -half, front), new Vector3(w + 0.3f, 0.3f, 0.3f));
        SetTrim(trimLeft, new Vector3(-half, 0f, front), new Vector3(0.3f, w + 0.3f, 0.3f));
        SetTrim(trimRight, new Vector3(half, 0f, front), new Vector3(0.3f, w + 0.3f, 0.3f));
        if (readout != null)
        {
            readout.transform.localPosition = new Vector3(0f, half + 3f + w * 0.1f, 0f);
            readout.fontSize = 5f * Mathf.Max(1f, w / 5f * 0.6f + 0.4f);
            readout.rectTransform.sizeDelta = new Vector2(5.5f, 4f) * (readout.fontSize / 5f);
        }
        if (compositionReadout != null)
        {
            // Beside the grinder's right edge, a little forward so it isn't hidden by the body.
            float size = Mathf.Max(1f, w / 5f * 0.6f + 0.4f);
            compositionReadout.fontSize = 4f * size;
            compositionReadout.rectTransform.sizeDelta = new Vector2(7f, 8f) * size;
            compositionReadout.transform.localPosition = new Vector3(half + 1f + 3.5f * size, 0f, half);
        }
        Rigidbody rb = ownBody != null ? ownBody : GetComponent<Rigidbody>();
        if (setsMass && rb != null) rb.mass = w * w * w * BlockMass;
    }

    /// <summary>Draws the grinder with its original look or the new one (PartLooks; GrinderShredder changes the shafts itself).</summary>
    public void ShowLook(bool original)
    {
        if (newLook == null) return;
        newLook.gameObject.SetActive(!original);
        if (originalLook != null) foreach (GameObject g in originalLook) if (g != null) g.SetActive(original);
    }

    static void SetTrim(Transform t, Vector3 position, Vector3 scale)
    {
        if (t == null) return;
        t.localPosition = position;
        t.localScale = scale;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Grinder.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (harvestZone == null) return;
        if (appliedTier != tier || !Mathf.Approximately(harvestZone.localScale.z, zoneDepth)) ApplyTierSize();

        RefreshGenerators();

        float dt = Time.deltaTime;
        probeTimer += dt;
        biteTimer += dt;

        // The drum climbs while rock is in the zone and the part works, and stops quickly otherwise (or when jammed).
        bool spinning = SwitchedOn && Powered && Time.time < contactUntil && contactState != GrindState.Jammed;
        DrumSpeed = GrinderRules.DrumStep(DrumSpeed, spinning, dt);
        if (spinning) drumSeconds = Mathf.Min(drumSeconds + dt * DrumSpeed, GrinderRules.MaxBiteSeconds);
        else if (DrumSpeed <= 0f) drumSeconds = 0f;
        BitePulse = Mathf.MoveTowards(BitePulse, 0f, dt * 4f);

        if (biteTimer >= (spinning ? GrinderRules.BiteInterval(DrumSpeed) : IdleBiteSeconds))
        {
            Step(true, drumSeconds);
            biteTimer = 0f;
            probeTimer = 0f;
            drumSeconds = 0f;
        }
        else if (probeTimer >= stepInterval)
        {
            Step(false, 0f);
            probeTimer = 0f;
        }

        UpdateVisuals();
    }

    /// <summary>The state of a body against this grinder: held (clamped or tethered) and how fast it moves against the zone.</summary>
    GrindState StateOf(AsteroidBody b)
    {
        bool held = BodyHolds.IsHeld(b);
        Rigidbody theirs = b != null ? BodyHolds.Mover(b.transform) : null;
        Vector3 p = harvestZone.position;
        Vector3 va = moverMine != null ? moverMine.GetPointVelocity(p) : Vector3.zero;
        Vector3 vb = theirs != null ? theirs.GetPointVelocity(p) : Vector3.zero;
        return GrinderRules.StateOf(held, (va - vb).magnitude);
    }

    void NoteContact(GrindState state)
    {
        contactNow = true;
        if (state > stateNow || !contactSeen) stateNow = state;
        contactSeen = true;
    }
    bool contactSeen;

    /// <summary>
    /// One check of the zone. A bite (every ~0.5 s) harvests: DrumSeconds is the drum speed integrated since the last bite, so the Mass is the
    /// rate's total over that time, only lumped. Other steps only look: is a body touching, is it held, how fast does it move.
    /// </summary>
    void Step(bool bite, float elapsed)
    {
        float stepMass = 0f;
        int voxels = 0;
        string target = null;
        if (bite) zoneRockVolume = 0f;
        BodyInZone = false;
        contactNow = false;
        contactSeen = false;
        stateNow = GrindState.Held;
        moverMine = BodyHolds.Mover(transform);
        // (a step that returns early leaves contactUntil to run out)

        // Switched Off it does nothing at all (and notices no body).
        if (!SwitchedOn)
        {
            workUntil = -1f;
            pendingTime.Clear();
            fallbackChunks.Clear();
            voxelsInZone = 0;
            rockFill = 0f;
            currentTarget = null;
            return;
        }

        // Without power it harvests nothing, and carries no time over (it doesn't catch up when the power returns).
        if (!Powered)
        {
            foreach (VoxelGenerator generator in generators)
                if (generator != null && NearZone(generator)) { BodyInZone = true; break; }
            if (BodyInZone && Working) workUntil = Time.time + WorkHold;
            pendingTime.Clear();
            fallbackChunks.Clear();
            voxelsInZone = 0;
            rockFill = 0f;
            currentTarget = null;
            return;
        }

        // With a sink, the Mass it has room for caps the step. A second of grinding gives at most the zone's volume
        // (with the strip behind it) x tier in Mass (the zone full of rock), and Mass and melting both scale with the
        // time, so a step is given only as many seconds as fit. A full sink stops the grinding altogether.
        float room = float.PositiveInfinity, massPerSecond = 1f;
        if (sink != null)
        {
            room = sink.IsFull ? 0f : sink.FreeCapacity;
            Vector3 zone = harvestZone.lossyScale;
            massPerSecond = Mathf.Max(1e-3f, zone.x * zone.y * (zone.z + BehindFace) * tier);
            if (room <= 0f)
            {
                pendingTime.Clear();
                fallbackChunks.Clear();
                voxelsInZone = 0;
                rockFill = 0f;
                currentTarget = null;
                return;
            }
        }

        foreach (VoxelGenerator generator in generators)
        {
            if (generator == null) continue;
            if (!NearZone(generator)) { pendingTime.Remove(generator); continue; }
            BodyInZone = true;

            AsteroidBody owningBody = generator.GetComponentInParent<AsteroidBody>();
            GrindState state = StateOf(owningBody);
            if (!bite || state == GrindState.Jammed)
            {
                // Only looking (or jammed: nothing is taken, and the time doesn't carry over).
                if (state == GrindState.Jammed) pendingTime.Remove(generator);
                if (Touching(generator)) NoteContact(state);
                continue;
            }

            pendingTime.TryGetValue(generator, out float time);
            time = Mathf.Min(time + elapsed * GrinderRules.ShareOf(state) * GrinderRules.FullDrumMultiplier * AnchorFactor, GrinderRules.MaxBiteSeconds);

            // Wait while Voxelica still has edits queued (ours included), so we never read a value
            // we've already taken from. The time carries over to the next step.
            if (!generator.IsInitialized || generator.Locked || generator.VoxelTreeDirty || generator.Data == null)
            {
                pendingTime[generator] = time;
                continue;
            }
            // A moon's or planet's rock gets finer voxels where the face bites it (LocalDetail); the time carries over until they are in.
            if (Touching(generator) && !LocalDetail.Prepare(owningBody, harvestZone.position, harvestZone.lossyScale.magnitude * 0.5f))
            {
                pendingTime[generator] = time;
                NoteContact(state);
                continue;
            }
            pendingTime[generator] = 0f;

            float mass = HarvestFrom(generator, Allowed(time), false, out int count, out bool rockShows);
            if (rockShows) rockSeen[BodyKey(generator)] = Time.time;
            else if (nearestFallback) fallbackChunks.Add((generator, time));
            if (rockShows || count > 0 || mass > 0f) NoteContact(state);
            Tally(generator, mass, count);
        }
        if (!bite)
        {
            fallbackChunks.Clear();
            FinishStep();
            return;
        }

        // The fallback, for chunks touching the zone of bodies with no rock showing in it. Decided per body, not per
        // chunk: with the zone by a chunk border, the chunk across it touches the zone but shows none of the rock the
        // other is being ground for, and melting its nearest voxels as well took ~8% extra (5 m voxels).
        foreach (var (generator, time) in fallbackChunks)
        {
            if (rockSeen.TryGetValue(BodyKey(generator), out float seen) && Time.time - seen < FallbackHold) continue;
            if (room <= 0f) break;
            float mass = HarvestFrom(generator, Allowed(time), true, out int count, out _);
            if (count > 0 || mass > 0f || Time.time - lastFallbackTime < 0.05f) NoteContact(StateOf(generator.GetComponentInParent<AsteroidBody>()));
            Tally(generator, mass, count);
        }
        fallbackChunks.Clear();
        if (rockSeen.Count > 32)
        {
            foreach (var entry in rockSeen) if (entry.Key == null || Time.time - entry.Value > FallbackHold) staleKeys.Add(entry.Key);
            foreach (Object key in staleKeys) rockSeen.Remove(key);
            staleKeys.Clear();
        }

        void Tally(VoxelGenerator generator, float mass, int count)
        {
            voxels += count;
            if ((count > 0 || mass > 0f) && target == null)
            {
                target = BodyName(generator);
                compositionBody = generator.GetComponentInParent<AsteroidBody>();
                lastGrindTime = Time.time;
            }
            stepMass += mass;
            room -= mass;
        }

        // Seconds of grinding a generator may use this step: all of them, or fewer if the sink has less room than that gives.
        float Allowed(float seconds) => sink == null ? seconds : Mathf.Min(seconds, Mathf.Max(0f, room) / massPerSecond);

        voxelsInZone = voxels;
        Vector3 zoneScale = harvestZone.lossyScale;
        rockFill = Mathf.Clamp01(zoneRockVolume / Mathf.Max(1e-3f, zoneScale.x * zoneScale.y * (zoneScale.z + BehindFace)));
        currentTarget = target;
        if (stepMass > 0f)
        {
            recent.Enqueue((Time.time, stepMass));
            workUntil = Time.time + WorkHold + GrinderRules.BiteInterval(DrumSpeed); // bites are spaced out: it works between them
            OnBite(stepMass);
        }
        FinishStep();
        if (sink != null) Deliver();
    }

    /// <summary>Keeps the contact the step saw alive for a moment; the drum and the warning follow it.</summary>
    void FinishStep()
    {
        if (!contactNow) return;
        contactUntil = Time.time + ContactHold;
        contactState = stateNow;
    }

    // ------------------------------------------------------------------ the bite's show

    const float KickStrength = 0.03f;          // camera kick (metres) at full drum speed, only felt near the camera
    const float KickSeconds = 0.1f;
    const int SparksMin = 10, SparksMax = 32;  // particles a bite throws, by drum speed
    static Material sparkMaterial;

    /// <summary>A bite: a burst of sparks at the face, a small kick near the camera, a pulse for the loop sound.</summary>
    void OnBite(float mass)
    {
        BitePulse = 1f;
        Vector3 face = harvestZone.position - harvestZone.forward * (harvestZone.lossyScale.z * 0.5f);
        CameraShake.KickFrom(face, KickStrength * (0.4f + 0.6f * DrumSpeed), KickSeconds, 6f, 30f);
        Smoke(face);
        if (sparks == null) sparks = MakeSparks();
        if (sparks == null) return;
        // The system is local to the ship (any floating origin shift moves it with the ship); the burst is placed ship-locally.
        sparks.transform.localPosition = transform.InverseTransformPoint(face);
        sparks.transform.localRotation = Quaternion.Inverse(transform.rotation) * harvestZone.rotation;
        ParticleSystem.ShapeModule shape = sparks.shape;
        shape.scale = new Vector3(harvestZone.lossyScale.x * 0.8f, harvestZone.lossyScale.y * 0.8f, 0.2f);
        sparks.Emit(Mathf.RoundToInt(Mathf.Lerp(SparksMin, SparksMax, DrumSpeed)));
    }

    /// <summary>Ground rock blown out round the edge of the mouth, in the rock's own colour, with every bite.</summary>
    void Smoke(Vector3 face)
    {
        if (Time.time >= dustReadAt) { dustReadAt = Time.time + 1f; dust = DigSmoke.Of(compositionBody, face + harvestZone.forward * 0.5f); }
        float wide = harvestZone.lossyScale.x, tall = harvestZone.lossyScale.y;
        Vector3 right = harvestZone.right, up = harvestZone.up, ahead = harvestZone.forward;
        Vector3 drift = ownBody != null ? ownBody.linearVelocity : Vector3.zero;
        int puffs = Mathf.RoundToInt(Mathf.Lerp(5f, 10f, DrumSpeed) * Mathf.Sqrt(wide / 5f));
        for (int i = 0; i < puffs; i++)
        {
            float along = Random.Range(-0.5f, 0.5f), side = Random.value < 0.5f ? -1f : 1f;
            bool level = Random.value < 0.5f;
            Vector3 outward = (level ? up : right) * side;
            Vector3 at = face + ahead * Random.Range(0f, 1f) + outward * ((level ? tall : wide) * 0.5f) + (level ? right * (along * wide) : up * (along * tall));
            DigSmoke.Puff(1, at, outward, 0.3f, 2.5f, 0.9f * Mathf.Sqrt(wide / 5f), dust, 0.7f, drift);
        }
    }

    ParticleSystem MakeSparks()
    {
        var go = new GameObject("Bite sparks");
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 160;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.4f, 0.1f));
        main.gravityModifier = 0f;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false; // bursts come from Emit
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.3f), 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = SparkMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 2f;
        renderer.velocityScale = 0.05f;
        ps.Play();
        return ps;
    }

    static Material SparkMaterial()
    {
        if (sparkMaterial != null) return sparkMaterial;
        foreach (string name in new[] { "Universal Render Pipeline/Particles/Unlit", "Sprites/Default", "Particles/Standard Unlit" })
        {
            Shader shader = Shader.Find(name);
            if (shader == null) continue;
            sparkMaterial = new Material(shader) { name = "Grinder sparks", hideFlags = HideFlags.DontSave };
            if (sparkMaterial.HasProperty("_Surface")) { sparkMaterial.SetFloat("_Surface", 1f); sparkMaterial.SetFloat("_Blend", 2f); sparkMaterial.renderQueue = 3000; } // transparent, additive
            return sparkMaterial;
        }
        return null;
    }

    /// <summary>Hands the sink what was harvested since the last step, per kind of matter.</summary>
    Ship owner; // the ship this grinder is on (for the harvest strip)

    void Deliver()
    {
        for (int i = 0; i < harvested.Length; i++)
        {
            float delta = harvested[i] - delivered[i];
            if (delta <= 0f) continue;
            float taken = sink is IMatterStore store ? store.Deposit((Matter)i, delta, SinkFrom) : sink.Deposit((Matter)i, delta);
            if (owner == null) owner = GetComponentInParent<Ship>();
            HarvestLog.RecordGround(owner, (Matter)i, taken); // the HUD's harvest strip
            delivered[i] = harvested[i];
        }
    }

    static Object BodyKey(VoxelGenerator generator)
    {
        AsteroidBody body = generator.GetComponentInParent<AsteroidBody>();
        return body != null ? body : generator;
    }

    bool NearZone(VoxelGenerator generator)
    {
        Transform t = generator.transform;
        float scale = t.lossyScale.x;
        Vector3 centre = t.TransformPoint(Vector3.one * (generator.RootSize * 0.5f));
        float reach = generator.RootSize * scale * 0.87f + harvestZone.lossyScale.magnitude * 0.5f;
        return (centre - harvestZone.position).sqrMagnitude < reach * reach;
    }

    /// <summary>
    /// Melts the rock in the zone (see MeltZone). Returns the Mass taken and how many voxels above the surface level
    /// were melted. With Fallback, it instead melts the chunk's rock voxels nearest the zone if its colliders touch it,
    /// so a body pressed against the face is never left unmined (Step decides when: no rock shows in the zone).
    /// </summary>
    float HarvestFrom(VoxelGenerator generator, float seconds, bool fallback, out int voxelsWithRock, out bool rockShows)
    {
        voxelsWithRock = 0;
        rockShows = false;
        // In the voxels there are at the zone. (A zone that reaches fine and coarse ones works in whichever its middle is among.)
        int depth = LocalDetail.DepthAt(generator, Vector3.Max(Vector3.zero, Vector3.Min(generator.transform.InverseTransformPoint(harvestZone.position), Vector3.one * (generator.RootSize * 0.9999f))));
        int width = generator.GetBlockWidth(depth);
        float voxelSize = generator.GetVoxelSize(depth);
        float metres = voxelSize * generator.transform.lossyScale.x;
        float fullVoxelMass = AsteroidOres.MassPerCubicMetre * metres * metres * metres;

        Matrix4x4 zoneToLocal = generator.transform.worldToLocalMatrix * harvestZone.localToWorldMatrix;
        Matrix4x4 localToZone = zoneToLocal.inverse;

        // Rock pushed past the zone into the grinder's face is ground too. Without this, a voxel that slips
        // behind the zone (a body held against the face outpacing the melt for a moment) is never eaten and wedges the body in place.
        float back = -0.5f - BehindFace / Mathf.Max(0.01f, harvestZone.lossyScale.z);

        // The zone's bounds in the generator's local space.
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 c = new Vector3((corner & 1) - 0.5f, ((corner >> 1) & 1) - 0.5f, ((corner >> 2) & 1) == 0 ? back : 0.5f);
            Vector3 p = zoneToLocal.MultiplyPoint3x4(c);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        // Voxelica's hull draws each voxel's value at the voxel's lower corner (marching cubes samples the grid at index
        // x * voxel size); edits still address a voxel through its centre, which is inside its cell.
        float h = voxelSize * 0.5f;
        Vector3 toSample = Vector3.one * h;
        Vector3 grow = Vector3.one * voxelSize;

        float maxRemove = AsteroidBody.VisibleRange * tier * seconds / FullVoxelSecondsAtTier1;
        meltChanged = false;
        meltMin = Vector3.positiveInfinity; meltMax = Vector3.negativeInfinity;
        System.Array.Clear(takenPerSlot, 0, takenPerSlot.Length);
        Matter[] palette = AsteroidPalette.For(generator);
        int slots = Mathf.Min(palette.Length, generator.Data.Length - 1);

        float mass = fallback ? 0f : MeltZone(generator, depth, width, voxelSize, metres, zoneToLocal, back, min, max, seconds,
            maxRemove, palette, slots, out rockShows, ref voxelsWithRock);

        // Fallback: touching, but no rock shows in the zone. Melt the rock voxels nearest the zone instead, as
        // many as cover the zone's face, at the rate a body just touching the zone would give: a layer Fallback Depth
        // deep across the face. (At full rate it melted as if the zone were packed with rock, 10x and more what the
        // same body gave once it was properly inside.)
        if (fallback && Touching(generator))
        {
            Vector3 zoneScale = harvestZone.lossyScale;
            Vector3 far = grow * 3f;
            Vector3Int from = VoxelIndex(min - far, voxelSize, width, true);
            Vector3Int to = VoxelIndex(max + far, voxelSize, width, false);
            nearest.Clear();
            for (int x = from.x; x <= to.x; x++)
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            {
                Vector3 centre = new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize);
                Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, generator.RootSize);
                if (generator.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth) <= SurfaceLevel) continue;
                Vector3 p = localToZone.MultiplyPoint3x4(centre - toSample);
                Vector3 clamped = new Vector3(Mathf.Clamp(p.x, -0.5f, 0.5f), Mathf.Clamp(p.y, -0.5f, 0.5f), Mathf.Clamp(p.z, back, 0.5f));
                nearest.Add((Vector3.Scale(p - clamped, zoneScale).sqrMagnitude, centre));
            }
            if (nearest.Count > 0)
            {
                nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
                int take = Mathf.Clamp(Mathf.RoundToInt(zoneScale.x * zoneScale.y / Mathf.Max(0.01f, metres * metres)), 1, nearest.Count);
                zoneVoxels.Clear();
                zoneShares.Clear();
                float share = Mathf.Min(1f, zoneScale.x * zoneScale.y * FallbackDepth / (take * metres * metres * metres));
                for (int i = 0; i < take; i++) { zoneVoxels.Add(nearest[i].centre); zoneShares.Add(share); }
                mass += Melt(generator, depth, maxRemove, fullVoxelMass, palette, slots, ref voxelsWithRock);
                FallbackSteps++;
                lastFallbackTime = Time.time;
            }
        }

        if (meltChanged)
        {
            Vector3 half = (meltMax - meltMin) * 0.5f + Vector3.one * voxelSize;
            if (LocalDetail.FineAt(generator, (meltMin + meltMax) * 0.5f)) generator.SupressPostProcess = true; // the second pass comes out the same
            generator.SetRegionsDirty((meltMin + meltMax) * 0.5f, half, half, 0);
        }
        if (mass > 0f)
        {
            AsteroidBody owner = generator.GetComponentInParent<AsteroidBody>();
            if (owner != null) owner.RemoveMass(takenPerSlot, slots);
        }
        return mass;
    }

    /// <summary>
    /// Melts the rock in the zone the way it's drawn. The hull blends the eight voxel corners around a point, so rock
    /// shows wherever that blend is above the surface level, whether or not any one voxel near it is. The zone (and the
    /// strip behind it) is sampled on a grid about a voxel apart (the blend weights of a grid that fine add up the same
    /// for every voxel, so all of them melt evenly), and at least 6 x 6 x 5 points. Every point:
    /// - melts its volume's worth of density at the full rate from the eight corners around it, shared by the same
    ///   blend weights, so the melt follows the hull and the rate per cubic metre holds at any voxel spacing;
    /// - gives its volume's worth of Mass if rock shows there, in the ore mix blended the same way.
    /// Each chunk melts only its own corners (reading its neighbours' for the blend), and a point's Mass goes to the
    /// chunk whose cell holds it, so a zone across chunk borders counts nothing twice.
    ///
    /// Mass used to come from whole voxels (each one's density above the surface level, in cells overlapping the zone).
    /// That broke down with voxels wider than the zone: the rock you see near the surface is mostly blended from voxels
    /// below the surface level, so a grinder pressed into a 10 m-spaced planet found 0 to 2 rock voxels, and its Mass
    /// came in lumps of one density unit (79 Mass at 10 m) a few times a minute.
    /// </summary>
    float MeltZone(VoxelGenerator generator, int depth, int width, float voxelSize, float metres, Matrix4x4 zoneToLocal,
        float back, Vector3 min, Vector3 max, float seconds, float maxRemove, Matter[] palette, int slots,
        out bool rockShows, ref int voxelsWithRock)
    {
        rockShows = false;
        readChunk = generator;
        readOwner = generator.GetComponentInParent<AsteroidBody>();
        readWidth = width;
        readDepth = depth;
        readVoxelSize = voxelSize;

        // The corners the points can blend from, in this chunk's indices; -1 and Width are the neighbours' first voxels.
        Vector3Int cMin = Vector3Int.Max(-Vector3Int.one, Vector3Int.FloorToInt(min / voxelSize));
        Vector3Int cMax = Vector3Int.Min(Vector3Int.one * width, Vector3Int.FloorToInt(max / voxelSize) + Vector3Int.one);
        if (cMin.x > cMax.x || cMin.y > cMax.y || cMin.z > cMax.z) return 0f;
        int sy = cMax.y - cMin.y + 1, sz = cMax.z - cMin.z + 1;
        int corners = (cMax.x - cMin.x + 1) * sy * sz;
        if (cornerDensity.Length < corners)
        {
            int size = Mathf.NextPowerOfTwo(corners);
            cornerDensity = new float[size];
            cornerRemove = new float[size];
            cornerOreRead = new bool[size];
            cornerOre = new float[size * AsteroidOres.MaxSlots];
        }
        for (int i = 0; i < corners; i++) { cornerDensity[i] = -1f; cornerRemove[i] = 0f; cornerOreRead[i] = false; }

        Vector3 zoneScale = harvestZone.lossyScale;
        float depthUnits = 0.5f - back;
        Vector3 extent = new Vector3(zoneScale.x, zoneScale.y, zoneScale.z * depthUnits);
        float spacing = metres;
        int nx = Mathf.Clamp(Mathf.CeilToInt(extent.x / spacing), 6, MaxPointsPerAxis);
        int ny = Mathf.Clamp(Mathf.CeilToInt(extent.y / spacing), 6, MaxPointsPerAxis);
        int nz = Mathf.Clamp(Mathf.CeilToInt(extent.z / spacing), 5, MaxPointsPerAxis);
        float pointVolume = extent.x * extent.y * extent.z / (nx * ny * nz);
        float removePerPoint = maxRemove * pointVolume / (metres * metres * metres);
        float massPerPoint = AsteroidOres.MassPerCubicMetre * pointVolume * tier * seconds / FullVoxelSecondsAtTier1;
        float mass = 0f;

        for (int ix = 0; ix < nx; ix++)
        for (int iy = 0; iy < ny; iy++)
        for (int iz = 0; iz < nz; iz++)
        {
            Vector3 q = new Vector3((ix + 0.5f) / nx - 0.5f, (iy + 0.5f) / ny - 0.5f, back + (iz + 0.5f) / nz * depthUnits);
            Vector3 p = zoneToLocal.MultiplyPoint3x4(q) / voxelSize;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            if (x < -1 || y < -1 || z < -1 || x >= width || y >= width || z >= width) continue; // no corner of this chunk's
            float u = p.x - x, v = p.y - y, w = p.z - z;

            float blend = 0f;
            bool known = true;
            for (int c = 0; c < 8; c++)
            {
                int ax = x + (c & 1), ay = y + ((c >> 1) & 1), az = z + (c >> 2);
                float weight = ((c & 1) != 0 ? u : 1f - u) * (((c >> 1) & 1) != 0 ? v : 1f - v) * ((c >> 2) != 0 ? w : 1f - w);
                int k = ((ax - cMin.x) * sy + (ay - cMin.y)) * sz + (az - cMin.z);
                pointWeight[c] = weight;
                pointCorner[c] = k;
                pointCoord[c] = new Vector3Int(ax, ay, az);
                float d = CornerDensity(k, ax, ay, az);
                if (float.IsNaN(d)) known = false; else blend += weight * d;
                if (ax >= 0 && ay >= 0 && az >= 0 && ax < width && ay < width && az < width) cornerRemove[k] += removePerPoint * weight;
            }
            if (!known || blend <= SurfaceLevel) continue;
            rockShows = true;
            if (x < 0 || y < 0 || z < 0) continue; // the point's cell is the neighbour's, which counts its Mass

            mass += massPerPoint;
            zoneRockVolume += pointVolume;
            float sum = 0f;
            for (int s = 0; s < slots; s++) shareScratch[s] = 0f;
            for (int c = 0; c < 8; c++)
            {
                if (pointWeight[c] <= 0f) continue;
                int k = pointCorner[c];
                if (!cornerOreRead[k])
                {
                    cornerOreRead[k] = true;
                    Vector3Int a = pointCoord[c];
                    for (int s = 0; s < slots; s++) cornerOre[k * AsteroidOres.MaxSlots + s] = ReadVoxel(a.x, a.y, a.z, AsteroidOres.Dimension(s));
                }
                for (int s = 0; s < slots; s++)
                {
                    float ore = pointWeight[c] * cornerOre[k * AsteroidOres.MaxSlots + s];
                    if (float.IsNaN(ore)) continue;
                    shareScratch[s] += ore;
                    sum += ore;
                }
            }
            if (sum <= 0f) { harvested[(int)palette[0]] += massPerPoint; takenPerSlot[0] += massPerPoint; continue; }
            for (int s = 0; s < slots; s++)
            {
                float part = massPerPoint * shareScratch[s] / sum;
                harvested[(int)palette[s]] += part;
                takenPerSlot[s] += part;
            }
        }

        float gone = 0f, voxelMass = AsteroidOres.MassPerCubicMetre * metres * metres * metres;
        System.Array.Clear(goneScratch, 0, goneScratch.Length);

        // Melt this chunk's corners. Density below the surface level melts too, so the hull shrinks smoothly; stochastic
        // rounding keeps the average rate exact when a step melts less than one unit.
        for (int ax = Mathf.Max(0, cMin.x); ax <= Mathf.Min(width - 1, cMax.x); ax++)
        for (int ay = Mathf.Max(0, cMin.y); ay <= Mathf.Min(width - 1, cMax.y); ay++)
        for (int az = Mathf.Max(0, cMin.z); az <= Mathf.Min(width - 1, cMax.z); az++)
        {
            int k = ((ax - cMin.x) * sy + (ay - cMin.y)) * sz + (az - cMin.z);
            float want = cornerRemove[k];
            if (want <= 0f) continue;
            int density = (int)CornerDensity(k, ax, ay, az);
            if (density <= 0) continue;
            if (density > SurfaceLevel) voxelsWithRock++;
            want = Mathf.Min(density, want);
            int remove = Mathf.FloorToInt(want);
            if (Random.value < want - remove) remove++;
            remove = Mathf.Min(remove, density);
            if (remove <= 0) continue;
            float visible = (Mathf.Min(density, 255) - Mathf.Max(density - remove, SurfaceLevel)) / AsteroidBody.VisibleRange * voxelMass;
            if (visible > 0f)
            {
                gone += visible;
                float ores = 0f;
                for (int s = 0; s < slots; s++) { float ore = ReadVoxel(ax, ay, az, AsteroidOres.Dimension(s)); shareScratch[s] = float.IsNaN(ore) ? 0f : ore; ores += shareScratch[s]; }
                if (ores <= 0f) goneScratch[0] += visible;
                else for (int s = 0; s < slots; s++) goneScratch[s] += visible * shareScratch[s] / ores;
            }

            Vector3 centre = new Vector3((ax + 0.5f) * voxelSize, (ay + 0.5f) * voxelSize, (az + 0.5f) * voxelSize);
            generator._SetVoxelAdditive(centre, (byte)depth, -remove, 0);
            BodyFresh.MarkVoxel(generator, centre, depth, voxelSize); // the face it leaves is freshly cut (same edit, set mode)
            meltChanged = true;
            meltMin = Vector3.Min(meltMin, centre);
            meltMax = Vector3.Max(meltMax, centre);
        }

        // Points just outside the hull melt solid corners and pay nothing. A still rock pays that back as it goes deeper, but one that turns (the Tractor
        // beam's lathe) keeps showing new faces and lost a fifth of its Mass. So the total paid for a body is the points' or the rock taken off it, whichever is
        // more: what is paid ahead of the points here comes off what they pay later.
        Object body = BodyKey(generator);
        unpaid.TryGetValue(body, out float before);
        float after = before + gone - mass, extra = Mathf.Max(0f, after) - Mathf.Max(0f, before);
        unpaid[body] = after;
        if (extra > 0f && gone > 0f)
        {
            for (int s = 0; s < slots; s++)
            {
                float part = extra * goneScratch[s] / gone;
                harvested[(int)palette[s]] += part;
                takenPerSlot[s] += part;
            }
            mass += extra;
        }
        else if (extra < 0f && mass > 0f)
        {
            float less = Mathf.Min(1f, -extra / mass);
            for (int s = 0; s < slots; s++)
            {
                harvested[(int)palette[s]] -= takenPerSlot[s] * less;
                takenPerSlot[s] *= 1f - less;
            }
            mass *= 1f - less;
        }
        if (unpaid.Count > 32)
        {
            foreach (var entry in unpaid) if (entry.Key == null) staleKeys.Add(entry.Key);
            foreach (Object key in staleKeys) unpaid.Remove(key);
            staleKeys.Clear();
        }
        return mass;
    }

    float CornerDensity(int k, int x, int y, int z)
    {
        float d = cornerDensity[k];
        if (d < 0f) cornerDensity[k] = d = ReadVoxel(x, y, z, 0);
        return d;
    }

    /// <summary>
    /// One voxel's value by its index in the chunk being melted; indices past its edge read the neighbouring chunk.
    /// No chunk there reads as empty; one a Voxelica job is writing reads as NaN (unknown).
    /// </summary>
    float ReadVoxel(int x, int y, int z, int dimension)
    {
        Vector3Int hop = Vector3Int.zero;
        if (x < 0) { hop.x = -1; x += readWidth; } else if (x >= readWidth) { hop.x = 1; x -= readWidth; }
        if (y < 0) { hop.y = -1; y += readWidth; } else if (y >= readWidth) { hop.y = 1; y -= readWidth; }
        if (z < 0) { hop.z = -1; z += readWidth; } else if (z >= readWidth) { hop.z = 1; z -= readWidth; }
        VoxelGenerator g = readChunk;
        if (hop != Vector3Int.zero)
        {
            g = readOwner != null ? readOwner.ChunkAt(readChunk.ChunkHash + hop) : null;
            if (g == null) return 0f;
            if (!BodyRaycast.Readable(g)) return float.NaN;
        }
        if (dimension >= g.Data.Length) return 0f;
        float root = g.RootSize;
        int ix = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * readVoxelSize, root);
        int iy = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * readVoxelSize, root);
        int iz = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((z + 0.5f) * readVoxelSize, root);
        return g.Data[dimension]._PeekVoxelId_InnerCoordinate(ix, iy, iz, (byte)readDepth);
    }

    /// <summary>Whether any of this generator's colliders reaches into the zone (or the strip behind it that's ground too).</summary>
    bool Touching(VoxelGenerator generator)
    {
        Vector3 scale = harvestZone.lossyScale;
        Vector3 centre = harvestZone.position - harvestZone.forward * (BehindFace * 0.5f);
        Vector3 half = scale * 0.5f + new Vector3(TouchMargin, TouchMargin, TouchMargin + BehindFace * 0.5f);
        int count = Physics.OverlapBoxNonAlloc(centre, half, touchOverlaps, harvestZone.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (AsteroidCutter.FindGenerator(touchOverlaps[i]) == generator) return true;
        return false;
    }

    /// <summary>Melts the voxels in Zone Voxels, each at its Zone Share of the full rate. Adds to the step's totals.</summary>
    float Melt(VoxelGenerator generator, int depth, float maxRemove, float fullVoxelMass, Matter[] palette, int slots, ref int voxelsWithRock)
    {
        const float visibleRange = AsteroidBody.VisibleRange;
        float mass = 0f;
        for (int v = 0; v < zoneVoxels.Count; v++)
        {
            Vector3 centre = zoneVoxels[v];
            Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, generator.RootSize);
            int density = generator.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
            if (density <= 0) continue;
            if (density > SurfaceLevel) voxelsWithRock++;

            // The visible part of a full voxel (127 density) melts in 10 / tier seconds, which gives tier Mass/s per
            // m³. Density below the surface keeps melting at the same pace so the hull shrinks smoothly, but holds no
            // Mass. Stochastic rounding keeps the average rate exact even when a step removes less than 1.
            float want = Mathf.Min(density, maxRemove * zoneShares[v]);
            int remove = Mathf.FloorToInt(want);
            if (Random.value < want - remove) remove++;
            remove = Mathf.Min(remove, density);
            if (remove > 0)
            {
                generator._SetVoxelAdditive(centre, (byte)depth, -remove, 0);
                BodyFresh.MarkVoxel(generator, centre, depth, generator.GetVoxelSize(depth));
                meltChanged = true;
                meltMin = Vector3.Min(meltMin, centre);
                meltMax = Vector3.Max(meltMax, centre);
            }

            // Only the part above the surface level counts as Mass. It's counted from the unrounded amount, which the
            // rounding matches on average: counting the rounded one paid out in lumps of a whole density unit (79 Mass
            // at 10 m spacing).
            float visibleRemoved = Mathf.Clamp(want, 0f, density - SurfaceLevel);
            if (visibleRemoved <= 0f) continue;
            float taken = fullVoxelMass * visibleRemoved / visibleRange;
            mass += taken;

            float sum = 0f;
            for (int s = 0; s < slots; s++)
            {
                shareScratch[s] = generator.Data[AsteroidOres.Dimension(s)]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
                sum += shareScratch[s];
            }
            if (sum <= 0f) { harvested[(int)palette[0]] += taken; takenPerSlot[0] += taken; continue; }
            for (int s = 0; s < slots; s++)
            {
                float part = taken * shareScratch[s] / sum;
                harvested[(int)palette[s]] += part;
                takenPerSlot[s] += part;
            }
        }
        return mass;
    }

    static Vector3Int VoxelIndex(Vector3 local, float voxelSize, int width, bool roundUp)
    {
        Vector3 f = local / voxelSize - Vector3.one * 0.5f;
        Vector3Int i = roundUp
            ? new Vector3Int(Mathf.CeilToInt(f.x), Mathf.CeilToInt(f.y), Mathf.CeilToInt(f.z))
            : new Vector3Int(Mathf.FloorToInt(f.x), Mathf.FloorToInt(f.y), Mathf.FloorToInt(f.z));
        return Vector3Int.Max(Vector3Int.zero, Vector3Int.Min(i, Vector3Int.one * (width - 1)));
    }

    /// <summary>The harvest zone's transform (the tractor lines a held body up on it).</summary>
    /// <summary>The grinder part's panel: whether it is working and how much Mass a second it takes.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.Grinder) return;
        panel.Section("Grinder");
        panel.Readout("Status", () => !part.Built ? "Not built yet" : !enabled || !SwitchedOn ? "Off" : Working ? "Working" : !Powered ? "<color=#FFB45A>No power</color>" : "Idle");
        panel.Readout("Rate", () => Rate.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass/s");
        panel.Readout("Drum", () => Mathf.RoundToInt(DrumSpeed * 100f) + "%" + (DrumSpeed < 0.99f && Time.time < contactUntil && contactState != GrindState.Jammed ? " (spinning up)" : ""));
        panel.Readout("Contact", () => Time.time >= contactUntil ? "None" : contactState == GrindState.Held ? "Held still: full rate" : contactState == GrindState.Loose ? "<color=#FFB45A>Not held: 20% rate</color>" : contactState == GrindState.Moving ? "<color=#FFB45A>Held but sliding: 20% rate</color>" : "<color=#FF6B6B>Jammed: moving too fast</color>");

        // The grinder's anchor: holds the whole ship in place for a faster grind (AnchorRules).
        GrinderAnchor anchor = OwnerShip != null ? OwnerShip.Anchor : null;
        if (anchor == null) return;
        panel.Section("Anchor");
        panel.Readout("Anchor", () => anchor.Anchored ? "<color=#7FE0A0>Anchored</color>" : "Free");
        for (int k = 0; k < AnchorRules.AnchoredLines.Length; k++)
        {
            string line = AnchorRules.AnchoredLines[k];
            panel.Readout(k == 0 ? "If anchored" : "", () => (anchor.Anchored ? "<color=#7FE0A0>" : "<color=#8A8F99>") + line + "</color>");
        }
        for (int k = 0; k < AnchorRules.FreeLines.Length; k++)
        {
            string line = AnchorRules.FreeLines[k];
            panel.Readout(k == 0 ? "If free" : "", () => (anchor.Anchored ? "<color=#8A8F99>" : "<color=#7FE0A0>") + line + "</color>");
        }
        panel.Button(() => anchor.Anchored ? "Release the anchor" : anchor.Refusal() ?? "Anchor this ship here", () => anchor.Set(!anchor.Anchored, out _), () => anchor.Anchored || anchor.Refusal() == null, null, FirstHourGuide.AnchorKey);
    }

    /// <summary>The ship this grinder is on.</summary>
    Ship OwnerShip { get { if (owner == null) owner = GetComponentInParent<Ship>(); return owner; } }

    /// <summary>2 while the grinder's own ship is anchored, else 1.</summary>
    float AnchorFactor => AnchorRules.RateFactor(OwnerShip != null && OwnerShip.Anchor != null && OwnerShip.Anchor.Anchored);

    public Transform HarvestZone => harvestZone;

    /// <summary>
    /// The space in front of the grinder where bodies get held and ground (the zone, Work Reach ahead of it and the strip
    /// behind it), as a world box. ColliderBaker keeps bodies' colliders on in here.
    /// </summary>
    public Bounds WorkBounds
    {
        get
        {
            if (harvestZone == null) return new Bounds(transform.position, Vector3.zero);
            Vector3 size = harvestZone.lossyScale;
            Vector3 half = new Vector3(size.x * 0.5f + 1f, size.y * 0.5f + 1f, size.z * 0.5f + (workReach + BehindFace) * 0.5f);
            Vector3 centre = harvestZone.position + harvestZone.forward * ((workReach - BehindFace) * 0.5f);
            Vector3 extent = new Vector3(
                Mathf.Abs(harvestZone.right.x) * half.x + Mathf.Abs(harvestZone.up.x) * half.y + Mathf.Abs(harvestZone.forward.x) * half.z,
                Mathf.Abs(harvestZone.right.y) * half.x + Mathf.Abs(harvestZone.up.y) * half.y + Mathf.Abs(harvestZone.forward.y) * half.z,
                Mathf.Abs(harvestZone.right.z) * half.x + Mathf.Abs(harvestZone.up.z) * half.y + Mathf.Abs(harvestZone.forward.z) * half.z);
            return new Bounds(centre, extent * 2f);
        }
    }

    /// <summary>The nearest-rock fallback for bodies that touch the zone without any rock voxel reaching into it.</summary>
    public bool NearestFallback { get => nearestFallback; set => nearestFallback = value; }

    static string BodyName(VoxelGenerator generator)
    {
        AsteroidBody body = generator.GetComponentInParent<AsteroidBody>();
        return body != null ? body.name : generator.name;
    }

    void UpdateVisuals()
    {
        while (recent.Count > 0 && Time.time - recent.Peek().time > RateWindow) recent.Dequeue();
        float windowMass = 0f;
        foreach (var entry in recent) windowMass += entry.mass;
        Rate = windowMass / RateWindow;

        glow = Mathf.MoveTowards(glow, Working ? 1f : 0f, Time.deltaTime * 3f);
        Renderer zone = newLook != null && newLook.gameObject.activeSelf ? newZone : zoneRenderer;
        if (zone != null)
        {
            zoneBlock ??= new MaterialPropertyBlock();
            zone.GetPropertyBlock(zoneBlock);
            Color c = Color.Lerp(zoneIdleColor, zoneGrindingColor, glow * (0.8f + 0.2f * Mathf.Sin(Time.time * 12f)));
            zoneBlock.SetColor("_EmissionColor", c); // the face strip glows (emission on an opaque, lit surface): dim when idle, bright while grinding
            zone.SetPropertyBlock(zoneBlock);
        }

        if (readout == null) return;

        Camera cam = Camera.main;
        if (cam != null)
            readout.transform.rotation = Quaternion.LookRotation(readout.transform.position - cam.transform.position, cam.transform.up);

        // The readout's text a few times a second: rebuilt every frame (numbers formatted, colours turned to hex) it was garbage every frame.
        readoutTimer -= Time.deltaTime;
        if (readoutTimer > 0f) { UpdateComposition(cam); return; }
        readoutTimer = 0.125f;

        text.Clear();
        text.Append("<b>GRINDER</b>  <size=75%>tier ").Append(tier).Append(" · ").Append(Width).Append(" wide</size>\n");
        if (currentTarget != null) text.Append("<size=80%>Grinding ").Append(currentTarget).Append("</size>\n");
        else text.Append("<size=80%><color=#8A8F99>Idle</color></size>\n");
        text.Append(Rate.ToString("0.0")).Append(" Mass/s  <size=70%><color=#8A8F99>drum ").Append(Mathf.RoundToInt(DrumSpeed * 100f)).Append("% · ")
            .Append(Mathf.RoundToInt(rockFill * 100f)).Append("% rock · ").Append(voxelsInZone).Append(" voxels").Append(Time.time - lastFallbackTime < 1f ? " · nearest" : "").Append("</color></size>\n");
        // One line per kind of matter collected so far.
        for (int i = 0; i < harvested.Length; i++)
        {
            if (harvested[i] <= 0f) continue;
            Matter m = (Matter)i;
            text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(m))).Append('>')
                .Append(AsteroidOres.Name(m)).Append("</color><pos=58%>")
                .Append(harvested[i].ToString("N1")).Append('\n');
        }
        text.Append("<b>Total</b><pos=58%><b>").Append(TotalHarvested.ToString("N1")).Append("</b> Mass");
        readout.SetText(text);

        UpdateComposition(cam);
    }

    /// <summary>Lists what the body being ground is made of, at Composition Tick Rate.</summary>
    void UpdateComposition(Camera cam)
    {
        if (compositionReadout == null) return;
        bool show = compositionBody != null && Time.time - lastGrindTime <= compositionLinger;
        if (compositionReadout.gameObject.activeSelf != show) compositionReadout.gameObject.SetActive(show);
        if (!show) { compositionTimer = 0f; return; }

        if (cam != null)
            compositionReadout.transform.rotation = Quaternion.LookRotation(compositionReadout.transform.position - cam.transform.position, cam.transform.up);

        compositionTimer -= Time.deltaTime;
        if (compositionTimer > 0f) return;
        compositionTimer = 1f / compositionTickRate;

        AsteroidBody b = compositionBody;
        compositionText.Clear();
        compositionText.Append("<b>").Append(b.name).Append("</b>\n");
        if (!b.HasComposition)
        {
            compositionText.Append("<size=80%><color=#8A8F99>Counting…</color></size>");
            compositionReadout.SetText(compositionText);
            return;
        }

        float total = b.VisibleMass;
        compositionOrder.Clear();
        for (int s = 0; s < b.SlotCount; s++) if (b.SlotMass(s) > 0.0005f) compositionOrder.Add(s);
        compositionOrder.Sort((p, q) => b.SlotMass(q).CompareTo(b.SlotMass(p)));

        compositionText.Append("<size=70%><color=#8A8F99>Mass<pos=55%>share</color></size>\n");
        foreach (int s in compositionOrder)
        {
            Matter m = b.SlotMatter(s);
            float mass = b.SlotMass(s);
            compositionText.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(m))).Append('>')
                .Append(AsteroidOres.Name(m)).Append("</color>\n<size=85%>  ")
                .Append(FormatMass(mass)).Append("<pos=55%>")
                .Append((total > 0f ? mass / total * 100f : 0f).ToString(mass / Mathf.Max(total, 1e-6f) < 0.01f ? "0.00" : "0.0")).Append("%</size>\n");
        }
        compositionText.Append("<b>Total</b><pos=55%><b>").Append(FormatMass(total)).Append("</b>");
        if (b.Recounting) compositionText.Append("\n<size=70%><color=#8A8F99>recounting…</color></size>");
        compositionReadout.SetText(compositionText);
    }

    float readoutTimer;

    static string FormatMass(float mass) =>
        mass >= 1e6f ? (mass / 1e6f).ToString("0.00") + " M" :
        mass >= 1e4f ? (mass / 1e3f).ToString("0.0") + " k" :
        mass.ToString(mass < 10f ? "0.00" : "N1");

    void OnDrawGizmos()
    {
        if (harvestZone == null) return;
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.9f);
        Gizmos.matrix = harvestZone.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
    }
}
