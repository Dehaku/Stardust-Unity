using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Laser cutter tool (key 2): every built laser cutter on the ship fires a beam along its own +Z, and while the player holds the fire button
/// the beam burns through the body it hits, along a flat plane, until the whole cross-section is cut and the body splits in two
/// (LaserCutMemory does the splitting, with AsteroidSplitter.Split, however big the body is).
///
/// The plane: it holds the beam and the part's local X axis, so the angle comes from how the part is mounted and how the ship is rolled
/// (LaserCutting.PlaneNormal). While the tool is in hand and the beam is on a body, a faint plane shows where a cut would run, with its outline
/// on the body's surface.
///
/// The work: 5 m² of the plane's cross-section a second for each block of laser (LaserCutting.AreaPerBlockSecond; the cross-section is
/// measured from the body's voxels, see LaserSampler). It draws 1 MW per block while it works (PowerUser.LaserCutter, the lowest priority) and
/// makes PartHeat.LaserKW of heat per block, and it does nothing while there is too little power or the part is shut down for heat.
///
/// Forgiving resume: a cut is kept on the body (LaserCutMemory), in the body's space, so pulling away, running out of power or overheating
/// loses nothing. The old plane stays drawn on every body near the ship while the tool is in hand, with the outline lit up as far as the cut has
/// burned and a small pin at the place it started; a new aim within LaserCutting.MatchAngleDegrees and a generous offset of an old plane snaps
/// to it. Cuts on a streamed body are saved with it (BodyRecord.Cuts) and put back by RestoreSavedCuts when it comes back.
///
/// Beams are aimed and stepped in FixedUpdate from the ship's physics pose (the interpolated ship is drawn up to a step's travel away from
/// its colliders), and drawn in LateUpdate from the transforms, after the camera has moved. Nothing here keeps a Unity world position
/// across frames (CLAUDE.md, Floating origin): hits, planes and cuts are in the body's space.
/// </summary>
[RequireComponent(typeof(ShipTools))]
public partial class LaserCutter : MonoBehaviour, IPartPanelSource
{
    [Header("Beam")]
    [Tooltip("How far the beam reaches, in metres.")]
    [SerializeField, Range(10f, 300f)] float range = 80f;
    [Tooltip("Square metres of cross-section one block of laser burns through each second (BODIES.md: 5 at tier 1). A bigger part has more blocks.")]
    [SerializeField, Min(0.1f)] float areaPerBlockSecond = LaserCutting.AreaPerBlockSecond;
    [Tooltip("Unlit additive material for the beam, the planes and the sparks (the tether beam's, made by Stardust/Build Game Scene).")]
    [SerializeField] Material glowMaterial;

    [Header("Splitting")]
    [Tooltip("Width of the slab the cut removes between the halves, in metres (never less than two voxels).")]
    [SerializeField, Min(0.1f)] float kerf = 0.5f;
    [Tooltip("Half the speed the halves part at, in metres per second (shared by mass: the lighter half moves faster).")]
    [SerializeField, Min(0f)] float separationSpeed = 0.6f;

    [Header("Resume")]
    [Tooltip("A new aim snaps to an old cut when its plane is within this angle of the old one, in degrees.")]
    [SerializeField, Range(1f, 60f)] float matchAngle = LaserCutting.MatchAngleDegrees;
    [Tooltip("A new aim snaps to an old cut when the hit is within this share of the body's radius of the old plane (at least Match Offset Min, at most Match Offset Max).")]
    [SerializeField, Range(0.02f, 1f)] float matchOffsetFraction = LaserCutting.MatchOffsetFraction;
    [SerializeField, Min(0.1f)] float matchOffsetMin = LaserCutting.MatchOffsetMin;
    [SerializeField, Min(0.1f)] float matchOffsetMax = LaserCutting.MatchOffsetMax;
    [Tooltip("Old planes are shown on bodies this near the ship while the tool is in hand, in metres.")]
    [SerializeField, Min(10f)] float showRange = 160f;
    [Tooltip("The finest the cross-section grid gets along its longer side (a big body is measured at coarser cells). More is more exact and costs more voxel reads.")]
    [SerializeField, Range(32, 400)] int maxCells = 160;

