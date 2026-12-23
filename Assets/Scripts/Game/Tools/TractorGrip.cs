using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Tractor beam (PartKind.TractorProjector, rules in TractorRules): grips a body or a ship and moves it. It pushes only the target: this ship feels
/// nothing (the user, 2026-12-23), and while the target touches this ship it is never pushed further into it, so that can't drive the ship either.
/// - Hold: the target keeps its place and angle in this ship's frame, so it swings round with it. R and G bring it nearer and push it off.
/// - Steer (hold the tractor key): the flight keys move and turn the target, along the line from the ship to it; the ship holds itself, the camera looks at it.
/// - Feed (R twice, TractorGrip.Feed.cs): takes a body to the grinder's mouth and feeds it in, turning it slowly with the lathe switched on.
/// The place it holds is kept in the frame of the Rigidbody that carries this ship (the docked group's root when docked), so a floating-origin shift
/// changes nothing. A gripped ship stops flying itself; let go, it holds where it was left. Added to every ship by Ship.
/// </summary>
[DefaultExecutionOrder(40)] // after ShipFlight has read the keys, and after the tether and the chip tow have taken theirs
public partial class TractorGrip : MonoBehaviour, IPartPanelSource
{
    public enum BeamMode { Hold, Steer, Feed }

    static readonly List<TractorGrip> gripping = new List<TractorGrip>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => gripping.Clear();

    /// <summary>Any ship's beam holds this body.</summary>
    public static bool Holds(AsteroidBody body)
    {
        if (body == null) return false;
        for (int i = 0; i < gripping.Count; i++) if (gripping[i].heldBody == body) return true;
        return false;
    }

    /// <summary>A beam holds this ship, or the docked group it is in: it doesn't fly itself meanwhile.</summary>
    public static bool HoldsShip(Ship ship)
    {
        if (gripping.Count == 0 || ship == null) return false;
        for (int i = 0; i < gripping.Count; i++)
            if (gripping[i].heldShip != null && HeldLayers.RootOf(gripping[i].heldShip) == HeldLayers.RootOf(ship)) return true;
        return false;
    }

    Ship ship;
    ShipAssembly assembly;
    Rigidbody shipBody;
    ShipPart part;
    PartView view;
    ChipTow chips;
    ShipControls actions;
    InputAction aTractor, aReel;

    Rigidbody held, frame;
    AsteroidBody heldBody;
    Ship heldShip;
    RigidbodyInterpolation oldInterpolation;
    float radius;
    BeamMode mode;

    // The place and angle it holds, in the frame Rigidbody's space.
    Vector3 goal;
    Quaternion goalTurn = Quaternion.identity;
    bool moving, turning;
    float unpowered, touchUntil;

    TapHold key;
    DoublePress feedKey;
    bool reelDown, tetherHadKey;
    float reel, nextAim, noticeUntil;
    Vector3 steerUp = Vector3.up;
    Func<Quaternion> steerView;
    string notice;

    // ------------------------------------------------------------------ what others read

    /// <summary>The ship has a finished Tractor beam.</summary>
    public bool Installed => part != null;
    public ShipPart Part => part;
    public bool Holding => held != null;
    public BeamMode Mode => mode;
    public bool Steering => Holding && mode == BeamMode.Steer;
    public bool Feeding => Holding && mode == BeamMode.Feed;
    /// <summary>The body it holds; null for a ship (or nothing).</summary>
    public AsteroidBody HeldBody => held != null ? heldBody : null;
    public Ship HeldShip => held != null ? heldShip : null;
    public string HeldName => heldShip != null && heldShip.Record != null ? heldShip.Record.Name : heldBody != null ? heldBody.name : held != null ? held.name : "";
    public float HeldMass => held != null ? held.mass : 0f;
    /// <summary>Where the target's middle is drawn now.</summary>
    public Vector3 HeldPoint => held != null ? held.transform.TransformPoint(held.centerOfMass) : EmitterPosition;
    public float HeldRadius => radius;
    /// <summary>The target's speed through space, m/s, and how fast it nears this ship (below 0: it goes away).</summary>
    public float Speed { get; private set; }
    public float Closing { get; private set; }
    /// <summary>What the beam added to its speed in the last physics step, m/s², and the share of its push that took, 0 to 1.</summary>
    public float Gain { get; private set; }
    public float Effort { get; private set; }
    /// <summary>It is being asked to move or turn the target now.</summary>
    public bool Pushing => moving || turning || mode == BeamMode.Feed;
    public bool Powered => unpowered <= 0f;
    public bool Overheated => part != null && assembly.Heat != null && assembly.Heat.IsShutdown(part);
    public float Range => TractorRules.Range(part != null ? part.Tier : 1);
    public float Force => TractorRules.Force(part != null ? part.OutputScale : 1f);
    public Vector3 EmitterPosition => view != null ? view.Emitter.position : transform.position;
    /// <summary>A short message for the player, or null (the readout shows it).</summary>
    public string Notice => Time.unscaledTime < noticeUntil ? notice : null;

