using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Build mode (B toggles it). Flight input is off and flight assist holds the ship, but physics carry on, so the ship can still be
/// moving ("build while flying"). The cursor is free and the orbit camera takes over (right or middle drag orbits, scroll zooms).
/// A translucent ghost of the selected part follows the cursor onto the face of the part you point at: green when it can be placed,
/// amber when it can but won't work (a thruster with its exhaust blocked), red when it can't, and Reason says why (a part you don't
/// own is red too). Left click places it as a scaffold for a Builder drone to build, X or Delete removes the part under the cursor (a
/// built part is queued for a drone to take off, a scaffold is cancelled and refunded), R turns the ghost about the face normal, T tips
/// it 90° about a perpendicular axis (together they reach all 24 orientations), 1 to 9 and 0 pick the part, a quick middle click on a part
/// picks that part, its tier and how it is turned (a pipette; a middle drag still orbits), Backspace twice resets to the
/// starter ship, B or Esc leaves. [ and ] (or Shift + the wheel) change the tier of the selected part, 1 to 10: a bigger part that does more
/// (each tier is its own stock of parts). , and . turn the palette's pages.
/// Removing many: with a selection, holding X for a second queues every selected part; with no selection, X on a part that others hang
/// off has to be held for a second too, and queues the part under the cursor and every part that would be cut off from the ship's anchor without it (ShipRemoval). The parts are queued outermost
/// first so the ship never splits while the drones work, and the selection is cleared. Letting go early cancels it.
/// Copy and paste: Ctrl+click a part starts a selection box round its whole footprint, and each further Ctrl+click on a part outside
/// the box grows it to take that part in (a Ctrl+click on a part already inside does nothing); every part lying entirely inside the box
/// is selected, and the box's twelve edges are drawn. Ctrl+C copies the selection, held by the part under the cursor (the grab point, drawn in the anchor colour while a selection exists). Ctrl+V sets a ghost
/// of the whole group beside the original parts, where it fits, and it stays there (it does not follow the mouse): the arrow keys and Page
/// Up / Page Down nudge it a cell along the ship axes nearest the camera's right, forward and up (hold to repeat), R and T turn it about
/// the grab point, H mirrors it across the ship's left-right centre, a left click on a part's face puts the grab point on that face, and
/// Enter pastes it as scaffolds (it is red when any part can't go or isn't owned). Esc cancels a paste, then a selection, and only then
/// leaves build mode.
/// Docked ships: the ship under the cursor is the one being built on, this one or any docked to it (EditedAssembly). The grid, the ghost, the keys' axes, the
/// forward arrow and the markers are all in that ship's frame. Another ship has to be under the cursor for a moment first (SteadyPick), and none takes over while a
/// ghost is locked, a paste is being laid out, X is held or the camera is dragged. A selection stays on the ship it was made on, so it can be copied and pasted
/// onto another. Undo and redo go through the group's steps in the order they were done. Everything drawn hangs under this ship (Frame), never under
/// another, so nothing is left behind when a ship undocks or freezes: build mode then goes back to this ship.
/// Uses the "Build" action map of the controls asset.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
[DefaultExecutionOrder(100)] // LateUpdate after OrbitCamera's (0), which moves the camera, and before CameraShake's (9000)
public class ShipBuildMode : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Ship map's BuildMode action turns build mode on, the Build map is read while it is on.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string shipMap = ShipControls.DefaultMap;
    [SerializeField] string buildMap = "Build";

    [Header("Selection")]
    [Tooltip("Drawn over each part picked with Ctrl+click. Empty: the amber ghost material.")]
    [SerializeField] Material selectionMaterial;
    [Tooltip("Unlit glowing material for the twelve edges of the selection box. Empty: no box is drawn.")]
    [SerializeField] Material edgeMaterial;
    [Tooltip("Thickness of the selection box's edges, in metres.")]
    [SerializeField, Range(0.01f, 0.2f)] float edgeWidth = 0.08f;
    [Tooltip("How far the selection box's edges stand outside the parts, in metres, so they don't flicker against part faces.")]
    [SerializeField, Range(0f, 0.2f)] float edgePadding = 0.03f;
    [Tooltip("Colour of the selection box's edges (the same yellow as the selection glass).")]
    [SerializeField, ColorUsage(false, true)] Color edgeColor = new Color(1f, 0.85f, 0.2f);
    [Tooltip("Drawn over the part a copy would be held by (the grab point), and over the held part of the paste ghost. Empty: the green ghost material.")]
    [SerializeField] Material anchorMaterial;

    [Header("Pasting")]
    [Tooltip("Seconds a nudge key is held before it starts to repeat.")]
    [SerializeField, Range(0.1f, 1f)] float nudgeDelay = 0.35f;
    [Tooltip("Cells per second a held nudge key moves the paste ghost once it repeats.")]
    [SerializeField, Range(2f, 30f)] float nudgeRate = 8f;

    [Header("Removing")]
    [Tooltip("Seconds X is held to remove a selection, or a part and what hangs off it.")]
    [SerializeField, Range(0.3f, 3f)] float removeHoldSeconds = 1f;

    [Header("Pointing")]
    [Tooltip("How far from the camera the cursor can point at a part, in metres.")]
    [SerializeField, Range(10f, 1000f)] float reach = 300f;
    [Tooltip("Seconds after the first Backspace in which a second one resets the ship to the starter.")]
    [SerializeField, Range(1f, 10f)] float resetConfirmSeconds = 3f;
    [SerializeField, Range(0.5f, 10f)] float messageSeconds = 3f;

    /// <summary>This ship, which the player flies.</summary>
    ShipAssembly home;
    /// <summary>The ship being built on: this one, or one docked to it.</summary>
    ShipAssembly assembly;
    ShipFlight flight;
    Ship ship;
    Rigidbody body;
    TowingTether tractor;
    OrbitCamera orbit;
    ShipControls shipActions, buildActions;
    InputAction aPagePrev, aPageNext, aTierPrev, aTierNext;
    InputAction aToggle, aPoint, aPlace, aRemove, aRotate, aTip, aExit, aReset, aCopy, aPaste, aModifier, aMirror, aConfirm;
    // Nudge keys and what each does, as cells along the camera's (right, forward, up): right, left, forward, back, up, down.
    readonly InputAction[] aNudge = new InputAction[6];
    static readonly Int3[] NudgeSteps = { new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1) };
    readonly float[] nextNudge = new float[6];
    readonly RaycastHit[] hits = new RaycastHit[128]; // a whole docked group can lie along the ray
    readonly PartView[] ghosts = new PartView[PartDef.All.Count];
    GhostSet pasteGhosts, selectionGhosts, removeGhosts, anchorGhosts;
    // Holders under this ship at the pose of the ship being built on, of the one the selection is on, and of the one parts are being removed from.
    Frame workFrame, pickFrame, removeFrame;

    /// <summary>A ship docked to this one while build mode is on: it is drawn as a ship being built on, and its notices are shown.</summary>
    sealed class Neighbour
    {
        public Ship Ship;
        public ShipAssembly Assembly;
        public Action<string> Notice;
    }

    readonly List<Neighbour> docked = new List<Neighbour>();
    readonly List<int> groupIds = new List<int>();
    readonly SteadyPick steady = new SteadyPick();
    /// <summary>The ship under the cursor while another one is held on to (a locked ghost, a paste...), or null.</summary>
    ShipAssembly passedOver;
    ShipAssembly picked; // the ship the selection is on (null: nothing selected)
    int copiedFrom;      // the id of the ship the clipboard was copied from
    readonly List<BuildHistory> histories = new List<BuildHistory>();
    readonly List<ShipAssembly> historyShips = new List<ShipAssembly>();
    string placeHint = "Click to place", namedFor;
    bool namedDocked;
    readonly List<ShipPart> selection = new List<ShipPart>();
    ShipPart anchorShown;
    SelectionBox box;
    readonly List<ShipPart> scratch = new List<ShipPart>();
    LineRenderer edges;
    SelectionBox edgesDrawn;
    bool edgesOn;
    readonly int[] tiers = new int[PartDef.All.Count];
    PartGroup clipboard, pasteGroup;
    Int3 copyOrigin;
    PasteAxes pasteAxes = PasteAxes.Identity;
    bool pasting, selectionDirty;
    readonly PlacementLock fine = new PlacementLock(); // a single part's ghost locked for fine-tuning
    float rightDownAt;
    Vector2 rightDownPos;
    bool hasHit;
    Vector3 hitPoint;
    Int3 hitCell;
    PartView ghost;
    Material ghostMaterial;
    bool active, wasOrbiting;
    int enteredFrame = -1;
    Int3 normal = Int3.Up;
    Int3 ghostOrigin;
    ShipPart hoverPart;
    TapDetector pipetteTap;   // a quick middle click picks the part under the cursor
    ShipPart pipettePart;     // the part under the cursor when the middle button went down
    bool removeHolding, removeDependents;
    // A part with nowhere to go (no storage bay left in the ship's network) is removed only on a second X within the confirm time.
    ShipPart lostConfirmPart;
    float lostConfirmUntil;
    float removeStart;
    ShipPart removeTarget;
    string removeLabel = "";
    float resetUntil, messageUntil;
    string message;

    /// <summary>A copied group is being laid out as a ghost (Ctrl+V); Enter pastes it, Esc cancels.</summary>
    public bool Pasting => pasting;
    /// <summary>A single part's ghost is locked in place (a nudge key locked it): arrows and Page Up / Page Down nudge it, Enter or a click on it places it, Esc unlocks.</summary>
    public bool Locked => fine.Locked;
    /// <summary>Parts inside the selection box.</summary>
    public int SelectedCount => selection.Count;
    /// <summary>Parts in the copied group (0 when nothing is copied).</summary>
    public int ClipboardCount => clipboard != null ? clipboard.Count : 0;
    /// <summary>True while building.</summary>
    public bool Active => active;
    /// <summary>The ship being built on: this one, or the ship docked to it that was last under the cursor.</summary>
    public ShipAssembly EditedAssembly => assembly != null ? assembly : home; // it may have been destroyed since the last RefreshGroup
    /// <summary>The id of the ship being built on.</summary>
    public int EditedId => IdOf(assembly);
    /// <summary>The name of the ship being built on.</summary>
    public string EditedName => NameOf(assembly);
    /// <summary>"Building on Clamp 1", for the HUD.</summary>
    public string BuildingOn { get; private set; } = "";
    /// <summary>Other ships are docked to this one: any of them can be built on.</summary>
    public bool Docked => docked.Count > 0;
    public PartKind Selected { get; private set; } = PartKind.Hull;
    /// <summary>The tier of the selected part (1 to its MaxTier), which the ghost shows and a click places. Each kind remembers its own.</summary>
    public int Tier => TierOf(Selected);
    /// <summary>The tier a kind of part is set to (1 until it is changed).</summary>
    public int TierOf(PartKind kind) => Mathf.Max(1, tiers[(int)kind]);
    /// <summary>A build mode is on: with Shift held the mouse wheel changes the tier, so the camera must not zoom with it.</summary>
    public static bool WheelIsTier => anyActive && Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
    static bool anyActive;
    /// <summary>Some ship's build mode is on (its Exit action, Escape among its keys, is listening).</summary>
    public static bool AnyActive => anyActive;
    /// <summary>The palette page shown (keys 1 to 0 pick from it); picking a part moves it to that part's page.</summary>
    public int Page { get; private set; }
    /// <summary>How the selected part is turned (what the ghost shows).</summary>
    public Rot24 Rotation { get; private set; } = Rot24.Identity;
    /// <summary>Where the ghost's part would go: the origin cell of its footprint in the ship's grid (meaningful while GhostShown).</summary>
    public Int3 GhostOriginCell => ghostOrigin;
    /// <summary>The ghost is on a face (when false, nothing is pointed at).</summary>
    public bool GhostShown { get; private set; }
    /// <summary>The ghost could be placed.</summary>
    public bool GhostValid { get; private set; }
    /// <summary>The ghost could be placed but the part won't work there.</summary>
    public bool GhostWarning { get; private set; }
    /// <summary>Why the ghost is as it is: what is wrong, or "Click to place".</summary>
    public string Reason { get; private set; } = "";
    /// <summary>X is being held to remove a selection or a part with what hangs off it.</summary>
    public bool RemoveHolding => removeHolding;
    /// <summary>How far through the hold, 0 to 1 (the HUD's spinner); 0 when not holding.</summary>
    public float RemoveProgress => removeHolding ? Mathf.Clamp01((Time.unscaledTime - removeStart) / removeHoldSeconds) : 0f;
    /// <summary>What the spinner says: "Remove", or "Remove + 6 attached" when the parts hanging off one are going too.</summary>
    public string RemoveLabel => removeLabel;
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
        home = assembly = GetComponent<ShipAssembly>();
        workFrame = new Frame(transform, "Build ghosts", home);
        pickFrame = new Frame(transform, "Build selection", home);
        removeFrame = new Frame(transform, "Build removal", home);
        flight = GetComponent<ShipFlight>();
        body = GetComponent<Rigidbody>();
        tractor = GetComponent<TowingTether>();
        orbit = GetComponent<OrbitCamera>();
        ship = GetComponent<Ship>();
        if (!TryGetComponent<BuildMarkers>(out _)) gameObject.AddComponent<BuildMarkers>(); // the centre of mass and thrust markers
    }

    void OnEnable()
    {
        if (controls == null) return;
        shipActions = ShipControls.Shared(controls, shipMap);
        aToggle = shipActions["BuildMode"];
        shipActions.Enable();
        buildActions = ShipControls.Shared(controls, buildMap);
        aPoint = buildActions["Point"]; aPlace = buildActions["Place"]; aRemove = buildActions["Remove"];
        aRotate = buildActions["Rotate"]; aTip = buildActions["Tip"]; aExit = buildActions["Exit"]; aReset = buildActions["Reset"];
        aCopy = buildActions["Copy"]; aPaste = buildActions["Paste"]; aModifier = buildActions["SelectModifier"];
        aMirror = buildActions["Mirror"]; aConfirm = buildActions["Confirm"];
        aPagePrev = buildActions.FindAction("PalettePrev"); aPageNext = buildActions.FindAction("PaletteNext");
        aTierPrev = buildActions.FindAction("TierPrev"); aTierNext = buildActions.FindAction("TierNext");
        string[] nudgeNames = { "NudgeRight", "NudgeLeft", "NudgeForward", "NudgeBack", "NudgeUp", "NudgeDown" };
        for (int i = 0; i < aNudge.Length; i++) aNudge[i] = buildActions[nudgeNames[i]];
        if (active) buildActions.Enable();
        home.Notice += Say;
        PartLooks.Changed += DropGhosts;
    }

    void OnDisable()
    {
        home.Notice -= Say;
        PartLooks.Changed -= DropGhosts;
        if (active) Leave();
        shipActions?.Dispose();
        buildActions?.Dispose();
        shipActions = buildActions = null;
    }

    public void Enter()
    {
        if (active) return;
        active = true;
        anyActive = true;
        enteredFrame = Time.frameCount;
        if (flight != null) flight.InputEnabled = false;
        if (tractor != null) tractor.InputEnabled = false;
        if (orbit != null) { wasOrbiting = orbit.Active; orbit.SetActive(true); orbit.Pinned = true; }
        home.SetBuilding(true);
        RefreshGroup();
        buildActions?.Enable();
        ModeChanged?.Invoke(true);
    }

    public void Leave()
    {
        if (!active) return;
        active = false;
        anyActive = false;
        HideGhost();
        ShowForwardArrow(false);
        StopPaste();
        fine.Unlock();
        ClearSelection();
        StopRemoveHold();
        Edit(home);
        hoverPart = pipettePart = lostConfirmPart = null;
        passedOver = null;
        for (int i = docked.Count - 1; i >= 0; i--) LetGo(i);
        resetUntil = 0f;
        if (flight != null) flight.InputEnabled = true;
        if (tractor != null) tractor.InputEnabled = true;
        if (orbit != null) { orbit.Pinned = false; if (!wasOrbiting) orbit.SetActive(false); }
        home.SetBuilding(false);
        ModeChanged?.Invoke(false);
    }

    // ------------------------------------------------------------------ the ship being built on

    static int IdOf(ShipAssembly on) => on != null && on.TryGetComponent(out Ship s) ? s.Id : 0;

    static string NameOf(ShipAssembly on) => on == null ? "" : on.TryGetComponent(out Ship s) && s.Record != null ? s.Record.Name : on.name;

    bool InGroup(ShipAssembly on)
    {
        if (on == home) return true;
        for (int i = 0; i < docked.Count; i++) if (docked[i].Assembly == on) return true;
        return false;
    }

    /// <summary>Keeps the list of ships docked to this one: a ship that undocked, froze or is gone is let go of (with everything build mode had on it), a new one joins.</summary>
    void RefreshGroup()
    {
        groupIds.Clear();
        DockGroups docks = DockGroups.Active;
        if (docks != null && ship != null && ship.Record != null) docks.Graph.Group(ship.Id, groupIds);
        for (int i = docked.Count - 1; i >= 0; i--)
        {
            Ship s = docked[i].Ship;
            if (s == null || !groupIds.Contains(s.Id) || !HeldWithThis(s)) LetGo(i);
        }
        for (int i = 0; i < groupIds.Count; i++)
        {
            int id = groupIds[i];
            if (id == ship.Id) continue;
            bool known = false;
            for (int k = 0; k < docked.Count; k++) if (docked[k].Ship.Id == id) { known = true; break; }
            if (known) continue;
            Ship s = Ship.Find(id);
            if (s != null && s.Assembly != null && s.Assembly.Stats != null && HeldWithThis(s)) TakeOn(s);
        }
        string name = EditedName;
        if (name == namedFor && namedDocked == Docked) return;
        namedFor = name;
        namedDocked = Docked;
        BuildingOn = "Building on " + name;
        placeHint = Docked ? "Click to place on " + name : "Click to place";
    }

    /// <summary>
    /// The ship is live and shares this one's DronePool: DockGroups fills that only while the whole group is live and held together, and the room
    /// beside docked ships (DockedRoom) is asked of it.
    /// </summary>
    bool HeldWithThis(Ship s)
    {
        if (!s.isActiveAndEnabled || s.Assembly == null || home.Stats == null || s.Assembly.Stats == null) return false;
        DronePool pool = home.Queue.Pool;
        return pool != null && s.Assembly.Queue.Pool == pool;
    }

    void TakeOn(Ship s)
    {
        ShipAssembly on = s.Assembly;
        var n = new Neighbour { Ship = s, Assembly = on, Notice = text => Say(on == assembly ? text : NameOf(on) + ": " + text) };
        on.Notice += n.Notice;
        on.SetBuilding(true);
        docked.Add(n);
    }

    void LetGo(int index)
    {
        Neighbour n = docked[index];
        docked.RemoveAt(index);
        if (ReferenceEquals(picked, n.Assembly)) ClearSelection();
        if (removeHolding && ReferenceEquals(removeFrame.On, n.Assembly)) StopRemoveHold();
        if (ReferenceEquals(assembly, n.Assembly)) Edit(home);
        if (n.Assembly == null) return; // destroyed: nothing left to put back
        n.Assembly.Notice -= n.Notice;
        n.Assembly.SetBuilding(false);
    }

    /// <summary>
    /// Builds on this ship from now on (this one, or one docked to it): what the cursor does by pointing at it. What was being laid out on the ship before
    /// (a paste, a locked ghost, a hold on X there) ends; the selection stays where it is. False when the ship isn't one of the group.
    /// </summary>
    public bool Edit(ShipAssembly on)
    {
        if (on == null || !InGroup(on)) return false;
        if (ReferenceEquals(on, assembly)) return true;
        HideGhost();
        StopPaste();
        fine.Unlock();
        if (removeHolding && removeDependents) StopRemoveHold();
        hoverPart = pipettePart = lostConfirmPart = null;
        hasHit = false;
        Reason = "";
        steady.Reset();
        assembly = on;
        workFrame.Put(on);
        return true;
    }

    /// <summary>Takes back the last placement, paste or removal on any ship of the docked group, on the ship it was done on.</summary>
    public bool Undo() => Step(true);

    /// <summary>Does the last undone step again, on the ship it was done on.</summary>
    public bool Redo() => Step(false);

    bool Step(bool undo)
    {
        histories.Clear();
        historyShips.Clear();
        if (home.History != null) { histories.Add(home.History); historyShips.Add(home); }
        for (int i = 0; i < docked.Count; i++)
        {
            ShipAssembly on = docked[i].Assembly;
            if (on != null && on.History != null) { histories.Add(on.History); historyShips.Add(on); }
        }
        int at = undo ? GroupHistory.NextUndo(histories) : GroupHistory.NextRedo(histories);
        if (at < 0) { home.Announce(undo ? "Nothing to undo" : "Nothing to redo"); return false; }
        return undo ? historyShips[at].Undo() : historyShips[at].Redo();
    }

    /// <summary>
    /// A holder of ghosts, a child of this ship kept at the pose of the ship they are for. Docked ships are held rigidly under the flown one, so it hardly ever
    /// moves; nothing is hung on another ship, which may undock or freeze.
    /// </summary>
    sealed class Frame
    {
        readonly Transform home;
        readonly string name;
        Transform root;
        public ShipAssembly On { get; private set; }

        public Frame(Transform home, string name, ShipAssembly on) { this.home = home; this.name = name; On = on; }

        public Transform Root
        {
            get
            {
                if (root != null) return root;
                root = new GameObject(name).transform;
                root.SetParent(home, false);
                Align();
                return root;
            }
        }

        public void Put(ShipAssembly on) { On = on; Align(); }

        public void Align()
        {
            if (root == null || On == null) return;
            Transform to = On.transform;
            if (to == home) root.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            else if (to.parent == home) root.SetLocalPositionAndRotation(to.localPosition, to.localRotation);
            else root.SetPositionAndRotation(to.position, to.rotation);
        }
    }

    /// <summary>Picks a part and shows its palette page. Stops a paste in progress, as the keys do.</summary>
    public void Select(PartKind kind)
    {
        if (kind != Selected && fine.Locked)
            fine.Resize(Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier)), Rotation.Footprint(PartDef.Of(kind).SizeAt(TierOf(kind)))); // the lock stays, the middle too
        Selected = kind;
        Page = PalettePages.PageOf(kind);
        StopPaste();
    }

    /// <summary>Shows another palette page (wraps round) without changing the selected part.</summary>
    public void TurnPage(int step) => Page = PalettePages.Wrap(Page + step);

    /// <summary>Sets the selected part's tier, kept between 1 and the most it comes in. Stops a paste in progress, as the part keys do.</summary>
    public void SetTier(int tier)
    {
        PartDef def = PartDef.Of(Selected);
        tier = def.ClampTier(tier);
        if (tier == Tier) { if (def.MaxTier == 1) Say($"The {def.Name.ToLowerInvariant()} has only tier 1"); return; }
        Int3 before = Rotation.Footprint(def.SizeAt(Tier));
        tiers[(int)Selected] = tier;
        fine.Resize(before, Rotation.Footprint(def.SizeAt(tier)));
        StopPaste();
        Int3 size = def.SizeAt(tier);
        Say($"{def.NameAt(tier)}: {size.X}x{size.Y}x{size.Z}, {def.CellsAt(tier):N0} blocks");
    }

    /// <summary>A quick middle click (a tap, not an orbiting drag) on a part picks it: its kind, tier and turn.</summary>
    void UpdatePipette()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;
        Vector2 at = mouse.position.ReadValue();
        float now = Time.unscaledTime;
        if (mouse.middleButton.wasPressedThisFrame)
        {
            if (!PointerOverUi && hoverPart != null) { pipetteTap.Press(now, at.x, at.y); pipettePart = hoverPart; }
            else pipetteTap.Cancel();
        }
        if (mouse.middleButton.isPressed) pipetteTap.Move(at.x, at.y);
        if (mouse.middleButton.wasReleasedThisFrame && pipetteTap.Release(now, at.x, at.y) && pipettePart != null) Pipette(pipettePart);
    }

    /// <summary>Picks a part of the ship as the one to build: its kind, its tier and how it is turned.</summary>
    public void Pipette(ShipPart part)
    {
        if (part == null) return;
        Int3 before = Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier));
        PartDef def = PartDef.Of(part.Kind);
        Selected = part.Kind;
        Page = PalettePages.PageOf(part.Kind);
        tiers[(int)part.Kind] = def.ClampTier(part.Tier);
        Rotation = part.Rotation;
        if (fine.Locked) fine.Resize(before, Rotation.Footprint(def.SizeAt(Tier))); // the lock stays, the middle too
        StopPaste();
        Say("Picked " + def.NameAt(Tier));
    }

    /// <summary>Changes the selected part's tier by a step (the keys [ and ], and the wheel with Shift).</summary>
    public void StepTier(int step) => SetTier(Tier + step);

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.BuildMode.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (shipActions == null) return;
        RefreshKeyText();
        if (!active)
        {
            if ((ship == null || ship.IsPiloted) && aToggle.WasPressedThisFrame() && !(ship != null && ship.Warp != null && ship.Warp.Busy)) Enter();
            return;
        }
        RefreshGroup();
        if (Time.frameCount != enteredFrame && aExit.WasPressedThisFrame())
        {
            if (!CancelPending()) Leave();
            return;
        }

        if (aPagePrev != null && aPagePrev.WasPressedThisFrame()) TurnPage(-1);
        if (aPageNext != null && aPageNext.WasPressedThisFrame()) TurnPage(1);
        if (aTierPrev != null && aTierPrev.WasPressedThisFrame()) StepTier(-1);
        if (aTierNext != null && aTierNext.WasPressedThisFrame()) StepTier(1);
        if (WheelIsTier && Mouse.current != null && !CraftingWindow.PointerOver)
        {
            Vector2 wheel = Mouse.current.scroll.ReadValue();
            float turn = Mathf.Abs(wheel.y) > 0.01f ? wheel.y : wheel.x; // some systems turn Shift + wheel sideways
            if (Mathf.Abs(turn) > 0.01f) StepTier(turn > 0f ? 1 : -1);
        }
        if (aReset.WasPressedThisFrame()) HandleReset();
        if (aCopy.WasPressedThisFrame()) Copy();
        if (aPaste.WasPressedThisFrame()) StartPaste();
        if (pasting) UpdatePasteKeys();
        else if (fine.Locked) UpdateLockKeys();
        else
        {
            TryLock();
            if (aRotate.WasPressedThisFrame()) Turn(normal);
            if (aTip.WasPressedThisFrame()) Turn(PerpendicularTo(normal));
        }
        UpdateUnlockTap();

        PruneSelection();
        ShowEdges(!pasting && !box.IsEmpty);
        UpdatePipette();
        // The ghost, the part pointed at and the anchor are worked out in LateUpdate: a click here acts on what was drawn last frame.
        if (PointerOverUi) { StopRemoveHold(); return; }
        if (aPlace.WasPressedThisFrame())
        {
            if (aModifier.IsPressed()) GrowSelection();
            else if (pasting) PlaceByAnchor();
            else if (fine.Locked) ClickWhileLocked();
            else if (GhostShown && GhostValid) PlaceSelected();
        }
        UpdateRemove();
    }

    /// <summary>
    /// The cursor's ray is cast here, after the camera has moved for this frame (OrbitCamera.LateUpdate), so the ghost matches the picture
    /// being drawn. Cast in Update, it used last frame's camera against this frame's ship, and the ghost jumped about while the ship moved.
    /// </summary>
    void LateUpdate()
    {
        if (shipActions == null || !active) { ShowForwardArrow(false); return; }
        RefreshGroup(); // a ship may have undocked since Update
        workFrame.Align(); pickFrame.Align(); removeFrame.Align();
        UpdateTarget();
        UpdateAnchorPreview();
        ShowForwardArrow(true);
    }

    // ------------------------------------------------------------------ the forward arrow

    /// <summary>Metres in front of the camera the forward arrow floats, its height on screen (0 bottom, 1 top), and its size.</summary>
    const float ArrowDistance = 4f, ArrowScreenHeight = 0.86f, ArrowScale = 0.32f, ArrowViewTilt = 35f;
    Transform forwardArrow;

    /// <summary>
    /// A 3D arrow near the top of the screen pointing along the ship's forward (+Z), the way the forward key pushes, so the ship's front reads
    /// from any camera angle. A child of the camera, placed every frame, so a floating-origin shift needs nothing.
    /// </summary>
    void ShowForwardArrow(bool show)
    {
        Camera cam = Camera.main;
        if (show && forwardArrow == null && cam != null) forwardArrow = MakeForwardArrow(cam.transform);
        if (forwardArrow == null) return;
        if (forwardArrow.gameObject.activeSelf != show) forwardArrow.gameObject.SetActive(show);
        if (!show || cam == null) return;
        if (forwardArrow.parent != cam.transform) forwardArrow.SetParent(cam.transform, false);
        forwardArrow.position = cam.ViewportToWorldPoint(new Vector3(0.5f, ArrowScreenHeight, ArrowDistance));
        // The ship's facing as the camera sees it, then shown from ArrowViewTilt degrees higher up: from behind the ship the true arrow points
        // straight into the screen (a "+"); tipped, it reads as an arrow and still turns with the ship as the camera orbits.
        Quaternion seen = Quaternion.Inverse(cam.transform.rotation) * assembly.transform.rotation;
        forwardArrow.rotation = cam.transform.rotation * Quaternion.Euler(-ArrowViewTilt, 0f, 0f) * seen;
    }

    /// <summary>Two copies of a thruster ghost's arrow crossed at right angles, so it looks solid from any side.</summary>
    Transform MakeForwardArrow(Transform cam)
    {
        PartView thruster = assembly.Prefab(PartKind.Thruster);
        GameObject template = thruster != null ? thruster.ThrustArrowTemplate : null;
        if (template == null) return null;
        var root = new GameObject("Forward arrow").transform;
        root.SetParent(cam, false);
        root.localScale = Vector3.one * ArrowScale;
        for (int k = 0; k < 2; k++)
        {
            GameObject copy = Instantiate(template, root, false);
            copy.name = "Arrow " + k;
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.Euler(0f, 0f, 90f * k);
            copy.transform.localScale = Vector3.one;
            copy.SetActive(true);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        AddUpArrow(root, template);
        return root;
    }

    /// <summary>
    /// A green arrow along the ship's up (+Y) rising from the forward arrow's tail, so the ship's roll reads too. Built from cubes with a copy of
    /// the forward arrow's own material (already in builds) tinted green; no colliders or shadows. A child of the root, so it turns with the ship.
    /// </summary>
    static void AddUpArrow(Transform root, GameObject template)
    {
        Renderer src = template.GetComponentInChildren<Renderer>(true);
        if (src == null) return;
        var mat = new Material(src.sharedMaterial) { name = "Up arrow" };
        var green = new Color(0.25f, 1f, 0.35f, 1f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", green);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", green);
        if (mat.HasProperty("_EmissionColor")) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", green * 1.5f); }
        var up = new GameObject("Up arrow").transform;
        up.SetParent(root, false);
        up.localPosition = new Vector3(0f, 0f, -1.1f);
        void Piece(string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(up, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            g.transform.localScale = scale;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        Piece("Shaft", new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(0.14f, 1.4f, 0.14f));
        Piece("Head back", new Vector3(0f, 1.25f, -0.17f), Quaternion.Euler(-45f, 0f, 0f), new Vector3(0.14f, 0.14f, 0.55f));
        Piece("Head front", new Vector3(0f, 1.25f, 0.17f), Quaternion.Euler(45f, 0f, 0f), new Vector3(0.14f, 0.14f, 0.55f));
    }

    /// <summary>Places the selected part at the ghost (the same validation, stock and build queue as a click always used); says why when it can't. The lock ends.</summary>
    void PlaceSelected()
    {
        if (!GhostShown || !GhostValid) { if (!string.IsNullOrEmpty(Reason)) Say(Reason); return; }
        ShipPart part = assembly.Place(Selected, Tier, Rotation, ghostOrigin, out string why);
        if (part == null) Say(why);
        else fine.Unlock(); // placed: the ghost follows the mouse again
    }

    // The keys named in build mode's messages, as bound now. Made again only after a rebind, so the hints cost nothing each frame.
    int keyVersion = -1;
    string copyKey, pasteKey, selectKey, removeKey, confirmKey, lockedMessage, lockedHint, lockedTail, growReason;

    void RefreshKeyText()
    {
        if (keyVersion == KeyBindings.Version) return;
        keyVersion = KeyBindings.Version;
        copyKey = KeyFor("Copy", "Ctrl + C");
        pasteKey = KeyFor("Paste", "Ctrl + V");
        selectKey = KeyFor("SelectModifier", "Ctrl");
        removeKey = KeyFor("Remove", "X");
        confirmKey = KeyFor("Confirm", "Enter");
        string flat = AllDefault("NudgeLeft", "NudgeRight", "NudgeForward", "NudgeBack") ? "arrows"
            : KeyFor("NudgeForward", "Up") + " " + KeyFor("NudgeLeft", "Left") + " " + KeyFor("NudgeBack", "Down") + " " + KeyFor("NudgeRight", "Right");
        string upDown = AllDefault("NudgeUp", "NudgeDown") ? "PgUp/PgDn" : KeyFor("NudgeUp", "PgUp") + "/" + KeyFor("NudgeDown", "PgDn");
        lockedMessage = $"Placement locked: {flat} and {upDown} nudge it, {confirmKey} places, Esc unlocks";
        lockedHint = $"[{confirmKey}] or click the ghost: place   {flat} {upDown}: nudge   {KeyFor("Rotate", "R")}/{KeyFor("Tip", "T")}: turn   click a face: move   [Esc] or right click: unlock";
        lockedTail = $"   ({flat} nudge, Esc unlocks)";
        growReason = $"{selectKey}+click a part: grow the selection box to take it in";
    }

    static string KeyFor(string action, string fallback) => KeyBindings.KeyText("Build", action, fallback);

    static bool AllDefault(params string[] buildActionNames)
    {
        foreach (string name in buildActionNames)
            if (KeyBindings.RowOf("Build", name) is KeyRow row && !row.IsDefault) return false;
        return true;
    }

    /// <summary>A nudge key pressed over a shown ghost locks it where it is (the press only locks).</summary>
    void TryLock()
    {
        if (!GhostShown) return;
        for (int i = 0; i < aNudge.Length; i++)
        {
            if (!aNudge[i].WasPressedThisFrame()) continue;
            fine.Lock(ghostOrigin);
            nextNudge[i] = Time.unscaledTime + nudgeDelay;
            Say(lockedMessage);
            return;
        }
    }

    void UpdateLockKeys()
    {
        pasteAxes = CameraAxes();
        NudgeKeys((r, f, u) => fine.Nudge(pasteAxes, r, f, u));
        // As for a paste: R spins it about the axis that is up on screen, T tips it about the one that is right on screen.
        if (aRotate.WasPressedThisFrame()) TurnLocked(pasteAxes.Up);
        if (aTip.WasPressedThisFrame()) TurnLocked(pasteAxes.Right);
        if (aConfirm.WasPressedThisFrame()) PlaceSelected();
    }

    void TurnLocked(Int3 axis)
    {
        Int3 before = Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier));
        Rotation = Rotation.Turned(axis);
        fine.Resize(before, Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier))); // the middle stays put
    }

    /// <summary>A right-button tap (released within a quarter second, hardly moved) unlocks; holding it still steers the camera.</summary>
    void UpdateUnlockTap()
    {
        Mouse m = Mouse.current;
        if (m == null || !fine.Locked) return;
        if (m.rightButton.wasPressedThisFrame) { rightDownAt = Time.unscaledTime; rightDownPos = m.position.ReadValue(); }
        if (m.rightButton.wasReleasedThisFrame && Time.unscaledTime - rightDownAt < 0.25f && (m.position.ReadValue() - rightDownPos).sqrMagnitude < 25f)
        {
            fine.Unlock();
            Say("Placement unlocked");
        }
    }

    /// <summary>Locked: a click on the ghost places it; a click on a part's face in front of or beside it moves the ghost there (still locked).</summary>
    void ClickWhileLocked()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray seen = cam.ScreenPointToRay(aPoint.ReadValue<Vector2>());
        Matrix4x4 toShip = assembly.transform.worldToLocalMatrix; // the ghost is drawn at the interpolated pose, like the ray
        Vector3 o = toShip.MultiplyPoint3x4(seen.origin), d = toShip.MultiplyVector(seen.direction).normalized;
        Int3 size = Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier));
        bool onGhost = PlacementLock.RayHitsBox(ToVec3(o), ToVec3(d), ghostOrigin, size, out float tGhost);
        float tPart = hasHit ? Vector3.Dot(hitPoint - o, d) : float.MaxValue;
        if (onGhost && tGhost <= tPart) PlaceSelected();
        else if (hoverPart != null) fine.MoveTo(ShipDesign.OriginOnFace(size, hitCell, normal));
        else SayPassedOver();
    }

    /// <summary>A click on another ship while the ghost is held on this one: says why nothing moved.</summary>
    void SayPassedOver()
    {
        if (passedOver != null) Say($"Still building on {EditedName}: press Esc first to build on {NameOf(passedOver)}");
    }

    /// <summary>Turns the ghost a quarter turn about a ship axis.</summary>
    void Turn(Int3 axis) => Rotation = Rotation.Turned(axis);

    // ------------------------------------------------------------------ removing

    /// <summary>
    /// X: with a selection, it has to be held for the hold time (the spinner) and removes the selection. With none, it removes the part
    /// under the cursor at once (a scaffold is cancelled), unless other parts hang off it: then it too has to be held, and takes them all.
    /// Letting go early cancels a hold.
    /// </summary>
    void UpdateRemove()
    {
        if (removeHolding) { ContinueRemoveHold(); return; }
        if (!aRemove.WasPressedThisFrame() || pasting) return;
        if (selection.Count > 0) { StartRemoveHold(false); return; }
        if (hoverPart == null) { Say("Point at a part to remove it"); return; }
        RemovalPlan chain = assembly.PlanRemovalWithDependents(hoverPart);
        if (chain.Allowed && chain.Count > 1) StartRemoveHold(true);
        else RemoveHovered();
    }

    void RemoveHovered()
    {
        if (hoverPart == null) { Say("Point at a part to remove it"); return; }
        string name = hoverPart.Label.ToLowerInvariant();
        bool lost = WouldBeLost(hoverPart);
        if (lost && !(lostConfirmPart == hoverPart && Time.unscaledTime < lostConfirmUntil))
        {
            lostConfirmPart = hoverPart;
            lostConfirmUntil = Time.unscaledTime + resetConfirmSeconds;
            Say($"Nowhere to keep the {name}: no storage bay on this ship or docked to it. It will be lost. Press X again to remove it anyway");
            CenterWarning.Show($"The {name} will be lost",
                $"There is no storage bay on this ship or docked to it to keep it.\nPress <b>X</b> again to remove it anyway.", resetConfirmSeconds);
            return;
        }
        lostConfirmPart = null;
        CenterWarning.Hide();
        switch (assembly.Remove(hoverPart, out string why))
        {
            case RemoveOutcome.Queued: Say(lost ? $"Removing the {name}: it will be lost (no storage bay)" : $"Removing the {name}: a drone will take it off"); break;
            case RemoveOutcome.Cancelled:
                Say(assembly.Instant ? $"Removed the {name}" : lost ? $"Cancelled the {name}: lost, with no storage bay to take it" : $"Cancelled the {name}" + (assembly.Supply != null ? ": back in your inventory" : ""));
                hoverPart = null;
                break;
            default: Say(why); break;
        }
    }

    /// <summary>The plan for what the hold is on now: the part under the cursor when it began and what hangs off it, or the selection.</summary>
    RemovalPlan CurrentRemovePlan() => removeDependents ? removeFrame.On.PlanRemovalWithDependents(removeTarget) : removeFrame.On.PlanRemoval(selection);

    void StartRemoveHold(bool dependents)
    {
        if (dependents && hoverPart == null) { Say("Point at a part to remove it and what hangs off it"); return; }
        removeDependents = dependents;
        removeTarget = dependents ? hoverPart : null;
        removeFrame.Put(dependents ? assembly : picked); // the ship it happens on: a selection may be on another than the one pointed at
        RemovalPlan plan = CurrentRemovePlan();
        if (!plan.Allowed) { Say(plan.Reason); return; }
        removeHolding = true;
        removeStart = Time.unscaledTime;
        ShowRemoval(plan);
    }

    void ContinueRemoveHold()
    {
        if (!aRemove.IsPressed())
        {
            StopRemoveHold();
            Say($"Hold {removeKey} to remove " + (removeDependents ? "the part and what hangs off it" : "the selection"));
            return;
        }
        RemovalPlan plan = CurrentRemovePlan(); // the ship changes while a drone works: keep the preview true
        if (!plan.Allowed) { StopRemoveHold(); Say(plan.Reason); return; }
        ShowRemoval(plan);
        if (RemoveProgress < 1f) return;

        StopRemoveHold();
        bool lost = WouldBeLost(removeFrame.On, plan.Parts);
        int queued = removeFrame.On.Remove(plan, out int cancelled);
        string text = queued > 0 ? $"Removing {queued} part{(queued == 1 ? "" : "s")}: drones will take them off" : "";
        if (cancelled > 0) text += (text.Length > 0 ? "; " : "") + $"cancelled {cancelled} scaffold{(cancelled == 1 ? "" : "s")}";
        if (lost) text += ". They will be lost: no storage bay to take them";
        Say(text);
        ClearSelection();
    }

    /// <summary>Draws the parts that will go in red and sets the spinner's label.</summary>
    void ShowRemoval(RemovalPlan plan)
    {
        removeLabel = removeDependents && plan.Count > 1 ? $"Remove + {plan.Count - 1} attached" : "Remove";
        if (WouldBeLost(removeFrame.On, plan.Parts)) removeLabel += ": LOST, no storage bay";
        removeGhosts ??= new GhostSet(home, removeFrame.Root, "Removing");
        removeGhosts.Begin();
        foreach (ShipPart p in plan.Parts)
        {
            ShipAssembly.PoseOf(p.Kind, p.Tier, p.Rotation, p.Origin, out Vector3 position, out Quaternion orientation);
            removeGhosts.Show(p.Kind, p.Tier, position, orientation, assembly.GhostInvalid, 1.06f);
        }
        removeGhosts.End();
    }

    /// <summary>
    /// Parts taken off would be lost: they go back to the ship's hold (ShipHold), and no storage bay would be left in its network to take them once
    /// these parts are gone (a Clamp ship on its own, say: a bay never refuses a part, however full, so any bay left is enough). Creative never gives
    /// parts back, so it never warns.
    /// </summary>
    bool WouldBeLost(ShipAssembly on, IEnumerable<ShipPart> removing)
    {
        if (on.Supply == null || on.Instant || !on.TryGetComponent(out Ship from) || from.BuildParts == null) return false;
        BayNetwork bays = from.BuildParts.Keeper.Hold.Bays; // the hold they go back to: the flown ship's when the two don't share storage
        if (bays == null) return true;
        int id = from.Id;
        for (int i = 0; i < bays.Count; i++)
        {
            BayRef bay = bays[i];
            bool going = false;
            if (bay.ShipId == id) foreach (ShipPart p in removing) if (PartKey.Of(p) == bay.Key) { going = true; break; }
            if (!going) return false;
        }
        return true;
    }

    bool WouldBeLost(ShipPart part) { lostOne[0] = part; return WouldBeLost(assembly, lostOne); }
    readonly ShipPart[] lostOne = new ShipPart[1];

    void StopRemoveHold()
    {
        removeHolding = false;
        removeTarget = null;
        removeGhosts?.Clear();
    }

    // ------------------------------------------------------------------ selecting, copying, pasting

    /// <summary>Esc: cancels a paste, then the selection box. False when there was nothing pending (so it leaves build mode).</summary>
    bool CancelPending()
    {
        if (removeHolding) { StopRemoveHold(); return true; }
        if (fine.Locked) { fine.Unlock(); Say("Placement unlocked"); return true; }
        if (pasting) { StopPaste(); Say("Paste cancelled"); return true; }
        if (!box.IsEmpty) { ClearSelection(); Say("Selection cleared"); return true; }
        return false;
    }

    /// <summary>Ctrl+click: grows the selection box to hold the whole footprint of the part under the cursor, and reselects what is inside it.</summary>
    void GrowSelection()
    {
        if (hoverPart == null) { Say("Point at a part to select it"); return; }
        if (picked != assembly)
        {
            ClearSelection(); // a box lies in one ship's grid: a click on another ship starts a new one there
            picked = assembly;
            pickFrame.Put(assembly);
        }
        if (box.Holds(hoverPart)) { Say("Already in the selection"); return; }
        box = box.Including(hoverPart);
        selectionDirty = true;
        RefreshSelection();
        Say($"Selected {selection.Count} part{(selection.Count == 1 ? "" : "s")} ({SizeText(box.Size)}): {copyKey} copies them");
    }

    static string SizeText(Int3 size) => $"{size.X}\u00D7{size.Y}\u00D7{size.Z}";

    /// <summary>Sets the selection to the parts inside the box now; flags a redraw if that changed it.</summary>
    void RefreshSelection()
    {
        ShipSelection.PartsInside(picked.Design, box, scratch);
        bool same = scratch.Count == selection.Count;
        for (int i = 0; same && i < scratch.Count; i++) same = scratch[i] == selection[i];
        if (same) return;
        selection.Clear();
        selection.AddRange(scratch);
        selectionDirty = true;
    }

    void Copy()
    {
        if (selection.Count == 0) { Say($"Nothing selected: {selectKey}+click parts to select them"); return; }
        ShipPart anchor = AnchorOfSelection();
        clipboard = PartGroup.FromParts(selection, anchor, out copyOrigin);
        copiedFrom = IdOf(picked);
        Say($"Copied {clipboard.Count} part{(clipboard.Count == 1 ? "" : "s")}, held by the {anchor.Label.ToLowerInvariant()}: {pasteKey} to paste");
    }

    /// <summary>The part a copy would be held by (the cursor counts only while it is on the ship the selection is on).</summary>
    ShipPart AnchorOfSelection() => ShipSelection.AnchorCandidate(selection, hoverPart, hasHit && picked == assembly, ToVec3(hitPoint));

    /// <summary>
    /// Ctrl+V: the ghost goes beside the original parts, to the camera's right if it fits there, else left, else above. On another ship than they were
    /// copied from it goes on the face under the cursor, or beside that ship's first part.
    /// </summary>
    void StartPaste()
    {
        if (clipboard == null) { Say($"Nothing copied: {selectKey}+click parts, then {copyKey}"); return; }
        fine.Unlock();
        pasting = true;
        pasteGroup = clipboard;
        pasteAxes = CameraAxes();
        bool sameShip = copiedFrom == IdOf(assembly);
        if (!sameShip && hoverPart != null) ghostOrigin = pasteGroup.OriginForAnchorBox(ShipDesign.OriginOnFace(pasteGroup.Anchor.Footprint, hitCell, normal));
        else
        {
            Int3 beside = sameShip || assembly.Design.Count == 0 ? copyOrigin : assembly.Design.Parts[0].Origin;
            ghostOrigin = PasteLayout.InPlaceOrigin(beside, clipboard.Size, pasteAxes, origin => assembly.CanPaste(clipboard, origin, out _));
        }
        HideGhost();
    }

    void StopPaste()
    {
        pasting = false;
        pasteGroup = null;
        pasteGhosts?.Clear();
    }

    /// <summary>The paste keys: arrows and Page Up / Page Down nudge (held keys repeat), R and T turn about the grab point, H mirrors.</summary>
    void UpdatePasteKeys()
    {
        pasteAxes = CameraAxes();
        NudgeKeys((r, f, u) => ghostOrigin = PasteLayout.Nudge(ghostOrigin, pasteAxes, r, f, u));
        // R spins it about the axis that is up on screen, T tips it about the one that is right on screen.
        if (aRotate.WasPressedThisFrame()) TurnPaste(pasteAxes.Up);
        if (aTip.WasPressedThisFrame()) TurnPaste(pasteAxes.Right);
        if (aMirror.WasPressedThisFrame()) MirrorPaste();
        if (aConfirm.WasPressedThisFrame()) Paste();
    }

    /// <summary>Calls step with (right, forward, up) cells for each nudge key pressed (a held key repeats after nudgeDelay at nudgeRate); a paste and a locked ghost share it.</summary>
    void NudgeKeys(System.Action<int, int, int> step)
    {
        for (int i = 0; i < aNudge.Length; i++)
        {
            bool pressed = aNudge[i].WasPressedThisFrame();
            if (pressed) nextNudge[i] = Time.unscaledTime + nudgeDelay;
            else if (aNudge[i].IsPressed() && Time.unscaledTime >= nextNudge[i])
            {
                pressed = true;
                nextNudge[i] = Time.unscaledTime + 1f / nudgeRate;
            }
            if (pressed) step(NudgeSteps[i].X, NudgeSteps[i].Y, NudgeSteps[i].Z);
        }
    }

    /// <summary>Turns the paste group a quarter turn about a ship axis, keeping the grab point's cell where it is.</summary>
    void TurnPaste(Int3 axis)
    {
        PartGroup turned = pasteGroup.Turned(Rot24.About(axis, 1));
        ghostOrigin = pasteGroup.OriginKeepingAnchor(ghostOrigin, turned);
        pasteGroup = turned;
    }

    /// <summary>Flips the paste group across the ship's left-right centre (the middle of the ship's extent in X) and moves the ghost across with it.</summary>
    void MirrorPaste()
    {
        PasteLayout.RangeX(assembly.Design, out int min, out int max);
        ghostOrigin = pasteGroup.MirroredOrigin(ghostOrigin, min, max);
        pasteGroup = pasteGroup.Mirrored();
    }

    /// <summary>A left click on a part's face: the group's grab part goes on the cell in front of it (the paste is not made).</summary>
    void PlaceByAnchor()
    {
        if (hoverPart == null) { SayPassedOver(); return; }
        ghostOrigin = pasteGroup.OriginForAnchorBox(ShipDesign.OriginOnFace(pasteGroup.Anchor.Footprint, hitCell, normal));
        UpdatePasteGhost();
    }

    /// <summary>The ship axes closest to the camera's right, forward and up (what the paste keys move along).</summary>
    PasteAxes CameraAxes()
    {
        Camera cam = Camera.main;
        if (cam == null) return PasteAxes.Identity;
        Transform t = cam.transform, on = assembly.transform;
        return PasteAxes.From(ToVec3(on.InverseTransformDirection(t.right)), ToVec3(on.InverseTransformDirection(t.forward)), ToVec3(on.InverseTransformDirection(t.up)));
    }

    static Vec3 ToVec3(Vector3 v) => new Vec3(v.x, v.y, v.z);

    /// <summary>Enter: pastes the group as scaffolds, or says why it can't be.</summary>
    void Paste()
    {
        int count = pasteGroup.Count;
        if (assembly.Paste(pasteGroup, ghostOrigin, out string why))
        {
            Say($"Pasted {count} part{(count == 1 ? "" : "s")}" + (assembly.Instant ? "" : ": waiting for a drone"));
            StopPaste();
        }
        else Say(why);
    }

    void ClearSelection()
    {
        if (removeHolding && !removeDependents) StopRemoveHold();
        selection.Clear();
        picked = null;
        box = SelectionBox.None;
        ShowEdges(false);
        selectionGhosts?.Clear();
        anchorGhosts?.Clear();
        anchorShown = null;
        selectionDirty = false;
    }

    /// <summary>While parts are selected, draws the one a copy would be held by (under the cursor, else the nearest to it) in the anchor colour.</summary>
    void UpdateAnchorPreview()
    {
        ShipPart candidate = !pasting && selection.Count > 0 ? AnchorOfSelection() : null;
        if (candidate == anchorShown) return;
        anchorShown = candidate;
        anchorGhosts ??= new GhostSet(home, pickFrame.Root, "Anchor");
        anchorGhosts.Begin();
        if (candidate != null)
        {
            ShipAssembly.PoseOf(candidate.Kind, candidate.Tier, candidate.Rotation, candidate.Origin, out Vector3 position, out Quaternion orientation);
            anchorGhosts.Show(candidate.Kind, candidate.Tier, position, orientation, AnchorLook, 1.08f);
        }
        anchorGhosts.End();
    }

    Material AnchorLook => anchorMaterial != null ? anchorMaterial : assembly.GhostValid;

    /// <summary>Drops parts that are gone (removed, destroyed) from the selection, and redraws the highlights when it changed.</summary>
    void PruneSelection()
    {
        if (!box.IsEmpty)
        {
            RefreshSelection(); // the design may have changed: parts gone, or new ones inside the box
            if (selection.Count == 0) { ClearSelection(); return; }
        }
        if (!selectionDirty) return;
        selectionDirty = false;
        selectionGhosts ??= new GhostSet(home, pickFrame.Root, "Selected");
        selectionGhosts.Begin();
        Material mark = selectionMaterial != null ? selectionMaterial : assembly.GhostWarn;
        foreach (ShipPart p in selection)
        {
            ShipAssembly.PoseOf(p.Kind, p.Tier, p.Rotation, p.Origin, out Vector3 position, out Quaternion orientation);
            selectionGhosts.Show(p.Kind, p.Tier, position, orientation, mark, 1.04f);
        }
        selectionGhosts.End();
    }

    /// <summary>Shows the selection box's twelve edges (one line that retraces three of them), padded outward, or hides them.</summary>
    void ShowEdges(bool on)
    {
        if (on == edgesOn && (!on || edgesDrawn.Min == box.Min && edgesDrawn.Max == box.Max)) return;
        edgesOn = on;
        if (edges == null)
        {
            if (!on || edgeMaterial == null) return;
            var go = new GameObject("Selection box");
            go.transform.SetParent(pickFrame.Root, false);
            edges = go.AddComponent<LineRenderer>();
            edges.useWorldSpace = false;
            edges.sharedMaterial = edgeMaterial;
            edges.numCornerVertices = 2;
            edges.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            edges.receiveShadows = false;
            edges.positionCount = EdgePath.Length;
        }
        edges.enabled = on;
        if (!on) return;
        edgesDrawn = box;
        edges.startWidth = edges.endWidth = edgeWidth;
        edges.startColor = edges.endColor = edgeColor;
        Vector3 low = box.Min.ToVector3() - Vector3.one * edgePadding, high = box.Max.ToVector3() + Vector3.one * edgePadding;
        for (int i = 0; i < EdgePath.Length; i++)
        {
            Int3 c = EdgePath[i];
            edges.SetPosition(i, new Vector3(c.X == 0 ? low.x : high.x, c.Y == 0 ? low.y : high.y, c.Z == 0 ? low.z : high.z));
        }
    }

    // Corners of the box (0 = low, 1 = high on each axis) in the order one line visits all twelve edges, retracing the three it must.
    static readonly Int3[] EdgePath =
    {
        new Int3(0, 0, 0), new Int3(1, 0, 0), new Int3(1, 1, 0), new Int3(0, 1, 0), new Int3(0, 0, 0), new Int3(0, 0, 1), new Int3(1, 0, 1), new Int3(1, 0, 0),
        new Int3(1, 0, 1), new Int3(1, 1, 1), new Int3(1, 1, 0), new Int3(1, 1, 1), new Int3(0, 1, 1), new Int3(0, 1, 0), new Int3(0, 1, 1), new Int3(0, 0, 1),
    };

    /// <summary>A world axis at right angles to the normal, for T to tip about.</summary>
    static Int3 PerpendicularTo(Int3 n) => n.Y != 0 ? Int3.Right : Int3.Up;

    void HandleReset()
    {
        // A real confirm window: a new game erases the profile's credits, parts, ships and jobs (Player backs the files up first).
        if (ConfirmDialog.IsOpen) return;
        ConfirmDialog.Confirm("Erase this profile's game?",
            "The ship goes back to the starter design and the game starts over. Credits, parts, ships and jobs are lost " +
            "(a copy of the save is kept as .before-new-game).", "Erase and start over", () =>
            {
                if (home == null) return;
                ClearSelection();
                Edit(home); // the ship that is flown, whichever was being built on
                home.ResetToStarter();
                hoverPart = null;
                Say("New game: ship reset to the starter design");
            });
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
        ShipPart before = hoverPart;
        hoverPart = null;
        hasHit = false;
        passedOver = null;
        Camera cam = Camera.main;
        bool pointing = cam != null && !PointerOverUi;
        if (pointing) Probe(cam, before); else steady.Reset();
        if (pasting) { UpdatePasteGhost(); return; } // the paste ghost stays where the keys put it, whatever the cursor does
        if (fine.Locked) { UpdateLockedGhost(); return; } // so does a locked single ghost
        if (!pointing) { HideGhost(); Reason = ""; return; }
        if (hoverPart == null) { HideGhost(); Reason = "Point at a part's face to build on it"; return; }

        if (aModifier.IsPressed())
        {
            HideGhost();
            Reason = growReason;
            return;
        }

        PartDef def = PartDef.Of(Selected);
        Int3 footprint = Rotation.Footprint(def.SizeAt(Tier));
        ghostOrigin = ShipDesign.OriginOnFace(footprint, hitCell, normal);
        EvaluateGhost(footprint, placeHint);
    }

    /// <summary>The locked ghost where the nudges have put it, shown valid, warned or invalid exactly like one following the mouse.</summary>
    void UpdateLockedGhost()
    {
        ghostOrigin = fine.Origin;
        EvaluateGhost(Rotation.Footprint(PartDef.Of(Selected).SizeAt(Tier)), lockedHint);
    }

    /// <summary>Checks the ghost at ghostOrigin (CanPlace, then Warning), sets Reason and shows it.</summary>
    void EvaluateGhost(Int3 footprint, string validHint)
    {
        GhostValid = assembly.CanPlace(Selected, Tier, Rotation, ghostOrigin, out string reason);
        GhostWarning = false;
        if (GhostValid)
        {
            string warn = Warning();
            GhostWarning = warn != null;
            reason = warn ?? validHint;
            if (warn != null && fine.Locked) reason += lockedTail;
        }
        else if (fine.Locked) reason += lockedTail;
        Reason = reason;
        ShowGhost(footprint);
        GhostShown = true; // after: ShowGhost hides the old ghost (and clears this) when the part changes
    }

    /// <summary>The paste ghost where the keys have put it: green when the group can be pasted there, red (with the reason) when not.</summary>
    void UpdatePasteGhost()
    {
        GhostValid = assembly.CanPaste(pasteGroup, ghostOrigin, out string pasteReason);
        GhostWarning = false;
        Reason = GhostValid ? $"[{confirmKey}] paste {pasteGroup.Count} part{(pasteGroup.Count == 1 ? "" : "s")}   click a face to move it   [Esc] cancel" : pasteReason;
        GhostShown = true;
        ShowPasteGhost();
    }

    /// <summary>The ship being built on stays, wherever the cursor goes: a ghost held on it, X held, or the camera being dragged round.</summary>
    bool HoldsShip()
    {
        if (pasting || fine.Locked || removeHolding) return true;
        Mouse mouse = Mouse.current;
        return mouse != null && (mouse.rightButton.isPressed || mouse.middleButton.isPressed);
    }

    /// <summary>
    /// The ship of the group and the part a collider stands for: a part's own, or (docked ships' colliders are off) the copy the flown ship's body
    /// carries for it (DockStandIn). False for ghosts, other ships and anything else.
    /// </summary>
    bool PartOf(Collider collider, out ShipAssembly on, out ShipPart part)
    {
        PartView view;
        if (collider.TryGetComponent(out DockStandIn standIn)) { on = standIn.Owner; view = standIn.View; }
        else
        {
            view = collider.GetComponentInParent<PartView>();
            on = view != null ? view.GetComponentInParent<ShipAssembly>() : null;
        }
        part = view != null ? view.Part : null;
        return part != null && on != null && on.ViewOf(part) == view && InGroup(on);
    }

    /// <summary>From this ship's frame into the frame of a ship of the group. A docked ship's place under this one is exact, so nothing is lost far from Unity's origin.</summary>
    Matrix4x4 HomeTo(ShipAssembly on)
    {
        if (on == home) return Matrix4x4.identity;
        Transform t = on.transform;
        return t.parent == transform ? Matrix4x4.TRS(t.localPosition, t.localRotation, Vector3.one).inverse : t.worldToLocalMatrix * transform.localToWorldMatrix;
    }

    static Int3 CellBehind(Vector3 point, Int3 normal)
    {
        Vector3 local = point - normal.ToVector3() * 0.01f;
        return new Int3(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y), Mathf.FloorToInt(local.z));
    }

    /// <summary>
    /// Casts the cursor's ray at the parts of the ships in the group: sets the ship being built on, the part under the cursor, the face's normal, the cell hit and
    /// the point hit, all in that ship's frame. Before is the part that was under it last frame.
    /// </summary>
    void Probe(Camera cam, ShipPart before)
    {
        // The ship is drawn at its interpolated pose, but its colliders are where the last physics step left it: while it moves the two
        // are up to a step's travel apart. So the ray is taken into the ship's frame as drawn and cast from the same place in the ship's
        // frame as physics has it, and the hit is brought back the same way.
        Ray seen = cam.ScreenPointToRay(aPoint.ReadValue<Vector2>());
        Matrix4x4 drawnToShip = transform.worldToLocalMatrix;
        Matrix4x4 shipToPhysics = body != null ? Matrix4x4.TRS(body.position, body.rotation, transform.lossyScale) : transform.localToWorldMatrix;
        Matrix4x4 physicsToShip = shipToPhysics.inverse;
        var ray = new Ray(shipToPhysics.MultiplyPoint3x4(drawnToShip.MultiplyPoint3x4(seen.origin)),
                          shipToPhysics.MultiplyVector(drawnToShip.MultiplyVector(seen.direction)));
        int count = Physics.RaycastNonAlloc(ray, hits, reach, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        ShipAssembly hitShip = null;
        ShipPart hitPart = null;
        Int3 newNormal = default, newCell = default;
        Vector3 newPoint = default;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance >= best) continue;
            if (!PartOf(hits[i].collider, out ShipAssembly on, out ShipPart part)) continue; // not a part of these ships (or a ghost)
            Matrix4x4 toShip = HomeTo(on) * physicsToShip;
            Int3 face = ShipConvert.SnapToAxis(toShip.MultiplyVector(hits[i].normal));
            Vector3 point = toShip.MultiplyPoint3x4(hits[i].point);
            Int3 cell = CellBehind(point, face);
            // A docked cargo bay's door still has its stand-in while building: the cursor goes through it, as it does through this ship's own doors.
            if (on != home && part.Kind == PartKind.CargoBay && CargoGeometry.IsDoorCell(part, cell)) continue;
            best = hits[i].distance;
            hitShip = on; hitPart = part; newNormal = face; newPoint = point; newCell = cell;
        }
        if (hitShip == null) { steady.Reset(); return; }
        if (hitShip == assembly) steady.Reset();
        else
        {
            if (HoldsShip()) { steady.Reset(); passedOver = hitShip; return; }
            bool pointedBefore = before != null && assembly.ViewOf(before) != null;
            if (!steady.Switch(IdOf(hitShip), pointedBefore, Time.unscaledTime))
            {
                hoverPart = before; // a moment longer on the ship it was on: hitCell, normal and hitPoint are still last frame's
                hasHit = true;
                return;
            }
            Edit(hitShip);
            RefreshGroup(); // the name it goes by
        }

        hoverPart = hitPart;
        hasHit = true;
        normal = newNormal;
        hitPoint = newPoint;
        hitCell = hoverPart.Contains(newCell) ? newCell : hoverPart.Origin; // numerically on an edge
    }

    /// <summary>
    /// Whether a part that fits would still be a problem: a thruster whose nozzle can't see out to space (ShipExposure), or a part that
    /// would cut off the view of a thruster already there. Tried by placing the part for a moment.
    /// </summary>
    string Warning()
    {
        ShipDesign design = assembly.Design;
        var before = new List<KeyValuePair<ShipPart, float>>();
        foreach (ShipPart p in design.Parts)
            if (p.Def.Thrust > 0f && !p.Def.Omni) before.Add(new KeyValuePair<ShipPart, float>(p, ShipExposure.Thruster(design, p)));

        ShipPart probe = design.Place(Selected, Tier, Rotation, ghostOrigin, out _);
        if (probe == null) return null;
        string warning = null;
        if (PartDef.Of(Selected).Thrust > 0f && !PartDef.Of(Selected).Omni) // thrusters and photon thrusters (omni-thrusters need no clear line)
        {
            float exposure = ShipExposure.Thruster(design, probe);
            if (exposure <= 0f) warning = "Placed here its exhaust is blocked: it won't fire";
            else if (exposure < 1f) warning = $"Its exhaust is partly blocked: it will push at {Mathf.RoundToInt(exposure * 100f)}%";
        }
        if (warning == null)
        {
            foreach (KeyValuePair<ShipPart, float> t in before)
            {
                float now = ShipExposure.Thruster(design, t.Key);
                if (now >= t.Value) continue;
                warning = now <= 0f ? "This would block a thruster's exhaust: it would stop firing" : "This would partly block a thruster's exhaust: it would lose thrust";
                break;
            }
        }
        design.RemoveParts(new[] { probe });
        return warning;
    }

    void ShowGhost(Int3 footprint)
    {
        PartView view = ghosts[(int)Selected];
        if (view == null)
        {
            PartView prefab = assembly.Prefab(Selected);
            if (prefab == null) return;
            view = Instantiate(prefab, workFrame.Root);
            view.name = "Ghost: " + PartDef.Of(Selected).Name;
            view.Part = null;
            view.SetCollidersEnabled(false);
            view.ShowThrustArrow(true);
            ghosts[(int)Selected] = view;
        }
        if (ghost != view) { HideGhost(); ghost = view; ghostMaterial = null; }
        ghost.gameObject.SetActive(true);
        ghost.SetTier(Tier);
        ShipAssembly.PoseOf(Selected, Tier, Rotation, ghostOrigin, out Vector3 position, out Quaternion orientation);
        ghost.transform.SetLocalPositionAndRotation(position, orientation);
        Material wanted = !GhostValid ? assembly.GhostInvalid : GhostWarning ? assembly.GhostWarn : assembly.GhostValid;
        if (wanted != ghostMaterial) { ghostMaterial = wanted; ghost.ShowMaterial(wanted); }
    }

    void ShowPasteGhost()
    {
        pasteGhosts ??= new GhostSet(home, workFrame.Root, "Paste");
        pasteGhosts.Begin();
        Material wanted = GhostValid ? assembly.GhostValid : assembly.GhostInvalid;
        foreach (GroupPart g in pasteGroup.Parts)
        {
            ShipAssembly.PoseOf(g.Kind, g.Tier, g.Rotation, g.Origin + ghostOrigin, out Vector3 position, out Quaternion orientation);
            pasteGhosts.Show(g.Kind, g.Tier, position, orientation, wanted, 1f);
        }
        GroupPart held = pasteGroup.Anchor; // the grab part gets the anchor colour over its green or red
        ShipAssembly.PoseOf(held.Kind, held.Tier, held.Rotation, held.Origin + ghostOrigin, out Vector3 heldPosition, out Quaternion heldOrientation);
        pasteGhosts.Show(held.Kind, held.Tier, heldPosition, heldOrientation, AnchorLook, 1.08f);
        pasteGhosts.End();
    }

    /// <summary>The set of part models changed: the ghosts are made again from the new ones when next shown.</summary>
    void DropGhosts()
    {
        HideGhost();
        ghostMaterial = null;
        for (int i = 0; i < ghosts.Length; i++) if (ghosts[i] != null) { Destroy(ghosts[i].gameObject); ghosts[i] = null; }
        pasteGhosts?.Destroy(); selectionGhosts?.Destroy(); removeGhosts?.Destroy(); anchorGhosts?.Destroy();
        pasteGhosts = selectionGhosts = removeGhosts = anchorGhosts = null;
    }

    void HideGhost()
    {
        if (ghost != null) ghost.gameObject.SetActive(false);
        ghost = null;
        pasteGhosts?.Clear();
        GhostShown = false;
    }

    /// <summary>A pool of see-through part looks (one per part of a pasted group, or per selected part), reused from frame to frame.</summary>
    sealed class GhostSet
    {
        readonly ShipAssembly assembly;
        readonly Transform parent;
        readonly string label;
        readonly List<PartView>[] pool = new List<PartView>[PartDef.All.Count];
        readonly List<Material>[] shown = new List<Material>[PartDef.All.Count];
        readonly int[] used = new int[PartDef.All.Count];

        public GhostSet(ShipAssembly assembly, Transform parent, string label)
        {
            this.assembly = assembly; this.parent = parent; this.label = label;
            for (int i = 0; i < pool.Length; i++) { pool[i] = new List<PartView>(); shown[i] = new List<Material>(); }
        }

        public void Begin() => Array.Clear(used, 0, used.Length);

        public void Show(PartKind kind, int tier, Vector3 position, Quaternion orientation, Material material, float scale)
        {
            int k = (int)kind, i = used[k]++;
            if (i == pool[k].Count)
            {
                PartView prefab = assembly.Prefab(kind);
                if (prefab == null) return;
                PartView view = UnityEngine.Object.Instantiate(prefab, parent);
                view.name = label + ": " + PartDef.Of(kind).Name;
                view.Part = null;
                view.SetCollidersEnabled(false);
                view.ShowThrustArrow(true);
                pool[k].Add(view);
                shown[k].Add(null);
            }
            PartView v = pool[k][i];
            v.gameObject.SetActive(true);
            v.SetTier(tier);
            v.transform.SetLocalPositionAndRotation(position, orientation);
            v.transform.localScale = v.TierScale * scale;
            if (shown[k][i] != material) { shown[k][i] = material; v.ShowMaterial(material); }
        }

        /// <summary>Hides the looks that weren't shown since Begin.</summary>
        public void End()
        {
            for (int k = 0; k < pool.Length; k++)
                for (int i = used[k]; i < pool[k].Count; i++) pool[k][i].gameObject.SetActive(false);
        }

        public void Clear() { Begin(); End(); }

        public void Destroy()
        {
            foreach (List<PartView> looks in pool) foreach (PartView v in looks) if (v != null) UnityEngine.Object.Destroy(v.gameObject);
        }
    }
}
