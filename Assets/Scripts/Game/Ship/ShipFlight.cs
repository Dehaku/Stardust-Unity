using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Flies the ship from its parts (it replaces GrinderPilot's force code in the Stardust scene). The player commands a local
/// acceleration and a turn rate with the same keys and feel as before (boost, brake, flight assist); what the ship can do about it
/// comes from the parts:
/// - Thrusters push along their facing, at their own position (AddForceAtPosition), so off-centre thrust spins the ship. Each fires
///   at max(0, dot(its direction, the wanted direction)) scaled toward the wanted force (ThrustAllocator). Nothing facing the wanted
///   way, nothing happens: there is no baseline thrust.
/// - Chemical Thrusters burn Propellant from the ship's own cargo in proportion to throttle (ShipFuel); with none they give no thrust
///   (creative mode burns none). Photon thrusters push on electricity instead (100 kW x throttle each, PowerUser.PhotonThrusters) and take
///   the first share of the push, so the ship still moves with no propellant; with no power they give none. A thruster shut down by heat
///   gives nothing until it recovers. The allocator is told which thrusters can fire, so what is asked of the rest is never lost.
/// - Gyroscopes give the turning torque, up to their total (the ones not shut down by heat). With none the ship doesn't turn at all. They draw
///   electricity (10 kW each at full torque, in proportion to the torque used); with no power there is no torque.
/// - Thrusters and gyroscopes at work make heat (PartHeat.WorkKW, scaled by the part's blocks, x their share of full output) in the ship's heat, when it has one.
/// - Flight assist (or the brake) uses the thrusters to null drift and the gyroscopes to null spin, including the spin
///   the thrusters themselves cause. Build mode by itself slows nothing: with assist off the ship keeps drifting while you build.
/// Mass and centre of mass come from ShipAssembly. Also drives the chase camera (OrbitCamera takes over while it is on), carrying it
/// along while the hyperdrive moves the ship.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ShipFlight : MonoBehaviour
{
    [Header("Command")]
    [Tooltip("The acceleration asked for at full input, in m/s². The thrusters give what they can: a ship with less thrust than this just flies flat out.")]
    [SerializeField, Range(0.5f, 20f)] float commandAcceleration = 4f;
    [Tooltip("The command multiplier while Shift is held. It helps only where the thrusters have thrust to spare.")]
    [SerializeField, Range(1f, 10f)] float boost = 3f;
    [Tooltip("Turn rate at full input, in degrees per second. The gyroscopes may take longer to get there.")]
    [SerializeField, Range(10f, 180f)] float turnRate = 60f;
    [Tooltip("Mouse movement (pixels) that gives full turn input while the right button is held.")]
    [SerializeField, Range(1f, 50f)] float mouseFullTurn = 12f;
    [Tooltip("Flight assist: cancels drift and spin on any axis you aren't steering. Toggle with Z.")]
    [SerializeField] bool flightAssist = true;

    [Header("Chase camera")]
    [Tooltip("Camera distance behind the ship, in ship widths.")]
    [SerializeField, Range(1f, 10f)] float distance = 2.6f;
    [Tooltip("Camera height above the ship, in ship widths.")]
    [SerializeField, Range(0f, 3f)] float height = 0.9f;
    [SerializeField, Range(1f, 30f)] float followSharpness = 8f;


    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls).")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    Rigidbody body;
    ShipAssembly assembly;
    Grinder grinder;
    Ship ship;
    Camera cam;
    ShipControls actions;
    InputAction aMove, aVertical, aRoll, aTurn, aLook, aLookHold, aLookAround, aZoom, aBoost, aBrake, aAssist, aReset;
    Vector3 moveInput, turnInput;
    bool brake, boosting, inputEnabled = true, externalCamera, snapCamera;
    float zoom = 1f, orbitYaw, orbitPitch;
    // The chase camera's offset from the ship and its up, smoothed (relative to the ship, so speed never makes it trail and a floating-origin shift can't touch it).
    Vector3 chaseOffset, chaseUp = Vector3.up;
    bool haveChase;
    /// <summary>The chase camera aims this far above the ship's centre, as a share of its distance, so the ship sits a little below the middle of the screen at every zoom.</summary>
    const float ChaseAimLift = 0.15f;

    // Per-thruster working state, rebuilt when the parts change.
    bool partsStale = true;
    ShipPart[] thrusterParts = new ShipPart[0];
    bool[] available = new bool[0], shutdown = new bool[0];
    readonly List<ShipPart> gyros = new List<ShipPart>();

    /// <summary>
    /// False while the player isn't flying: input is ignored and the ship holds itself, as with flight assist on. Build mode is the exception
    /// (the user, 2026-12-22): it leaves the drift and the spin alone unless flight assist itself is on.
    /// </summary>
    public bool InputEnabled { get => inputEnabled; set { inputEnabled = value; if (!value) { moveInput = turnInput = Vector3.zero; boosting = brake = false; } } }
    public bool Piloting => inputEnabled;
    /// <summary>Thrust input in the ship's axes (x right, y up, z forward), each -1 to 1.</summary>
    public Vector3 MoveInput => inputEnabled ? moveInput : Vector3.zero;
    public bool Boosting => inputEnabled && boosting;
    public bool FlightAssist => flightAssist;
    /// <summary>The Z key (and the HUD strip's assist chip): flight assist on or off.</summary>
    public void ToggleAssist() => flightAssist = !flightAssist;
    /// <summary>The hands must be off the thrust keys this long before braking counts, s (the user, 2026-12-25: at once drew the eye in normal flight).</summary>
    const float AssistQuiet = 1f;
    float pushedAt;
    /// <summary>Flight assist is on and does nothing but brake: the player has given no thrust and no brake for a second, and nothing else flies the ship.</summary>
    public bool AssistBraking => Time.time - pushedAt > AssistQuiet && flightAssist && !AssistPaused && inputEnabled && Commander == null && LendKeys == null && !brake && moveInput.sqrMagnitude < 1e-4f && ThrustDelivered > 0.01f;
    /// <summary>Docking arms are pulling this ship in: flight assist holds off so it doesn't fight them, and comes back (if it was on) once docked.</summary>
    public bool AssistPaused { get; private set; }
    /// <summary>
    /// Set while the Tractor beam steers what it holds: the flight keys are read into the Lent values for it, this ship holds itself (as with flight assist
    /// on), and the chase camera looks along the rotation this gives instead of the ship's. Null: the keys fly the ship.
    /// </summary>
    public System.Func<Quaternion> LendKeys { get; set; }
    public Vector3 LentMove { get; private set; }
    public Vector3 LentTurn { get; private set; }
    public bool LentBoost { get; private set; }
    public bool LentBrake { get; private set; }
    /// <summary>True while another script (OrbitCamera) drives the camera: the chase camera and mouse steering stand down.</summary>
    public bool ExternalCamera { get => externalCamera; set => externalCamera = value; }

    /// <summary>The chase camera goes to where it wants to be at the next frame instead of gliding there (the ship was put somewhere else).</summary>
    public void SnapCamera() => snapCamera = true;
    /// <summary>The chase camera looks ahead along the ship again (what a middle-drag turned is undone).</summary>
    public void LookAhead() => orbitYaw = orbitPitch = 0f;
    /// <summary>A size to frame the ship by, in metres: the grinder's width or most of the ship's length, whichever is more.</summary>
    public float Width => Mathf.Max(grinder != null ? grinder.Width : 5f, assembly != null && assembly.Stats != null ? assembly.Extent * 0.8f : 0f);
    /// <summary>The ship's centre of mass in the world (smoothed with the rendering, unlike the Rigidbody's).</summary>
    public Vector3 FocusPoint => assembly != null && assembly.Stats != null ? transform.TransformPoint(assembly.ComLocal) : transform.position;
    /// <summary>Propellant the thrusters burned per second in the last physics step (0 in creative mode).</summary>
    public float PropellantBurn { get; private set; }
    /// <summary>The ship has chemical thrusters but no propellant to burn (and isn't in creative mode): they give no thrust.</summary>
    public bool PropellantOut { get; private set; }
    /// <summary>An autopilot that flies the ship instead of the keys (the Ship, while nobody pilots it). Null for the ship the player flies.</summary>
    public IFlightCommander Commander { get; set; }
    /// <summary>
    /// A turn rate (ship axes, rad/s) that replaces the turn part of the PILOTED control while set (ShipAlign sets it each physics step, before this
    /// runs). The thrust side is untouched; an axis the player is steering by hand ignores it. Null: no override.
    /// </summary>
    public Vector3? TurnOverride { get; set; }
    /// <summary>The player's turn input this frame (arrows, mouse steer, roll), ship axes, -1.5 to 1.5; zero while not piloting.</summary>
    public Vector3 TurnInput => inputEnabled ? turnInput : Vector3.zero;
    /// <summary>The acceleration the thrusters that can fire right now give along a direction (ShipDirs index), in m/s2.</summary>
    public float UsableAcceleration(int dirIndex) => body != null && body.mass > 0f ? usableThrust[dirIndex] / body.mass : 0f;
    readonly float[] usableThrust = new float[ShipDirs.Count];
    /// <summary>The ship's photon thrusters were refused electricity in the last physics step: they gave no thrust.</summary>
    public bool PhotonsUnpowered { get; private set; }
    /// <summary>
    /// How much of the force asked for the thrusters really gave in the last physics step, 0..1: 0 with no propellant, no power or every
    /// thruster too hot (and when nothing was asked for). The thruster sound follows it, so pressing a key with nothing to burn is silent.
    /// </summary>
    public float ThrustDelivered { get; private set; }
    /// <summary>How many thrusters (chemical or photon) are shut down by heat and giving nothing.</summary>
    public int ThrustersShutDown { get; private set; }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        grinder = GetComponent<Grinder>();
        ship = GetComponent<Ship>();
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
    }

    void Start() => cam = Camera.main;

    void OnEnable()
    {
        if (assembly != null) assembly.Changed += OnPartsChanged;
        partsStale = true; // parts built or lost while this was off (a docked ship's is) were not heard of
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aMove = actions["Move"]; aVertical = actions["Vertical"]; aRoll = actions["Roll"]; aTurn = actions["Turn"];
        aLook = actions["Look"]; aLookHold = actions["LookHold"]; aLookAround = actions["LookAround"]; aZoom = actions["Zoom"];
        aBoost = actions["Boost"]; aBrake = actions["Brake"]; aAssist = actions["FlightAssist"]; aReset = actions["ResetView"];
        actions.Enable();
    }

    void OnDisable()
    {
        if (assembly != null) assembly.Changed -= OnPartsChanged;
        actions?.Dispose();
        actions = null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Flight.Update");
    /// <summary>The mouse is over a HUD panel or window: the wheel leaves the camera zoom alone.</summary>
    static bool PointerOverHud() => Mouse.current != null && GameHud.PointerOverHud(Mouse.current.position.ReadValue());

    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (actions == null) return;
        LentMove = LentTurn = Vector3.zero;
        LentBoost = LentBrake = false;
        if (!inputEnabled || (ship != null && !ship.IsPiloted)) { moveInput = turnInput = Vector3.zero; boosting = brake = false; return; } // only the ship the player flies reads the keys

        if (aAssist.WasPressedThisFrame()) ToggleAssist();
        if (aReset.WasPressedThisFrame()) { orbitYaw = orbitPitch = 0f; zoom = 1f; }

        Vector2 planar = aMove.ReadValue<Vector2>();
        moveInput = new Vector3(planar.x, aVertical.ReadValue<float>(), planar.y);
        boosting = aBoost.IsPressed();
        brake = aBrake.IsPressed();
        if (brake || boosting || moveInput.sqrMagnitude > 1e-4f) pushedAt = Time.time;

        // Turning: hold the look button (right mouse) and move the mouse to pitch and yaw, arrows too, roll on its own axis.
        Vector3 turn = Vector3.zero;
        if (!externalCamera && aLookHold.IsPressed() && !PartPanels.LookBlocked)
        {
            Vector2 delta = aLook.ReadValue<Vector2>() * (ControlPrefs.Steer / mouseFullTurn); // Settings > Controls scales it
            turn.x = Mathf.Clamp(-delta.y * ControlPrefs.YSign, -1f, 1f);
            turn.y = Mathf.Clamp(delta.x, -1f, 1f);
        }
        Vector2 arrows = aTurn.ReadValue<Vector2>();
        turn.x -= arrows.y;
        turn.y += arrows.x;
        turn.z = aRoll.ReadValue<float>();
        turnInput = Vector3.ClampMagnitude(turn, 1.5f);
        if (LendKeys != null)
        {
            LentMove = moveInput; LentTurn = turnInput; LentBoost = boosting; LentBrake = brake;
            moveInput = turnInput = Vector3.zero;
            boosting = brake = false;
        }

        // Chase camera: scroll to zoom, middle-drag to look around the ship.
        if (externalCamera) return;
        float scroll = PartPanels.PointerOver || CraftingWindow.PointerOver || HoldDrawer.PointerOver || PointerOverHud() ? 0f : aZoom.ReadValue<Vector2>().y;
        if (Mathf.Abs(scroll) > 0.01f) zoom = Mathf.Clamp(zoom * (scroll > 0f ? 1f / 1.12f : 1.12f), 0.35f, 6f);
        if (aLookAround.IsPressed() && !PartPanels.LookBlocked)
        {
            Vector2 delta = aLook.ReadValue<Vector2>() * 0.2f;
            orbitYaw += delta.x;
            orbitPitch = Mathf.Clamp(orbitPitch - delta.y, -80f, 80f);
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Flight.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        ShipStats stats = assembly != null ? assembly.Stats : null;
        if (stats == null || stats.PartCount == 0) { ThrustDelivered = 0f; return; }
        if (ship != null && (GrinderAnchor.Holds(ship) || TractorGrip.HoldsShip(ship)))
        {
            // anchored (a grinder's anchor in its docked group holds it), or gripped by a Tractor beam, which it doesn't fight: no thrusters, no gyroscopes, nothing burned
            ThrustDelivered = 0f;
            if (assembly.Throttles != null) System.Array.Clear(assembly.Throttles, 0, assembly.Throttles.Length);
            return;
        }
        float dt = Time.fixedDeltaTime;
        Quaternion rotation = body.rotation;
        Quaternion inverse = Quaternion.Inverse(rotation);
        Vector3 localVelocity = inverse * body.linearVelocity;
        Vector3 localSpin = inverse * body.angularVelocity;
        FlightCommand command = Commander != null ? Commander.Command(this, dt) : default;
        bool piloting = inputEnabled && Commander == null;
        float maxAccel = commandAcceleration * (piloting && boosting ? boost : 1f);
        AssistPaused = DockGroups.Active != null && ship != null && DockGroups.Active.IsPulling(ship.Id);
        bool building = Commander == null && ship != null && ship.Build != null && ship.Build.Active;
        bool assist = (flightAssist || LendKeys != null || (!piloting && !building)) && !AssistPaused;
        bool auto = Commander != null;

        // Linear: the wanted acceleration (the input, or against drift for assist and brake) as a force, shared out among the thrusters.
        Vector3 accel = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            if (auto) { accel[axis] = command.LocalAcceleration[axis]; continue; }
            float input = piloting ? moveInput[axis] : 0f;
            if (Mathf.Abs(input) > 0.01f && !brake) accel[axis] = input * maxAccel;
            else if (assist || brake) accel[axis] = Mathf.Clamp(-localVelocity[axis] / dt, -maxAccel, maxAccel);
        }
        if (partsStale) RefreshParts(stats);
        IShipHeat heat = assembly.Heat;
        float[] throttles = assembly.Throttles;
        FireThrusters(stats, heat, throttles, (accel * body.mass).ToVec3(), dt);
        IReadOnlyList<ThrusterSpec> thrusters = stats.Thrusters;
        for (int i = 0; i < thrusters.Count; i++)
        {
            if (throttles[i] <= 0.001f) continue;
            ThrusterSpec t = thrusters[i];
            Vector3 push = rotation * t.Direction.ToVector3() * (t.MaxForce * throttles[i]);
            body.AddForceAtPosition(push, body.position + rotation * t.Position.ToVector3(), ForceMode.Force);
        }

        // Angular: steer toward the input's turn rate; assist (or the brake) stops spin on unsteered axes. The torque is what the
        // gyroscopes that are working can give (their total, no more) and cancels the torque the thrusters just caused on the axes being held.
        float rate = turnRate * Mathf.Deg2Rad;
        Vector3 alpha = Vector3.zero, held = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            if (auto) { alpha[axis] = (command.LocalTurnRate[axis] - localSpin[axis]) / dt; held[axis] = 1f; continue; }
            float input = piloting ? turnInput[axis] : 0f;
            bool steering = Mathf.Abs(input) > 0.01f;
            if (!steering && piloting && TurnOverride.HasValue) { alpha[axis] = (TurnOverride.Value[axis] - localSpin[axis]) / dt; held[axis] = 1f; continue; }
            if (!steering && !assist && !brake) continue;
            float target = steering ? input * rate : 0f;
            alpha[axis] = (target - localSpin[axis]) / dt;
            held[axis] = 1f;
        }
        Vector3 thrustTorque = ThrustAllocator.Torque(stats, throttles).ToVector3();
        Vector3 torque = stats.TimesInertia(alpha.ToVec3()).ToVector3() - Vector3.Scale(thrustTorque, held);
        float gyroTorque = WorkingGyroTorque(stats, heat, out float gyroKW);
        torque = Vector3.ClampMagnitude(Vector3.Scale(torque, held), gyroTorque);
        float share = gyroTorque > 0f ? Mathf.Clamp01(torque.magnitude / gyroTorque) : 0f;
        if (!GyrosPowered(gyroKW, share)) return;
        if (heat != null && share >= 0.001f) HeatGyros(heat, share);
        body.AddRelativeTorque(torque, ForceMode.Force);
    }

    /// <summary>The parts' thrusters and gyroscopes, looked up again after the parts change.</summary>
    void OnPartsChanged() => partsStale = true;

    void RefreshParts(ShipStats stats)
    {
        partsStale = false;
        int count = stats.Thrusters.Count;
        thrusterParts = new ShipPart[count];
        available = new bool[count];
        shutdown = new bool[count];
        gyros.Clear();
        var byId = new Dictionary<int, ShipPart>();
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            byId[p.Id] = p;
            if (p.Torque > 0f) gyros.Add(p);
        }
        for (int i = 0; i < count; i++) byId.TryGetValue(stats.Thrusters[i].PartId, out thrusterParts[i]);
    }

    /// <summary>
    /// Shares the wanted force out among the thrusters that can fire, pays for it (propellant for the chemical thrusters, electricity for
    /// the photon thrusters) and makes the heat. Fills the throttles with what the thrusters really give: a thruster with no propellant,
    /// no power or too hot gives none, and the others make up what they can. In creative mode the propellant is free.
    /// </summary>
    void FireThrusters(ShipStats stats, IShipHeat heat, float[] throttles, Vec3 wanted, float dt)
    {
        IMatterStore tank = ship != null ? ship.FuelTank : null; // the ship's own hold (null: free fuel in creative mode)
        bool hasPropellant = tank == null || tank.Amount(Matter.Propellant) > 0f;
        ThrustersShutDown = 0;
        for (int i = 0; i < stats.Thrusters.Count; i++)
        {
            shutdown[i] = heat != null && thrusterParts[i] != null && heat.IsShutdown(thrusterParts[i]);
            if (shutdown[i]) ThrustersShutDown++;
        }

        ShipFuel.Availability(available, stats, hasPropellant, true, shutdown);
        ThrustAllocator.Allocate(stats, wanted, throttles, available);
        bool photonsWerePowered = true;
        // The photon thrusters ask for their electricity; refused, they give nothing this step and the chemical thrusters cover the push.
        float photonKW = ShipFuel.PhotonDraw(stats, throttles);
        PhotonsUnpowered = photonKW > 0f && assembly.Power != null && !assembly.Power.Draw(PowerUser.PhotonThrusters, photonKW);
        if (PhotonsUnpowered)
        {
            ShipFuel.Availability(available, stats, hasPropellant, false, shutdown);
            ThrustAllocator.Allocate(stats, wanted, throttles, available);
            photonsWerePowered = false;
        }
        System.Array.Clear(usableThrust, 0, usableThrust.Length);
        float delivered = 0f;
        for (int i = 0; i < stats.Thrusters.Count; i++)
        {
            ThrusterSpec t = stats.Thrusters[i];
            bool canFire = t.Active && !shutdown[i] && (t.Photon ? photonsWerePowered : hasPropellant);
            if (canFire) usableThrust[ShipDirs.Index(t.Direction)] += t.MaxForce;
            if (canFire) delivered += throttles[i] * t.MaxForce;
        }
        float asked = wanted.Magnitude;
        ThrustDelivered = asked > 1e-3f ? Mathf.Clamp01(delivered / asked) : 0f;

        PropellantBurn = tank != null ? ShipFuel.Spend(tank, stats, throttles, dt) / dt : 0f;
        PropellantOut = !hasPropellant && stats.ChemicalCount > 0;

        if (heat == null) return;
        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (throttles[i] > 0.001f && thrusterParts[i] != null) heat.Produce(thrusterParts[i], PartHeat.WorkKW(thrusterParts[i]) * throttles[i]);
    }

    /// <summary>The torque the gyroscopes can give right now, in newton metres, and how many there are: the ones shut down by heat are left out.</summary>
    float WorkingGyroTorque(ShipStats stats, IShipHeat heat, out float powerKW)
    {
        if (heat == null) { powerKW = 0f; foreach (ShipPart g in gyros) powerKW += g.PowerUse; return stats.GyroTorque; }
        float torque = 0f;
        powerKW = 0f;
        foreach (ShipPart g in gyros)
        {
            if (heat.IsShutdown(g)) continue;
            torque += g.Torque;
            powerKW += g.PowerUse;
        }
        return torque;
    }

    /// <summary>Each working gyroscope makes heat in proportion to the share of its torque in use.</summary>
    void HeatGyros(IShipHeat heat, float share)
    {
        foreach (ShipPart g in gyros)
            if (!heat.IsShutdown(g)) heat.Produce(g, PartHeat.WorkKW(g) * share);
    }

    /// <summary>
    /// Asks the ship's power for what the working gyroscopes use at this share of their torque (10 kW a block at full torque). True: they
    /// may turn the ship this step. With no power part set up the gyroscopes always run, and one asked to do next to nothing needs no power.
    /// </summary>
    bool GyrosPowered(float gyroKW, float share)
    {
        if (assembly.Power == null || gyroKW <= 0f || share < 0.001f) return true;
        return assembly.Power.Draw(PowerUser.Gyroscopes, gyroKW * share);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Flight.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (externalCamera || (ship != null && !ship.IsPiloted)) return; // the chase camera follows the ship the player flies
        if (cam == null) { cam = Camera.main; if (cam == null) return; }

        // Behind and above the ship's centre of mass, turned by the look-around angles. Only the offset and the up are smoothed (so the camera
        // swings round after a turn), never the position itself: at any speed, hyperdrive included, the camera keeps its distance. It always
        // looks at the ship (a little above its centre), so zooming in or looking around never leaves the ship off to one side.
        float w = Width;
        Quaternion look = (LendKeys != null ? LendKeys() : transform.rotation) * Quaternion.Euler(orbitPitch, orbitYaw, 0f);
        Vector3 centre = FocusPoint;
        Vector3 wantedOffset = look * new Vector3(0f, height * w, -distance * w) * zoom;
        Vector3 wantedUp = look * Vector3.up;
        float t = snapCamera || !haveChase ? 1f : 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
        snapCamera = false; haveChase = true;
        chaseOffset = Vector3.Lerp(chaseOffset, wantedOffset, t);
        chaseUp = Vector3.Slerp(chaseUp, wantedUp, t);
        Vector3 position = centre + chaseOffset;
        Vector3 aim = centre + chaseUp * (ChaseAimLift * chaseOffset.magnitude);
        Vector3 forward = aim - position;
        if (forward.sqrMagnitude < 1e-6f) forward = transform.forward;
        cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, chaseUp));
    }
}
