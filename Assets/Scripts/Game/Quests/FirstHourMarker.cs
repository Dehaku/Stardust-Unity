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
    public void MarkPlace(string name, GalacticPosition at, double radius) { Target = null; placeName = name; place = at; placeRadius = radius; }

    /// <summary>Marks nothing.</summary>
    public void Clear() { Target = null; placeName = null; }

    RectTransform canvasRect, root, square, pin;
    TMP_Text label;
    Canvas canvas;
    Camera cam;
    int shownKey = int.MinValue;
    string shownWhat;
    static Sprite pinSprite;
    readonly WaypointSource waypoints = new WaypointSource();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => pinSprite = null;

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
    }

    void OnEnable() => Waypoints.Register(waypoints);
    void OnDisable() => Waypoints.Unregister(waypoints);

    void LateUpdate()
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
        else if (placeName != null)
        {
            waypoint = waypoints.Add(new WaypointKey(WaypointKind.FirstHour), placeName, Amber, place);
            waypoint.ListName = "First Hour: " + placeName;
            waypoint.Radius = placeRadius;
        }
        bool show = waypoint != null && waypoint.Drawable && !MapScreen.IsOpen;
        if (show)
        {
            if (cam == null) cam = Camera.main;
            show = cam != null;
        }
        if (!show) { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); return; }

        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        Vector3 camPos = cam.transform.position;
        // A far place is worked out in doubles and seen along its direction, a kilometre off (WorldToScreenPoint has no use for big floats).
        Vector3 offset = body != null ? body.transform.position - camPos : FromCamera(camPos);
        float distance = body != null ? offset.magnitude : (float)System.Math.Max(0.0, Metres(camPos) - placeRadius);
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
        if (off) { pin.localRotation = Quaternion.Euler(0f, 0f, angle - 90f); label.rectTransform.anchoredPosition = new Vector2(0f, body != null ? -22f : 22f + LabelHeight); }
        else
        {
            float side = body != null
                ? JobMarkerMath.SquareSide(JobMarkerMath.ApparentRadius(Mathf.Max(1f, (float)BodyResolution.RadiusOfMass(body.VisibleMass)), distance, cam.fieldOfView, height)) / scale
                : 30f;
            half = side * 0.5f;
            square.sizeDelta = new Vector2(side, side);
            label.rectTransform.anchoredPosition = new Vector2(0f, body != null ? -half - 2f : half + 2f + LabelHeight);
        }
        waypoint.Drawn(root, label, half);
        int key = distance < 1000f ? Mathf.RoundToInt(distance) : 100000 + Mathf.RoundToInt(distance / 100f);
        string what = body != null ? "ROCK" : "GOAL";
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
