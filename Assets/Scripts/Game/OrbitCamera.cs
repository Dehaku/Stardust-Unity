using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A free orbit camera around the ship, as an alternative to the chase camera (ShipFlight's). The camera-mode key
/// switches between them. While orbiting, hold the right or middle mouse button and move the mouse to swing around the
/// ship, and scroll to zoom; the ship keeps flying (the mouse doesn't steer it then; the arrow keys and Q / E still do).
/// The camera-mode key (Tab) switches on a short tap only: held longer it arranges the HUD (HudArranger) instead.
/// </summary>
[RequireComponent(typeof(ShipFlight))]
public class OrbitCamera : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls).")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Orbit")]
    [SerializeField] bool startInOrbit;
    [Tooltip("Start distance, in grinder widths.")]
    [SerializeField, Range(1f, 20f)] float distance = 3.2f;
    [SerializeField, Range(0.5f, 5f)] float minDistance = 1.2f;
    [SerializeField, Range(5f, 40f)] float maxDistance = 14f;
    [Tooltip("Degrees per pixel of mouse movement.")]
    [SerializeField, Range(0.02f, 1f)] float sensitivity = 0.2f;
    [SerializeField, Range(1f, 30f)] float followSharpness = 14f;

    ShipFlight pilot;
    Ship ship;
    Camera cam;
    ShipControls actions;
    InputAction aMode, aLook, aHoldRight, aHoldMiddle, aZoom, aReset;
    bool active;
    float yaw, pitch, zoomDistance;
    Vector3 smoothedOffset;
    bool haveOffset;
    float modeDownTime;
    bool modeIsTap;

    public bool Active => active;
    /// <summary>True while the camera is held in orbit (build mode): the camera-mode key does nothing.</summary>
    public bool Pinned { get; set; }

    void Awake()
    {
        pilot = GetComponent<ShipFlight>();
        ship = GetComponent<Ship>();
        zoomDistance = distance;
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aMode = actions["CameraMode"]; aLook = actions["Look"]; aHoldRight = actions["LookHold"]; aHoldMiddle = actions["LookAround"];
        aZoom = actions["Zoom"]; aReset = actions["ResetView"];
        actions.Enable();
    }

    void OnDisable()
    {
        SetActive(false);
        actions?.Dispose();
        actions = null;
    }

    void Start()
    {
        cam = Camera.main;
        if (startInOrbit && (ship == null || ship.IsPiloted)) SetActive(true);
    }

    public void SetActive(bool on)
    {
        if (on == active) return;
        active = on;
        if (pilot != null) pilot.ExternalCamera = on;
        haveOffset = false;
        if (!on) return;

        // Start from wherever the chase camera is, so the switch doesn't jump.
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector3 offset = cam.transform.position - pilot.FocusPoint;
        if (offset.sqrMagnitude < 1e-4f) offset = -transform.forward;
        Vector3 dir = offset.normalized;
        pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        yaw = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
        zoomDistance = Mathf.Clamp(offset.magnitude / Mathf.Max(1f, pilot.Width), minDistance, maxDistance);
    }

    /// <summary>Swings the orbit so the ship is in front of a direction (world axes), seen from a little above it so what is that way isn't covered by the ship.</summary>
    public void LookToward(Vector3 way)
    {
        if (!active || way.sqrMagnitude < 1e-6f) return;
        Vector3 d = way.normalized;
        yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg + 12f, -85f, 85f);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Orbit.Update");
    /// <summary>The mouse is over a HUD panel or window: the wheel leaves the camera zoom alone.</summary>
    static bool PointerOverHud() => Mouse.current != null && GameHud.PointerOverHud(Mouse.current.position.ReadValue());

    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (actions == null || (ship != null && !ship.IsPiloted)) return;
        UpdateModeKey();
        if (!active || HudArranger.Arranging) return;

        if (aReset.WasPressedThisFrame()) { yaw = transform.eulerAngles.y; pitch = 15f; zoomDistance = distance; }
        if ((aHoldRight.IsPressed() || aHoldMiddle.IsPressed()) && !PartPanels.LookBlocked)
        {
            Vector2 delta = aLook.ReadValue<Vector2>() * (sensitivity * ControlPrefs.Orbit); // Settings > Controls scales it
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch + delta.y * ControlPrefs.YSign, -85f, 85f); // mouse up lifts the camera
        }
        float scroll = GameHud.PointerOverPalette || CraftingWindow.PointerOver || PartPanels.PointerOver || HoldDrawer.PointerOver || PointerOverHud() || ShipBuildMode.WheelIsTier ? 0f : aZoom.ReadValue<Vector2>().y; // the wheel turns palette pages or scrolls the crafting list there, and with Shift in build mode it changes the part's tier
        if (Mathf.Abs(scroll) > 0.01f) zoomDistance = Mathf.Clamp(zoomDistance * (scroll > 0f ? 1f / 1.12f : 1.12f), minDistance, maxDistance);
    }

    /// <summary>
    /// Switches the camera mode when the key is released after a tap: within HudArrangement.TapSeconds, with no scroll and no
    /// mouse button meanwhile (that would be arranging the HUD, not a tap).
    /// </summary>
    void UpdateModeKey()
    {
        if (aMode.WasPressedThisFrame()) { modeDownTime = Time.unscaledTime; modeIsTap = true; }
        if (aMode.IsPressed() && (Mathf.Abs(aZoom.ReadValue<Vector2>().y) > 0.01f || aHoldRight.IsPressed() || aHoldMiddle.IsPressed()
            || (Mouse.current != null && Mouse.current.leftButton.isPressed))) modeIsTap = false;
        if (!aMode.WasReleasedThisFrame()) return;
        if (modeIsTap && Time.unscaledTime - modeDownTime < HudArrangement.TapSeconds && !Pinned) SetActive(!active);
        modeIsTap = false;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Orbit.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (!active || (ship != null && !ship.IsPiloted)) return;
        if (cam == null) { cam = Camera.main; if (cam == null) return; }

        Vector3 wanted = Quaternion.Euler(pitch, yaw, 0f) * new Vector3(0f, 0f, -zoomDistance * pilot.Width);
        if (!haveOffset) { smoothedOffset = wanted; haveOffset = true; }
        // The offset is smoothed, not the position, so the camera never lags behind a fast ship.
        smoothedOffset = Vector3.Slerp(smoothedOffset, wanted, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));
        Vector3 focus = pilot.FocusPoint;
        cam.transform.SetPositionAndRotation(focus + smoothedOffset, Quaternion.LookRotation(-smoothedOffset, Vector3.up));
    }
}
