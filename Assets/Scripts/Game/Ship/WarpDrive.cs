using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>What the warp drive is doing.</summary>
public enum WarpState
{
    Idle,
    /// <summary>The ship is turning to face the map target (nothing is charged yet).</summary>
    Aligning,
    /// <summary>The drive is filling its energy from the ship's power; red lightning plays.</summary>
    Charging,
    /// <summary>The bubble: controls locked, the ship held still; it moves at the instant the bubble is full.</summary>
    Bubble,
}

/// <summary>
/// The ship's warp drive (the Warp Drive part). A warp is asked for from the map (Warp beside Align: the ship aligns first, then charges) or from the
/// drive's panel (straight ahead, 0 / 25 / 125 / 625 km, no align). Charging draws the energy WarpRules.ChargeEnergyKJ from the ship's power over
/// WarpRules.ChargeSeconds; power refused, a drive too hot or lost, a mass lock zone, build mode or the player cancelling ends it with the energy lost.
/// When charged, the bubble grows out of the drive (WarpFx), all controls are locked and the ship (and what rides with it) is held still. The
/// instant it is full: every storage network of every warping ship turns WarpRules.GooShare of its matter into Organic Goo, and the ship moves.
///
/// Floating origin: the target is a GalacticPosition and the arrival is worked out in doubles. The move is: the followers within carry distance are
/// switched off and everything left behind is stored as data (FleetManager), the origin is moved to the arrival's sector (WorldOrigin.MoveOrigin,
/// applied at the start of the next physics step), and in the step after it (this component runs right after WorldOrigin, first of all) the ship is
/// put at WorldOrigin.ToUnity(arrival) with zero velocity, the towed body at its offset, the followers around it, and the camera snaps. Nothing is
/// ever put at a far float position by this component. Docked ships ride on the root body's transform. Only the ship the player flies warps.
/// </summary>
[DefaultExecutionOrder(-9000)] // right after WorldOrigin (-10000): the step after a move of the origin, the ship is placed before anything else reads it
[RequireComponent(typeof(Rigidbody))]
public sealed class WarpDrive : MonoBehaviour, IPartPanelSource
{
    [Tooltip("Seconds a message (why a warp can't start or was cancelled) stays on the HUD.")]
    [SerializeField, Range(1f, 10f)] float messageSeconds = 5f;
    [Tooltip("Seconds between looks at the mass lock zones around the ship while idle (for the refusal text).")]
    [SerializeField, Range(0.1f, 1f)] float lookSeconds = 0.25f;
    [Tooltip("Seconds of refused power the charge waits out before it is cancelled.")]
    [SerializeField, Range(0f, 1f)] float powerGrace = 0.3f;

    /// <summary>Raised with a short text when a warp can't start or is cancelled, and when one starts.</summary>
    public event Action<string> Notice;

    Rigidbody body;
    ShipAssembly assembly;
    ShipFlight flight;
    ShipBuildMode build;
    Ship ship;
    TowingTether tractor;
    Hyperdrive hyper;
    WarpFx fx;

    readonly List<ShipPart> drives = new List<ShipPart>();
    bool drivesStale = true;
    int builtCount, workingCount, workingTiers, bestTier = 1;
    float heatFraction;

    WarpState state;
    float charge;           // 0..1
    double chargeSeconds;   // total seconds the charge takes
    float drawKW;           // power drawn per step while charging
    float refusedFor;
    int tiersAtStart, drivesAtStart;
    float massAtStart;
    string message = "";
    float messageAt = -100f;
    float lookTimer;
    string lockText;        // why the ship is inside a mass lock zone now, or null

    // What was asked for.
    bool forward;                     // straight ahead (metres), else to a map target
    double forwardMetres;
    GalacticPosition target;
    Func<GalacticPosition?> track;    // a moving target (a ship): where it is now
    double standoff;
    double plannedMetres;
    string targetName;

    // The bubble and the move.
    float bubbleT;
    bool full, moved, awaitPlace, inputLocked;
    GalacticPosition arrivalCom;
    Quaternion arrivalRotation;
    Vector3 comLocal;
    Rigidbody towedBody;
    Vector3 towedLocal;
    Quaternion towedRotation;
    bool brake;
    readonly List<Ship> groupScratch = new List<Ship>();
    readonly List<int> idScratch = new List<int>();
    readonly List<Ship> followerScratch = new List<Ship>();
    readonly List<Ship> riders = new List<Ship>();                          // followers (or their docked groups' roots) warping with this ship, each in its own bubble
    readonly List<(Vector3 position, Quaternion rotation)> riderOffsets = new List<(Vector3, Quaternion)>(); // in this ship's frame, at the move
    readonly List<Ship> riderGroup = new List<Ship>();
    readonly HashSet<object> netsDone = new HashSet<object>();
    readonly List<LockZone> zones = new List<LockZone>();
    readonly List<Star> starScratch = new List<Star>();
    readonly List<GasGiant> giantScratch = new List<GasGiant>();

