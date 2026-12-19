using System;
using System.IO;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Lets the player arrange the HUD. Hold the arrange key (Tab, longer than a tap) and every panel shows a faint outline:
/// drag one with the left mouse button to move it, scroll over it to scale it (0.5x to 2x), right-click it to put it back.
/// Panels stay on the screen. Each panel's placement is an offset from where the scene builder put it and a scale, saved by
/// the panel's GameObject name to hud_layout.json (a per-player setting: a new game leaves it alone). While arranging, the
/// ship's input is switched off (no steering, no camera zoom, no building clicks) and the mouse cursor is shown.
/// The scene builder adds this to the HUD canvas and fills in the references below. Panels made in code on a canvas of their own (the Fleet menu)
/// join with AddPanel; their buttons ignore clicks while arranging. The arrange key works with the pointer over the Fleet menu too (its actions
/// are exempt from ShipControls.Blocked), but not while a text field has focus.
/// </summary>
public class HudArranger : MonoBehaviour
{
    /// <summary>True while the player is arranging the HUD (the camera and the build mode leave the mouse alone then).</summary>
    public static bool Arranging { get; private set; }

    static HudArranger active;
    static readonly List<(RectTransform rect, Canvas canvas, Vector2 minSize)> waiting = new List<(RectTransform, Canvas, Vector2)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Arranging = false; active = null; waiting.Clear(); }

    /// <summary>
    /// Makes a panel built in code movable and scalable like the scene's HUD panels, saved by its GameObject name (which must differ from the
    /// others). Its canvas is a screen-space overlay of its own; its raycaster is switched off while arranging so a drag presses none of its buttons.
    /// </summary>
    public static void AddPanel(RectTransform rect, Canvas canvas) => AddWindow(rect, canvas, Vector2.zero);

    /// <summary>
    /// Like AddPanel, for a window the player can also move by its title bar and resize from its edges (WindowFrame): its size is saved with
    /// its place. MinSize is the smallest it may be made (zero: not resizable). Its contents must follow its size (anchors).
    /// </summary>
    public static void AddWindow(RectTransform rect, Canvas canvas, Vector2 minSize)
    {
        if (rect == null) return;
        if (active != null) active.Add(rect, canvas, minSize);
        else waiting.Add((rect, canvas, minSize));
    }

    /// <summary>Moves a window by Delta (canvas units, as dragged by its title bar); Done saves where it ended.</summary>
    public static void MoveWindow(RectTransform rect, Vector2 delta, bool done)
    {
        if (active == null || active.Find(rect) is not PanelView view) return;
        HudPlacement p = active.layout.Get(view.name);
        active.layout.Set(view.name, p.WithOffset(p.X + delta.x, p.Y + delta.y));
        active.Place(view);
        if (done) { active.Commit(view); active.Save(); }
    }

    /// <summary>
    /// Gives a window a new size (canvas units, kept between its smallest and the screen) and moves it by Shift, so the edge the player
    /// didn't drag stays where it is; Done saves it. Returns the size it got.
    /// </summary>
    public static Vector2 ResizeWindow(RectTransform rect, Vector2 size, Vector2 shift, bool done)
    {
        if (active == null || active.Find(rect) is not PanelView view || view.minSize == Vector2.zero) return rect.rect.size;
        HudPlacement p = active.layout.Get(view.name);
        active.layout.Set(view.name, p.WithOffset(p.X + shift.x, p.Y + shift.y).WithSize(size.x, size.y));
        active.Place(view);
        if (done) { active.Commit(view); active.Save(); }
        return rect.rect.size;
    }

    /// <summary>The largest a window may be: the screen, in its canvas's units.</summary>
    public static Vector2 MaxWindowSize(RectTransform rect)
    {
        if (active == null || active.Find(rect) is not PanelView view) return new Vector2(Screen.width, Screen.height);
        return new Vector2(Screen.width, Screen.height) / active.ScaleOf(view) / Mathf.Max(0.01f, rect.localScale.x);
    }

    PanelView Find(RectTransform rect)
    {
        foreach (PanelView v in views) if (v.rect == rect) return v;
        return null;
    }

    [Header("Wiring (set by Stardust/Build Game Scene)")]
    [Tooltip("Input Actions asset (StardustControls): the Hud map and the Ship map's look-hold button.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] Canvas canvas;
    [Tooltip("The panels the player may move and scale, found by their GameObject names (which must differ).")]
    [SerializeField] RectTransform[] panels;
    [Tooltip("The hint shown at the top while arranging.")]
    [SerializeField] GameObject hint;

    [Header("Arrange")]
    [SerializeField] string saveFile = "hud_layout.json";
    [Tooltip("Outline of a movable panel.")]
    [SerializeField] Color outlineColor = new Color(0.5f, 0.89f, 1f, 0.35f);
    [Tooltip("Outline of the panel under the pointer, or being dragged.")]
    [SerializeField] Color hoverColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Thickness of the outline, in canvas units.")]
    [SerializeField, Range(1f, 8f)] float outlineWidth = 3f;

    public string SavePath => Path.Combine(Application.persistentDataPath, saveFile);

    sealed class PanelView
    {
        public string name;
        public RectTransform rect;
        public Vector2 defaultPosition;
        public Vector3 defaultScale;
        public Vector2 defaultSize;   // a window's size as built
        public Vector2 minSize;       // zero: not resizable
        public Vector2 lastSize;
        public GameObject outline;
        public Image[] edges;
        public Canvas canvas;       // null: the HUD canvas
        public GraphicRaycaster raycaster; // of a panel's own canvas: off while arranging
        public float lastScale;
    }

    readonly HudArrangement layout = new HudArrangement();
    readonly List<PanelView> views = new List<PanelView>();
    readonly Vector3[] corners = new Vector3[4];
    ShipControls hudActions, shipActions;
    InputAction aArrange, aPoint, aDrag, aScale, aReset;
    float holdStart;
    Vector3 lastView; // screen width, height and the canvas scale of the last time the panels were placed
    CursorLockMode savedLock;
    bool savedVisible;
    PanelView dragging;
    Vector2 dragStartPointer, dragStartOffset;

    float ScaleOf(PanelView view) => Mathf.Max(0.01f, (view.canvas != null ? view.canvas : canvas).scaleFactor);

    void Awake()
    {
        active = this;
        foreach (RectTransform rect in panels) Add(rect, null, Vector2.zero);
        foreach ((RectTransform rect, Canvas own, Vector2 minSize) in waiting) Add(rect, own, minSize);
        waiting.Clear();
        Load();
    }

    void OnDestroy()
    {
        if (active == this) active = null;
    }

    void Add(RectTransform rect, Canvas own, Vector2 minSize)
    {
        if (rect == null) return;
        foreach (PanelView v in views)
            if (v.name == rect.name) { Debug.LogWarning($"[Stardust] Two HUD panels are called '{rect.name}': the second can't be arranged."); return; }
        var view = new PanelView
        {
            name = rect.name, rect = rect, defaultPosition = rect.anchoredPosition, defaultScale = rect.localScale,
            defaultSize = rect.sizeDelta, minSize = minSize,
            outline = MakeOutline(rect, out Image[] edges), edges = edges,
            canvas = own, raycaster = own != null ? own.GetComponent<GraphicRaycaster>() : null,
        };
        views.Add(view);
        if (Arranging) SetArranging(view, true);
    }

    void OnEnable()
    {
        if (controls == null) return;
        hudActions = ShipControls.Shared(controls, "Hud", true); // exempt: arranging works with the pointer over the Fleet menu
        aArrange = hudActions["Arrange"]; aPoint = hudActions["Point"]; aDrag = hudActions["Drag"]; aScale = hudActions["Scale"];
        hudActions.Enable();
        shipActions = new ShipControls(controls, ShipControls.DefaultMap, true);
        aReset = shipActions["LookHold"]; // the right mouse button (only this is read)
        shipActions.Enable();
    }

    void OnDisable()
    {
        if (Arranging) EndArranging();
        hudActions?.Dispose();
        hudActions = null;
        shipActions?.Dispose();
        shipActions = null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.HudArranger.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (hudActions == null) return;
        if (aArrange.WasPressedThisFrame()) holdStart = Time.unscaledTime;
        bool wanted = aArrange.IsPressed() && Time.unscaledTime - holdStart >= HudArrangement.TapSeconds && (Arranging || !Typing());
        if (wanted && !Arranging) BeginArranging();
        else if (!wanted && Arranging) EndArranging();

        KeepPlaced();
        if (Arranging) Arrange();
    }

    /// <summary>Build mode places and removes parts on a click unless the pointer is over the UI: while arranging it always is.</summary>
    void LateUpdate()
    {
        if (!Arranging) return;
        Ship ship = Pilot.Ship;
        if (ship != null && ship.Build != null) ship.Build.PointerOverUi = true;
    }

    // ------------------------------------------------------------------ the mode

    void BeginArranging()
    {
        Arranging = true;
        savedLock = Cursor.lockState;
        savedVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SetShipInput(false);
        if (hint != null) hint.SetActive(true);
        foreach (PanelView view in views) SetArranging(view, true);
    }

    void EndArranging()
    {
        if (dragging != null) FinishDrag();
        Arranging = false;
        Cursor.lockState = savedLock;
        Cursor.visible = savedVisible;
        SetShipInput(true);
        if (hint != null) hint.SetActive(false);
        foreach (PanelView view in views) SetArranging(view, false);
    }

    static void SetArranging(PanelView view, bool on)
    {
        view.outline.SetActive(on);
        if (view.raycaster != null) view.raycaster.enabled = !on;
    }

    /// <summary>A text field has focus (a ship's name in the Fleet menu): Tab is the user's, not the arranger's.</summary>
    static bool Typing()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    /// <summary>Flight input off while arranging (nothing to steer or zoom with); back on after, unless build mode has it off.</summary>
    static void SetShipInput(bool on)
    {
        Ship ship = Pilot.Ship;
        if (ship == null || ship.Flight == null) return;
        ship.Flight.InputEnabled = on && !(ship.Build != null && ship.Build.Active);
    }

    void Arrange()
    {
        Vector2 pointer = aPoint.ReadValue<Vector2>();
        PanelView hover = dragging ?? PanelAt(pointer);
        if (dragging == null && hover != null && aDrag.WasPressedThisFrame())
        {
            dragging = hover;
            dragStartPointer = pointer;
            HudPlacement start = layout.Get(hover.name);
            dragStartOffset = new Vector2(start.X, start.Y);
        }

        if (dragging != null)
        {
            if (aDrag.IsPressed())
            {
                // From where the drag began, so a panel held against an edge doesn't lag when the pointer comes back.
                Vector2 offset = dragStartOffset + (pointer - dragStartPointer) / ScaleOf(dragging);
                layout.Set(dragging.name, layout.Get(dragging.name).WithOffset(offset.x, offset.y));
                Place(dragging);
            }
            else FinishDrag();
        }
        else if (hover != null)
        {
            float scroll = aScale.ReadValue<float>();
            if (Mathf.Abs(scroll) > 0.01f) ScaleBy(hover, scroll > 0f ? 1 : -1);
            else if (aReset.WasPressedThisFrame()) ResetPanel(hover);
        }

        foreach (PanelView view in views)
        {
            Color color = view == hover ? hoverColor : outlineColor;
            foreach (Image edge in view.edges) edge.color = color;
        }
    }

    void FinishDrag()
    {
        Commit(dragging);
        dragging = null;
        Save();
    }

    void ScaleBy(PanelView view, int notches)
    {
        HudPlacement placement = layout.Get(view.name);
        float scale = HudGeometry.StepScale(placement.Scale, notches);
        if (Mathf.Approximately(scale, placement.Scale)) return;
        layout.Set(view.name, placement.WithScale(scale));
        Place(view);
        Commit(view);
        Save();
    }

    void ResetPanel(PanelView view)
    {
        layout.Set(view.name, HudDefaults.For(view.name)); // back to the default layout's place (HudDefaults)
        Place(view);
        Save();
    }

    /// <summary>The topmost visible panel under the pointer (screen pixels), or null.</summary>
    PanelView PanelAt(Vector2 pointer)
    {
        PanelView found = null;
        foreach (PanelView view in views)
        {
            if (!view.rect.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(view.rect, pointer, null)) continue;
            if (found == null || view.rect.GetSiblingIndex() > found.rect.GetSiblingIndex()) found = view;
        }
        return found;
    }

    // ------------------------------------------------------------------ placing

    /// <summary>Places every panel again when the screen or canvas scale changed, and any whose size changed (the quest panel grows).</summary>
    void KeepPlaced()
    {
        var view = new Vector3(Screen.width, Screen.height, canvas.scaleFactor);
        bool all = view != lastView;
        lastView = view;
        foreach (PanelView panel in views)
            if (all || panel.rect.rect.size != panel.lastSize || !Mathf.Approximately(ScaleOf(panel), panel.lastScale)) Place(panel);
    }

    /// <summary>Puts the panel where the layout says (default position plus offset, default scale times scale), kept on the screen.</summary>
    void Place(PanelView view)
    {
        HudPlacement placement = layout.Get(view.name);
        view.rect.anchoredPosition = view.defaultPosition + new Vector2(placement.X, placement.Y);
        view.rect.localScale = view.defaultScale * placement.Scale;
        if (view.minSize != Vector2.zero)
        {
            Vector2 max = new Vector2(Screen.width, Screen.height) / ScaleOf(view) / Mathf.Max(0.01f, view.rect.localScale.x);
            Vector2 size = placement.HasSize ? new Vector2(placement.Width, placement.Height) : view.defaultSize;
            view.rect.sizeDelta = Vector2.Max(Vector2.Min(view.minSize, max), Vector2.Min(size, max));
        }
        view.rect.GetWorldCorners(corners); // an overlay canvas: world corners are screen pixels
        var rect = new HudRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        HudRect inside = rect.ClampInside(new HudRect(0f, 0f, Screen.width, Screen.height));
        view.rect.anchoredPosition += new Vector2(inside.XMin - rect.XMin, inside.YMin - rect.YMin) / ScaleOf(view);
        view.lastSize = view.rect.rect.size;
        view.lastScale = ScaleOf(view);
    }

    /// <summary>Stores where the panel really is (after being kept on the screen) as its placement.</summary>
    void Commit(PanelView view)
    {
        Vector2 offset = view.rect.anchoredPosition - view.defaultPosition;
        layout.Set(view.name, layout.Get(view.name).WithOffset(offset.x, offset.y));
    }

    /// <summary>Four thin edges just inside the panel's rect, switched off until arranging.</summary>
    GameObject MakeOutline(RectTransform parent, out Image[] edges)
    {
        var root = new GameObject("Arrange outline", typeof(RectTransform));
        var rt = (RectTransform)root.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        edges = new Image[4];
        // top, bottom, left, right
        Vector2[] min = { new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
        Vector2[] max = { new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        Vector2[] pivot = { new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f) };
        for (int i = 0; i < 4; i++)
        {
            var go = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            var edge = (RectTransform)go.transform;
            edge.SetParent(rt, false);
            edge.anchorMin = min[i];
            edge.anchorMax = max[i];
            edge.pivot = pivot[i];
            edge.anchoredPosition = Vector2.zero;
            edge.sizeDelta = i < 2 ? new Vector2(0f, outlineWidth) : new Vector2(outlineWidth, 0f);
            edges[i] = go.GetComponent<Image>();
            edges[i].color = outlineColor;
            edges[i].raycastTarget = false;
        }
        root.SetActive(false);
        return root;
    }

    // ------------------------------------------------------------------ save

    void Load()
    {
        try
        {
            if (File.Exists(SavePath)) layout.Apply(JsonUtility.FromJson<HudLayoutData>(File.ReadAllText(SavePath)));
            else layout.Apply(HudDefaults.Layout()); // no layout of the player's own yet: the default one
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't read the HUD layout ({SavePath}): {e.Message}"); }
    }

    void Save()
    {
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(layout.ToData(), false)); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the HUD layout: {e.Message}"); }
    }
}
