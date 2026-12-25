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
/// The scene builder adds this to the HUD canvas and fills in the references below. Panels made in code join with AddPanel; every window made with
/// Ui.MakeWindow joins by itself (WindowFrame) and is also moved by its title bar. A canvas's own buttons ignore clicks while arranging. The arrange
/// key works with the pointer over the Fleet menu too (its actions are exempt from ShipControls.Blocked), but not while a text field has focus.
/// The list of panels and the layout are shared (static), so windows can be moved where there is no HUD (the main menu), and the ones that live
/// on between scenes stay known.
/// </summary>
public class HudArranger : MonoBehaviour
{
    /// <summary>True while the player is arranging the HUD (the camera and the build mode leave the mouse alone then).</summary>
    public static bool Arranging { get; private set; }

    static HudArranger active;
    static readonly HudArrangement layout = new HudArrangement();
    static readonly List<PanelView> views = new List<PanelView>();
    static readonly Vector3[] corners = new Vector3[4];
    static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Arranging = false; active = null; views.Clear(); layout.Clear(); loaded = false; }

    /// <summary>
    /// Makes a panel built in code movable and scalable like the scene's HUD panels, saved by its GameObject name (which must differ from the
    /// others). Its canvas is a screen-space overlay of its own; its raycaster is switched off while arranging so a drag presses none of its buttons.
    /// </summary>
    public static void AddPanel(RectTransform rect, Canvas canvas) => Add(rect, canvas, canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null, Vector2.zero, false, false);

    /// <summary>
    /// Like AddPanel, for WindowFrame (make a window with Ui.MakeWindow, not with this): its size is saved with its place. MinSize is the smallest it may
    /// be made (zero: not resizable; it is then drawn smaller where the screen is smaller than it). UpDownOnly: it hangs on the screen's side and only
    /// slides along it. A newer window of the same name takes the name over (a confirm that opens another).
    /// </summary>
    internal static PanelView AddWindow(RectTransform rect, Canvas canvas, Vector2 minSize, bool upDownOnly) =>
        Add(rect, canvas, canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null, minSize, true, upDownOnly);

    /// <summary>
    /// Where a panel or window stands when the player hasn't moved it, for one whose code places it anew (a drawer sliding, a list under another): use
    /// this, not anchoredPosition, so the player's own move is kept on top of it.
    /// </summary>
    public static void SetHome(RectTransform rect, Vector2 home)
    {
        PanelView view = Find(rect);
        if (view == null) { if (rect.anchoredPosition != home) rect.anchoredPosition = home; return; }
        if (view.home == home) return;
        view.home = home;
        Place(view);
    }

    /// <summary>Moves a window by Delta (canvas units, as dragged by its title bar); Done saves where it ended.</summary>
    internal static void MoveWindow(PanelView view, Vector2 delta, bool done)
    {
        if (view == null || view.rect == null) return;
        HudPlacement p = layout.Get(view.name);
        layout.Set(view.name, p.WithOffset(p.X + delta.x, p.Y + delta.y));
        Place(view);
        if (done) { Commit(view); Save(); }
    }

    /// <summary>
    /// Gives a window a new size (canvas units, kept between its smallest and the screen) and moves it by Shift, so the edge the player
    /// didn't drag stays where it is; Done saves it.
    /// </summary>
    internal static void ResizeWindow(PanelView view, Vector2 size, Vector2 shift, bool done)
    {
        if (view == null || view.rect == null || view.minSize == Vector2.zero) return;
        HudPlacement p = layout.Get(view.name);
        layout.Set(view.name, p.WithOffset(p.X + shift.x, p.Y + shift.y).WithSize(size.x, size.y));
        Place(view);
        if (done) { Commit(view); Save(); }
    }

    /// <summary>The largest a window may be: the screen, in its canvas's units.</summary>
    internal static Vector2 MaxWindowSize(PanelView view) =>
        new Vector2(Screen.width, Screen.height) / ScaleOf(view) / Mathf.Max(0.01f, view.rect.localScale.x);

    static PanelView Find(RectTransform rect)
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
    [Tooltip("Outline of a movable panel.")]
    [SerializeField] Color outlineColor = new Color(0.5f, 0.89f, 1f, 0.35f);
    [Tooltip("Outline of the panel under the pointer, or being dragged.")]
    [SerializeField] Color hoverColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Thickness of the outline, in canvas units.")]
    [SerializeField, Range(1f, 8f)] float outlineWidth = 3f;

    public static string SavePath => Path.Combine(SaveRoot.Path, "hud_layout.json");

    /// <summary>One panel or window the player can move.</summary>
    internal sealed class PanelView
    {
        public string name;
        public RectTransform rect;
        public Vector2 home;          // where it stands with no move of the player's
        public Vector3 defaultScale;
        public Vector2 defaultSize;   // a window's size as built
        public Vector2 minSize;       // zero: not resizable
        public bool window, upDownOnly;
        public Vector2 lastSize, lastScreen;
        public GameObject outline;
        public Image[] edges;
        public Canvas canvas;
        public GraphicRaycaster raycaster; // of a panel made in code: off while arranging
        public float lastScale;
    }

    ShipControls hudActions, shipActions;
    InputAction aArrange, aPoint, aDrag, aScale, aReset;
    float holdStart;
    CursorLockMode savedLock;
    bool savedVisible;
    PanelView dragging;
    Vector2 dragStartPointer, dragStartOffset;

    static float ScaleOf(PanelView view) => view.canvas != null ? Mathf.Max(0.01f, view.canvas.scaleFactor) : 1f;

    void Awake()
    {
        active = this;
        foreach (RectTransform rect in panels) Add(rect, canvas, null, Vector2.zero, false, false);
    }

    void OnDestroy()
    {
        if (active == this) active = null;
    }

    static PanelView Add(RectTransform rect, Canvas on, GraphicRaycaster raycaster, Vector2 minSize, bool window, bool upDownOnly)
    {
        if (rect == null) return null;
        Load();
        for (int i = views.Count - 1; i >= 0; i--)
        {
            PanelView v = views[i];
            if (v.rect == null) { views.RemoveAt(i); continue; } // it went with its scene, or was a dialog that closed
            if (v.name != rect.name) continue;
            if (v.rect == rect) return v;
            if (!window) { Debug.LogWarning($"[Stardust] Two HUD panels are called '{rect.name}': the second can't be arranged."); return null; }
            views.RemoveAt(i);
        }
        var view = new PanelView
        {
            name = rect.name, rect = rect, home = rect.anchoredPosition, defaultScale = rect.localScale,
            defaultSize = rect.sizeDelta, minSize = minSize, window = window, upDownOnly = upDownOnly,
            outline = MakeOutline(rect, out Image[] edges), edges = edges,
            canvas = on, raycaster = raycaster,
        };
        views.Add(view);
        if (Arranging) SetArranging(view, true);
        return view;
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
        if (view.outline != null) { view.outline.SetActive(on); if (on) view.outline.transform.SetAsLastSibling(); } // over what the window was filled with since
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
            foreach (Image edge in view.edges) if (edge != null) edge.color = color;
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

    /// <summary>Puts a panel or window back where it stands by default, at its own size.</summary>
    internal static void ResetPanel(PanelView view)
    {
        if (view == null || view.rect == null) return;
        layout.Set(view.name, HudDefaults.For(view.name)); // back to the default layout's place (HudDefaults)
        Place(view);
        Save();
    }

    /// <summary>The topmost visible panel under the pointer (screen pixels), or null.</summary>
    static PanelView PanelAt(Vector2 pointer)
    {
        PanelView found = null;
        foreach (PanelView view in views)
        {
            if (view.rect == null || !view.rect.gameObject.activeInHierarchy || view.canvas == null || !view.canvas.enabled) continue; // the map switches canvases off
            if (!RectTransformUtility.RectangleContainsScreenPoint(view.rect, pointer, null)) continue;
            int above = found == null ? 1 : view.canvas.sortingOrder.CompareTo(found.canvas.sortingOrder);
            if (above > 0 || (above == 0 && view.rect.GetSiblingIndex() > found.rect.GetSiblingIndex())) found = view;
        }
        return found;
    }

    // ------------------------------------------------------------------ placing

    /// <summary>Places every panel again when the screen or canvas scale changed, and any whose size changed (the quest panel grows).</summary>
    void KeepPlaced()
    {
        for (int i = views.Count - 1; i >= 0; i--)
        {
            if (views[i].rect == null) views.RemoveAt(i);
            else Keep(views[i]);
        }
    }

    /// <summary>Places one panel again if the screen, its canvas's scale or its own size changed (an open window asks every frame).</summary>
    internal static void Keep(PanelView view)
    {
        if (view == null || view.rect == null) return;
        if (view.lastScreen.x != Screen.width || view.lastScreen.y != Screen.height || view.rect.rect.size != view.lastSize || !Mathf.Approximately(ScaleOf(view), view.lastScale)) Place(view);
    }

    /// <summary>Puts the panel where the layout says (its home plus offset, default scale times scale), kept on the screen.</summary>
    static void Place(PanelView view)
    {
        HudPlacement placement = layout.Get(view.name);
        view.rect.anchoredPosition = view.home + new Vector2(view.upDownOnly ? 0f : placement.X, placement.Y);
        view.rect.localScale = view.defaultScale * placement.Scale;
        if (view.minSize != Vector2.zero)
        {
            Vector2 max = new Vector2(Screen.width, Screen.height) / ScaleOf(view) / Mathf.Max(0.01f, view.rect.localScale.x);
            Vector2 size = placement.HasSize ? new Vector2(placement.Width, placement.Height) : view.defaultSize;
            view.rect.sizeDelta = Vector2.Max(Vector2.Min(view.minSize, max), Vector2.Min(size, max));
        }
        else if (view.window)
        {
            Vector2 pixels = view.rect.rect.size * (ScaleOf(view) * view.rect.localScale.x);
            float fit = HudGeometry.FitScale(pixels.x, pixels.y, Screen.width, Screen.height);
            if (fit < 1f) view.rect.localScale *= fit;
        }
        view.rect.GetWorldCorners(corners); // an overlay canvas: world corners are screen pixels
        var rect = new HudRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        HudRect inside = rect.ClampInside(new HudRect(view.upDownOnly ? rect.XMin : 0f, 0f, view.upDownOnly ? rect.XMax : Screen.width, Screen.height));
        view.rect.anchoredPosition += new Vector2(inside.XMin - rect.XMin, inside.YMin - rect.YMin) / ScaleOf(view);
        view.lastSize = view.rect.rect.size;
        view.lastScale = ScaleOf(view);
        view.lastScreen = new Vector2(Screen.width, Screen.height);
    }

    /// <summary>Stores where the panel really is (after being kept on the screen) as its placement.</summary>
    static void Commit(PanelView view)
    {
        if (view.rect == null) return;
        Vector2 offset = view.rect.anchoredPosition - view.home;
        layout.Set(view.name, layout.Get(view.name).WithOffset(offset.x, offset.y));
    }

    /// <summary>Four thin edges just inside the panel's rect, switched off until arranging.</summary>
    static GameObject MakeOutline(RectTransform parent, out Image[] edges)
    {
        float width = active != null ? active.outlineWidth : 3f;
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
            edge.sizeDelta = i < 2 ? new Vector2(0f, width) : new Vector2(width, 0f);
            edges[i] = go.GetComponent<Image>();
            edges[i].raycastTarget = false;
        }
        root.SetActive(false);
        return root;
    }

    // ------------------------------------------------------------------ save

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            if (File.Exists(SavePath) && !SafeFile.LooksWhole(SavePath) && File.Exists(SavePath + ".bak")) File.Copy(SavePath + ".bak", SavePath, true);
            if (File.Exists(SavePath)) layout.Apply(JsonUtility.FromJson<HudLayoutData>(File.ReadAllText(SavePath)));
            else layout.Apply(HudDefaults.Layout()); // no layout of the player's own yet: the default one
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't read the HUD layout ({SavePath}): {e.Message}"); }
    }

    static void Save()
    {
        try { SaveProfiles.SafeWrite(SavePath, JsonUtility.ToJson(layout.ToData(), false)); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the HUD layout: {e.Message}"); }
    }
}