    // ---- public state

    public WarpState State => state;
    /// <summary>0 to 1: how far the charge has got.</summary>
    public float Charge => charge;
    /// <summary>A warp is under way (aligning, charging or in the bubble).</summary>
    public bool Active => state != WarpState.Idle;
    /// <summary>The bubble is up: controls are locked.</summary>
    public bool Busy => state == WarpState.Bubble;
    /// <summary>Where the ship is going (a map target, or the point straight ahead).</summary>
    public GalacticPosition Target => target;
    /// <summary>The ship has at least one built warp drive.</summary>
    public bool Installed => builtCount > 0;
    /// <summary>The best working tier (the ship's range).</summary>
    public int BestTier => bestTier;
    /// <summary>How far the ship can warp, in metres.</summary>
    public double RangeMetres => WarpRules.RangeMetres(bestTier);
    public float HeatFraction => heatFraction;
    public string Message => message;
    public float MessageAge => Time.unscaledTime - messageAt;
    public bool MessageShown => !string.IsNullOrEmpty(message) && MessageAge < messageSeconds;
    /// <summary>Seconds of the bubble left (0 outside it).</summary>
    public float BubbleLeft => state == WarpState.Bubble ? Mathf.Max(0f, WarpRules.BubbleSeconds - bubbleT) : 0f;
    /// <summary>Where the warp is headed, for the HUD ("125 km", "Warp Brake").</summary>
    public string TargetLabel => forward ? (forwardMetres <= 0.0 ? "Warp Brake" : WarpRules.Describe(forwardMetres) + " ahead") : (string.IsNullOrEmpty(targetName) ? WarpRules.Describe(plannedMetres) : targetName);

    // ------------------------------------------------------------------ refusals and requests

    /// <summary>Why a warp of this many metres can't be asked for now (the panel's and the map's words), or null when it can.</summary>
    public string Refusal(double metres)
    {
        string why = BaseRefusal();
        if (why != null) return why;
        if (Free) return null; // Creative: any distance
        if (metres > 0.0 && lockText != null) return lockText;
        if (!WarpRules.InRange(metres, bestTier))
        {
            int need = WarpRules.TierFor(metres);
            return need > PartDef.TierCount ? "Out of range" : "Needs tier " + need;
        }
        return null;
    }

    /// <summary>Why a warp to a map target can't be asked for now, or null. The distance is the straight line less the stand-off (the arrival can differ a little).</summary>
    public string RefusalTo(GalacticPosition at, double standOff)
    {
        string why = Free ? FreeRefusal() : BaseRefusal();
        if (why != null) return why;
        if (lockText != null && !Free) return lockText;
        double metres = Math.Max(0.0, (at - WorldOrigin.ToGalactic(body.worldCenterOfMass)).Length - standOff);
        if (metres < MinMetres) return "Already there";
        return Free ? null : Refusal(metres);
    }

    const double MinMetres = 50.0;

    /// <summary>Creative mode: a warp needs no drive, no range, no power and ignores mass lock zones (the arrival still stands off them).</summary>
    static bool Free => Player.Active != null && Player.Active.Creative;

    const double FreeChargeSeconds = 1.5;

    /// <summary>What still stops the map's warp in Creative: nothing but a warp already in its bubble, or no ship being flown.</summary>
    string FreeRefusal()
    {
        if (ship != null && !ship.IsPiloted) return "Pilot this ship to warp";
        if (state == WarpState.Bubble) return "Warping…";
        if (Pilot.PendingId >= 0) return "Switching ships";
        return null;
    }

    /// <summary>
    /// Creative's warp from the map: the bubble starts at once, with no turning and no charge, whatever the heat. What would be in the way is
    /// let go first: the hyperdrive stops dead, the anchor is released, and the bubble leaves build mode and stops an align.
    /// </summary>
    void StartFree()
    {
        if (hyper != null && hyper.Running) hyper.StopNow();
        if (ship != null && ship.Anchor != null && ship.Anchor.Anchored) ship.Anchor.Set(false, out _);
        brake = false;
        charge = 0f;
        lookTimer = 0f;
        BeginBubble();
    }

