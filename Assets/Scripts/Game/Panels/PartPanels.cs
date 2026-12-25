using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The scene's part panels (milestone 18 step 4). A quick right-click (a tap: released within TapDetector.MaxSeconds, hardly moved) on a part of any
/// live ship opens that part's panel; holding the button still steers and orbits as before. A ray from the camera through the pointer finds the part
/// (a collider under a PartView, a docked ship's stand-in collider, the walls and doors of a cargo bay). Several panels can be open; each follows its
/// part on the screen (placed after the camera in LateUpdate from the part's transform every frame, so a floating-origin shift changes nothing), can be
/// dragged by its title, and closes with its X, with Esc (the one most recently opened or clicked), when its part is gone or its ship is frozen. While
/// the pointer is over a panel the fire button, the look buttons and the wheel are left alone (PointerOver, LookBlocked). It makes itself when the first
/// ship wakes (Ensure) and builds its canvas in code.
/// </summary>
[DefaultExecutionOrder(-50)]
public sealed class PartPanels : MonoBehaviour
{
    public static PartPanels Active { get; private set; }

    /// <summary>The pointer is over an open panel: the fire button and the wheel do nothing to the game (as GameHud.PointerOverPalette).</summary>
    public static bool PointerOver { get; private set; }

    /// <summary>A right or middle button went down over a panel and is still held, or a window is being dragged: the mouse does not steer or orbit.</summary>
    public static bool LookBlocked { get; private set; }

    /// <summary>A panel opened (or an open one was brought to the front).</summary>
    public static event Action<PartPanel> Opened;
    public static event Action<PartPanel> Closed;

    /// <summary>The farthest the click's ray looks for a part, in metres.</summary>
    const float Reach = 2000f;
    /// <summary>The gap between a part and its panel, in canvas pixels.</summary>
    const float Gap = 28f;

    readonly List<PartPanel> panels = new List<PartPanel>();
    readonly PanelStack<PartPanel> stack = new PanelStack<PartPanel>();
    readonly List<IPartPanelSource> sources = new List<IPartPanelSource>();
    readonly RaycastHit[] hits = new RaycastHit[128];
    readonly List<PartPanel> dead = new List<PartPanel>();
    readonly List<PanelPlacement.Box> taken = new List<PanelPlacement.Box>();
    Canvas canvas;
    RectTransform canvasRoot;
    TapDetector tap;
    Ship pressedShip;      // the part under the pointer when the right button went down: a tap opens this one, even if the ship turned
    ShipPart pressedPart;  // under the pointer before the button came up
    bool rightBlocked, middleBlocked, inputBlocked;

