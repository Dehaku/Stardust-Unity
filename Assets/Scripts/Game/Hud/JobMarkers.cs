using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The green squares of a Clearing job: while a job's "Show bodies" is on (ActiveJob.Shown, saved with the job), each of its bodies that is not used up
/// gets a hollow green square on screen, sized to the body (never under 24 px) with its distance under it. One that is off screen or behind gets a green
/// arrow at the screen's edge pointing its way. Where a body is comes from the streamer as a GalacticPosition every frame, taken from the camera's in
/// doubles, so a shift of the origin changes nothing and nothing is kept between frames. Made at start (no scene setup); its canvas is under the windows
/// (order 13), so the map hides it with the rest of the HUD.
/// </summary>
public class JobMarkers : MonoBehaviour
{
    const float Margin = 60f, Edge = 2f;
    static readonly Color Green = new Color(0.3f, 1f, 0.45f, 1f);

    static JobMarkers instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; pinSprite = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<JobMarkers>() != null) return;
        LoadingStage.Say("Setting up markers and jobs");
        var go = new GameObject("Job Markers");
        DontDestroyOnLoad(go);
        go.AddComponent<JobMarkers>();
    }

    sealed class Marker
    {
        public RectTransform Root, Square, Pin;
        public TMP_Text Label;
        public int ShownKey = int.MinValue; // the rounded distance the label shows
    }

    readonly List<Marker> markers = new List<Marker>();
    readonly Dictionary<string, BodyId> ids = new Dictionary<string, BodyId>();
    readonly WaypointSource waypoints = new WaypointSource();
    // The jobs' titles (each is a new string whenever it is asked for).
    readonly Dictionary<ActiveJob, string> titles = new Dictionary<ActiveJob, string>();
    Canvas canvas;
    RectTransform canvasRect;
    Camera cam;
    static Sprite pinSprite;

    void Awake()
    {
        instance = this;
        var go = new GameObject("Job Markers UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 13; // above the HUD (10), under the part panels and windows; the map hides canvases under 15
        canvasRect = (RectTransform)go.transform;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void OnEnable() => Waypoints.Register(waypoints);
    void OnDisable() => Waypoints.Unregister(waypoints);

    void LateUpdate()
    {
        int used = 0;
        waypoints.Begin();
        PlayerState state = Player.Active != null ? Player.Active.State : null;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (state != null && streamer != null && streamer.Initialised && Pilot.Ship != null && state.Jobs.Active.Count > 0)
        {
            if (cam == null) cam = Camera.main;
            if (cam != null) used = Draw(state, streamer);
        }
        for (int i = used; i < markers.Count; i++)
            if (markers[i].Root.gameObject.activeSelf) markers[i].Root.gameObject.SetActive(false);
    }

    int Draw(PlayerState state, AsteroidStreamer streamer)
    {
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        GalacticPosition eye = WorldOrigin.ToGalactic(cam.transform.position);
        Vector3 camPos = cam.transform.position;
        float width = Screen.width, height = Screen.height;
        int used = 0;
        bool mapOpen = MapScreen.IsOpen; // the map covers the HUD, but lists the waypoints: they are reported and not drawn
        foreach (ActiveJob job in state.Jobs.Active)
        {
            if (job.Kind != JobKind.Clearing || !job.Shown) continue;
            if (!titles.TryGetValue(job, out string title))
            {
                if (titles.Count > 32) titles.Clear();
                titles[job] = title = JobLog.TitleOf(job);
            }
            foreach (string key in job.Bodies)
            {
                if (!ids.TryGetValue(key, out BodyId id))
                {
                    if (!BodyId.TryParse(key, out id)) continue;
                    ids[key] = id;
                }
                if (!streamer.TryGetBodyMarker(id, out GalacticPosition at, out float radius)) continue; // not surveyed, or gone

                Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Job, job.Id), "Asteroid", Green, at); // one switch for the job's bodies: its Show bodies
                waypoint.ListName = title;
                if (mapOpen || !waypoint.Drawable) continue;

                Double3 offset = at - eye;
                double distance = offset.Length;
                Vector3 direction = distance > 1e-3 ? WorldOrigin.ToVector3(offset / distance) : cam.transform.forward;
                Vector3 screen = cam.WorldToScreenPoint(camPos + direction * 1000f);
                bool behind = screen.z <= 0f;
                if (behind) // the mirrored point says which way round the edge to go; push it far out so it always lands on the edge
                {
                    float cx = width * 0.5f, cy = height * 0.5f;
                    screen.x = cx + (width - screen.x - cx) * 1e4f;
                    screen.y = cy + (height - screen.y - cy) * 1e4f;
                }
                bool off = JobMarkerMath.EdgePin(screen.x, screen.y, width, height, Margin, out float x, out float y, out float angle);

                while (markers.Count <= used) markers.Add(Make());
                Marker m = markers[used++];
                if (!m.Root.gameObject.activeSelf) m.Root.gameObject.SetActive(true);
                m.Root.anchoredPosition = new Vector2(x, y) / scale;
                if (m.Square.gameObject.activeSelf == off) m.Square.gameObject.SetActive(!off);
                if (m.Pin.gameObject.activeSelf != off) m.Pin.gameObject.SetActive(off);
                float side = 22f;
                if (off) m.Pin.localRotation = Quaternion.Euler(0f, 0f, angle - 90f); // the sprite points up
                else
                {
                    side = JobMarkerMath.SquareSide(JobMarkerMath.ApparentRadius(radius, distance, cam.fieldOfView, height)) / scale;
                    m.Square.sizeDelta = new Vector2(side, side);
                    m.Label.rectTransform.anchoredPosition = new Vector2(0f, -side * 0.5f - 2f);
                }
                if (off) m.Label.rectTransform.anchoredPosition = new Vector2(0f, -22f);
                waypoint.Drawn(m.Root, m.Label, side * 0.5f);
                int shown = distance < 1000.0 ? (int)System.Math.Round(distance) : 100000 + (int)System.Math.Round(distance / 100.0); // text only when what it says changes
                if (shown != m.ShownKey) { m.ShownKey = shown; m.Label.text = Dist(distance); }
            }
        }
        return used;
    }

    static string Dist(double metres) =>
        metres >= 1000.0 ? (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km" : metres.ToString("0", CultureInfo.InvariantCulture) + " m";

    Marker Make()
    {
        RectTransform root = Ui.Node("Marker", canvasRect);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = Vector2.zero;

        RectTransform square = Ui.Node("Square", root);
        square.anchorMin = square.anchorMax = new Vector2(0.5f, 0.5f);
        square.sizeDelta = new Vector2(24f, 24f);
        // Hollow: four thin edges stretched along the sides.
        Edges(square);

        RectTransform pin = Ui.Node("Pin", root);
        pin.anchorMin = pin.anchorMax = new Vector2(0.5f, 0.5f);
        pin.sizeDelta = new Vector2(22f, 22f);
        var pinImage = pin.gameObject.AddComponent<Image>();
        pinImage.sprite = PinSprite();
        pinImage.color = Green;
        pinImage.raycastTarget = false;

        TMP_Text label = Ui.Label(root, "", 15f, Green, UiWeight.SemiBold, TextAlignmentOptions.Top);
        RectTransform lr = label.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.pivot = new Vector2(0.5f, 1f);
        lr.sizeDelta = new Vector2(120f, 20f);
        return new Marker { Root = root, Square = square, Pin = pin, Label = label };
    }

    static void Edges(RectTransform square)
    {
        Side(square, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -Edge), new Vector2(0f, 0f)); // top
        Side(square, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, Edge)); // bottom
        Side(square, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(Edge, 0f)); // left
        Side(square, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-Edge, 0f), new Vector2(0f, 0f)); // right
    }

    static void Side(RectTransform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rt = Ui.Node("Edge", parent);
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        Ui.Flat(rt, Green);
    }

    /// <summary>A small triangle pointing up, drawn in code once.</summary>
    static Sprite PinSprite()
    {
        if (pinSprite != null) return pinSprite;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            float half = (n - 2 - y) * 0.5f * 0.9f; // a half-width of 0 at the tip (top), widest at the bottom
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