    string BaseRefusal()
    {
        if (ship != null && !ship.IsPiloted) return "Pilot this ship to warp";
        if (state == WarpState.Bubble) return "Warping…";
        if (state != WarpState.Idle) return "Already warping";
        if (build != null && build.Active) return "Not in build mode";
        if (hyper != null && hyper.Running) return "Hyperdrive running";
        if (ship != null && ship.Anchor != null && ship.Anchor.Anchored) return "Anchored: release the anchor (grinder panel)";
        if (Pilot.PendingId >= 0) return "Switching ships";
        if (Free) return null;
        if (builtCount <= 0) return "No warp drive";
        if (workingCount <= 0) return "Warp drive too hot";
        return null;
    }

    /// <summary>The panel's Warp N km: straight ahead along the ship's facing, no align. Zero is the Warp Brake.</summary>
    public bool RequestWarpForward(double metres, out string why)
    {
        why = Refusal(metres);
        if (why != null) { Say(why); return false; }
        forward = true;
        forwardMetres = metres;
        track = null;
        targetName = null;
        GalacticPosition destination = ComputeDestination(out double moveMetres);
        plannedMetres = moveMetres;
        target = destination;
        return BeginCharge(out why);
    }

    /// <summary>The map's Warp: align to the target, then charge (in Creative the bubble starts at once). The arrival is a stand-off short of the target, outside any mass lock zone.</summary>
    public bool RequestWarpTo(GalacticPosition at, double standOff, out string why) => RequestWarpTo(at, standOff, null, null, out why);

    /// <summary>The same for a moving target (track says where it is now) and with a name for the HUD.</summary>
    public bool RequestWarpTo(GalacticPosition at, double standOff, Func<GalacticPosition?> tracker, string name, out string why)
    {
        why = RefusalTo(at, standOff);
        if (why != null) { Say(why); return false; }
        forward = false;
        target = at;
        track = tracker;
        standoff = standOff;
        targetName = name;
        GalacticPosition destination = ComputeDestination(out double moveMetres);
        why = moveMetres < MinMetres ? "Already there" : Free ? null : Refusal(moveMetres);
        if (why != null) { Say(why); return false; }
        plannedMetres = moveMetres;
        if (Free) { StartFree(); return true; }
        ShipAlign align = ShipAlign.For(ship);
        if (align == null) { why = "No flight controls"; Say(why); return false; }
        align.Begin(target);
        SetState(WarpState.Aligning);
        Say("Warp: aligning" + (string.IsNullOrEmpty(name) ? "" : " to " + name));
        return true;
    }

    /// <summary>The panel's Cancel warp: aligning or charging stops; the energy already charged is lost. Once the bubble is up nothing stops it.</summary>
    public bool Cancel() => Cancel("Warp cancelled");

    bool Cancel(string why)
    {
        if (state != WarpState.Aligning && state != WarpState.Charging) return false;
        if (!forward) ShipAlign.For(ship)?.Stop();
        charge = 0f;
        fx?.SetCharge(0f);
        SetState(WarpState.Idle);
        Say(why);
        return true;
    }