    [Header("Look")]
    [SerializeField, Range(0.02f, 1f)] float beamWidth = 0.22f;
    [SerializeField, Range(0.005f, 0.2f)] float aimWidth = 0.025f;
    [SerializeField] Color aimColor = new Color(1f, 0.45f, 0.5f, 0.3f);
    [SerializeField] Color badAimColor = new Color(0.55f, 0.55f, 0.6f, 0.3f);
    [SerializeField] Color coreColor = new Color(1f, 0.96f, 0.9f, 1f);
    [SerializeField] Color glowColor = new Color(1f, 0.22f, 0.28f, 0.55f);
    [SerializeField] Color lightColor = new Color(1f, 0.4f, 0.3f);
    [SerializeField, Min(0f)] float lightIntensity = 4f;
    [SerializeField, Min(1f)] float lightRange = 9f;
    [Tooltip("How much the beam's width and brightness flicker, 0 to 1.")]
    [SerializeField, Range(0f, 0.8f)] float flicker = 0.28f;
    [SerializeField, Range(1f, 80f)] float flickerSpeed = 28f;
    [Tooltip("Seconds the beam takes to reach full strength, and to fade away.")]
    [SerializeField, Min(0.01f)] float rampUpSeconds = 0.18f;
    [SerializeField, Min(0.01f)] float rampDownSeconds = 0.12f;
    [Tooltip("Sparks a second at the hit while cutting, per beam.")]
    [SerializeField, Min(0f)] float sparkRate = 90f;
    [Tooltip("The plane a cut would run along (faint cyan), an old cut's plane (amber), and one the beam is lined up with (green).")]
    [SerializeField] Color previewColor = new Color(0.3f, 0.85f, 1f, 0.07f);
    [SerializeField] Color oldPlaneColor = new Color(1f, 0.65f, 0.2f, 0.07f);
    [SerializeField] Color linedPlaneColor = new Color(0.4f, 1f, 0.55f, 0.11f);
    [Tooltip("The outline still to be cut, and the outline burned so far.")]
    [SerializeField] Color outlineColor = new Color(0.5f, 0.8f, 0.9f, 0.22f);
    [SerializeField] Color scarColor = new Color(1f, 0.55f, 0.18f, 0.95f);
    [Tooltip("The pin at the place a cut started: translucent; its radius is this, or a hundredth of its distance from the ship when that is more, in metres.")]
    [SerializeField, Min(0.1f)] float pinRadius = 0.45f;
    [SerializeField] Color pinColor = new Color(0.45f, 1f, 0.85f, 0.22f);

    [Header("Feel")]
    [Tooltip("Camera shake while cutting, in metres, kicked every Shake Interval seconds.")]
    [SerializeField, Min(0f)] float cutShake = 0.012f;
    [SerializeField, Min(0.02f)] float shakeInterval = 0.08f;
    [Tooltip("Camera shake and sparks when a cut goes through and the body splits (stronger the nearer: full inside 15 m).")]
    [SerializeField, Min(0f)] float splitShake = 0.3f;
    [SerializeField, Min(0f)] float splitShakeSeconds = 0.7f;
    [SerializeField, Min(0)] int splitSparks = 160;

