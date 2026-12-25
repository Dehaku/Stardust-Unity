using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The First Hour's marker: a hollow amber square round the goal's asteroid, or on the station, planet or site the goal is about (or an arrow at the
/// screen's edge when it is off screen or behind), with its distance under it (over it for a place: a station has its own name and distance under the same spot). For a rock it holds the body object itself and reads where it is from its
/// transform every frame; a place is galactic. So a floating-origin shift changes nothing. Its canvas is under the windows (order 13), so the map hides it with the rest of the HUD.
/// </summary>
public sealed class FirstHourMarker : MonoBehaviour
{
    const float Margin = 60f, Edge = 2f;
    static readonly Color Amber = new Color(1f, 0.78f, 0.3f, 1f);

    /// <summary>The body to mark, or null for none.</summary>
    public AsteroidBody Target { get; set; }

    GalacticPosition place;
    double placeRadius;
    string placeName;

    /// <summary>Marks a place instead of a body (used while Target is null): its name, and its radius when it has a surface to measure to.</summary>
    public void MarkPlace(string name, GalacticPosition at, double radius) { Clear(); placeName = name; place = at; placeRadius = radius; }

    /// <summary>Marks something on a ship (a docking arm, the grinder's open front): a transform that moves with it, read every frame.</summary>
    public void MarkOn(Transform on, float radius, string name) { Clear(); anchor = on; anchorRadius = radius; anchorName = name; }

    /// <summary>Marks a body.</summary>
    public void MarkBody(AsteroidBody body) { Clear(); Target = body; }

    /// <summary>Marks nothing.</summary>
    public void Clear() { Target = null; placeName = null; anchor = null; arm = null; armShip = null; }

    /// <summary>The marked docking arm (null when something else is marked): a right-click anywhere in its square opens it, not the solar panel or thruster in front.</summary>
    public void MarkArm(Transform on, float radius, string name, Ship ship, ShipPart part) { MarkOn(on, radius, name); armShip = ship; arm = part; }

    /// <summary>The marked docking arm, when the point (screen pixels) is in its square.</summary>
    public static bool ArmAt(Vector2 screenPoint, out Ship ship, out ShipPart part)
    {
        ship = null; part = null;
        if (active == null || active.arm == null || active.armShip == null || !active.root.gameObject.activeSelf || !active.square.gameObject.activeSelf) return false;
        if (!RectTransformUtility.RectangleContainsScreenPoint(active.square, screenPoint, null)) return false;
        ship = active.armShip; part = active.arm;
        return true;
    }

    static FirstHourMarker active;
    Ship armShip;
    ShipPart arm;
    Transform anchor;
    float anchorRadius;
    string anchorName;

    /// <summary>Where the mark was drawn this frame, in screen pixels; null when nothing is.</summary>
    public Vector2? DrawnAt { get; private set; }

    /// <summary>A line is drawn from here to there this frame (screen pixels): from the objective under the pointer to what it is about. Null: none.</summary>
    public (Vector2 from, Vector2 to)? Pointer { get; set; }

    /// <summary>How strong the line is drawn, 0 to 1.</summary>
    public float PointerAlpha { get; set; } = 1f;

    RectTransform canvasRect, root, square, pin, line, lineHead;
    Image[] lineImages;
    TMP_Text label;
    Canvas canvas;
    Camera cam;
    int shownKey = int.MinValue;
    string shownWhat;
    static Sprite pinSprite;
    readonly WaypointSource waypoints = new WaypointSource();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { pinSprite = null; active = null; }

    void Awake()
    {
        var go = new GameObject("First Hour marker UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 13;
        canvasRect = (RectTransform)go.transform;

        root = Ui.Node("Marker", canvasRect);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = Vector2.zero;
        square = Ui.Node("Square", root);
        square.anchorMin = square.anchorMax = new Vector2(0.5f, 0.5f);
        square.sizeDelta = new Vector2(24f, 24f);
        Side(square, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -Edge), new Vector2(0f, 0f));
        Side(square, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, Edge));
        Side(square, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(Edge, 0f));
        Side(square, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-Edge, 0f), new Vector2(0f, 0f));
        pin = Ui.Node("Pin", root);
        pin.anchorMin = pin.anchorMax = new Vector2(0.5f, 0.5f);
        pin.sizeDelta = new Vector2(22f, 22f);
        var image = pin.gameObject.AddComponent<Image>();
        image.sprite = PinSprite();
        image.color = Amber;
        image.raycastTarget = false;
        label = Ui.Label(root, "", 15f, Amber, UiWeight.SemiBold, TextAlignmentOptions.Top);
        RectTransform lr = label.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.pivot = new Vector2(0.5f, 1f);
        lr.sizeDelta = new Vector2(140f, 20f);
        root.gameObject.SetActive(false);
        BuildLine();
    }

    /// <summary>The pointing line has its own canvas, over the windows: what it points at can be a button in one.</summary>
    void BuildLine()
    {
        var go = new GameObject("First Hour pointer UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        lineCanvas = go.GetComponent<Canvas>();
        lineCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        lineCanvas.sortingOrder = 70;
        line = Ui.Node("Line", go.transform);
        line.anchorMin = line.anchorMax = Vector2.zero;
        line.pivot = new Vector2(0f, 0.5f);
        Image bar = Ui.Flat(line, Amber);
        lineHead = Ui.Node("Head", go.transform);
        lineHead.anchorMin = lineHead.anchorMax = Vector2.zero;
        lineHead.pivot = new Vector2(0.5f, 0.5f);
        lineHead.sizeDelta = new Vector2(26f, 26f);
        var head = lineHead.gameObject.AddComponent<Image>();
        head.sprite = PinSprite();
        head.color = Amber;
        head.raycastTarget = false;
        lineImages = new[] { bar, head };
        go.SetActive(false);
    }

    Canvas lineCanvas;

    void DrawPointer()
    {
        bool on = Pointer.HasValue && (Pointer.Value.to - Pointer.Value.from).sqrMagnitude > 60f * 60f;
        if (lineCanvas.gameObject.activeSelf != on) lineCanvas.gameObject.SetActive(on);
        if (!on) return;
        (Vector2 from, Vector2 to) = Pointer.Value;
        Vector2 along = (to - from).normalized;
        Vector2 end = to - along * 26f; // just short of it, so it isn't covered
        float angle = Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg;
        line.position = from;
        line.localRotation = Quaternion.Euler(0f, 0f, angle);
        line.sizeDelta = new Vector2(Mathf.Max(0f, (end - from).magnitude - 10f), 3f);
        lineHead.position = end;
        lineHead.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);
        float alpha = (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f)) * PointerAlpha;
        foreach (Image i in lineImages) i.canvasRenderer.SetAlpha(alpha);
    }

    void OnEnable() { active = this; Waypoints.Register(waypoints); }
    void OnDisable() { if (active == this) active = null; Waypoints.Unregister(waypoints); }

    void LateUpdate()
    {
        DrawnAt = null;
        Draw();
        DrawPointer();
    }

    void Draw()
    {
        waypoints.Begin();
        AsteroidBody body = Target;
        Waypoint waypoint = null;
        if (body != null)
        {
            // One switch for the goal's rock, whichever rock it is now. Reported while the map is open too (its panel lists it), and not drawn then.
            waypoint = waypoints.Add(new WaypointKey(WaypointKind.FirstHour), "Asteroid", Amber, WorldOrigin.ToGalactic(body.transform.position));
            waypoint.ListName = "First Hour rock";
        }
        // A mark on a ship's part is no waypoint: the click must reach the part under it, not open the marker's menu.
        else if (anchor == null && placeName != null)
        {
            waypoint = waypoints.Add(new WaypointKey(WaypointKind.FirstHour), placeName, Amber, place);
            waypoint.ListName = "First Hour: " + placeName;
            waypoint.Radius = placeRadius;
        }
        bool show = (anchor != null || (waypoint != null && waypoint.Drawable)) && !MapScreen.IsOpen;
        if (show)
        {
            if (cam == null) cam = Camera.main;
            show = cam != null;
        }
        if (!show) { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); return; }

        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        Vector3 camPos = cam.transform.position;
        // A far place is worked out in doubles and seen along its direction, a kilometre off (WorldToScreenPoint has no use for big floats).
        bool near = body != null || anchor != null; // a thing in the scene, not a far place
        Vector3 offset = body != null ? body.transform.position - camPos : anchor != null ? anchor.position - camPos : FromCamera(camPos);
        float distance = near ? offset.magnitude : (float)System.Math.Max(0.0, Metres(camPos) - placeRadius);
        float width = Screen.width, height = Screen.height;
        Vector3 screen = cam.WorldToScreenPoint(camPos + offset);
        bool behind = screen.z <= 0f;
        if (behind)
        {
            float cx = width * 0.5f, cy = height * 0.5f;
            screen.x = cx + (width - screen.x - cx) * 1e4f;
            screen.y = cy + (height - screen.y - cy) * 1e4f;
        }
        bool off = JobMarkerMath.EdgePin(screen.x, screen.y, width, height, Margin, out float x, out float y, out float angle);
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        root.anchoredPosition = new Vector2(x, y) / scale;
        if (square.gameObject.activeSelf == off) square.gameObject.SetActive(!off);
        if (pin.gameObject.activeSelf != off) pin.gameObject.SetActive(off);
        float half = 11f;
        const float LabelHeight = 20f;
        if (off) { pin.localRotation = Quaternion.Euler(0f, 0f, angle - 90f); label.rectTransform.anchoredPosition = new Vector2(0f, near ? -22f : 22f + LabelHeight); }
        else
        {
            float side = near
                ? JobMarkerMath.SquareSide(JobMarkerMath.ApparentRadius(Mathf.Max(1f, body != null ? (float)BodyResolution.RadiusOfMass(body.VisibleMass) : anchorRadius), distance, cam.fieldOfView, height)) / scale
                : 30f;
            half = side * 0.5f;
            square.sizeDelta = new Vector2(side, side);
            label.rectTransform.anchoredPosition = new Vector2(0f, near ? -half - 2f : half + 2f + LabelHeight);
            square.localScale = Vector3.one * (anchor != null ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f) : 1f); // on a ship it breathes, to stand out from the hull
        }
        DrawnAt = new Vector2(x, y);
        waypoint?.Drawn(root, label, half);
        int key = distance < 1000f ? Mathf.RoundToInt(distance) : 100000 + Mathf.RoundToInt(distance / 100f);
        string what = body != null ? "ROCK" : anchor != null ? anchorName : "GOAL";
        if (key != shownKey || !ReferenceEquals(what, shownWhat))
        {
            shownKey = key;
            shownWhat = what;
            label.text = what + "  " + (distance >= 1000f ? (distance / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km" : Mathf.RoundToInt(distance) + " m");
        }
    }

    double Metres(Vector3 camPos) => GalacticPosition.Distance(WorldOrigin.ToGalactic(camPos), place);

    /// <summary>From the camera toward the marked place: the real offset when near, else a kilometre along its direction.</summary>
    Vector3 FromCamera(Vector3 camPos)
    {
        Double3 d = place - WorldOrigin.ToGalactic(camPos);
        double length = d.Length;
        if (length > 1000.0) d = d * (1000.0 / length);
        return new Vector3((float)d.X, (float)d.Y, (float)d.Z);
    }

    static void Side(RectTransform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rt = Ui.Node("Edge", parent);
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        Ui.Flat(rt, Amber);
    }

    static Sprite PinSprite()
    {
        if (pinSprite != null) return pinSprite;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            float half = (n - 2 - y) * 0.5f * 0.9f;
            for (int x = 0; x < n; x++)
            {
                float edge = Mathf.Clamp01(half - Mathf.Abs(x - (n - 1) * 0.5f) + 0.5f);
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(edge * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        pinSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return pinSprite;
    }
}