    public IReadOnlyList<PartPanel> Panels => panels;
    public int Count => panels.Count;
    /// <summary>A part panel is open: Escape closes the top one.</summary>
    public static bool AnyOpen => Active != null && Active.stack.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = null; PointerOver = false; LookBlocked = false; Opened = null; Closed = null; }

    /// <summary>The panels of the scene (made when the first ship wakes).</summary>
    public static PartPanels Ensure()
    {
        if (Active != null) return Active;
        if (!Application.isPlaying) return null;
        PartPanels found = FindAnyObjectByType<PartPanels>();
        if (found != null) return Active = found;
        var go = new GameObject("Part panels");
        return go.AddComponent<PartPanels>();
    }

    void Awake() => Active = this;

    void OnEnable()
    {
        Active = this;
        BuildCanvas();
        late = gameObject.AddComponent<PartPanelsLate>();
        late.Panels = this;
    }

    PartPanelsLate late;

    void OnDisable()
    {
        CloseAll();
        if (late != null) Destroy(late);
        if (Active == this) Active = null;
        PointerOver = false; LookBlocked = false;
        if (inputBlocked) { ShipControls.PanelsBlock = false; inputBlocked = false; }
    }

    void BuildCanvas()
    {
        if (canvas != null) return;
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var root = new GameObject("Part panels canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 12; // above the HUD (and the fleet markers), under the Fleet menu
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRoot = (RectTransform)root.transform;
    }

    // ------------------------------------------------------------------ opening and closing

    /// <summary>
    /// What a right-click tap does: finds the part under the screen point and opens its panel (or brings the one it has to the front). False when the
    /// point is over no part of a live ship. Scripts and tests can call it with any screen point.
    /// </summary>
    public bool OpenAt(Vector2 screenPoint) => OpenAt(screenPoint, out _);

    public bool OpenAt(Vector2 screenPoint, out PartPanel panel)
    {
        panel = null;
        if (!Pick(screenPoint, out Ship ship, out ShipPart part)) return false;
        panel = Open(ship, part);
        return panel != null;
    }

    /// <summary>Opens the panel of a part (or brings the open one to the front).</summary>
    public PartPanel Open(Ship ship, ShipPart part)
    {
        if (ship == null || part == null || ship.Assembly == null || ship.Assembly.ViewOf(part) == null) return null;
        PartPanel panel = Find(ship, part);
        if (panel != null) { Focus(panel); Opened?.Invoke(panel); return panel; }

        panel = new PartPanel(this, ship, part);
        panel.Build(canvasRoot, part.Label, ship.Record != null ? ship.Record.Name : ship.name);
        sources.Clear();
        ship.GetComponents(sources);
        sources.Sort((a, b) => a.PanelOrder.CompareTo(b.PanelOrder));
        foreach (IPartPanelSource source in sources)
        {
            try { source.Describe(part, panel); }
            catch (Exception e) { Debug.LogException(e); }
        }
        PartTransfers.Describe(panel, this); // the Transfer section of bays and batteries (it lists the other open panels)
        panel.Finish();
        panels.Add(panel);
        stack.Raise(panel);
        panel.Root.SetAsLastSibling();
        Juice.WindowOpened(panel.Root);
        Opened?.Invoke(panel);
        return panel;
    }

    public PartPanel Find(Ship ship, ShipPart part)
    {
        foreach (PartPanel p in panels) if (p.Ship == ship && p.Part == part) return p;
        return null;
    }

    /// <summary>Brings a panel to the front, and makes it the one Esc closes first.</summary>
    public void Focus(PartPanel panel)
    {
        if (panel == null || panel.Root == null) return;
        stack.Raise(panel);
        panel.Root.SetAsLastSibling();
    }

    public void Close(PartPanel panel)
    {
        if (panel == null) return;
        if (!panels.Remove(panel)) return;
        stack.Remove(panel);
        panel.Destroy();
        Closed?.Invoke(panel);
    }

    public void CloseAll()
    {
        for (int i = panels.Count - 1; i >= 0; i--) Close(panels[i]);
    }

    // ------------------------------------------------------------------ finding the part

    /// <summary>
    /// The part of a live ship under a screen point: a ray from the camera through it, the nearest hit that is a part. Each ship that moves on its own
    /// (the root of a docked group counts for the whole group: its members' colliders are stand-ins on its body) is hit in its own frame: the ship is
    /// drawn at its interpolated pose but its colliders are where the last physics step left them, so the ray is taken into the ship's frame as drawn
    /// and cast from the same place in the frame physics has. Ghosts, loose pieces, asteroids and everything else that is not a part are ignored.
    /// </summary>
    public bool Pick(Vector2 screenPoint, out Ship foundShip, out ShipPart foundPart)
    {
        if (FirstHourMarker.ArmAt(screenPoint, out foundShip, out foundPart)) return true; // the First Hour says to right-click the marked arm
        Camera cam = Camera.main;
        if (cam == null) return false;
        Ray seen = cam.ScreenPointToRay(screenPoint);
        float best = float.MaxValue;
        for (int s = 0; s < Ship.All.Count; s++)
        {
            Ship ship = Ship.All[s];
            if (ship == null || !ship.isActiveAndEnabled || ship.Docked || ship.Body == null) continue;
            Transform drawn = ship.transform;
            Rigidbody body = ship.Body;
            Matrix4x4 drawnToShip = drawn.worldToLocalMatrix;
            Matrix4x4 shipToPhysics = Matrix4x4.TRS(body.position, body.rotation, drawn.lossyScale);
            var ray = new Ray(shipToPhysics.MultiplyPoint3x4(drawnToShip.MultiplyPoint3x4(seen.origin)),
                              shipToPhysics.MultiplyVector(drawnToShip.MultiplyVector(seen.direction)));
            int count = Physics.RaycastNonAlloc(ray, hits, Reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= best) continue;
                Collider collider = hits[i].collider;
                if (collider == null || collider.attachedRigidbody != body) continue;
                if (!Resolve(collider, out Ship owner, out ShipPart part)) continue;
                best = hits[i].distance;
                foundShip = owner; foundPart = part;
            }
        }
        return foundPart != null;
    }

    /// <summary>The ship and part a collider stands for: its PartView's part, or the part a docked ship's stand-in collider stands for. False for ghosts and anything else.</summary>
    public static bool Resolve(Collider collider, out Ship ship, out ShipPart part)
    {
        ship = null; part = null;
        ShipAssembly assembly;
        PartView view;
        if (collider.TryGetComponent(out DockStandIn standIn)) { assembly = standIn.Owner; view = standIn.View; }
        else
        {
            view = collider.GetComponentInParent<PartView>();
            assembly = view != null ? view.GetComponentInParent<ShipAssembly>() : null;
        }
        if (view == null || view.Part == null || assembly == null || assembly.ViewOf(view.Part) != view) return false;
        ship = assembly.GetComponent<Ship>();
        if (ship == null) return false;
        part = view.Part;
        return true;
    }

    // ------------------------------------------------------------------ every frame

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.PartPanels.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        float now = Time.unscaledTime;
        CloseDead();
        Mouse mouse = Mouse.current;
        Vector2 pointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;

        PartPanel under = null;
        for (int i = stack.Count - 1; i >= 0; i--)
            if (stack[i].Contains(pointer)) { under = stack[i]; break; }
        PointerOver = under != null && mouse != null;

        if (mouse != null)
        {
            if (under != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)) Focus(under);

            if (mouse.rightButton.wasPressedThisFrame)
            {
                rightBlocked = PointerOver;
                pressedShip = null; pressedPart = null;
                if (!PointerOver && CanOpenFrom(pointer)) { tap.Press(now, pointer.x, pointer.y); Pick(pointer, out pressedShip, out pressedPart); }
                else tap.Cancel();
            }
            if (mouse.middleButton.wasPressedThisFrame) middleBlocked = PointerOver;
            if (!mouse.rightButton.isPressed) rightBlocked = false;
            if (!mouse.middleButton.isPressed) middleBlocked = false;
            if (mouse.rightButton.isPressed) tap.Move(pointer.x, pointer.y);
            if (mouse.rightButton.wasReleasedThisFrame && tap.Release(now, pointer.x, pointer.y) && CanOpenFrom(pointer))
            {
                // The part that was under the pointer when the button went down: a turning ship moves its parts under a still pointer during a tap.
                if (pressedShip != null && pressedShip.isActiveAndEnabled && pressedPart != null && pressedShip.Assembly != null && pressedShip.Assembly.ViewOf(pressedPart) != null)
                    Open(pressedShip, pressedPart);
                else OpenAt(pointer);
            }
            if (mouse.rightButton.wasReleasedThisFrame) { pressedShip = null; pressedPart = null; }
        }
        LookBlocked = rightBlocked || middleBlocked || WindowFrame.Dragging;

        bool typing = IsTyping();
        if (typing != inputBlocked) { inputBlocked = typing; ShipControls.PanelsBlock = typing; }
        Keyboard keys = Keyboard.current;
        if (keys != null && keys.escapeKey.wasPressedThisFrame && !typing && stack.Count > 0 && !WaypointMenu.UsesEscape && !EngineSiteMenu.UsesEscape) Close(stack.Top);

        for (int i = 0; i < panels.Count; i++) panels[i].Tick(now);
    }

    /// <summary>A tap opens a panel only when nothing else owns the right button here: not while arranging the HUD or building, not over a HUD panel or the Fleet menu.</summary>
    static bool CanOpenFrom(Vector2 pointer)
    {
        if (HudArranger.Arranging || ShipControls.Blocked || CraftingWindow.PointerOver || SettingsMenu.IsOpen) return false;
        Ship piloted = Pilot.Ship;
        if (piloted != null && piloted.Build != null && piloted.Build.Active) return false;
        if (WaypointMenu.Claims(pointer)) return false; // a waypoint's own right-click menu comes first
        return !GameHud.PointerOverHud(pointer);
    }

    static bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    /// <summary>Closes the panels whose part was destroyed or taken off, whose ship was frozen or removed, and all of them while the player builds.</summary>
    void CloseDead()
    {
        if (panels.Count == 0) return;
        Ship piloted = Pilot.Ship;
        bool building = piloted != null && piloted.Build != null && piloted.Build.Active;
        dead.Clear();
        foreach (PartPanel p in panels)
        {
            Ship ship = p.Ship;
            if (building || ship == null || !ship.isActiveAndEnabled || ship.Assembly == null || ship.Assembly.ViewOf(p.Part) == null) dead.Add(p);
        }
        foreach (PartPanel p in dead) Close(p);
    }

    /// <summary>
    /// Puts every panel beside its part (called after the camera has its final pose of the frame, like the heat tooltip). The panel is hidden while its
    /// part is behind the camera, and kept on the screen otherwise.
    /// </summary>
    static readonly Unity.Profiling.ProfilerMarker ProfilePlaceAll = new Unity.Profiling.ProfilerMarker("Stardust.PartPanels.PlaceAll");
    internal void PlaceAll()
    {
        using var profilePlaceAll = ProfilePlaceAll.Auto();
        if (panels.Count == 0) return;
        Camera cam = Camera.main;
        float scale = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        taken.Clear();
        // Panels the player dragged stand where they were put; the others find room beside their part that the dragged ones and the earlier ones leave free.
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (PartPanel p in panels)
            {
                if (p.Root == null || p.Dragged != (pass == 0)) continue;
                PartView view = p.Ship != null && p.Ship.Assembly != null ? p.Ship.Assembly.ViewOf(p.Part) : null;
                if (view == null || cam == null) continue;
                Vector3 centre = view.transform.position;
                Vector3 at = cam.WorldToScreenPoint(centre);
                bool front = at.z > 0f;
                if (p.Root.gameObject.activeSelf != front) p.Root.gameObject.SetActive(front);
                if (!front) continue;
                Vector2 size = (p.Root.rect.size + new Vector2(0f, p.HangBelow)) * scale; // its Pilot tab too, so that stays on the screen and clear of other panels
                float left, top;
                if (p.Dragged)
                    PanelPlacement.Place(at.x, at.y, p.UserOffset.x, p.UserOffset.y, size.x, size.y, Screen.width, Screen.height, Gap * scale, out left, out top);
                else
                {
                    // The part's size on the screen: its biggest half extent in metres, as pixels at its depth.
                    float world = view.ApproxRadius;
                    Vector3 edge = cam.WorldToScreenPoint(centre + cam.transform.right * world);
                    float half = Mathf.Clamp(Mathf.Abs(edge.x - at.x), 8f * scale, 400f * scale);
                    p.PlacedSide = PanelPlacement.Layout(at.x, at.y, half, half, size.x, size.y, Screen.width, Screen.height, Gap * scale * 0.5f, p.PlacedSide, taken, out left, out top);
                }
                p.Placed = new PanelPlacement.Box(left, top, size.x, size.y);
                taken.Add(p.Placed);
                p.Root.anchoredPosition = new Vector2(left, top) / scale;
            }
        }
    }
}

/// <summary>Places the panels after the camera's final pose of the frame (OrbitCamera moves in LateUpdate, CameraShake after it).</summary>
[DefaultExecutionOrder(9600)]
sealed class PartPanelsLate : MonoBehaviour
{
    public PartPanels Panels;

    void LateUpdate()
    {
        if (Panels != null) Panels.PlaceAll();
    }
}