    // ------------------------------------------------------------------ the panel

    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.WarpDrive) return;
        panel.Section("Warp drive");
        panel.Readout("State", () => !part.Built ? "Not built yet" : StateText());
        panel.Readout("Range", () => WarpRules.Describe(RangeMetres) + " (tier " + bestTier + ")");
        panel.Readout("Charge", () => Mathf.RoundToInt(charge * 100f) + "%");
        foreach (double km in WarpRules.PanelKm)
        {
            double metres = km * 1000.0;
            string label = km <= 0.0 ? "Warp 0 km (Warp Brake)" : "Warp " + WarpRules.Describe(metres);
            panel.Button(() => Refusal(metres) ?? label, () => RequestWarpForward(metres, out _), () => Refusal(metres) == null);
        }
        panel.Button("Cancel warp", () => Cancel(), () => state == WarpState.Aligning || state == WarpState.Charging, () => state == WarpState.Aligning || state == WarpState.Charging);
    }

    string StateText()
    {
        switch (state)
        {
            case WarpState.Aligning: return "Aligning to " + TargetLabel;
            case WarpState.Charging: return "Charging for " + TargetLabel;
            case WarpState.Bubble: return "Warp bubble, " + BubbleLeft.ToString("0", CultureInfo.InvariantCulture) + " s";
            default: return workingCount <= 0 && builtCount > 0 ? "Too hot" : "Ready";
        }
    }

    /// <summary>One line for the map's panel while a warp is under way, or null.</summary>
    public string StatusLine()
    {
        switch (state)
        {
            case WarpState.Aligning: return "Warp · aligning";
            case WarpState.Charging: return "Warp · charging " + Mathf.RoundToInt(charge * 100f) + "%";
            case WarpState.Bubble: return "Warp · bubble " + BubbleLeft.ToString("0", CultureInfo.InvariantCulture) + " s";
            default: return null;
        }
    }

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        flight = GetComponent<ShipFlight>();
        build = GetComponent<ShipBuildMode>();
        ship = GetComponent<Ship>();
        tractor = GetComponent<TowingTether>();
        hyper = GetComponent<Hyperdrive>();
    }

    void OnEnable()
    {
        if (assembly != null) assembly.Changed += OnPartsChanged;
        Pilot.Changed += OnPilotChanged;
        drivesStale = true;
    }

    void OnDisable()
    {
        if (assembly != null) assembly.Changed -= OnPartsChanged;
        Pilot.Changed -= OnPilotChanged;
        if (state == WarpState.Bubble || inputLocked) Unlock();
        if (state == WarpState.Aligning) ShipAlign.For(ship)?.Stop();
        state = WarpState.Idle;
        charge = 0f;
    }

    void OnPartsChanged() => drivesStale = true;

    void OnPilotChanged(Ship from, Ship to)
    {
        if (from == ship && (state == WarpState.Aligning || state == WarpState.Charging)) Cancel("Warp cancelled: switched ships");
    }

    void SetState(WarpState next)
    {
        if (next == state) return;
        state = next;
        if (ship != null && ship.IsPiloted) AsteroidStreamer.LoadsHeld = false;
    }

    void Say(string text)
    {
        message = text;
        messageAt = Time.unscaledTime;
        Notice?.Invoke(text);
        if (assembly != null && ship != null && ship.IsPiloted) assembly.Announce(text);
    }

    // ------------------------------------------------------------------ the physics step

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.WarpDrive.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Stats == null) return;
        float dt = Time.fixedDeltaTime;
        if (drivesStale) RefreshDrives();
        CountWorking();

        if (awaitPlace) { Place(); return; }
        switch (state)
        {
            case WarpState.Idle: IdleLook(dt); break;
            case WarpState.Aligning: StepAlign(); break;
            case WarpState.Charging: StepCharge(dt); break;
            case WarpState.Bubble: StepBubble(dt); break;
        }
    }

    void IdleLook(float dt)
    {
        lookTimer -= dt;
        if (lookTimer > 0f) return;
        lookTimer = lookSeconds;
        lockText = builtCount > 0 && ship != null && ship.IsPiloted ? InsideLock() : null;
    }

    /// <summary>Why the ship may not warp from here (inside a mass lock zone), or null.</summary>
    string InsideLock()
    {
        GalacticPosition at = WorldOrigin.ToGalactic(body.worldCenterOfMass);
        CollectZones(at, zones);
        for (int i = 0; i < zones.Count; i++)
            if (zones[i].Gap(at) < 0.0) return "Mass lock: " + zones[i].Kind;
        Vector3 forwardDir = body.rotation * Vector3.forward;
        LockVerdict look = HyperPhysicsLook.Look(body, assembly, tractor, forwardDir, 60.0);
        if (look.Locked && look.Inside) return "Mass lock: " + look.Kind;
        return null;
    }

    void StepAlign()
    {
        if (!Piloting()) { Cancel("Warp cancelled"); return; }
        ShipAlign align = ShipAlign.For(ship);
        if (align == null || !align.IsActive) { Cancel("Warp cancelled: alignment stopped"); return; }
        if (track != null)
        {
            GalacticPosition? now = track();
            if (now.HasValue) { target = now.Value; align.Begin(target); }
        }
        if (workingCount <= 0 && !Free) { Cancel("Warp cancelled: drive too hot"); return; }
        if (align.AngleLeftDegrees > AlignMath.DoneDegrees) return;
        // Faced: work out the arrival again (the target may have moved) and start charging.
        GalacticPosition destination = ComputeDestination(out double moveMetres);
        plannedMetres = moveMetres;
        string why = moveMetres < MinMetres ? "Already there" : (Free || WarpRules.InRange(moveMetres, bestTier)) ? null : "Needs tier " + WarpRules.TierFor(moveMetres);
        if (why != null) { Cancel("Warp cancelled: " + why); return; }
        string lockWhy = Free ? null : InsideLock();
        if (lockWhy != null) { Cancel("Warp cancelled: " + lockWhy); return; }
        BeginCharge(out _);
    }

    /// <summary>Starts the charge (the facing is held by the align, if any).</summary>
    bool BeginCharge(out string why)
    {
        why = null;
        brake = forward && forwardMetres <= 0.0;
        massAtStart = WarpMass();
        double metres = brake ? 0.0 : plannedMetres;
        tiersAtStart = Mathf.Max(1, workingTiers);
        drivesAtStart = workingCount;
        double energy = WarpRules.ChargeEnergyKJ(metres, massAtStart);
        chargeSeconds = Math.Max(0.05, WarpRules.ChargeSeconds(metres, massAtStart, tiersAtStart));
        drawKW = (float)(energy / chargeSeconds);
        if (Free) { chargeSeconds = FreeChargeSeconds; drawKW = 0f; }
        charge = 0f;
        refusedFor = 0f;
        EnsureFx();
        SetState(WarpState.Charging);
        Say(brake ? "Warp Brake: charging" : "Warping " + WarpRules.Describe(metres) + ": charging");
        return true;
    }

    bool Piloting() => ship == null || ship.IsPiloted;

    void StepCharge(float dt)
    {
        if (!Piloting()) { Cancel("Warp cancelled: switched ships"); return; }
        if (build != null && build.Active) { Cancel("Warp cancelled: build mode"); return; }
        if (hyper != null && hyper.Running) { Cancel("Warp cancelled: hyperdrive running"); return; }
        bool free = Free;
        if (!free && workingCount <= 0) { Cancel(builtCount > 0 ? "Warp cancelled: drive overheated" : "Warp cancelled: drive lost"); return; }
        if (!free && (workingCount < drivesAtStart || workingTiers < tiersAtStart)) { Cancel("Warp cancelled: drive lost or too hot"); return; }
        if (!forward)
        {
            if (track != null) { GalacticPosition? now = track(); if (now.HasValue) target = now.Value; }
        }
        if (!brake)
        {
            lookTimer -= dt;
            if (lookTimer <= 0f)
            {
                lookTimer = lookSeconds;
                lockText = free ? null : InsideLock();
                if (lockText != null) { Cancel("Warp cancelled: " + lockText); return; }
                ComputeDestination(out _); // keeps the arrival's asteroid sectors generating, so they are known when the bubble is full
            }
        }

        bool powered = free || assembly.Power == null || assembly.Power.Draw(PowerUser.Hyperdrive, drawKW);
        if (!powered)
        {
            refusedFor += dt;
            if (refusedFor > powerGrace) { Cancel("Warp cancelled: out of power"); return; }
        }
        else
        {
            refusedFor = 0f;
            charge = Mathf.Min(1f, charge + (float)(dt / chargeSeconds));
            if (!free) MakeHeat();
        }
        fx?.SetCharge(charge);
        if (charge >= 1f) BeginBubble();
    }

    void MakeHeat()
    {
        IShipHeat heat = assembly.Heat;
        if (heat == null) return;
        foreach (ShipPart p in drives)
            if (!heat.IsShutdown(p)) heat.Produce(p, WarpRules.HeatKW(p.Tier));
    }

    // ------------------------------------------------------------------ the bubble

    void BeginBubble()
    {
        ShipAlign.For(ship)?.Stop();
        SetState(WarpState.Bubble);
        bubbleT = 0f;
        full = moved = awaitPlace = false;
        if (build != null && build.Active) build.Leave();
        Lock();
        EnsureFx();
        fx.SetCharge(0f);
        fx.PlayBubble(BubbleRadius(), () => full = true);
        // The followers that come along (FleetManager.FollowersOf: a docked group stands as its root) each get a bubble of their own.
        riders.Clear();
        ship.Fleet?.FollowersOf(ship, riders);
        foreach (Ship r in riders)
        {
            WarpFx rfx = r.GetComponent<WarpFx>();
            if (rfx == null) rfx = r.gameObject.AddComponent<WarpFx>();
            rfx.SetSources(null); // no drive of its own: the bubble grows from the middle of the ship
            rfx.PlayBubble(GroupRadius(r) * 1.25f + 4f, null);
        }
        Say(brake ? "Warp Brake" : "Warping to " + (string.IsNullOrEmpty(targetName) ? WarpRules.Describe(plannedMetres) + " away" : targetName));
    }

    void StepBubble(float dt)
    {
        bubbleT += dt;
        if (build != null && build.Active) build.Leave();
        if (flight != null && flight.InputEnabled) flight.InputEnabled = false;
        if (tractor != null && tractor.InputEnabled) tractor.InputEnabled = false;
        if (!moved && !brake)
        {
            lookTimer -= dt;
            if (lookTimer <= 0f) { lookTimer = lookSeconds; ComputeDestination(out _); } // with no charge before it (Creative), the bubble gets the arrival's sectors scanned
        }
        if (!moved && (full || bubbleT >= WarpRules.GrowSeconds + 1f)) { Move(); }
        HoldStill();
        bool fxDone = fx == null || !fx.BubbleActive;
        if (moved && !awaitPlace && bubbleT >= WarpRules.BubbleSeconds && fxDone) EndBubble();
        else if (moved && !awaitPlace && bubbleT >= WarpRules.BubbleSeconds + 3f) EndBubble(); // the effect never reported: don't hold the ship for ever
    }

    void EndBubble()
    {
        riders.Clear();
        Unlock();
        SetState(WarpState.Idle);
        charge = 0f;
    }

    void Lock()
    {
        inputLocked = true;
        if (flight != null) flight.InputEnabled = false;
        if (tractor != null) tractor.InputEnabled = false;
    }

    void Unlock()
    {
        inputLocked = false;
        bool building = build != null && build.Active;
        if (flight != null) flight.InputEnabled = !building;
        if (tractor != null) tractor.InputEnabled = !building;
    }

    /// <summary>Zero velocity for the ship and what is held with it.</summary>
    void HoldStill()
    {
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        if (towedBody != null && !towedBody.isKinematic) { towedBody.linearVelocity = Vector3.zero; towedBody.angularVelocity = Vector3.zero; }
        if (state != WarpState.Bubble) return;
        foreach (Ship r in riders)
            if (r != null && r.Body != null && !r.Body.isKinematic) { r.Body.linearVelocity = Vector3.zero; r.Body.angularVelocity = Vector3.zero; }
    }

    // ------------------------------------------------------------------ the move

    /// <summary>The bubble is full: turn cargo to Goo, and send the ship (and what comes with it) to the arrival.</summary>
    void Move()
    {
        moved = true;
        FleetManager fleet = ship != null ? ship.Fleet : null;
        MakeGoo(riders);
        HoldStill();
        if (brake) return;

        GalacticPosition destination = ComputeDestination(out double moveMetres);
        GalacticPosition shipAt = WorldOrigin.ToGalactic(body.worldCenterOfMass);
        arrivalCom = destination;
        comLocal = Quaternion.Inverse(body.rotation) * (body.worldCenterOfMass - body.position);
        arrivalRotation = body.rotation;
        if (!forward)
        {
            Vector3 toward = WorldOrigin.ToVector3(target - destination);
            if (toward.sqrMagnitude > 1f)
            {
                Vector3 up = body.rotation * Vector3.up;
                if (Mathf.Abs(Vector3.Dot(toward.normalized, up)) > 0.99f) up = body.rotation * Vector3.forward;
                arrivalRotation = Quaternion.LookRotation(toward, up);
            }
        }

        // What comes along.
        towedBody = null;
        if (tractor != null && tractor.Latched && tractor.LatchedBody != null)
        {
            Rigidbody towed = tractor.LatchedBody.GetComponent<Rigidbody>();
            if (towed != null && !towed.isKinematic)
            {
                towedBody = towed;
                towedLocal = Quaternion.Inverse(body.rotation) * (towed.position - body.position);
                towedRotation = Quaternion.Inverse(body.rotation) * towed.rotation;
            }
        }
        // The riders are remembered in this ship's frame and put back around it at the arrival (they stay live, so their bubbles play on).
        riderOffsets.Clear();
        Quaternion inverse = Quaternion.Inverse(body.rotation);
        foreach (Ship r in riders)
            riderOffsets.Add((inverse * (r.Body.position - body.position), inverse * r.Body.rotation));
        if (fleet != null) fleet.FreezeLeftBehind(ship); // ships that stay are data from now on: nothing reads their far float positions
        WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(destination));
        awaitPlace = true;
    }

    /// <summary>The step after the origin moved (this runs right after WorldOrigin): the ship is put at the arrival, stopped.</summary>
    void Place()
    {
        awaitPlace = false;
        Vector3 position = WorldOrigin.ToUnity(arrivalCom) - arrivalRotation * comLocal;
        ship.Place(position, arrivalRotation, Vector3.zero, false);
        ClearEffects();
        if (towedBody != null)
        {
            towedBody.position = position + arrivalRotation * towedLocal;
            towedBody.rotation = arrivalRotation * towedRotation;
            towedBody.linearVelocity = Vector3.zero;
            towedBody.angularVelocity = Vector3.zero;
            towedBody.transform.SetPositionAndRotation(towedBody.position, towedBody.rotation);
            Physics.SyncTransforms();
        }
        for (int i = 0; i < riders.Count && i < riderOffsets.Count; i++)
        {
            Ship r = riders[i];
            if (r == null || !r.isActiveAndEnabled) continue;
            r.Place(position + arrivalRotation * riderOffsets[i].position, arrivalRotation * riderOffsets[i].rotation, Vector3.zero, false);
        }
        riderOffsets.Clear();
        if (flight != null) flight.SnapCamera();
        AsteroidStreamer.LoadsHeld = false;
    }

    /// <summary>Trails and the smoke of thrusters are cleared (they would streak across the jump); the warp effect's own particles stay.</summary>
    void ClearEffects()
    {
        foreach (TrailRenderer t in GetComponentsInChildren<TrailRenderer>(true)) t.Clear();
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
            if (ps.GetComponentInParent<WarpFx>() == null) ps.Clear(true);
    }

    // ------------------------------------------------------------------ arrival and mass

    /// <summary>Where the ship ends up: straight ahead, or a stand-off short of the target; pulled back out of any mass lock zone there.</summary>
    GalacticPosition ComputeDestination(out double metres)
    {
        GalacticPosition from = WorldOrigin.ToGalactic(body.worldCenterOfMass);
        GalacticPosition raw;
        if (forward)
        {
            Vector3 f = body.rotation * Vector3.forward;
            raw = from + WorldOrigin.ToDouble3(f.normalized) * forwardMetres;
            if (forwardMetres <= 0.0) { metres = 0.0; return from; }
        }
        else
        {
            if (track != null) { GalacticPosition? now = track(); if (now.HasValue) target = now.Value; }
            raw = WarpRules.StandOff(from, target, standoff);
        }
        CollectZones(raw, zones);
        GalacticPosition arrival = ClearOfRocks(WarpRules.ClearOf(raw, from, zones), from);
        metres = (arrival - from).Length;
        return arrival;
    }

    /// <summary>Metres of the way in to the arrival that are checked for the generator's asteroids.</summary>
    const double RockApproach = 2000.0;

    /// <summary>
    /// The arrival pulled back along the way in so it doesn't land in an asteroid (or within its clearance): the generator's asteroids, loaded or not
    /// (AsteroidStreamer.RockLook). The look starts the sectors' generation in the background; the charge keeps asking, so by the time the bubble is
    /// full they are known. Sectors still being scanned are taken as clear.
    /// </summary>
    GalacticPosition ClearOfRocks(GalacticPosition arrival, GalacticPosition from)
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || !streamer.Initialised) return arrival;
        Double3 way = arrival - from;
        double length = way.Length;
        if (length < 1.0) return arrival;
        Double3 dir = way / length;
        double back = Math.Min(length, RockApproach);
        GalacticPosition start = arrival - dir * back;
        LockVerdict v = streamer.RockLook(start, dir, back + 1.0, back + 500.0);
        if (!v.Locked || v.Kind == LockKind.Scanning || v.Distance >= back) return arrival;
        return start + dir * Math.Max(0.0, v.Distance - WarpRules.ClearMargin);
    }

    /// <summary>The generator's mass lock zones near a place: moons, planets, parked home bodies and the stars around.</summary>
    void CollectZones(GalacticPosition at, List<LockZone> into)
    {
        into.Clear();
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer != null && streamer.Initialised) into.AddRange(streamer.LockZones(at));
        StarLayout stars = Envelopes.Stars;
        if (stars != null)
        {
            stars.Around(at, starScratch);
            foreach (Star s in starScratch) into.Add(MassLock.OfStar(s));
        }
        GasGiantLayout giants = Envelopes.GasGiants; // gas giants stop the warp short like stars
        if (giants != null)
        {
            giantScratch.Clear();
            giants.GiantsNear(at, StarLayout.CellSize * 1.5, giantScratch);
            foreach (GasGiant g in giantScratch) into.Add(MassLock.OfGiant(g));
        }
    }

    /// <summary>The ships that warp together: the player's ship and the ships docked to it (live objects).</summary>
    void GroupShips(List<Ship> into) => GroupShips(ship, into);

    /// <summary>A ship and the ships docked to it (live objects).</summary>
    void GroupShips(Ship of, List<Ship> into)
    {
        into.Clear();
        into.Add(of);
        FleetManager fleet = of.Fleet;
        if (fleet == null || DockGroups.Active == null) return;
        idScratch.Clear();
        DockGroups.Active.GroupOf(of.Id, idScratch);
        foreach (int id in idScratch)
        {
            Ship s = fleet.LiveShip(id);
            if (s != null && s != of && !into.Contains(s)) into.Add(s);
        }
    }

    /// <summary>How far a ship's docked group reaches from its centre of mass, in metres.</summary>
    float GroupRadius(Ship of)
    {
        Vector3 centre = of.Body.worldCenterOfMass;
        float radius = of.Radius;
        GroupShips(of, riderGroup);
        foreach (Ship s in riderGroup)
            if (s != of) radius = Mathf.Max(radius, (s.transform.position - centre).magnitude + s.Radius);
        riderGroup.Clear();
        return radius;
    }

    /// <summary>Everything that warps, in Mass units: the group's ships (docked ones included, with what they carry), the followers that come along, and the body on the tether.</summary>
    float WarpMass()
    {
        GroupShips(groupScratch);
        float mass = MassOf(groupScratch);
        FleetManager fleet = ship.Fleet;
        if (fleet != null)
        {
            fleet.FollowersOf(ship, followerScratch);
            foreach (Ship f in followerScratch)
            {
                GroupShips(f, riderGroup);
                mass += MassOf(riderGroup);
            }
            riderGroup.Clear();
            followerScratch.Clear();
        }
        if (tractor != null && tractor.Latched && tractor.LatchedBody != null)
        {
            AsteroidBody towed = tractor.LatchedBody;
            Rigidbody rb = towed.GetComponent<Rigidbody>();
            mass += towed.HasComposition ? towed.VisibleMass : rb != null ? rb.mass : 0f;
        }
        return mass;
    }

    /// <summary>The Mass of a docked group. The ship the others hang on already counts them in its own (DockGroups.Carry), so the docked ones aren't added again.</summary>
    static float MassOf(List<Ship> group)
    {
        float mass = 0f;
        foreach (Ship s in group) if (!s.Docked && s.Assembly != null && s.Assembly.Stats != null) mass += s.Assembly.Stats.Mass;
        return mass;
    }

    /// <summary>Turns WarpRules.GooShare of the cargo into Organic Goo in every distinct storage network of every ship that warps.</summary>
    void MakeGoo(List<Ship> followers)
    {
        netsDone.Clear();
        GroupShips(groupScratch);
        foreach (Ship s in groupScratch) ConvertOne(s);
        foreach (Ship f in followers)
        {
            GroupShips(f, riderGroup);
            foreach (Ship s in riderGroup) ConvertOne(s);
        }
        riderGroup.Clear();
        netsDone.Clear();
    }

    void ConvertOne(Ship s)
    {
        if (s == null || s.Hold == null) return;
        object net = s.Net != null ? (object)s.Net : s;
        if (!netsDone.Add(net)) return;
        WarpRules.ConvertToGoo(s.Hold);
    }

    /// <summary>A bubble that surrounds the ship (and the docked ships) and the chase camera, with a margin.</summary>
    float BubbleRadius()
    {
        Vector3 centre = body.worldCenterOfMass;
        float radius = ship.Radius;
        GroupShips(groupScratch);
        foreach (Ship s in groupScratch)
            if (s != ship) radius = Mathf.Max(radius, (s.transform.position - centre).magnitude + s.Radius);
        Camera cam = Camera.main;
        float camDist = cam != null ? (cam.transform.position - centre).magnitude : 0f;
        return Mathf.Max(radius * 1.25f, camDist + 3f) + 4f;
    }

    // ------------------------------------------------------------------ drives

    void RefreshDrives()
    {
        drivesStale = false;
        drives.Clear();
        builtCount = 0;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (p.Kind != PartKind.WarpDrive || !p.Built) continue;
            drives.Add(p);
            builtCount++;
        }
        if (builtCount > 0 && fx == null && ship != null) EnsureFx();
        if (fx != null) fx.SetSources(drives);
    }

    void CountWorking()
    {
        workingCount = 0;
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
            if (ship != null && ship.IsOff(p)) continue;
            workingCount++;
            workingTiers += p.Tier;
            best = Mathf.Max(best, p.Tier);
        }
        bestTier = best > 0 ? best : bestBuilt;
    }

    void EnsureFx()
    {
        if (fx == null) fx = GetComponent<WarpFx>();
        if (fx == null) fx = gameObject.AddComponent<WarpFx>();
        fx.SetSources(drives);
    }
}