    /// <summary>What F would grip: something is under the aim, and where (this ship flown, nothing gripped).</summary>
    public bool HasAim => !Holding && aimAt != null;
    public string AimName { get; private set; }
    /// <summary>It is a ship (a body's name is on the scan panel already).</summary>
    public bool AimIsShip { get; private set; }
    public Vector3 AimPoint => aimAt != null ? aimAt.TransformPoint(aimLocal) : Vector3.zero;
    Transform aimAt;
    Vector3 aimLocal; // on the thing itself: a floating-origin shift changes nothing

    /// <summary>It gripped something, or let go (with why).</summary>
    public event Action Gripped;
    public event Action<string> LetGo;

    void Say(string text) { notice = text; noticeUntil = Time.unscaledTime + 3f; }

    // ------------------------------------------------------------------ set-up

    void Awake()
    {
        ship = GetComponent<Ship>();
        assembly = GetComponent<ShipAssembly>();
        shipBody = GetComponent<Rigidbody>();
        chips = GetComponent<ChipTow>();
        steerView = () => SteerFrame;
    }

    void OnEnable()
    {
        if (assembly != null) { assembly.Changed += Rescan; Rescan(); }
        actions = ShipControls.Shared(GameSettings.Controls, ShipControls.DefaultMap);
        if (actions == null) return;
        aTractor = actions["Tractor"];
        aReel = actions["Reel"];
        actions.Enable();
    }

    void OnDisable()
    {
        if (assembly != null) assembly.Changed -= Rescan;
        Release("switched off");
        beam?.Hide();
        actions?.Dispose();
        actions = null;
        aTractor = aReel = null;
    }

    void OnDestroy() => beam?.Destroy();

    void Rescan()
    {
        ShipPart found = assembly.Design != null ? assembly.Design.Find(PartKind.TractorProjector) : null;
        part = found != null && found.Built ? found : null;
        view = part != null ? assembly.ViewOf(part) : null;
        if (part == null) { Release("no Tractor beam"); aimAt = null; }
    }

    // ------------------------------------------------------------------ grip and let go

    /// <summary>Grips what is under the aim (or, for the panel, along the part's own facing).</summary>
    public bool TryGrip(bool alongFacing = false)
    {
        if (!Installed) return false;
        if (Holding) Release("gripped something else");
        if (Overheated) { Say("Tractor beam too hot"); return false; }
        if (!Look(alongFacing, out BodyHit hit)) { Say("Nothing in the beam's reach"); return false; }
        string why = Refusal(hit, out Transform what, out Rigidbody mover);
        if (why != null) { Say(why); return false; }
        return Grip(what, mover);
    }

    /// <summary>Grips this body or ship, wherever it is in reach. False when it can't be moved.</summary>
    public bool Grip(Transform what)
    {
        Rigidbody mover = BodyHolds.Mover(what);
        if (!Installed || mover == null || mover == Carrier()) return false;
        if (Holding) Release("gripped something else");
        return Grip(what, mover);
    }

    bool Grip(Transform what, Rigidbody mover)
    {
        heldBody = what.GetComponentInParent<AsteroidBody>();
        heldShip = heldBody == null ? what.GetComponentInParent<Ship>() : null;
        held = mover;
        frame = Carrier();
        mode = BeamMode.Hold;
        radius = RadiusOf(mover);
        oldInterpolation = mover.interpolation;
        mover.interpolation = RigidbodyInterpolation.Interpolate;
        mover.WakeUp();
        unpowered = 0f;
        moving = turning = true; // the first step brakes it, and its place is where it comes to rest
        aimAt = null;
        gripping.Add(this);
        Gripped?.Invoke();
        return true;
    }

