using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Build mode (B toggles it). Flight input is off and flight assist holds the ship, but physics carry on, so the ship can still be
/// moving ("build while flying"). The cursor is free and the orbit camera takes over (right or middle drag orbits, scroll zooms).
/// A translucent ghost of the selected part follows the cursor onto the face of the part you point at: green when it can be placed,
/// amber when it can but won't work (a thruster with its exhaust blocked), red when it can't, and Reason says why. Left click places
/// it (it builds for a second as a scaffold), X or Delete removes the part under the cursor, R turns the ghost about the face
/// normal, T tips it 90° about a perpendicular axis (together they reach all 24 orientations), 1 to 8 pick the part, Backspace
/// twice resets to the starter ship, B or Esc leaves. Uses the "Build" action map of the controls asset.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipBuildMode : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Ship map's BuildMode action turns build mode on, the Build map is read while it is on.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string shipMap = ShipControls.DefaultMap;
    [SerializeField] string buildMap = "Build";

    [Header("Pointing")]
    [Tooltip("How far from the camera the cursor can point at a part, in metres.")]
    [SerializeField, Range(10f, 1000f)] float reach = 300f;
    [Tooltip("Seconds after the first Backspace in which a second one resets the ship to the starter.")]
    [SerializeField, Range(1f, 10f)] float resetConfirmSeconds = 3f;
    [SerializeField, Range(0.5f, 10f)] float messageSeconds = 3f;

    ShipAssembly assembly;
    ShipFlight flight;
    TractorBeam tractor;
    OrbitCamera orbit;
    ShipControls shipActions, buildActions;
    InputAction aToggle, aPoint, aPlace, aRemove, aRotate, aTip, aExit, aReset;
    readonly InputAction[] aSelect = new InputAction[8];
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly PartView[] ghosts = new PartView[8];
    PartView ghost;
    Material ghostMaterial;
    bool active, wasOrbiting;
    int enteredFrame = -1;
    Int3 normal = Int3.Up;
    Int3 ghostOrigin;
    ShipPart hoverPart;
    float resetUntil, messageUntil;
    string message;

    /// <summary>True while building.</summary>
    public bool Active => active;
    public PartKind Selected { get; private set; } = PartKind.Hull;
    /// <summary>How the selected part is turned (what the ghost shows).</summary>
    public Rot24 Rotation { get; private set; } = Rot24.Identity;
    /// <summary>The ghost is on a face (when false, nothing is pointed at).</summary>
    public bool GhostShown { get; private set; }
    /// <summary>The ghost could be placed.</summary>
    public bool GhostValid { get; private set; }
    /// <summary>The ghost could be placed but the part won't work there.</summary>
    public bool GhostWarning { get; private set; }
    /// <summary>Why the ghost is as it is: what is wrong, or "Click to place".</summary>
    public string Reason { get; private set; } = "";
    /// <summary>The part under the cursor (X removes it), or null.</summary>
    public ShipPart Hover => hoverPart;
    /// <summary>A short message about the last action (a removal refused, the reset), for a few seconds; null otherwise.</summary>
    public string Message => Time.unscaledTime < messageUntil ? message : null;
    /// <summary>Set by the HUD: the cursor is over one of its panels, so clicks don't place or remove.</summary>
    public bool PointerOverUi { get; set; }
    public bool ResetArmed => Time.unscaledTime < resetUntil;

    /// <summary>Build mode was switched on or off.</summary>
    public event Action<bool> ModeChanged;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        flight = GetComponent<ShipFlight>();
        tractor = GetComponent<TractorBeam>();
        orbit = GetComponent<OrbitCamera>();
    }

    void OnEnable()
    {
        if (controls == null) return;
        shipActions = new ShipControls(controls, shipMap);
        aToggle = shipActions["BuildMode"];
        shipActions.Enable();
        buildActions = new ShipControls(controls, buildMap);
        aPoint = buildActions["Point"]; aPlace = buildActions["Place"]; aRemove = buildActions["Remove"];
        aRotate = buildActions["Rotate"]; aTip = buildActions["Tip"]; aExit = buildActions["Exit"]; aReset = buildActions["Reset"];
        for (int i = 0; i < aSelect.Length; i++) aSelect[i] = buildActions["Select" + (i + 1)];
        if (active) buildActions.Enable();
    }

    void OnDisable()
    {
        if (active) Leave();
        shipActions?.Dispose();
        buildActions?.Dispose();
        shipActions = buildActions = null;
    }

    public void Enter()
    {
        if (active) return;
        active = true;
        enteredFrame = Time.frameCount;
        if (flight != null) flight.InputEnabled = false;
        if (tractor != null) tractor.InputEnabled = false;
        if (orbit != null) { wasOrbiting = orbit.Active; orbit.SetActive(true); orbit.Pinned = true; }
        assembly.SetBuilding(true);
        buildActions?.Enable();
        ModeChanged?.Invoke(true);
    }

    public void Leave()
    {
        if (!active) return;
        active = false;
        buildActions?.Disable();
        HideGhost();
        hoverPart = null;
        resetUntil = 0f;
        if (flight != null) flight.InputEnabled = true;
        if (tractor != null) tractor.InputEnabled = true;
        if (orbit != null) { orbit.Pinned = false; if (!wasOrbiting) orbit.SetActive(false); }
        assembly.SetBuilding(false);
        ModeChanged?.Invoke(false);
    }

    public void Select(PartKind kind) => Selected = kind;

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.BuildMode.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (shipActions == null) return;
        if (!active)
        {
            if (aToggle.WasPressedThisFrame()) Enter();
            return;
        }
        if (Time.frameCount != enteredFrame && aExit.WasPressedThisFrame()) { Leave(); return; }

        for (int i = 0; i < aSelect.Length; i++)
            if (aSelect[i].WasPressedThisFrame()) Selected = (PartKind)i;
        if (aRotate.WasPressedThisFrame()) Rotation = Rotation.Turned(normal);
        if (aTip.WasPressedThisFrame()) Rotation = Rotation.Turned(PerpendicularTo(normal));
        if (aReset.WasPressedThisFrame()) HandleReset();

        UpdateTarget();
        if (PointerOverUi) return;
        if (aPlace.WasPressedThisFrame() && GhostShown && GhostValid)
        {
            ShipPart part = assembly.Place(Selected, Rotation, ghostOrigin, out string why);
            if (part == null) Say(why);
        }
        if (aRemove.WasPressedThisFrame())
        {
            if (hoverPart == null) Say("Point at a part to remove it");
            else
            {
                string name = hoverPart.Def.Name;
                if (assembly.Remove(hoverPart, out string why)) { Say($"Removed the {name.ToLowerInvariant()}"); hoverPart = null; }
                else Say(why);
            }
        }
    }

    /// <summary>A world axis at right angles to the normal, for T to tip about.</summary>
    static Int3 PerpendicularTo(Int3 n) => n.Y != 0 ? Int3.Right : Int3.Up;

    void HandleReset()
    {
        if (ResetArmed)
        {
            resetUntil = 0f;
            assembly.ResetToStarter();
            hoverPart = null;
            Say("Ship reset to the starter design");
        }
        else
        {
            resetUntil = Time.unscaledTime + resetConfirmSeconds;
            Say("Press Backspace again to reset the ship to the starter design");
        }
    }

    void Say(string text)
    {
        message = text;
        messageUntil = Time.unscaledTime + messageSeconds;
    }

    // ------------------------------------------------------------------ the cursor and the ghost

    void UpdateTarget()
    {
        GhostShown = false;
        hoverPart = null;
        Camera cam = Camera.main;
        if (cam == null || PointerOverUi) { HideGhost(); Reason = ""; return; }

        Ray ray = cam.ScreenPointToRay(aPoint.ReadValue<Vector2>());
        int count = Physics.RaycastNonAlloc(ray, hits, reach, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        RaycastHit hit = default;
        PartView hitView = null;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance >= best) continue;
            PartView view = hits[i].collider.GetComponentInParent<PartView>();
            if (view == null || view.Part == null || assembly.ViewOf(view.Part) != view) continue; // not a part of this ship (or a ghost)
            best = hits[i].distance;
            hit = hits[i];
            hitView = view;
        }
        if (hitView == null) { HideGhost(); Reason = "Point at a part's face to build on it"; return; }

        hoverPart = hitView.Part;
        normal = ShipConvert.SnapToAxis(transform.InverseTransformDirection(hit.normal));
        Vector3 local = transform.InverseTransformPoint(hit.point) - normal.ToVector3() * 0.01f;
        var cell = new Int3(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y), Mathf.FloorToInt(local.z));
        if (!hoverPart.Contains(cell)) cell = hoverPart.Origin; // numerically on an edge

        PartDef def = PartDef.Of(Selected);
        Int3 footprint = Rotation.Footprint(def.Size);
        ghostOrigin = ShipDesign.OriginOnFace(footprint, cell, normal);
        GhostValid = assembly.Design.CanPlace(Selected, Rotation, ghostOrigin, out string reason);
        GhostWarning = false;
        if (GhostValid)
        {
            string warn = Warning(footprint);
            GhostWarning = warn != null;
            reason = warn ?? "Click to place";
        }
        Reason = reason;
        GhostShown = true;
        ShowGhost(footprint);
    }

    /// <summary>Whether a part that fits would still be a problem: a thruster pointing its exhaust into a part, or a part in a thruster's exhaust.</summary>
    string Warning(Int3 footprint)
    {
        ShipDesign design = assembly.Design;
        if (Selected == PartKind.Thruster)
        {
            Int3 exhaust = ghostOrigin - Rotation.Rotate(Int3.Forward);
            if (design.IsOccupied(exhaust)) return "Placed here its exhaust is blocked: it won't fire";
        }
        foreach (ShipPart p in design.Parts)
        {
            if (p.Kind != PartKind.Thruster) continue;
            Int3 exhaust = p.Origin - p.Facing;
            if (exhaust.X >= ghostOrigin.X && exhaust.Y >= ghostOrigin.Y && exhaust.Z >= ghostOrigin.Z &&
                exhaust.X < ghostOrigin.X + footprint.X && exhaust.Y < ghostOrigin.Y + footprint.Y && exhaust.Z < ghostOrigin.Z + footprint.Z)
                return "This would block a thruster's exhaust: it would stop firing";
        }
        return null;
    }

    void ShowGhost(Int3 footprint)
    {
        PartView view = ghosts[(int)Selected];
        if (view == null)
        {
            PartView prefab = assembly.Prefab(Selected);
            if (prefab == null) return;
            view = Instantiate(prefab, transform);
            view.name = "Ghost: " + PartDef.Of(Selected).Name;
            view.Part = null;
            view.SetCollidersEnabled(false);
            ghosts[(int)Selected] = view;
        }
        if (ghost != view) { HideGhost(); ghost = view; ghostMaterial = null; }
        ghost.gameObject.SetActive(true);
        ShipAssembly.PoseOf(Selected, Rotation, ghostOrigin, out Vector3 position, out Quaternion orientation);
        ghost.transform.SetLocalPositionAndRotation(position, orientation);
        Material wanted = !GhostValid ? assembly.GhostInvalid : GhostWarning ? assembly.GhostWarn : assembly.GhostValid;
        if (wanted != ghostMaterial) { ghostMaterial = wanted; ghost.ShowMaterial(wanted); }
    }

    void HideGhost()
    {
        if (ghost != null) ghost.gameObject.SetActive(false);
        ghost = null;
        GhostShown = false;
    }
}
