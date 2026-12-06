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
/// - Gyroscopes give the turning torque, up to their total. With none the ship doesn't turn at all. They draw electricity
///   (10 kW each at full torque, in proportion to the torque used); with no power there is no torque.
/// - Flight assist (or the brake, or build mode) uses the thrusters to null drift and the gyroscopes to null spin, including the spin
///   the thrusters themselves cause.
/// Mass and centre of mass come from ShipAssembly. Also drives the chase camera (OrbitCamera takes over while it is on).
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
    ShipPower power;
    Camera cam;
    ShipControls actions;
    InputAction aMove, aVertical, aRoll, aTurn, aLook, aLookHold, aLookAround, aZoom, aBoost, aBrake, aAssist, aReset;
    Vector3 moveInput, turnInput;
    bool brake, boosting, inputEnabled = true, externalCamera;
    float zoom = 1f, orbitYaw, orbitPitch;

    /// <summary>False while the player isn't flying (build mode): input is ignored and the ship holds itself with flight assist.</summary>
    public bool InputEnabled { get => inputEnabled; set { inputEnabled = value; if (!value) { moveInput = turnInput = Vector3.zero; boosting = brake = false; } } }
    public bool Piloting => inputEnabled;
    /// <summary>Thrust input in the ship's axes (x right, y up, z forward), each -1 to 1.</summary>
    public Vector3 MoveInput => inputEnabled ? moveInput : Vector3.zero;
    public bool Boosting => inputEnabled && boosting;
    public bool FlightAssist => flightAssist;
    /// <summary>True while another script (OrbitCamera) drives the camera: the chase camera and mouse steering stand down.</summary>
    public bool ExternalCamera { get => externalCamera; set => externalCamera = value; }
    /// <summary>A size to frame the ship by, in metres: the grinder's width or most of the ship's length, whichever is more.</summary>
    public float Width => Mathf.Max(grinder != null ? grinder.Width : 5f, assembly != null && assembly.Stats != null ? assembly.Extent * 0.8f : 0f);
    /// <summary>The ship's centre of mass in the world (smoothed with the rendering, unlike the Rigidbody's).</summary>
    public Vector3 FocusPoint => assembly != null && assembly.Stats != null ? transform.TransformPoint(assembly.ComLocal) : transform.position;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        grinder = GetComponent<Grinder>();
        power = GetComponent<ShipPower>();
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
    }

    void Start() => cam = Camera.main;

    void OnEnable()
    {
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        aMove = actions["Move"]; aVertical = actions["Vertical"]; aRoll = actions["Roll"]; aTurn = actions["Turn"];
        aLook = actions["Look"]; aLookHold = actions["LookHold"]; aLookAround = actions["LookAround"]; aZoom = actions["Zoom"];
        aBoost = actions["Boost"]; aBrake = actions["Brake"]; aAssist = actions["FlightAssist"]; aReset = actions["ResetView"];
        actions.Enable();
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Flight.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (actions == null) return;
        if (!inputEnabled) { moveInput = turnInput = Vector3.zero; boosting = brake = false; return; }

        if (aAssist.WasPressedThisFrame()) flightAssist = !flightAssist;
        if (aReset.WasPressedThisFrame()) { orbitYaw = orbitPitch = 0f; zoom = 1f; }

        Vector2 planar = aMove.ReadValue<Vector2>();
        moveInput = new Vector3(planar.x, aVertical.ReadValue<float>(), planar.y);
        boosting = aBoost.IsPressed();
        brake = aBrake.IsPressed();

        // Turning: hold the look button (right mouse) and move the mouse to pitch and yaw, arrows too, roll on its own axis.
        Vector3 turn = Vector3.zero;
        if (!externalCamera && aLookHold.IsPressed())
        {
            Vector2 delta = aLook.ReadValue<Vector2>() / mouseFullTurn;
            turn.x = Mathf.Clamp(-delta.y, -1f, 1f);
            turn.y = Mathf.Clamp(delta.x, -1f, 1f);
        }
        Vector2 arrows = aTurn.ReadValue<Vector2>();
        turn.x -= arrows.y;
        turn.y += arrows.x;
        turn.z = aRoll.ReadValue<float>();
        turnInput = Vector3.ClampMagnitude(turn, 1.5f);

        // Chase camera: scroll to zoom, middle-drag to look around the ship.
        if (externalCamera) return;
        float scroll = aZoom.ReadValue<Vector2>().y;
        if (Mathf.Abs(scroll) > 0.01f) zoom = Mathf.Clamp(zoom * (scroll > 0f ? 1f / 1.12f : 1.12f), 0.35f, 6f);
        if (aLookAround.IsPressed())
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
        if (stats == null || stats.PartCount == 0) return;
        float dt = Time.fixedDeltaTime;
        Quaternion rotation = body.rotation;
        Quaternion inverse = Quaternion.Inverse(rotation);
        Vector3 localVelocity = inverse * body.linearVelocity;
        Vector3 localSpin = inverse * body.angularVelocity;
        bool piloting = inputEnabled;
        float maxAccel = commandAcceleration * (piloting && boosting ? boost : 1f);
        bool assist = flightAssist || !piloting;

        // Linear: the wanted acceleration (the input, or against drift for assist and brake) as a force, shared out among the thrusters.
        Vector3 accel = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float input = piloting ? moveInput[axis] : 0f;
            if (Mathf.Abs(input) > 0.01f && !brake) accel[axis] = input * maxAccel;
            else if (assist || brake) accel[axis] = Mathf.Clamp(-localVelocity[axis] / dt, -maxAccel, maxAccel);
        }
        float[] throttles = assembly.Throttles;
        ThrustAllocator.Allocate(stats, (accel * body.mass).ToVec3(), throttles);
        IReadOnlyList<ThrusterSpec> thrusters = stats.Thrusters;
        for (int i = 0; i < thrusters.Count; i++)
        {
            if (throttles[i] <= 0.001f) continue;
            ThrusterSpec t = thrusters[i];
            Vector3 push = rotation * t.Direction.ToVector3() * (t.MaxForce * throttles[i]);
            body.AddForceAtPosition(push, body.position + rotation * t.Position.ToVector3(), ForceMode.Force);
        }

        // Angular: steer toward the input's turn rate; assist (or the brake) stops spin on unsteered axes. The torque is what the
        // gyroscopes can give (their total, no more) and cancels the torque the thrusters just caused on the axes being held.
        float rate = turnRate * Mathf.Deg2Rad;
        Vector3 alpha = Vector3.zero, held = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float input = piloting ? turnInput[axis] : 0f;
            bool steering = Mathf.Abs(input) > 0.01f;
            if (!steering && !assist && !brake) continue;
            float target = steering ? input * rate : 0f;
            alpha[axis] = (target - localSpin[axis]) / dt;
            held[axis] = 1f;
        }
        Vector3 thrustTorque = ThrustAllocator.Torque(stats, throttles).ToVector3();
        Vector3 torque = stats.TimesInertia(alpha.ToVec3()).ToVector3() - Vector3.Scale(thrustTorque, held);
        torque = Vector3.ClampMagnitude(Vector3.Scale(torque, held), stats.GyroTorque);
        if (!GyrosPowered(stats, stats.GyroTorque > 0f ? torque.magnitude / stats.GyroTorque : 0f)) return;
        body.AddRelativeTorque(torque, ForceMode.Force);
    }

    /// <summary>
    /// Asks the ship's power for what the gyroscopes use at this share of their torque (10 kW each at full torque). True: they may turn
    /// the ship this step. With no power part set up the gyroscopes always run, and one asked to do next to nothing needs no power.
    /// </summary>
    bool GyrosPowered(ShipStats stats, float share)
    {
        if (power == null || stats.GyroCount == 0 || share < 0.001f) return true;
        return power.Draw(PowerUser.Gyroscopes, PartDef.Of(PartKind.Gyroscope).PowerUse * stats.GyroCount * Mathf.Clamp01(share));
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Flight.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (externalCamera) return;
        if (cam == null) { cam = Camera.main; if (cam == null) return; }

        float w = Width;
        Quaternion look = transform.rotation * Quaternion.Euler(orbitPitch, orbitYaw, 0f);
        Vector3 focus = FocusPoint + transform.forward * (w * 0.5f);
        Vector3 offset = look * new Vector3(0f, height * w, -distance * w) * zoom;
        Vector3 wantedPosition = focus + offset;
        Quaternion wantedRotation = Quaternion.LookRotation(focus + transform.forward * w - wantedPosition, transform.up);

        float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
        cam.transform.SetPositionAndRotation(
            Vector3.Lerp(cam.transform.position, wantedPosition, t),
            Quaternion.Slerp(cam.transform.rotation, wantedRotation, t));
    }
}