    /// <summary>Why this can't be gripped (null when it can), and the Rigidbody that moves it.</summary>
    string Refusal(in BodyHit hit, out Transform what, out Rigidbody mover)
    {
        what = hit.body != null ? hit.body.transform : hit.rigidbody != null ? hit.rigidbody.transform : hit.collider != null ? hit.collider.transform : null;
        mover = BodyHolds.Mover(what);
        if (mover == null) return "That won't move: it is fixed in place";
        if (mover == Carrier()) return "That is part of your own ship";
        if (hit.body != null && !hit.body.HasComposition) return "Still scanning this body: try again in a moment";
        return null;
    }

    float RadiusOf(Rigidbody mover)
    {
        if (heldBody != null) return Mathf.Max(0.5f, (float)BodyResolution.RadiusOfMass(heldBody.VisibleMass));
        if (heldShip == null) return 1f;
        float r = 1f;
        Ship root = HeldLayers.RootOf(heldShip);
        foreach (Ship s in Ship.All)
            if (s != null && HeldLayers.RootOf(s) == root) r = Mathf.Max(r, Vector3.Distance(s.Body.worldCenterOfMass, mover.worldCenterOfMass) + s.Radius);
        return r;
    }

    public void Release() => Release("released");

    public void Release(string why)
    {
        if (!gripping.Remove(this)) return;
        StopSteering();
        if (held != null) held.interpolation = oldInterpolation;
        if (heldShip != null) LeaveThere(heldShip);
        held = null;
        heldBody = null;
        heldShip = null;
        mode = BeamMode.Hold;
        moving = turning = false;
        Speed = Closing = Gain = Effort = unpowered = 0f;
        view?.SetFlame(0f);
        LetGo?.Invoke(why);
    }

    /// <summary>A ship let go (and those docked to it) holds where it is now, instead of flying back to where its order was given.</summary>
    static void LeaveThere(Ship let)
    {
        Ship root = HeldLayers.RootOf(let);
        foreach (Ship s in Ship.All)
        {
            if (s == null || s.Record == null || s.IsPiloted || s.Body == null || HeldLayers.RootOf(s) != root) continue;
            Quaternion q = s.Body.rotation;
            PilotRules.Carried(s.Record, WorldOrigin.ToGalactic(s.Body.worldCenterOfMass), new Quat4(q.x, q.y, q.z, q.w));
        }
    }

    /// <summary>The Rigidbody that carries this ship: its own, or its docked group's root.</summary>
    Rigidbody Carrier() => BodyHolds.Mover(transform) ?? shipBody;

    // ------------------------------------------------------------------ aim

    bool Look(bool alongFacing, out BodyHit hit)
    {
        Vector3 from = EmitterPosition;
        Ray ray;
        float lead = 0f;
        Camera cam = Camera.main;
        if (!alongFacing && ship.Orbit != null && ship.Orbit.Active && cam != null)
        {
            ray = new Ray(cam.transform.position, cam.transform.forward); // orbiting: what the camera looks at
            lead = Vector3.Distance(ray.origin, from);
        }
        else ray = new Ray(from, view != null ? view.Emitter.forward : transform.forward);
        if (!BodyRaycast.Raycast(ray, Range + lead, shipBody, out hit)) return false;
        return (hit.point - from).sqrMagnitude <= Range * Range;
    }

    void LookAhead()
    {
        aimAt = null;
        if (Overheated || !Look(false, out BodyHit hit) || Refusal(hit, out Transform what, out _) != null) return;
        Ship other = hit.body == null ? what.GetComponentInParent<Ship>() : null;
        AimIsShip = other != null;
        AimName = other != null && other.Record != null ? other.Record.Name : what.name;
        aimAt = what;
        aimLocal = what.InverseTransformPoint(hit.point);
    }

    // ------------------------------------------------------------------ the keys

    void Update()
    {
        bool reads = Installed && ship.IsPiloted && ship.Flight.InputEnabled && aTractor != null;
        bool tetherHas = (ship.Tether != null && ship.Tether.Latched) || (chips != null && chips.Holding); // that key press was, or is, theirs
        if (!reads)
        {
            reel = 0f;
            reelDown = false;
            key.Clear();
            aimAt = null;
            StopSteering();
        }
        else
        {
            if (!Holding)
            {
                reel = 0f;
                if (aTractor.WasPressedThisFrame() && !tetherHas && !tetherHadKey) TryGrip();
                key.Spend(); // the press that gripped does nothing else
                if (!aTractor.IsPressed()) key.Clear();
                if (!Holding && Time.unscaledTime >= nextAim) { nextAim = Time.unscaledTime + 0.1f; LookAhead(); }
            }
            else
            {
                BeamPress press = key.Step(aTractor.IsPressed(), Time.unscaledDeltaTime);
                if (press == BeamPress.Tap) { if (Feeding) StopFeeding(null); else if (Steering) StopSteering(); else Release(); }
                else if (press == BeamPress.Hold) { if (Steering) StopSteering(); else StartSteering(); }
            }
            ReadReel();
        }
        tetherHadKey = tetherHas;
        if (Steering) TurnSteerFrame();
    }

