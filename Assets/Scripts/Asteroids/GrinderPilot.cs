using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Test flight controls and a chase camera for the grinder. T switches between flying the grinder
/// and the free-fly camera (AsteroidPlayerTools). While nobody is flying it, the grinder holds station.
///
/// Prototype flight model: thrust and turning are set as accelerations, so the grinder handles the
/// same at every tier. IDEAS.md's real model (thrusters, centre of mass, torque) replaces this later.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class GrinderPilot : MonoBehaviour
{
    [Header("Flight")]
    [Tooltip("Thrust, in m/s².")]
    [SerializeField, Range(0.5f, 20f)] float thrust = 4f;
    [Tooltip("Thrust multiplier while Shift is held.")]
    [SerializeField, Range(1f, 10f)] float boost = 3f;
    [Tooltip("Turn rate at full input, in degrees per second.")]
    [SerializeField, Range(10f, 180f)] float turnRate = 60f;
    [Tooltip("How quickly turning reaches the turn rate, in degrees per second².")]
    [SerializeField, Range(10f, 720f)] float turnAcceleration = 180f;
    [Tooltip("Mouse movement (pixels) that gives full turn input while the right button is held.")]
    [SerializeField, Range(1f, 50f)] float mouseFullTurn = 12f;
    [Tooltip("Flight assist: cancels drift and spin on any axis you aren't steering. Toggle with Z.")]
    [SerializeField] bool flightAssist = true;

    [Header("Chase camera")]
    [Tooltip("Camera distance behind the grinder, in grinder widths.")]
    [SerializeField, Range(1f, 10f)] float distance = 2.6f;
    [Tooltip("Camera height above the grinder, in grinder widths.")]
    [SerializeField, Range(0f, 3f)] float height = 0.9f;
    [SerializeField, Range(1f, 30f)] float followSharpness = 8f;

    [Header("See-through while piloting")]
    [Tooltip("Renderers that switch to the see-through material while you fly, so you can see what's in front of the grinder.")]
    [SerializeField] Renderer[] seeThrough;
    [SerializeField] Material seeThroughMaterial;

    [Header("Start")]
    [SerializeField] bool startPiloting;
    [SerializeField] bool showHelp = true;

    [Header("Input (optional)")]
    [Tooltip("Input Actions asset (StardustControls) to fly with. Empty: the prototype's raw keyboard and mouse polling, which also has the debug keys (T, H, R, N, [ ]). With one, only the ship actions are read and T does nothing here.")]
    [SerializeField] InputActionAsset controls;
    [Tooltip("The action map in the asset that has the ship's actions.")]
    [SerializeField] string actionMap = ShipControls.DefaultMap;
    [Tooltip("Draw the prototype's help panel (IMGUI). Off in the game scene, where the HUD takes over.")]
    [SerializeField] bool debugGui = true;

    Rigidbody body;
    Grinder grinder;
    Camera cam;
    AsteroidPlayerTools freeFly;
    bool piloting;
    float zoom = 1f, orbitYaw, orbitPitch;
    Vector3 moveInput, turnInput;
    bool brake, boosting;
    GUIStyle helpStyle;
    Material[] normalMaterials;
    ShipControls actions;
    InputAction aMove, aVertical, aRoll, aTurn, aLook, aLookHold, aLookAround, aZoom, aBoost, aBrake, aAssist, aTractor, aReset;
    bool externalCamera;

    public bool Piloting => piloting;
    /// <summary>Thrust input in the ship's axes (x right, y up, z forward), each -1 to 1.</summary>
    public Vector3 MoveInput => piloting ? moveInput : Vector3.zero;
    public bool Boosting => piloting && boosting;
    public bool FlightAssist => flightAssist;
    /// <summary>True while another script (OrbitCamera) drives the camera: the chase camera and mouse steering stand down.</summary>
    public bool ExternalCamera { get => externalCamera; set => externalCamera = value; }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grinder = GetComponent<Grinder>();
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
    }

    void Start()
    {
        cam = Camera.main;
        if (cam != null) freeFly = cam.GetComponent<AsteroidPlayerTools>();
        SetPiloting(startPiloting);
    }

    void SetPiloting(bool on)
    {
        piloting = on;
        if (freeFly != null) freeFly.UpdateSplitLaser(false, default, default, null); // the beam starts off on either side
        if (freeFly != null) freeFly.enabled = !on;
        moveInput = turnInput = Vector3.zero;
        if (on) { orbitYaw = orbitPitch = 0f; }
        SetSeeThrough(on);
    }

    void SetSeeThrough(bool on)
    {
        if (seeThrough == null || seeThroughMaterial == null) return;
        if (normalMaterials == null || normalMaterials.Length != seeThrough.Length)
        {
            normalMaterials = new Material[seeThrough.Length];
            for (int i = 0; i < seeThrough.Length; i++) if (seeThrough[i] != null) normalMaterials[i] = seeThrough[i].sharedMaterial;
        }
        for (int i = 0; i < seeThrough.Length; i++)
            if (seeThrough[i] != null) seeThrough[i].sharedMaterial = on ? seeThroughMaterial : normalMaterials[i];
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        aMove = actions["Move"]; aVertical = actions["Vertical"]; aRoll = actions["Roll"]; aTurn = actions["Turn"];
        aLook = actions["Look"]; aLookHold = actions["LookHold"]; aLookAround = actions["LookAround"]; aZoom = actions["Zoom"];
        aBoost = actions["Boost"]; aBrake = actions["Brake"]; aAssist = actions["FlightAssist"]; aTractor = actions["Tractor"];
        aReset = actions["ResetView"];
        actions.Enable();
    }

    void OnDisable()
    {
        SetSeeThrough(false);
        actions?.Dispose();
        actions = null;
    }

    public float Width => grinder != null ? grinder.Width : 5f;

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Pilot.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (actions != null) { UpdateFromActions(); return; }
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null) return;

        if (keyboard.tKey.wasPressedThisFrame) SetPiloting(!piloting);
        if (!piloting) { brake = true; return; }

        if (keyboard.hKey.wasPressedThisFrame) showHelp = !showHelp;
        if (keyboard.zKey.wasPressedThisFrame) flightAssist = !flightAssist;
        if (keyboard.fKey.wasPressedThisFrame && grinder != null) grinder.FeedOn = !grinder.FeedOn;
        if (keyboard.nKey.wasPressedThisFrame && grinder != null) grinder.NearestFallback = !grinder.NearestFallback;
        // The free-fly camera's split laser, aimed at the cursor and fired from the grinder's nose. (The free-fly
        // script is disabled while piloting, so it's driven from here.)
        if (freeFly != null && cam != null)
        {
            Ray aim = cam.ScreenPointToRay(mouse.position.ReadValue());
            freeFly.UpdateSplitLaser(keyboard.rKey.isPressed, aim, transform.position + transform.forward * (Width * 0.6f), body);
        }
        if (keyboard.vKey.wasPressedThisFrame) { orbitYaw = orbitPitch = 0f; zoom = 1f; }
        if (grinder != null)
        {
            if (keyboard.leftBracketKey.wasPressedThisFrame) grinder.Tier--;
            if (keyboard.rightBracketKey.wasPressedThisFrame) grinder.Tier++;
        }

        // Thrust in the grinder's own axes: x right, y up, z forward (toward the harvest zone).
        Vector3 move = Vector3.zero;
        if (keyboard.wKey.isPressed) move.z += 1f;
        if (keyboard.sKey.isPressed) move.z -= 1f;
        if (keyboard.dKey.isPressed) move.x += 1f;
        if (keyboard.aKey.isPressed) move.x -= 1f;
        if (keyboard.spaceKey.isPressed) move.y += 1f;
        if (keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed) move.y -= 1f;
        moveInput = move;
        boosting = keyboard.shiftKey.isPressed;
        brake = keyboard.xKey.isPressed;

        // Turning: right-drag the mouse to pitch and yaw, Q / E to roll.
        Vector3 turn = Vector3.zero;
        if (mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue() / mouseFullTurn;
            turn.x = Mathf.Clamp(-delta.y, -1f, 1f); // mouse up = nose up
            turn.y = Mathf.Clamp(delta.x, -1f, 1f);
        }
        if (keyboard.upArrowKey.isPressed) turn.x -= 1f;
        if (keyboard.downArrowKey.isPressed) turn.x += 1f;
        if (keyboard.leftArrowKey.isPressed) turn.y -= 1f;
        if (keyboard.rightArrowKey.isPressed) turn.y += 1f;
        if (keyboard.qKey.isPressed) turn.z += 1f;
        if (keyboard.eKey.isPressed) turn.z -= 1f;
        turnInput = Vector3.ClampMagnitude(turn, 1.5f);

        // Camera: scroll to zoom, middle-drag to look around the grinder.
        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f) zoom = Mathf.Clamp(zoom * (scroll > 0f ? 1f / 1.12f : 1.12f), 0.35f, 6f);
        if (mouse.middleButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue() * 0.2f;
            orbitYaw += delta.x;
            orbitPitch = Mathf.Clamp(orbitPitch - delta.y, -80f, 80f);
        }
    }

    /// <summary>The same controls as the raw polling in Update, read through the Input Actions asset (no debug keys).</summary>
    void UpdateFromActions()
    {
        if (!piloting) { brake = true; return; }

        if (aAssist.WasPressedThisFrame()) flightAssist = !flightAssist;
        if (grinder != null && aTractor.WasPressedThisFrame()) grinder.FeedOn = !grinder.FeedOn;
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

        // Chase camera: scroll to zoom, middle-drag to look around the grinder.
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

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Pilot.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        Quaternion rotation = body.rotation;
        Vector3 localVelocity = Quaternion.Inverse(rotation) * body.linearVelocity;
        Vector3 localSpin = Quaternion.Inverse(rotation) * body.angularVelocity;
        float maxAccel = thrust * (piloting && boosting ? boost : 1f);
        bool assist = flightAssist || !piloting;

        // Linear: thrust where there's input; flight assist (or the brake) thrusts against drift on the rest.
        Vector3 accel = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float input = piloting ? moveInput[axis] : 0f;
            if (Mathf.Abs(input) > 0.01f && !brake) accel[axis] = input * maxAccel;
            else if (assist || brake) accel[axis] = Mathf.Clamp(-localVelocity[axis] / Time.fixedDeltaTime, -maxAccel, maxAccel);
        }
        body.AddRelativeForce(accel, ForceMode.Acceleration);

        // Angular: steer toward the input's turn rate; assist (or the brake) stops spin on unsteered axes.
        float rate = turnRate * Mathf.Deg2Rad, maxTurnAccel = turnAcceleration * Mathf.Deg2Rad;
        Vector3 angular = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float input = piloting ? turnInput[axis] : 0f;
            bool steering = Mathf.Abs(input) > 0.01f;
            if (!steering && !assist && !brake) continue;
            float target = steering ? input * rate : 0f;
            angular[axis] = Mathf.Clamp((target - localSpin[axis]) / Time.fixedDeltaTime, -maxTurnAccel, maxTurnAccel);
        }
        body.AddRelativeTorque(angular, ForceMode.Acceleration);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Pilot.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (!piloting || cam == null || externalCamera) return;

        float w = Width;
        Quaternion look = transform.rotation * Quaternion.Euler(orbitPitch, orbitYaw, 0f);
        Vector3 focus = transform.position + transform.forward * (w * 0.5f);
        Vector3 offset = look * new Vector3(0f, height * w, -distance * w) * zoom;
        Vector3 wantedPosition = focus + offset;
        Quaternion wantedRotation = Quaternion.LookRotation(focus + transform.forward * w - wantedPosition, transform.up);

        float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
        cam.transform.SetPositionAndRotation(
            Vector3.Lerp(cam.transform.position, wantedPosition, t),
            Quaternion.Slerp(cam.transform.rotation, wantedRotation, t));
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileOnGUI = new Unity.Profiling.ProfilerMarker("Stardust.Pilot.OnGUI");
    void OnGUI()
    {
        using var profileOnGUI = ProfileOnGUI.Auto();
        if (!debugGui) return;
        helpStyle ??= new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = 14, padding = new RectOffset(10, 10, 8, 8) };
        if (!piloting) return; // free-fly mode shows its own help, which includes T

        if (!showHelp)
        {
            GUI.Box(new Rect(10, 10, 250, 30), "<b>Piloting grinder</b>   H  show help", helpStyle);
            return;
        }

        Vector3 v = body.linearVelocity;
        string tier = grinder != null ? $"tier {grinder.Tier}, {grinder.Width} wide" : "";
        string help =
            $"<b>PILOTING GRINDER</b>  <color=#9AA0AA>{tier}</color>\n" +
            "<b>W / S</b>  forward / back    <b>A / D</b>  strafe\n" +
            "<b>Space / Ctrl</b>  up / down    <b>Shift</b>  boost\n" +
            "<b>Right drag</b> or <b>arrows</b>  pitch, yaw    <b>Q / E</b>  roll\n" +
            "<b>X</b>  brake    <b>Z</b>  flight assist: " + OnOff(flightAssist) +
                (grinder != null ? "    <b>F</b>  tractor: " + OnOff(grinder.FeedOn) + "    <b>N</b>  nearest fallback: " + OnOff(grinder.NearestFallback) : "") + "\n" +
            "<b>[ / ]</b>  tier down / up    <b>R (hold)</b>  split laser at the cursor\n" +
            "<b>Scroll</b>  zoom    <b>Middle drag</b>  look around    <b>V</b>  reset view\n" +
            (DebugMiningLaser.Active != null ? "<b>G (hold)</b>  debug mining laser at the cursor\n" : "") +
            "<b>T</b>  back to free-fly camera    <b>H</b>  hide help\n" +
            $"<color=#9AA0AA>Speed {v.magnitude:0.00} m/s    Spin {body.angularVelocity.magnitude * Mathf.Rad2Deg:0} °/s    Mass {body.mass:N0}</color>";
        float height = DebugMiningLaser.Active != null ? 212 : 192;
        GUI.Box(new Rect(10, 10, 600, height), help, helpStyle);
        string status = freeFly != null ? freeFly.SplitStatus : null;
        if (status != null) GUI.Label(new Rect(14, height + 16, 700, 22), status);
    }

    static string OnOff(bool on) => on ? "<color=#7CFC9A>on</color>" : "<color=#FF8A6A>off</color>";
}
