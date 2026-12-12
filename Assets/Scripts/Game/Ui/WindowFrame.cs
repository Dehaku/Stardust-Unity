using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Makes a code-built window behave like a desktop window: drag any edge or corner to resize it (the cursor shows the resize arrows), drag
/// its title bar to move it. The size and place go through HudArranger (AddWindow), which keeps the window on the screen and saves both with
/// the HUD layout. The window's contents must follow its size (anchors). Add it with Attach once the window is registered.
/// </summary>
public class WindowFrame : MonoBehaviour
{
    /// <summary>Thickness of the grab zone along each edge, in canvas units (half inside the window, half outside).</summary>
    const float Grip = 14f;
    const float CornerGrip = 22f;

    /// <summary>The player is dragging a window's edge or title bar: the pointer belongs to the window until the button is let go.</summary>
    public static bool Dragging { get; private set; }

    RectTransform window;
    Canvas canvas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Dragging = false;

    /// <summary>Adds the edge handles (call it after the window's contents are made, so they lie on top) and makes Title (a bar inside the window) move it.</summary>
    public static WindowFrame Attach(RectTransform window, Canvas canvas, RectTransform title)
    {
        var frame = window.gameObject.AddComponent<WindowFrame>();
        frame.window = window;
        frame.canvas = canvas;
        // left, right, bottom, top edges; then the corners: bottom-left, bottom-right, top-left, top-right
        frame.Handle("Resize L", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-1, 0), Grip, CornerGrip);
        frame.Handle("Resize R", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1, 0), Grip, CornerGrip);
        frame.Handle("Resize B", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0, -1), Grip, CornerGrip);
        frame.Handle("Resize T", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0, 1), Grip, CornerGrip);
        frame.Handle("Resize BL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(-1, -1), CornerGrip, 0f);
        frame.Handle("Resize BR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1, -1), CornerGrip, 0f);
        frame.Handle("Resize TL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-1, 1), CornerGrip, 0f);
        frame.Handle("Resize TR", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1, 1), CornerGrip, 0f);
        if (title != null) title.gameObject.AddComponent<MoveHandle>().frame = frame;
        return frame;
    }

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
    }

    float Units => Mathf.Max(0.01f, (canvas != null ? canvas.scaleFactor : 1f) * window.localScale.x);

    void Resize(Vector2 side, Vector2 pointerDelta, bool done)
    {
        Vector2 d = pointerDelta / Units;
        Vector2 size = window.rect.size;
        Vector2 min = WindowMin, max = HudArranger.MaxWindowSize(window);
        Vector2 pivot = window.pivot;
        Vector2 want = size + new Vector2(side.x * d.x, side.y * d.y);
        want = Vector2.Max(Vector2.Min(min, max), Vector2.Min(want, max));
        Vector2 grow = want - size; // what the size really changes by, after the limits
        // The far edge stays put: growing the right edge moves the pivot right by pivot.x of the growth; the left edge by (1 - pivot.x), the other way.
        var shift = new Vector2(side.x > 0f ? grow.x * pivot.x : side.x < 0f ? -grow.x * (1f - pivot.x) : 0f,
                                side.y > 0f ? grow.y * pivot.y : side.y < 0f ? -grow.y * (1f - pivot.y) : 0f);
        HudArranger.ResizeWindow(window, want, shift, done);
    }

    void Move(Vector2 pointerDelta, bool done) => HudArranger.MoveWindow(window, pointerDelta / Units, done);

    Vector2 WindowMin => minSize;
    Vector2 minSize = new Vector2(900f, 560f);

    /// <summary>The smallest the player may make the window (as given to HudArranger.AddWindow).</summary>
    public WindowFrame WithMinSize(Vector2 min) { minSize = min; return this; }

    // ------------------------------------------------------------------ the handles

    sealed class EdgeHandle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public WindowFrame frame;
        public Vector2 side;
        bool over, dragging;

        public void OnPointerEnter(PointerEventData e) { over = true; ResizeCursor.Show(side); }
        public void OnPointerExit(PointerEventData e) { over = false; if (!dragging) ResizeCursor.Hide(); }
        public void OnBeginDrag(PointerEventData e) { dragging = true; Dragging = true; ResizeCursor.Show(side); }
        public void OnDrag(PointerEventData e) => frame.Resize(side, e.delta, false);
        public void OnEndDrag(PointerEventData e)
        {
            frame.Resize(side, Vector2.zero, true);
            dragging = false; Dragging = false;
            if (!over) ResizeCursor.Hide();
        }
        void OnDisable() { if (dragging) Dragging = false; dragging = false; if (over) ResizeCursor.Hide(); over = false; }
    }

    sealed class MoveHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public WindowFrame frame;
        bool dragging;
        public void OnBeginDrag(PointerEventData e) { dragging = true; Dragging = true; }
        public void OnDrag(PointerEventData e) => frame.Move(e.delta, false);
        public void OnEndDrag(PointerEventData e) { frame.Move(Vector2.zero, true); dragging = false; Dragging = false; }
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