    void ReadReel()
    {
        float value = aReel.ReadValue<float>();
        bool down = Mathf.Abs(value) > 0.5f, pressed = down && !reelDown;
        reelDown = down;
        if (!Holding) { feedKey.Step(false, Time.unscaledDeltaTime); reel = 0f; return; }
        if (Feeding)
        {
            if (pressed) StopFeeding(null);
            reel = 0f; // the press that started or stopped it doesn't also pull
            return;
        }
        if (feedKey.Step(value > 0.5f, Time.unscaledDeltaTime)) { reel = 0f; StartFeeding(); return; }
        reel = value;
    }

    /// <summary>The flight keys go to the target from now on.</summary>
    public void StartSteering()
    {
        if (!Holding || !ship.IsPiloted) return;
        if (Feeding) StopFeeding(null);
        mode = BeamMode.Steer;
        steerUp = transform.up;
        TurnSteerFrame();
        ship.Flight.LendKeys = steerView;
    }

    public void StopSteering()
    {
        if (ship != null && ship.Flight != null && ship.Flight.LendKeys == steerView) ship.Flight.LendKeys = null;
        if (mode == BeamMode.Steer) mode = BeamMode.Hold;
    }

    /// <summary>The axes the keys move the target along: forward is from the ship to the target.</summary>
    Quaternion SteerFrame
    {
        get
        {
            Vector3 forward = HeldPoint - ship.Flight.FocusPoint;
            return forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, steerUp) : transform.rotation;
        }
    }

    /// <summary>Keeps the steering's up level with the ship's, but never lets it flip as the target passes over or under the ship.</summary>
    void TurnSteerFrame()
    {
        Vector3 forward = (HeldPoint - ship.Flight.FocusPoint).normalized;
        if (Mathf.Abs(Vector3.Dot(forward, transform.up)) < 0.95f) steerUp = Vector3.Slerp(steerUp, transform.up, 1f - Mathf.Exp(-3f * Time.deltaTime));
        Vector3 up = Vector3.ProjectOnPlane(steerUp, forward);
        if (up.sqrMagnitude > 1e-4f) steerUp = up.normalized;
    }

    // ------------------------------------------------------------------ the push

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TractorGrip.FixedUpdate");
    void FixedUpdate()
    {
        if (gripping.Count == 0 || !gripping.Contains(this)) return;
        using var profile = ProfileFixedUpdate.Auto();
        if (!StillHeld()) return;
        float dt = Time.fixedDeltaTime;
        if (assembly.Power is ShipPower power && !power.Draw(PowerUser.TowingTether, part.Id, part.PowerUse))
        {
            unpowered += dt;
            Gain = Effort = 0f;
            view?.SetFlame(0f);
            Measure();
            if (unpowered >= TractorRules.UnpoweredSeconds) { Release("no power"); Say("The Tractor beam let go: no power"); }
            return;
        }
        unpowered = 0f;
        assembly.Heat?.Produce(part, PartHeat.WorkKW(part));

        float most = TractorRules.Acceleration(Force, held.mass);
        Vector3 inertia = held.inertiaTensor;
        float mostTurn = TractorRules.AngularAcceleration(Force, radius, Mathf.Max(inertia.x, inertia.y, inertia.z));
        Vector3 at = held.worldCenterOfMass;
        // The ship's frame where the target is. Its swing is capped: a ship spinning on the spot would otherwise fling what it holds.
        Vector3 swing = Vector3.ClampMagnitude(frame.GetPointVelocity(at) - frame.linearVelocity, TractorRules.MaxSpeed);
        Vector3 relative = held.linearVelocity - frame.linearVelocity - swing, spin = held.angularVelocity - frame.angularVelocity;
        Vector3 push, twist;
        if (mode == BeamMode.Feed) { if (!Feed(at, relative, spin, most, mostTurn, dt, out push, out twist)) return; }
        else Carry(at, relative, spin, most, mostTurn, dt, out push, out twist);

        // Against this ship it is never pushed further in: that would move the ship.
        if (Time.time < touchUntil)
        {
            Vector3 toShip = (frame.worldCenterOfMass - at).normalized;
            float into = Vector3.Dot(push, toShip);
            if (into > 0f) push -= toShip * into;
        }
        if (!IsFinite(push) || !IsFinite(twist)) return;
        held.AddForce(push, ForceMode.Acceleration); // only the target: this ship feels nothing
        held.AddTorque(twist, ForceMode.Acceleration);
        Gain = push.magnitude;
        Effort = most > 0f ? Mathf.Clamp01(Gain / most) : 0f;
        view?.SetFlame(0.55f + 0.45f * Effort);
        Measure();
    }

    void Measure()
    {
        Speed = held.linearVelocity.magnitude;
        Vector3 at = held.worldCenterOfMass;
        Closing = Vector3.Dot(held.linearVelocity - frame.GetPointVelocity(at), (frame.worldCenterOfMass - at).normalized);
    }

    /// <summary>Hold and Steer: moves as the keys say, else keeps the target where it came to rest.</summary>
    void Carry(Vector3 at, Vector3 relative, Vector3 spin, float most, float mostTurn, float dt, out Vector3 push, out Vector3 twist)
    {
        ShipFlight flight = ship.Flight;
        bool steer = mode == BeamMode.Steer;
        Vector3 move = steer ? flight.LentMove : Vector3.zero, turn = steer ? flight.LentTurn : Vector3.zero;
        bool brake = steer && flight.LentBrake;
        float speed = TractorRules.KeySpeed * (steer && flight.LentBoost ? TractorRules.BoostFactor : 1f);
        move.z -= reel; // R: nearer
        if (move.z < 0f && Vector3.Distance(at, EmitterPosition) - radius < TractorRules.NearGap) move.z = 0f;
        Quaternion axes = steer ? SteerFrame : Quaternion.LookRotation((at - EmitterPosition).sqrMagnitude > 1e-4f ? at - EmitterPosition : transform.forward, transform.up);

        if (brake || move.sqrMagnitude > 1e-4f)
        {
            moving = true;
            Vector3 want = brake ? Vector3.zero : axes * Vector3.ClampMagnitude(move, 1f) * speed;
            push = TractorRules.ToVelocity(want.ToVec3(), relative.ToVec3(), most, dt).ToVector3();
        }
        else
        {
            if (moving) { moving = false; PlaceHere(at + TractorRules.StopOffset(relative.ToVec3(), most).ToVector3()); }
            Vector3 place = frame.position + frame.rotation * goal;
            push = TractorRules.Toward((place - at).ToVec3(), relative.ToVec3(), most, TractorRules.MaxSpeed, dt).ToVector3();
        }

        if (brake || turn.sqrMagnitude > 1e-4f)
        {
            turning = true;
            Vector3 want = brake ? Vector3.zero : axes * turn * TractorRules.KeyTurn;
            twist = TractorRules.ToVelocity(want.ToVec3(), spin.ToVec3(), mostTurn, dt).ToVector3();
        }
        else
        {
            if (turning) { turning = false; TurnHere(Rotated(TractorRules.StopTurn(spin.ToVec3(), mostTurn).ToVector3()) * held.rotation); }
            twist = KeepAngle(spin, mostTurn, dt);
        }
    }

    Vector3 KeepAngle(Vector3 spin, float mostTurn, float dt)
    {
        Quaternion off = frame.rotation * goalTurn * Quaternion.Inverse(held.rotation);
        off.ToAngleAxis(out float degrees, out Vector3 axis);
        if (degrees > 180f) degrees -= 360f;
        Vector3 error = IsFinite(axis) ? axis * (degrees * Mathf.Deg2Rad) : Vector3.zero;
        return TractorRules.Toward(error.ToVec3(), spin.ToVec3(), mostTurn, 1f, dt).ToVector3();
    }

    static Quaternion Rotated(Vector3 by) => by.sqrMagnitude > 1e-12f ? Quaternion.AngleAxis(by.magnitude * Mathf.Rad2Deg, by.normalized) : Quaternion.identity;
    void PlaceHere(Vector3 world) => goal = Quaternion.Inverse(frame.rotation) * (world - frame.position);
    void TurnHere(Quaternion world) => goalTurn = Quaternion.Inverse(frame.rotation) * world;

    /// <summary>Lets go, saying why, when the target or the beam is no longer what it was. False: nothing is held any more.</summary>
    bool StillHeld()
    {
        string why = null, say = null;
        Transform what = heldBody != null ? heldBody.transform : heldShip != null ? heldShip.transform : held != null ? held.transform : null;
        if (what == null || held == null || !held.gameObject.activeInHierarchy) { why = Feeding || mode == BeamMode.Feed ? "ground up" : "gone"; }
        else if (part == null) why = "no Tractor beam";
        else if (Overheated) { why = "too hot"; say = "The Tractor beam let go: too hot"; }
        else if (mode == BeamMode.Feed && heldBody != null && heldBody.VisibleMass < 0.05f) why = "ground up"; // crumbs too thin to see
        else if (heldBody != null && BodyWeld.IsHeld(heldBody)) why = "held";
        else if ((ship.Warp != null && ship.Warp.Busy) || (ship.Hyper != null && ship.Hyper.State == HyperState.Engaged)) { why = "jump"; say = "The Tractor beam let go for the jump"; }
        else if (heldShip != null && Pilot.Ship != null && HeldLayers.RootOf(Pilot.Ship) == HeldLayers.RootOf(heldShip)) why = "you fly it";
        else
        {
            Rigidbody carrier = Carrier(), mover = BodyHolds.Mover(what);
            if (mover == null || mover == carrier) why = "docked";
            else
            {
                if (mover != held || carrier != frame)
                {
                    // Docked or undocked meanwhile: another Rigidbody carries it (or this ship) now.
                    if (mover != held) { held.interpolation = oldInterpolation; oldInterpolation = mover.interpolation; mover.interpolation = RigidbodyInterpolation.Interpolate; held = mover; }
                    frame = carrier;
                    radius = RadiusOf(mover);
                    moving = turning = true;
                }
                if (heldBody != null) radius = RadiusOf(mover);
                if (Vector3.Distance(mover.worldCenterOfMass, EmitterPosition) - radius > Range * TractorRules.LoseFactor) { why = "out of reach"; say = "Out of the Tractor beam's reach"; }
            }
        }
        if (why == null) return true;
        Release(why);
        if (say != null) Say(say);
        return false;
    }

    void OnCollisionStay(Collision hit)
    {
        // This ship (or the root of its docked group) touches something: a beam of the group that holds it stops pushing it in.
        for (int i = 0; i < gripping.Count; i++)
        {
            TractorGrip g = gripping[i];
            if (g.frame == shipBody && g.held != null && hit.rigidbody == g.held) g.touchUntil = Time.time + 0.25f;
        }
    }

    static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    // ------------------------------------------------------------------ the beam as drawn

    TractorBeamView beam;

    void LateUpdate()
    {
        if (!Holding || view == null || !Powered) { beam?.Hide(); return; }
        if (beam == null) beam = new TractorBeamView(transform, ship.Tether != null ? ship.Tether.BeamMaterial : null);
        beam.Draw(view.Emitter.position, HeldPoint, radius, Effort, Closing, view.TierScale.x);
    }

    // ------------------------------------------------------------------ the part panel

    public void Describe(ShipPart p, PartPanel panel)
    {
        if (p.Kind != PartKind.TractorProjector) return;
        CultureInfo c = CultureInfo.InvariantCulture;
        panel.Section("Tractor beam");
        panel.Readout("State", () => !Installed ? "Not built yet" : Overheated ? "<color=#FF6B6B>Too hot</color>" : !Holding ? "Free" : !Powered ? "<color=#FF6B6B>No power</color>"
            : mode == BeamMode.Feed ? FeedStatus : (Steering ? "Steering " : "Holding ") + HeldName);
        panel.Readout("Target", () => Holding ? HeldMass.ToString("N0", c) + " Mass, " + TractorRules.SpeedText(Speed) : "-");
        panel.Button("Grip (along this part's facing)", () => TryGrip(true), () => Installed && !Holding && !Overheated, () => !Holding);
        panel.Button("Let go", () => Release(), () => Holding, () => Holding);
        panel.Section("Grinder");
        panel.Button(() => Feeding ? "Stop feeding" : FeedRefusal() ?? "Feed it to the grinder", () => { if (Feeding) StopFeeding(null); else StartFeeding(); }, () => Feeding || FeedRefusal() == null);
        panel.Toggle("Lathe: turn the rock slowly while feeding", () => Lathe, on => Lathe = on, () => Installed);
    }

    /// <summary>The lathe switch, saved with the part.</summary>
    public bool Lathe
    {
        get => part != null && ship.Record != null && ship.Record.Parts.TryGet(PartKey.Of(part), out PartState s) && s.Lathe;
        set { if (part == null || ship.Record == null) return; ship.Record.Parts.Get(part).Lathe = value; if (ship.Fleet != null) ship.Fleet.MarkDirty(); }
    }
}