    [Header("Sound")]
    [Tooltip("Looped under the beam: a hum that rises with the beam's strength, a high whine, and the crackle of rock burning.")]
    [SerializeField] AudioClip humLoop;
    [SerializeField] AudioClip whineLoop;
    [SerializeField] AudioClip crackleLoop;
    [Tooltip("One shots: the body splitting, the power or heat stopping the beam, and the beam lining up with an old cut.")]
    [SerializeField] AudioClip splitClip;
    [SerializeField] AudioClip splitHiss;
    [SerializeField] AudioClip stopClip;
    [SerializeField] AudioClip lineUpClip;
    [SerializeField, Range(0f, 1f)] float humVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] float whineVolume = 0.08f;
    [SerializeField, Range(0f, 1f)] float crackleVolume = 0.3f;
    [SerializeField, Range(0f, 1f)] float oneShotVolume = 0.7f;

    // ---- what the beams read (LaserBeam)
    public float Range => range;
    public float BeamWidth => beamWidth;
    public float AimWidth => aimWidth;
    public Color AimColor => aimColor;
    public Color BadAimColor => badAimColor;
    public Color CoreColor => coreColor;
    public Color GlowColor => glowColor;
    public Color LightColor => lightColor;
    public float LightIntensity => lightIntensity;
    public float LightRange => lightRange;
    public float Flicker => flicker;
    public float FlickerSpeed => flickerSpeed;
    public float RampUpSeconds => rampUpSeconds;
    public float RampDownSeconds => rampDownSeconds;
    public float SparkRate => sparkRate;

    ShipTools tools;
    ShipAssembly assembly;
    Rigidbody shipBody;
    Transform viewParent;
    readonly List<LaserBeam> beams = new List<LaserBeam>();
    readonly List<LaserPlaneView> storedViews = new List<LaserPlaneView>();
    readonly HashSet<StreamedBody> restored = new HashSet<StreamedBody>();
    int lastRestoredPrune;
    AudioSource hum, whine, crackle, oneShot;
    float nextRestore, nextShake, nextStatus, soundLevel;
    string status = "";
    bool wasWorking, wasStopped;
    LaserCut lastLined;
    const int MaxStoredViews = 12;

    /// <summary>The ship's laser cutter beams (one per built part).</summary>
    public IReadOnlyList<LaserBeam> Beams => beams;
    /// <summary>The laser cutter is in hand.</summary>
    public bool Selected => tools != null && tools.Selected == ToolKind.LaserCutter;

    void Awake()
    {
        tools = GetComponent<ShipTools>();
        assembly = GetComponent<ShipAssembly>();
        shipBody = GetComponent<Rigidbody>();
        var holder = new GameObject("Laser views");
        viewParent = holder.transform; // a scene root, like the bodies it is drawn on: WorldOrigin shifts it with them
        hum = Loop("Laser hum", humLoop);
        whine = Loop("Laser whine", whineLoop);
        crackle = Loop("Laser crackle", crackleLoop);
        oneShot = Loop("Laser one shots", null);
        oneShot.loop = false;
    }

    AudioSource Loop(string name, AudioClip clip)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        ShipSound.Make3D(source);
        source.volume = 0f;
        return source;
    }

    void OnEnable()
    {
        if (assembly != null) assembly.Changed += RebuildBeams;
        LaserCutMemory.CutThrough += OnCutThrough;
        LaserCutMemory.CutDropped += OnCutDropped;
        RebuildBeams();
    }

    void OnDisable()
    {
        if (assembly != null) assembly.Changed -= RebuildBeams;
        LaserCutMemory.CutThrough -= OnCutThrough;
        LaserCutMemory.CutDropped -= OnCutDropped;
        foreach (LaserBeam beam in beams) beam.Destroy();
        beams.Clear();
        foreach (LaserPlaneView view in storedViews) view.Destroy();
        storedViews.Clear();
        DestroyDice();
        if (tools != null && tools.Selected == ToolKind.LaserCutter) tools.Status = "";
    }

    void OnDestroy()
    {
        if (viewParent != null) Destroy(viewParent.gameObject);
    }

    /// <summary>One beam per built laser cutter; a beam for a part that is still there keeps its objects.</summary>
    void RebuildBeams()
    {
        if (assembly == null || assembly.Design == null) return;
        var keep = new List<LaserBeam>();
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.LaserCutter) continue;
            LaserBeam existing = beams.Find(b => b.Part == part);
            keep.Add(existing ?? new LaserBeam(part, glowMaterial, transform, viewParent));
        }
        foreach (LaserBeam beam in beams) if (!keep.Contains(beam)) beam.Destroy();
        beams.Clear();
        beams.AddRange(keep);
    }

    // ------------------------------------------------------------------ per physics step

    void FixedUpdate()
    {
        Matrix4x4 shipToPhysics = Matrix4x4.TRS(shipBody.position, shipBody.rotation.normalized, transform.lossyScale); // a docked ship's rotation drifts from length 1 by rounding, which logs an error
        foreach (LaserBeam beam in beams)
        {
            if (Active(beam)) Step(beam, shipToPhysics, Time.fixedDeltaTime);
            else beam.Reset();
        }
    }

    /// <summary>The beam is live: the laser is in hand, or the panel's Fire is burning it (on any ship, flown or not).</summary>
    bool Active(LaserBeam beam) => Selected || Time.time < beam.PanelUntil;

    /// <summary>The beam is burning: the fire button is held with the laser in hand, or the panel's burst is on.</summary>
    bool Firing(LaserBeam beam) => !IsBeacon && ((Selected && tools.FireHeld) || Time.time < beam.PanelUntil);

    /// <summary>How long the panel's Fire burns a beam, in seconds.</summary>
    public const float PanelBurstSeconds = 1f;

    /// <summary>Why this laser can't burn now (a panel button's text), or null when it can.</summary>
    public string FireRefusal(ShipPart part)
    {
        LaserBeam beam = BeamOf(part);
        if (beam == null || !part.Built) return "Not built yet";
        if (assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(part)) return "Too hot";
        if (IsBeacon) return "Calling the planet laser";
        if (Time.time < beam.PanelUntil) return "Burning";
        return null;
    }

    LaserBeam BeamOf(ShipPart part)
    {
        foreach (LaserBeam b in beams) if (b.Part == part) return b;
        return null;
    }

    /// <summary>Burns this laser for about a second along its own facing (any ship), cutting whatever body it is on, drawing the ship's power.</summary>
    public bool FireFromPanel(ShipPart part)
    {
        if (FireRefusal(part) != null) return false;
        BeamOf(part).PanelUntil = Time.time + PanelBurstSeconds;
        return true;
    }

    /// <summary>A Laser cutter's panel: its beam's state and a Fire button (a burst of about a second).</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.LaserCutter) return;
        panel.Section("Laser cutter");
        panel.Readout("Beam", () =>
        {
            LaserBeam b = BeamOf(part);
            if (b == null || !part.Built) return "-";
            if (Time.time >= b.PanelUntil && !Selected) return "Off";
            return b.State.ToString();
        });
        panel.Readout("Needs", () => (PartDef.LaserCutterPowerUse * Mathf.Max(1, part.Footprint.Volume)).ToString("0") + " kW while cutting");
        DescribeBeacon(panel);
        panel.Button(() => FireRefusal(part) ?? "Fire (1 s burst)", () => FireFromPanel(part), () => FireRefusal(part) == null);
    }

    /// <summary>How big a body is, in metres: the radius of the sphere round its chunks' box (kept for a couple of seconds, since the box is a few dozen transforms).</summary>
    float BodyRadius(AsteroidBody body)
    {
        if (radii.TryGetValue(body, out (float radius, float time) known) && Time.time - known.time < 2f) return known.radius;
        float radius = LaserSampler.BodyBox(body, out Bounds box) ? box.extents.magnitude * body.transform.lossyScale.x : 5f;
        if (radii.Count > 32) radii.Clear();
        radii[body] = (radius, Time.time);
        return radius;
    }

    readonly Dictionary<AsteroidBody, (float radius, float time)> radii = new Dictionary<AsteroidBody, (float, float)>();

    float OffsetTolerance(AsteroidBody body) => LaserCutting.MatchOffset(BodyRadius(body), matchOffsetFraction, matchOffsetMin, matchOffsetMax);

    static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);
    static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

    void Step(LaserBeam b, in Matrix4x4 shipToPhysics, float dt)
    {
        IShipHeat heat = assembly.Heat;
        b.Hot = heat != null && heat.IsShutdown(b.Part);
        if (!b.Part.Built) { b.Reset(); return; }

        // Aim from where physics has the ship, not where it is drawn.
        var ray = new Ray(shipToPhysics.MultiplyPoint3x4(b.LocalOrigin), shipToPhysics.MultiplyVector(b.LocalDirection).normalized);
        if (!BodyRaycast.Raycast(ray, AimRange, shipBody, out BodyHit hit))
        {
            b.State = LaserBeamState.NoTarget; b.Body = null; b.Cut = null; b.HitDistance = AimRange;
            return;
        }
        b.HitDistance = hit.distance;
        if (hit.body == null) { b.State = LaserBeamState.Blocked; b.Body = null; b.Cut = null; return; }

        AsteroidBody body = hit.body;
        Transform bt = body.transform;
        b.Body = body;
        b.HitLocal = bt.InverseTransformPoint(hit.point);
        b.HitNormalLocal = bt.InverseTransformDirection(hit.normal).normalized;
        Vector3 aimNormal = bt.InverseTransformDirection(shipToPhysics.MultiplyVector(b.LocalNormal)).normalized;

        // The old cut this aim snaps to, if any.
        LaserCutMemory memory = LaserCutMemory.Of(body);
        int current = memory != null && b.Cut != null ? memory.IndexOf(b.Cut) : -1;
        int index = memory != null && !IsBeacon ? LaserCutting.Match(memory.Cuts, V(b.HitLocal), V(aimNormal), matchAngle, OffsetTolerance(body), current) : -1;
        LaserCut cut = index >= 0 ? memory.Cuts[index] : null;
        b.Cut = cut;
        bool firing = Firing(b);

        // The cross-section of the plane: the old cut's, or the aimed plane's (measured on the aim as it moves, and for a cut about to begin).
        LaserSection section;
        bool complete = true;
        if (cut != null) { section = memory.SectionOf(cut, maxCells, force: firing); complete = memory.IsComplete(cut); }
        else section = MeasureAim(b, body, b.HitLocal, aimNormal, firing, out complete);
        if (cut != null && memory.IndexOf(cut) < 0) { cut = b.Cut = null; section = null; } // the measure found no rock on it: it is gone

        if (!firing) { b.State = LaserBeamState.Aiming; return; }
        if (b.Hot) { b.State = LaserBeamState.Hot; return; }
        if (!body.Settled || section == null || !complete) { b.State = LaserBeamState.Scanning; return; }
        float scale = LaserSampler.AreaScale(body);
        if (section.Area * scale < LaserCutting.MinArea) { b.State = LaserBeamState.TooThin; return; }
        if (cut != null && cut.IsThrough) { b.State = LaserBeamState.Splitting; return; }

        // Power, then heat, then the cut: with too little power the beam does nothing and nothing is lost.
        float powerKW = PartDef.LaserCutterPowerUse * b.Blocks;
        if (!assembly.DrawPower(PowerUser.LaserCutter, b.Part.Id, powerKW)) { b.State = LaserBeamState.NoPower; return; } // each cutter asks for itself
        heat?.Produce(b.Part, PartHeat.WorkKW(PartKind.LaserCutter) * b.Blocks);

        if (cut == null)
        {
            // The cut begins on the plane the section was measured on, so the scar grows from where the measurement puts its middle.
            memory = LaserCutMemory.For(body);
            cut = memory.Begin(b.AimPoint, b.AimNormal);
            memory.Adopt(cut, section, complete);
            b.Cut = cut;
        }
        cut.done = Mathf.Min(cut.needed, cut.done + LaserCutting.AreaRate(b.Blocks, areaPerBlockSecond) * dt);
        b.State = cut.IsThrough ? LaserBeamState.Splitting : LaserBeamState.Cutting;
    }

    /// <summary>The aimed plane's cross-section, measured again when the plane has moved or the measurement is old (at most every tenth of a second, or at once when Now).</summary>
    LaserSection MeasureAim(LaserBeam b, AsteroidBody body, Vector3 point, Vector3 normal, bool now, out bool complete)
    {
        bool moved = b.AimBody != body || b.AimSection == null ||
                     LaserCutting.AngleDegrees(V(b.AimNormal), V(normal)) > 1f || Mathf.Abs(Vector3.Dot(point - b.AimPoint, b.AimNormal)) > 0.3f;
        float age = Time.time - b.AimTime;
        if (moved || age > LaserCutMemory.MeasureLife || !b.AimComplete)
        {
            if (now || age >= 0.1f)
            {
                b.AimBody = body;
                b.AimPoint = point;
                b.AimNormal = normal;
                b.AimSection = LaserSampler.Sample(body, point, normal, maxCells, out b.AimComplete);
                b.AimTime = Time.time;
            }
        }
        complete = b.AimComplete;
        return b.AimBody == body ? b.AimSection : null;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        UpdateBeacon();
        if (Time.unscaledTime >= nextRestore)
        {
            nextRestore = Time.unscaledTime + 0.5f;
            RestoreSavedCuts();
        }
        if (!Selected) return;

        if (Time.unscaledTime >= nextStatus)
        {
            nextStatus = Time.unscaledTime + 0.1f;
            status = BuildStatus();
        }
        tools.Status = status;
    }

    /// <summary>
    /// Puts back the cuts saved with streamed bodies that have just come into the world (the streamer makes a body from its record without
    /// knowing about cuts). Each body is looked at once.
    /// </summary>
    void RestoreSavedCuts()
    {
        IReadOnlyList<StreamedBody> all = StreamedBody.All;
        for (int i = 0; i < all.Count; i++)
        {
            StreamedBody streamed = all[i];
            if (streamed == null || !streamed.Registered || !streamed.FromRecord || restored.Contains(streamed)) continue;
            restored.Add(streamed);
            LaserCut[] saved = AsteroidStreamer.SavedCuts(streamed.Id);
            if (saved == null || saved.Length == 0 || !streamed.TryGetComponent(out AsteroidBody body) || LaserCutMemory.Of(body) != null) continue;
            LaserCutMemory.For(body).Restore(saved);
        }
        if (restored.Count > 0 && Time.frameCount - lastRestoredPrune > 300)
        {
            lastRestoredPrune = Time.frameCount;
            restored.RemoveWhere(s => s == null); // a destroyed body keeps its wrapper (and all it references) alive while it sits here
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool working = false;
        float intensity = 0f;
        foreach (LaserBeam beam in beams)
        {
            if (!Active(beam)) { beam.Hide(); continue; }
            beam.Draw(transform, this, dt);
            working |= beam.Working;
            intensity = Mathf.Max(intensity, beam.Intensity);
        }
        if (!Selected)
        {
            // Only the panel's burst: no old planes or previews, just the beam and its sound.
            foreach (LaserPlaneView view in storedViews) view.Hide();
            Mix(intensity, working ? 1f : 0f, dt);
            wasWorking = working;
            return;
        }
        DrawPlanes();
        Mix(intensity, working ? 1f : 0f, dt);

        if (working && Time.time >= nextShake)
        {
            nextShake = Time.time + shakeInterval;
            CameraShake.Kick(cutShake, shakeInterval * 1.5f);
        }
        bool stopped = false;
        foreach (LaserBeam beam in beams) stopped |= Firing(beam) && (beam.State == LaserBeamState.NoPower || beam.State == LaserBeamState.Hot);
        if (stopped && !wasStopped && stopClip != null) oneShot.PlayOneShot(stopClip, oneShotVolume * 0.6f * SoundLevels.Of(stopClip));
        wasStopped = stopped;
        wasWorking = working;
    }

    /// <summary>
    /// Draws the old planes of every body near the ship, and the preview where a beam is on a body with no old cut near its aim. The old cut
    /// a beam is lined up with is drawn green.
    /// </summary>
    void DrawPlanes()
    {
        Vector3 shipPosition = transform.position;
        int used = 0;
        IReadOnlyList<LaserCutMemory> all = LaserCutMemory.All;
        for (int m = 0; m < all.Count && used < MaxStoredViews; m++)
        {
            LaserCutMemory memory = all[m];
            if (memory == null || memory.Body == null || !memory.Any) continue;
            Transform bt = memory.Body.transform;
            float distance = Vector3.Distance(bt.position, shipPosition);
            if (distance > showRange) continue;
            for (int i = memory.Cuts.Count - 1; i >= 0 && used < MaxStoredViews; i--)
            {
                LaserCut cut = memory.Cuts[i];
                LaserSection section = memory.SectionOf(cut, maxCells);
                if (memory.IndexOf(cut) < 0) continue; // the measure found it empty and removed it
                bool lined = false, idle = true;
                foreach (LaserBeam beam in beams)
                    if (beam.Cut == cut && beam.Body == memory.Body) { lined = true; idle &= !beam.Working; }
                // A soft blip when the aim comes onto an old cut (not when the beam itself has just begun a new one).
                if (lined && idle && cut.done > 0.01f && cut != lastLined)
                {
                    lastLined = cut;
                    if (lineUpClip != null) oneShot.PlayOneShot(lineUpClip, oneShotVolume * 0.4f * SoundLevels.Of(lineUpClip));
                }
                LaserPlaneView view = StoredView(used++);
                float scale = LaserSampler.AreaScale(memory.Body);
                var look = new LaserPlaneView.Look
                {
                    Disc = lined ? linedPlaneColor : oldPlaneColor,
                    Burned = scarColor,
                    Rest = lined ? outlineColor * 1.4f : outlineColor,
                    Pin = lined ? new Color(pinColor.r, pinColor.g, pinColor.b, pinColor.a * 1.8f) : pinColor,
                };
                float burned = scale > 0f ? cut.done / scale : cut.done;
                // With no section yet the disc is clipped to the body's size.
                view.Show(bt, V(cut.Point), V(cut.Normal), section, burned, Mathf.Max(pinRadius, distance * 0.01f), look, section == null ? BodyRadius(memory.Body) : 0f);
            }
        }
        for (int i = used; i < storedViews.Count; i++) storedViews[i].Hide();
        if (lastLined != null && !AnyBeamOn(lastLined)) lastLined = null;

        foreach (LaserBeam beam in beams)
        {
            bool show = beam.Body != null && beam.Cut == null && beam.AimBody == beam.Body && beam.AimSection != null && !beam.Working && mode != Mode.Dice &&
                        beam.State != LaserBeamState.Blocked && beam.State != LaserBeamState.NoTarget;
            if (!show) { beam.Preview.Hide(); continue; }
            var look = new LaserPlaneView.Look { Disc = previewColor, Burned = scarColor, Rest = outlineColor, Pin = Color.clear };
            beam.Preview.Show(beam.Body.transform, beam.AimPoint, beam.AimNormal, beam.AimSection, 0f, 0f, look, 0f);
        }
    }

    bool AnyBeamOn(LaserCut cut)
    {
        foreach (LaserBeam beam in beams) if (beam.Cut == cut) return true;
        return false;
    }

    LaserPlaneView StoredView(int index)
    {
        while (storedViews.Count <= index) storedViews.Add(new LaserPlaneView($"Laser cut {storedViews.Count}", glowMaterial, viewParent));
        return storedViews[index];
    }

    /// <summary>The loops follow how hard the beams are working: the hum rises with the strength, the crackle is there while cutting.</summary>
    void Mix(float intensity, float cutting, float dt)
    {
        float k = 1f - Mathf.Exp(-12f * dt);
        soundLevel = Mathf.Lerp(soundLevel, intensity, k);
        SetLoop(hum, humVolume * soundLevel, 0.8f + 0.45f * soundLevel);
        SetLoop(whine, whineVolume * soundLevel, 1.6f + 0.5f * soundLevel);
        SetLoop(crackle, crackleVolume * soundLevel * cutting, 1.35f + 0.1f * Mathf.PerlinNoise(Time.time * 9f, 3f));
    }

    static void SetLoop(AudioSource source, float volume, float pitch)
    {
        if (source.clip == null) return;
        source.volume = volume * SoundLevels.Of(source.clip); // the sound's own level, read every frame
        source.pitch = pitch;
        if (volume > 0.002f && !source.isPlaying) source.Play();
        else if (volume <= 0.002f && source.isPlaying) source.Stop();
    }

    // ------------------------------------------------------------------ events

    static int partedAt = -1;
    static AsteroidBody partedBody;

    /// <summary>A cut went through: shake, sparks along the cut and sounds. The positions are used here and now.</summary>
    void OnCutThrough(AsteroidBody body, AsteroidBody half, Vector3 point, Vector3 normal, float area)
    {
        if (partedAt != Time.frameCount || partedBody != body) // every ship with a laser hears of the cut: the rock parts once
        {
            partedAt = Time.frameCount; partedBody = body;
            CameraShake.KickFrom(point, splitShake, splitShakeSeconds, 15f, 120f);
            WorldSound.Play(SoundBank.SliceCrack, point, 1f, Random.Range(0.92f, 1.08f), 40f, 700f); // the body parting, heard where it happens
            Juice.Split(point);
        }
        bool mine = Selected; // the laser in hand hears any cut; a panel burst only its own
        foreach (LaserBeam beam in beams) if (Active(beam) && (beam.Body == body || beam.Body == half)) mine = true;
        if (!mine) return;
        foreach (LaserBeam beam in beams)
        {
            if (beam.Body != body && beam.Body != half) continue;
            beam.Burst(beam.Body.transform.TransformPoint(beam.HitLocal), beam.Body.transform.TransformDirection(beam.HitNormalLocal), splitSparks);
        }
        // the beam's own split sound: the generator winding down (SoundBank.LaserSplitTool); the prefab's click + hiss only if that file is missing
        AudioClip tool = SoundBank.LaserSplitTool;
        if (tool != null) oneShot.PlayOneShot(tool, oneShotVolume * SoundLevels.Of(tool));
        else
        {
            if (splitClip != null) oneShot.PlayOneShot(splitClip, oneShotVolume * SoundLevels.Of(splitClip));
            if (splitHiss != null) oneShot.PlayOneShot(splitHiss, oneShotVolume * 0.7f * SoundLevels.Of(splitHiss));
        }
    }

    void OnCutDropped(AsteroidBody body, string why)
    {
        bool mine = Selected;
        foreach (LaserBeam beam in beams) if (Time.time < beam.PanelUntil && beam.Body == body) mine = true;
        if (mine && stopClip != null) oneShot.PlayOneShot(stopClip, oneShotVolume * 0.6f * SoundLevels.Of(stopClip));
        assembly?.Announce(why);
    }

    // ------------------------------------------------------------------ the HUD line

    const string Warn = "#FF8A5C", Good = "#7BD88F", Dim = "#7B8794";

    /// <summary>The tool panel's one or two short lines: the cut's progress, then what is wrong or what to do.</summary>
    string BuildStatus()
    {
        if (beams.Count == 0) return "";
        if (IsBeacon) return BeaconStatus();
        LaserBeam p = PrimaryBeam();
        string first, second = "";
        switch (p.State)
        {
            case LaserBeamState.NoTarget:
                first = $"<color={Dim}>No body in range.</color> Aim the beam at one (up to {range:0} m).";
                break;
            case LaserBeamState.Blocked:
                first = $"<color={Warn}>Something that is not a body is in the way.</color>";
                break;
            case LaserBeamState.TooThin:
                first = $"<color={Warn}>The plane only grazes this body: nothing to cut.</color>";
                second = $"<color={Dim}>Roll the ship, or aim nearer the middle.</color>";
                break;
            default:
                first = ProgressLine(p, out second);
                break;
        }
        return second.Length > 0 ? first + "\n" + second : first;
    }

    LaserBeam PrimaryBeam()
    {
        LaserBeam best = beams[0];
        foreach (LaserBeam b in beams)
        {
            if (b.Working) return b;
            if (b.Body != null && best.Body == null) best = b;
            else if (b.Hot && !best.Hot && best.Body == null) best = b;
        }
        return best;
    }

    string ProgressLine(LaserBeam p, out string second)
    {
        second = "";
        IShipHeat heat = assembly.Heat;
        string line;
        // The area rate of every beam on this cut (or this plane), so the time left counts all of them.
        float blocks = 0f;
        foreach (LaserBeam b in beams) if (b.Body == p.Body && (b.Cut == p.Cut) && b.State != LaserBeamState.Off && b.State != LaserBeamState.NoTarget && b.Body != null) blocks += b.Blocks;
        float rate = LaserCutting.AreaRate(Mathf.Max(1, Mathf.RoundToInt(blocks)), areaPerBlockSecond);

        if (p.Cut != null)
        {
            LaserCut c = p.Cut;
            int percent = Mathf.FloorToInt(c.Fraction * 100f);
            string left = LaserCutting.FormatSeconds(LaserCutting.SecondsLeft(c.done, c.needed, rate));
            line = $"<b>{percent}%</b>  {c.done:0.#} / {c.needed:0.#} m²" + (c.IsThrough ? "" : $"   <color={Dim}>{left} left at {rate:0.#} m²/s</color>");
        }
        else if (p.AimSection != null && p.AimBody == p.Body && p.Body != null)
        {
            float area = p.AimSection.Area * LaserSampler.AreaScale(p.Body);
            line = $"Cuts {area:0.#} m²   <color={Dim}>{LaserCutting.FormatSeconds(LaserCutting.SecondsLeft(0f, area, rate))} at {rate:0.#} m²/s</color>";
        }
        else line = $"<color={Dim}>Measuring the body...</color>";

        float temperature = heat != null && p.Part != null ? heat.Temperature(p.Part) : PartHeat.AmbientC;
        float shutdown = PartHeat.ShutdownC(PartKind.LaserCutter);
        bool warm = (temperature - PartHeat.AmbientC) > 0.75f * (shutdown - PartHeat.AmbientC);
        bool resumed = p.Cut != null && p.Cut.done > 0.01f;
        if (p.Hot || p.State == LaserBeamState.Hot)
            second = $"<color={Warn}>Too hot to cut ({temperature:0} °C): it keeps its progress while it cools.</color>";
        else if (p.State == LaserBeamState.NoPower)
            second = $"<color={Warn}>Not enough power for the beam (1 MW a block): it keeps its progress.</color>";
        else if (p.State == LaserBeamState.Scanning)
            second = $"<color={Dim}>Waiting for the body to settle.</color>";
        else if (p.State == LaserBeamState.Splitting)
            second = $"<color={Good}>Cut through: splitting the body.</color>";
        else if (warm)
            second = $"<color={Warn}>Getting hot: {temperature:0} of {shutdown:0} °C.</color>";
        else if (p.Working)
            second = $"<color={Dim}>Cutting at {PartDef.LaserCutterPowerUse * p.Blocks / 1000f:0.#} MW</color>" + (resumed ? $"  <color={Good}>old cut</color>" : "");
        else if (resumed)
            second = $"<color={Good}>Lined up with an old cut.</color> <color={Dim}>Hold left mouse to carry on.</color>";
        else
            second = $"<color={Dim}>Hold left mouse to cut along the plane.</color>";
        return line;
    }
}
