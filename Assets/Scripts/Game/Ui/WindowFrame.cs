using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Makes a code-built window behave like a desktop window: drag its title bar to move it, double-click the bar to put it back, and, when its contents
/// follow its size, drag any edge or corner to resize it (the cursor shows the resize arrows). Every window gets it from Ui.MakeWindow, which also draws the
/// window's back. The place and size go through HudArranger, which keeps the window on the screen and saves both with the HUD layout
/// (hud_layout.json) by the window's name. It works with no HUD too (the main menu).
/// </summary>
public class WindowFrame : MonoBehaviour
{
    /// <summary>Thickness of the grab zone along each edge, in canvas units (half inside the window, half outside).</summary>
    const float Grip = 14f;
    const float CornerGrip = 22f;

    /// <summary>The player is dragging a window's edge or title bar: the pointer belongs to the window until the button is let go.</summary>
    public static bool Dragging { get; private set; }

    static readonly List<WindowFrame> open = new List<WindowFrame>();
    static readonly Vector3[] corners = new Vector3[4];

    RectTransform window;
    Canvas canvas;
    string openTag; // made once: HitchLog asks in every long frame
    HudArranger.PanelView view;
    readonly List<Transform> grips = new List<Transform>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Dragging = false; open.Clear(); }

    /// <summary>
    /// The pointer (screen pixels) is over an open window, or dragging one: a click there is the window's, never the ship's or the builder's. New windows
    /// need nothing more to be left alone by the tools, the camera and build mode.
    /// </summary>
    public static bool Over(Vector2 pointer)
    {
        if (Dragging) return true;
        for (int i = 0; i < open.Count; i++)
        {
            WindowFrame f = open[i];
            if (f.window == null || f.canvas == null || !f.canvas.enabled) continue;
            f.window.GetWorldCorners(corners); // overlay canvases: world corners are screen pixels
            float m = f.grips.Count > 0 ? Grip * 0.5f * f.canvas.scaleFactor : 0f;
            if (pointer.x >= corners[0].x - m && pointer.x <= corners[2].x + m && pointer.y >= corners[0].y - m && pointer.y <= corners[2].y + m) return true;
        }
        return false;
    }

    /// <summary>
    /// Makes a placed and sized rect a window the player can move. Name must be its own (it keys its place in the HUD layout: never change one that is
    /// out). Returns the title bar, TitleHeight tall along its top, to put the title and buttons on (contents made later, in the bar or over it, still get
    /// their clicks). MinSize: the smallest it can be made; leave it out when the contents can't follow another size, and it only moves. UpDownOnly: for a
    /// drawer on the screen's side.
    /// </summary>
    public static RectTransform Movable(RectTransform window, string name, float titleHeight, Vector2 minSize = default, bool upDownOnly = false)
    {
        window.name = name;
        RectTransform bar = Ui.Node("Title bar", window).TopBand(0f, 0f, 0f, titleHeight);
        Ui.Flat(bar, new Color(0f, 0f, 0f, 0f), true); // invisible, but it takes the pointer
        var frame = window.gameObject.AddComponent<WindowFrame>();
        frame.window = window;
        frame.openTag = "window: " + name;
        Canvas on = window.GetComponentInParent<Canvas>(true);
        frame.canvas = on != null ? on.rootCanvas : null;
        frame.view = HudArranger.AddWindow(window, frame.canvas, minSize, upDownOnly);
        if (minSize != Vector2.zero)
        {
            // left, right, bottom, top edges; then the corners: bottom-left, bottom-right, top-left, top-right
            frame.Handle("Resize L", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-1, 0), Grip, CornerGrip);
            frame.Handle("Resize R", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1, 0), Grip, CornerGrip);
            frame.Handle("Resize B", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0, -1), Grip, CornerGrip);
            frame.Handle("Resize T", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0, 1), Grip, CornerGrip);
            frame.Handle("Resize BL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(-1, -1), CornerGrip, 0f);
            frame.Handle("Resize BR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1, -1), CornerGrip, 0f);
            frame.Handle("Resize TL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-1, 1), CornerGrip, 0f);
            frame.Handle("Resize TR", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1, 1), CornerGrip, 0f);
        }
        frame.MoveBy(bar, true);
        return bar;
    }

    /// <summary>Makes another piece of the window (a drawer's tab) drag it too; a double-click puts the window back only when Resets is set.</summary>
    public void MoveBy(RectTransform piece, bool resets) => DragBy(piece, Move, resets ? PutBack : (Action)null);

    /// <summary>
    /// Makes dragging Handle with the left button call Moved (the pointer's step in screen pixels, and whether the drag ended), as a title bar does, for a
    /// panel placed by its own rules (the part panels). PutBack runs on a double-click. Dragging is set meanwhile; a drag never counts as a click.
    /// </summary>
    public static void DragBy(RectTransform handle, Action<Vector2, bool> moved, Action putBack)
    {
        var drag = handle.gameObject.AddComponent<MoveHandle>();
        drag.moved = moved;
        drag.putBack = putBack;
    }

    /// <summary>Adds "window: name" for each window on the screen (HitchLog). A drawer counts when it is pulled out, which only its owner knows, so it is left out.</summary>
    public static void AddOpenTags(List<string> tags)
    {
        for (int i = 0; i < open.Count; i++)
        {
            WindowFrame f = open[i];
            if (f.view != null && !f.view.upDownOnly && (f.canvas == null || f.canvas.enabled)) tags.Add(f.openTag);
        }
    }

    void OnEnable() { open.Add(this); TextMemory.Opened(transform); }
    void OnDisable() { open.Remove(this); TextMemory.Closed(transform); shown = false; }

    /// <summary>It is on the screen: some windows switch their canvas, not themselves. A drawer on the screen's side has its own slide and sound.</summary>
    bool shown;
    void NoteShown()
    {
        bool on = canvas == null || canvas.enabled;
        if (on && !shown && view != null && !view.upDownOnly && Time.timeSinceLevelLoad > 1f) Juice.WindowOpened(window);
        shown = on;
    }

    /// <summary>The window's contents are made by the time it first runs: the edge handles go on top of them.</summary>
    void Start() { foreach (Transform t in grips) t.SetAsLastSibling(); }

    void LateUpdate() { HudArranger.Keep(view); NoteShown(); }

    void Handle(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 side, float thickness, float inset)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(window, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        bool corner = side.x != 0f && side.y != 0f;
        if (corner) rt.sizeDelta = new Vector2(thickness, thickness);
        else if (side.x != 0f) { rt.sizeDelta = new Vector2(thickness, -2f * inset); }
        else rt.sizeDelta = new Vector2(-2f * inset, thickness);
        rt.anchoredPosition = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0f); // invisible, but it takes the pointer
        var edge = go.AddComponent<EdgeHandle>();
        edge.frame = this;
        edge.side = side;
        grips.Add(rt);
    }

    float Pixels => Mathf.Max(0.01f, canvas != null ? canvas.scaleFactor : 1f);

    void Resize(Vector2 side, Vector2 pointerDelta, bool done)
    {
        if (view == null) return;
        float scale = Mathf.Max(0.01f, window.localScale.x);
        Vector2 d = pointerDelta / (Pixels * scale);
        Vector2 size = window.rect.size;
        Vector2 min = view.minSize, max = HudArranger.MaxWindowSize(view);
        Vector2 pivot = window.pivot;
        Vector2 want = size + new Vector2(side.x * d.x, side.y * d.y);
        want = Vector2.Max(Vector2.Min(min, max), Vector2.Min(want, max));
        Vector2 grow = want - size; // what the size really changes by, after the limits
        var shift = new Vector2(HudGeometry.ResizeShift(side.x, grow.x, pivot.x, scale), HudGeometry.ResizeShift(side.y, grow.y, pivot.y, scale));
        HudArranger.ResizeWindow(view, want, shift, done);
    }

    void Move(Vector2 pointerDelta, bool done) => HudArranger.MoveWindow(view, pointerDelta / Pixels, done);

    void PutBack() => HudArranger.ResetPanel(view);

    // ------------------------------------------------------------------ the handles

    sealed class EdgeHandle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public WindowFrame frame;
        public Vector2 side;
        bool over, dragging;

        public void OnPointerEnter(PointerEventData e) { over = true; ResizeCursor.Show(side); }
        public void OnPointerExit(PointerEventData e) { over = false; if (!dragging) ResizeCursor.Hide(); }
        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            dragging = true; Dragging = true;
            ResizeCursor.Show(side);
        }
        public void OnDrag(PointerEventData e) { if (dragging && e.button == PointerEventData.InputButton.Left) frame.Resize(side, e.delta, false); }
        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging || e.button != PointerEventData.InputButton.Left) return;
            frame.Resize(side, Vector2.zero, true);
            dragging = false; Dragging = false;
            if (!over) ResizeCursor.Hide();
        }
        void OnDisable() { if (dragging) Dragging = false; dragging = false; if (over) ResizeCursor.Hide(); over = false; }
    }

    sealed class MoveHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public Action<Vector2, bool> moved;
        public Action putBack;
        bool dragging;

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            dragging = true; Dragging = true;
            e.eligibleForClick = false; // letting go after a drag isn't a click
        }
        public void OnDrag(PointerEventData e) { if (dragging && e.button == PointerEventData.InputButton.Left) moved(e.delta, false); }
        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging || e.button != PointerEventData.InputButton.Left) return;
            dragging = false; Dragging = false;
            moved(Vector2.zero, true);
        }
        /// <summary>Only for the bar itself: a tab or button on it takes its own clicks.</summary>
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left && e.clickCount == 2) putBack?.Invoke(); }
        void OnDisable() { if (dragging) Dragging = false; dragging = false; }
    }
}

