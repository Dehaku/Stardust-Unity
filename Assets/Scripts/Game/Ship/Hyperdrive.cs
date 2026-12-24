using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>What the hyperdrive is doing.</summary>
public enum HyperState
{
    /// <summary>Switched off (or never on).</summary>
    Off,
    /// <summary>Switched on and building up its field: nothing moves yet.</summary>
    Spooling,
    /// <summary>Carrying the ship: the speed ramps up to the top and stays there.</summary>
    Engaged,
    /// <summary>Switched off or dropped out: the speed ramps down to nothing.</summary>
    Dropping,
}

/// <summary>
/// The ship's hyperdrive (the Hyperdrive part; H). Press H to switch it on: it spools up for two seconds, then the ship is carried along
/// its facing, ramping to a top speed of about 2.5 km/s for one block of drive (HyperRules). Turn the ship and the direction of travel
/// follows its facing smoothly. Press H again and the speed ramps down; the ship then goes on at the sub-light speed it never lost.
///
/// How it moves (CLAUDE.md, rule 8). The Rigidbody never gets the hyper speed. Each physics step the ship, and what travels with it, is
/// moved by Speed x dt as a teleport (Rigidbody.position), and the floating origin follows as usual when the ship passes ShiftDistance
/// (WorldOrigin, first in the next physics step). What travels with the ship:
///  - everything under the ship's transform (parts, the grinder rig, builder drones, welded bodies in cargo bays and mooring clamps): the
///    ship's own transform carries them;
///  - a body on the tractor's tether: moved by the same amount, so the tether never stretches;
///  - the chase camera: ShipFlight adds Velocity x frame time to the camera before it smooths, so the camera keeps its distance.
/// The ship's Rigidbody is interpolated, so the drawn ship slides along smoothly at the hyper speed between physics steps.
///
/// It drops out by itself when: the power can't be had; every drive is too hot; the player starts building; or the mass lock sees something
/// ahead. Mass lock: it only stops for what is really in its path. It won't engage with something solid ahead within a safe distance, and
/// the look-ahead is the braking distance plus a margin, so the ship has stopped before it gets there. What is solid: stations, live bodies
/// and the home area's things (physics queries); the generator's asteroids along the way, each with its own clearance, loaded or not
/// (AsteroidStreamer.RockLook, AsteroidScan: the drive flies through the gaps of a field); and moons and planets (the generator's data, in
/// galactic doubles: AsteroidStreamer.LockZones). While
/// it is engaged the streamer makes no new live asteroid bodies (AsteroidStreamer.LoadsHeld).
///
/// Power: 1 MW per tier of drive while on (PowerUser.Hyperdrive, the last to be served). Heat: PartHeat.HyperKW per tier in each working drive.
/// Several drives add up: top speed by the square root of their number (a drive of any tier counts as one), power and heat by their tiers.
/// A higher tier spools up faster (the spool time divided by the best working tier) and goes no faster.
/// Put it on the ship root.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Hyperdrive : MonoBehaviour, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Ship map's Hyperdrive action (H) switches the drive on and off.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Steering")]
    [Tooltip("How quickly the direction of travel follows the ship's facing, per second (higher is tighter).")]
    [SerializeField, Range(0.5f, 10f)] float steerSharpness = 2.5f;
    [Tooltip("The most the direction of travel turns, in degrees per second.")]
    [SerializeField, Range(10f, 180f)] float maxTurnRate = 70f;

    [Header("Mass lock")]
    [Tooltip("Metres: the drive won't engage if a lock zone's edge is closer than this along the ship's facing (and never inside a zone).")]
    [SerializeField, Range(0f, 2000f)] float engageClearance = 300f;
    [Tooltip("Metres ahead the drive scans the generator's asteroids along its way, at least, so they are known before the drive needs them.")]
    [SerializeField, Range(1000f, 12000f)] float minScanAhead = 5000f;
    [Tooltip("Seconds between looks at the surroundings while the drive is off (for the HUD's lock readout).")]
    [SerializeField, Range(0.05f, 1f)] float idleLookSeconds = 0.25f;
    [Tooltip("Seconds a message (why it dropped out, why it won't engage) stays on the HUD.")]
    [SerializeField, Range(1f, 10f)] float messageSeconds = 5f;

    /// <summary>Raised when the state changes (old, new).</summary>
    public event Action<HyperState, HyperState> StateChanged;
    /// <summary>Raised with a short text when the drive can't start or drops out (why).</summary>
    public event Action<string> Notice;

    // ---- state
    Rigidbody body;
    ShipAssembly assembly;
    ShipFlight pilot;
    ShipBuildMode build;
    Ship player;
    TowingTether tractor;
    ShipControls actions;
    InputAction aToggle;
    readonly List<ShipPart> drives = new List<ShipPart>();
    bool drivesStale = true;
    bool toggleRequested, wanted, frozen, lockDrop;
    HyperGlide glide;
    HyperState state;
    float spool, speed, referenceTop, lookTimer, messageAt = -100f;
    Vector3 direction = Vector3.forward;
    string message = "";
    LockVerdict verdict;
    int workingBlocks, builtBlocks, workingTiers, bestTier = 1;
    float powerKW, heatKW, heatFraction;
    bool powerRefused;
    readonly List<LockZone> zones = new List<LockZone>();

    // ---- public state
    /// <summary>The drive's state.</summary>
    public HyperState State => state;
    /// <summary>The hyper speed along Direction, in m/s (0 when off). The Rigidbody has none of it.</summary>
    public float Speed => speed;
    /// <summary>The way the ship is being carried: a unit vector in Unity's frame. Follows the ship's facing while the drive runs.</summary>
    public Vector3 Direction => direction;
    /// <summary>The hyper velocity in Unity's frame, in m/s: what the ship is carried at, on top of its Rigidbody velocity.</summary>
    public Vector3 Velocity => direction * speed;
    /// <summary>How fast the ship really goes, sub-light and hyper together, in m/s.</summary>
    public float TotalSpeed => (body != null ? body.linearVelocity + Velocity : Velocity).magnitude;
    /// <summary>0 to 1: how far the field has built up (it holds at 1 once the drive is engaged).</summary>
    public float Spool => spool;
    /// <summary>The top speed the working drives give, in m/s (0 with none).</summary>
    public float TopSpeed => HyperRules.TopSpeed(workingBlocks);
    /// <summary>0 to 1 and more: the speed as a share of what one block of drive gives.</summary>
    public float SpeedFraction => speed / HyperRules.TopSpeedPerBlock;
    /// <summary>The ship has at least one built hyperdrive.</summary>
    public bool Installed => builtBlocks > 0;
    /// <summary>Drives that are built and not shut down by heat (each counts as one block of drive for the top speed, whatever its tier).</summary>
    public int WorkingBlocks => workingBlocks;
    /// <summary>Drives built.</summary>
    public int BuiltBlocks => builtBlocks;
    /// <summary>The highest tier among the working drives: the drive spools up this many times faster.</summary>
    public int BestTier => bestTier;
    /// <summary>Seconds the spool takes now.</summary>
    public float SpoolSeconds => HyperRules.SpoolSecondsAt(bestTier);
    /// <summary>The drive is running at all: spooling, engaged or dropping.</summary>
    public bool Running => state != HyperState.Off;
    /// <summary>The player wants the drive on (it may still be spooling or have been dropped).</summary>
    public bool Wanted => wanted;
    /// <summary>The electricity the drive asked for in the last step, in kW.</summary>
    public float PowerKW => powerKW;
    /// <summary>The heat the working drives made in the last step, in kW.</summary>
    public float HeatKW => heatKW;
    /// <summary>0 to 1: how far the hottest drive is from ambient toward its shutdown temperature.</summary>
    public float HeatFraction => heatFraction;
    /// <summary>The ship's power refused the drive in the last step.</summary>
    public bool PowerRefused => powerRefused;
    /// <summary>The mass lock's last look: what is nearest ahead (or around, when the drive is off), if anything.</summary>
    public LockVerdict Lock => verdict;
    /// <summary>The last thing worth telling the player and how long ago it was (seconds); the HUD shows it for a few seconds.</summary>
    public string Message => message;
    public float MessageAge => Time.unscaledTime - messageAt;
    public bool MessageShown => !string.IsNullOrEmpty(message) && MessageAge < messageSeconds;

    /// <summary>Why the panel's Spool can't be pressed now (the button's text), or null when it can. Only the ship the player flies jumps.</summary>
    public string SpoolRefusal()
    {
        if (player != null && !player.IsPiloted) return "Pilot this ship to jump";
        if (player != null && player.Warp != null && player.Warp.Active) return "Warping";
        if (wanted) return "Already spooling";
        if (player != null && player.Anchor != null && player.Anchor.Anchored) return "Anchored: release the anchor (grinder panel)";
        if (build != null && build.Active) return "Not in build mode";
        if (builtBlocks <= 0) return "No hyperdrive on the ship";
        if (workingBlocks <= 0) return "Hyperdrive too hot";
        return null;
    }

    /// <summary>The panel's Spool: the same as H when the drive is off (the flown ship only). The mass lock may still refuse, and says so in the HUD.</summary>
    public bool RequestSpool()
    {
        if (SpoolRefusal() != null) return false;
        toggleRequested = true;
        return true;
    }

    /// <summary>The panel's Cancel: switches the drive off (it ramps down).</summary>
    public bool RequestCancel()
    {
        if (!wanted) return false;
        toggleRequested = true;
        return true;
    }

    /// <summary>Stops the drive dead, with no ramp down (Creative's instant warp from the map): the followers it carried are put back around the ship.</summary>
    public void StopNow()
    {
        toggleRequested = false;
        wanted = false;
        frozen = false;
        lockDrop = false;
        speed = spool = 0f;
        referenceTop = 0f;
        SetState(HyperState.Off);
    }

    /// <summary>A Hyperdrive's panel: the drive's state and Spool / Cancel on the ship you fly; on any other ship only its state and a note.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.Hyperdrive) return;
        panel.Section("Hyperdrive");
        panel.Readout("State", () => !part.Built ? "Not built yet" : state.ToString() + (state == HyperState.Engaged || state == HyperState.Dropping ? ", " + (speed / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " km/s" : ""));
        panel.Readout("Field", () => Mathf.RoundToInt(spool * 100f) + "% spooled (" + SpoolSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s)");
        if (player != null && !player.IsPiloted) panel.Readout("Jump", () => player.IsPiloted ? "" : "Pilot this ship to jump");
        panel.Button(() => SpoolRefusal() ?? "Spool (engage the drive)", () => RequestSpool(), () => SpoolRefusal() == null);
        panel.Button("Cancel (drop out of hyper)", () => RequestCancel(), () => wanted);
    }

    /// <summary>Debug, for tests driven from a script in Play: presses H once.</summary>
    [NonSerialized] public bool ToggleOverride;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        pilot = GetComponent<ShipFlight>();
        build = GetComponent<ShipBuildMode>();
        player = GetComponent<Ship>();
        tractor = GetComponent<TowingTether>();
        direction = transform.forward;
        glide = GetComponent<HyperGlide>();
        if (glide == null) glide = gameObject.AddComponent<HyperGlide>();
    }

    void OnEnable()
    {
        if (assembly != null) assembly.Changed += OnPartsChanged;
        drivesStale = true;
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aToggle = actions.FindAction("Hyperdrive");
        actions.Enable();
    }

    void OnDisable()
    {
        if (assembly != null) assembly.Changed -= OnPartsChanged;
        actions?.Dispose();
        actions = null;
        aToggle = null;
        if (player != null && player.IsPiloted) AsteroidStreamer.LoadsHeld = false;
        speed = spool = 0f;
        wanted = false;
        state = HyperState.Off;
    }

    void OnPartsChanged() => drivesStale = true;

    void Update()
    {
        if (aToggle != null && (player == null || player.IsPiloted) && aToggle.WasPressedThisFrame()) toggleRequested = true;
        if (ToggleOverride) { toggleRequested = true; ToggleOverride = false; }
    }

    // ------------------------------------------------------------------ the physics step

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Hyperdrive.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Stats == null) return;
        float dt = Time.fixedDeltaTime;
        if (drivesStale) RefreshDrives();
        CountWorking();

        bool building = build != null && build.Active;
        bool piloting = (pilot == null || pilot.InputEnabled) && !building && (player == null || player.IsPiloted);
        if (toggleRequested)
        {
            toggleRequested = false;
            if (piloting || wanted) Toggle();
        }
        if (wanted && !piloting) Drop(building ? "Build mode" : "No pilot", false);
        if (state == HyperState.Off && !wanted && speed <= 0f && spool <= 0f)
        {
            IdleLook(dt);
            if (player != null && player.IsPiloted) AsteroidStreamer.LoadsHeld = false;
            return;
        }

        Vector3 forward = body.rotation * Vector3.forward;
        float top = HyperRules.TopSpeed(workingBlocks);
        if (top > 0f) referenceTop = top;
        float steady = Mathf.Max(top, referenceTop);

        // Power and heat: a drive that is refused electricity, or is too hot to work, drops out.
        if (wanted && workingBlocks <= 0) Drop(builtBlocks > 0 ? "Overheated" : "No drive", false);
        powerKW = HyperRules.PowerKW(Mathf.Max(1, workingTiers));
        bool powered = assembly.Power == null || assembly.Power.Draw(PowerUser.Hyperdrive, powerKW);
        powerRefused = !powered;
        if (!powered && wanted) Drop("Out of power", false);
        if (powered) MakeHeat();

        // Steering: the direction of travel follows the facing (frozen while braking for the mass lock, so the stop is straight).
        if (state == HyperState.Spooling || speed <= 0f) direction = forward;
        else if (!frozen) direction = Follow(direction, forward, dt);

        // Mass lock: look ahead by the braking distance; if a lock zone is in the way, drop out now.
        verdict = Look(direction, forward, HyperRules.Lookahead(speed, steady, wanted, dt));
        // Sectors ahead not yet scanned for asteroids (the background scan can fall behind a fast ship) are not a solid thing: the drive
        // doesn't drop out for them, it slows at its braking rate until the scan catches up (the lookahead shrinks with the speed) and then
        // speeds up again by itself. It brakes the same as a drop would, so it is as safe, and the pilot keeps the drive on.
        bool scanHold = wanted && verdict.Locked && verdict.Kind == LockKind.Scanning;
        if (verdict.Locked && !scanHold)
        {
            if (wanted) { Drop("Mass lock: " + Describe(verdict), true); lockDrop = true; }
            else if (speed > 0f) frozen = true; // braking already: keep it straight
            // While braking for it, the message follows the distance still to go, so the player reads how close they will stop.
            if (lockDrop && !wanted && speed > 0f && MessageShown) message = "Mass lock: " + Describe(verdict);
        }
        if (state == HyperState.Off || wanted) lockDrop = false;

        // The field and the speed.
        if (wanted)
        {
            if (spool < 1f) spool = Mathf.Min(1f, spool + dt / SpoolSeconds);
            else speed = HyperRules.Step(speed, top, !scanHold, dt); // scanHold: slows (see above)
        }
        else
        {
            speed = HyperRules.Step(speed, steady, false, dt);
            if (speed <= HyperRules.StoppedSpeed) speed = 0f;
            if (speed <= 0f) spool = Mathf.Max(0f, spool - dt * 2f / SpoolSeconds);
        }
        SetState(Evaluate());
        if (player != null && player.IsPiloted) AsteroidStreamer.LoadsHeld = state != HyperState.Off;

        if (speed > 0f) Carry(direction * (speed * dt));
        if (state == HyperState.Off) { frozen = false; referenceTop = 0f; }
    }

    HyperState Evaluate()
    {
        if (wanted) return spool < 1f ? HyperState.Spooling : HyperState.Engaged;
        return speed > 0f || spool > 0f ? HyperState.Dropping : HyperState.Off;
    }

    void SetState(HyperState next)
    {
        if (next == state) return;
        HyperState old = state;
        state = next;
        StateChanged?.Invoke(old, next);
    }

    /// <summary>The player pressed H: switch on if it may, or off.</summary>
    void Toggle()
    {
        if (wanted) { Drop(null, false); return; }
        if (!TryEngage(out string why)) { Say(why); return; }
        wanted = true;
        frozen = false;
        direction = body.rotation * Vector3.forward;
        SetState(spool >= 1f ? HyperState.Engaged : HyperState.Spooling);
    }

    /// <summary>Whether the drive may be switched on now, and if not why (the HUD's words).</summary>
    public bool TryEngage(out string why)
    {
        why = null;
        if (player != null && player.Warp != null && player.Warp.Active) { why = "Warping"; return false; }
        if (builtBlocks <= 0) { why = "No hyperdrive on the ship"; return false; }
        if (workingBlocks <= 0) { why = "Hyperdrive too hot"; return false; }
        Vector3 forward = body.rotation * Vector3.forward;
        LockVerdict look = Look(forward, forward, engageClearance);
        verdict = look;
        if (look.Locked) { why = "Mass lock: " + Describe(look); return false; }
        return true;
    }

    /// <summary>Drops the drive: it ramps down. The reason is told to the player (null: they switched it off). Frozen holds the direction for the braking.</summary>
    void Drop(string reason, bool freeze)
    {
        if (!wanted) return;
        wanted = false;
        if (freeze) frozen = true;
        if (reason != null) Say(reason);
    }

    void Say(string text)
    {
        message = text;
        messageAt = Time.unscaledTime;
        if (player == null || player.IsPiloted) MessageLog.Add(text, MessageKind.Warning);
        Notice?.Invoke(text);
    }

    // ------------------------------------------------------------------ drives, power, heat

    void RefreshDrives()
    {
        drivesStale = false;
        drives.Clear();
        builtBlocks = 0;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (p.Kind != PartKind.Hyperdrive || !p.Built) continue;
            drives.Add(p);
            builtBlocks++;
        }
    }

    void CountWorking()
    {
        workingBlocks = 0;
        workingTiers = 0;
        heatFraction = 0f;
        int best = 0, bestBuilt = 1;
        foreach (ShipPart p in drives)
        {
            bestBuilt = Mathf.Max(bestBuilt, p.Tier);
            if (assembly.Heat != null)
            {
                float fraction = Mathf.InverseLerp(PartHeat.AmbientC, PartHeat.ShutdownC(p.Kind), assembly.Heat.Temperature(p));
                heatFraction = Mathf.Max(heatFraction, fraction);
                if (assembly.Heat.IsShutdown(p)) continue;
            }
            workingBlocks++;
            workingTiers += p.Tier;
            best = Mathf.Max(best, p.Tier);
        }
        bestTier = best > 0 ? best : bestBuilt;
    }

    /// <summary>Each working drive makes its heat while the drive runs (more at speed than while it spools).</summary>
    void MakeHeat()
    {
        IShipHeat heat = assembly.Heat;
        if (heat == null) return;
        float share = state == HyperState.Spooling ? 0.5f : 1f;
        heatKW = 0f;
        foreach (ShipPart p in drives)
        {
            if (heat.IsShutdown(p)) continue;
            float kW = HyperRules.HeatKW(p.Tier) * share;
            heat.Produce(p, kW);
            heatKW += kW;
        }
    }

    // ------------------------------------------------------------------ moving

    Vector3 Follow(Vector3 from, Vector3 to, float dt)
    {
        float angle = Vector3.Angle(from, to);
        if (angle < 0.01f) return to;
        float step = Mathf.Min(angle * HyperRules.FollowShare(steerSharpness, dt), maxTurnRate * dt);
        return Vector3.RotateTowards(from, to, step * Mathf.Deg2Rad, 0f).normalized;
    }

    /// <summary>Moves the ship, and everything that doesn't ride on its transform, by this much (Unity metres).</summary>
    void Carry(Vector3 delta)
    {
        body.position += delta;
        Rigidbody towed = null;
        if (tractor != null && tractor.Latched && tractor.LatchedBody != null)
        {
            towed = tractor.LatchedBody.GetComponent<Rigidbody>();
            if (towed != null && towed.isKinematic) towed = null;
            if (towed != null) towed.position += delta;
        }
        glide.Carried(towed); // HyperGlide draws them smoothly between the steps (a teleported Rigidbody is not interpolated)
    }

    // ------------------------------------------------------------------ mass lock

    void IdleLook(float dt)
    {
        lookTimer -= dt;
        if (lookTimer > 0f || builtBlocks <= 0) { if (builtBlocks <= 0) verdict = LockVerdict.Clear; return; }
        lookTimer = idleLookSeconds;
        Vector3 forward = body.rotation * Vector3.forward;
        verdict = Look(forward, forward, engageClearance);
    }

    static string Describe(LockVerdict v)
    {
        if (v.Kind == LockKind.Scanning) return "Scanning ahead";
        string name = v.Kind == LockKind.GasGiant ? "Gas giant" : v.Kind.ToString();
        double m = Math.Max(0.0, v.Surface);
        return name + " " + (m < 1000.0 ? Math.Round(m).ToString("0") + " m" : (m / 1000.0).ToString("0.0") + " km");
    }

    /// <summary>
    /// The nearest lock zone along the direction of travel within the distance (also along the ship's facing, which the direction is
    /// turning toward): the generator's data in galactic doubles, and whatever is solid in the scene's physics.
    /// </summary>
    LockVerdict Look(Vector3 along, Vector3 facing, double lookahead)
    {
        GalacticPosition at = WorldOrigin.ToGalactic(body.position);
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        LockVerdict best = LockVerdict.Clear;
        if (streamer != null && streamer.Initialised)
        {
            IReadOnlyList<LockZone> data = streamer.LockZones(at);
            double scanAhead = Math.Max(minScanAhead, lookahead * 1.5);
            Double3 alongD = WorldOrigin.ToDouble3(along), facingD = WorldOrigin.ToDouble3(facing);
            IReadOnlyList<LockZone> suns = StarZones(at);
            best = Nearer(best, MassLock.Look(at, alongD, lookahead, data));
            best = Nearer(best, MassLock.Look(at, alongD, lookahead, suns));
            best = Nearer(best, streamer.RockLook(at, alongD, lookahead, scanAhead));
            if (Vector3.Angle(along, facing) > 3f)
            {
                best = Nearer(best, MassLock.Look(at, facingD, lookahead, data));
                best = Nearer(best, MassLock.Look(at, facingD, lookahead, suns));
                best = Nearer(best, streamer.RockLook(at, facingD, lookahead, scanAhead));
            }
        }
        best = Nearer(best, HyperPhysicsLook.Look(body, assembly, tractor, along, lookahead));
        return best;
    }

    // The stars around, as lock zones: rebuilt only when the ship moves into another star cell (a star cell is 130 km; the 27 around cover 195 km
    // every way, far more than the longest lookahead), so the per-step cost is a few ray tests.
    readonly List<LockZone> starZones = new List<LockZone>();
    readonly List<Star> starScratch = new List<Star>();
    readonly List<GasGiant> giantScratch = new List<GasGiant>();
    StarLayout starsFor;
    Long3 starCell;
    bool starZonesBuilt;
    int starVersion;

    IReadOnlyList<LockZone> StarZones(GalacticPosition at)
    {
        StarLayout stars = Envelopes.Stars;
        if (stars == null) return starZones;
        Long3 cell = StarLayout.CellOf(at);
        if (!starZonesBuilt || stars != starsFor || cell != starCell || stars.Version != starVersion)
        {
            starsFor = stars; starVersion = stars.Version; starCell = cell; starZonesBuilt = true;
            stars.Around(at, starScratch);
            starZones.Clear();
            foreach (Star s in starScratch) starZones.Add(MassLock.OfStar(s));
            GasGiantLayout giants = Envelopes.GasGiants; // gas giants stop the drive like stars
            if (giants != null)
            {
                giantScratch.Clear();
                giants.GiantsNear(at, StarLayout.CellSize * 1.5, giantScratch);
                foreach (GasGiant g in giantScratch) starZones.Add(MassLock.OfGiant(g));
            }
        }
        return starZones;
    }

    static LockVerdict Nearer(LockVerdict a, LockVerdict b) => !b.Locked ? a : !a.Locked || b.Distance < a.Distance ? b : a;
}