/// <summary>The resize arrows the pointer shows over a window's edge (drawn in code: a white double arrow with a dark outline).</summary>
public static class ResizeCursor
{
    static Texture2D horizontal, vertical, rising, falling;
    static bool shown;

    public static void Show(Vector2 side)
    {
        Texture2D t = side.x != 0f && side.y != 0f ? (side.x * side.y > 0f ? Get(ref rising, 1) : Get(ref falling, 2))
                    : side.x != 0f ? Get(ref horizontal, 0) : Get(ref vertical, 3);
        Cursor.SetCursor(t, new Vector2(16f, 16f), CursorMode.Auto);
        shown = true;
    }

    public static void Hide()
    {
        if (!shown) return;
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        shown = false;
    }

    static Texture2D Get(ref Texture2D t, int kind)
    {
        if (t == null) t = Draw(kind);
        return t;
    }

    /// <summary>A 32 x 32 double arrow: 0 left-right, 1 bottom-left to top-right, 2 top-left to bottom-right, 3 up-down.</summary>
    static Texture2D Draw(int kind)
    {
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
        var px = new Color32[n * n];
        Vector2 dir = kind switch { 0 => new Vector2(1f, 0f), 3 => new Vector2(0f, 1f), 1 => new Vector2(1f, 1f).normalized, _ => new Vector2(1f, -1f).normalized };
        Vector2 normal = new Vector2(-dir.y, dir.x);
        var c = new Vector2(15.5f, 15.5f);
        for (int pass = 0; pass < 2; pass++)
        {
            float grow = pass == 0 ? 1.3f : 0f; // the outline first, then the white arrow inside it
            Color32 col = pass == 0 ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Vector2 p = new Vector2(x, y) - c;
                    float along = Vector2.Dot(p, dir), across = Mathf.Abs(Vector2.Dot(p, normal));
                    float a = Mathf.Abs(along);
                    bool shaft = a <= 9f + grow && across <= 1.2f + grow;
                    // arrow heads: a triangle at each end, 6 long, 6 wide at the base
                    bool head = a >= 7f - grow && a <= 13f + grow && across <= (13f - a) * 0.95f + grow;
                    if (shaft || head) px[y * n + x] = col;
                }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }
}
