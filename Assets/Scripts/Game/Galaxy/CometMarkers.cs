using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>
/// The HUD markers of comets: a comet in flight within CometRules.SeenRange (12 km) of the ship gets a pale blue diamond and "Comet  4.2 km"
/// at its place on screen, or pinned to the screen's edge when it is off screen or behind. Modelled on DerelictMarkers: where a comet is is
/// read from its galactic position each frame (converted to Unity at that moment, never kept), so a shift of the origin changes nothing.
/// Made at start (no scene setup); its canvas is under the windows (order 12), so the map hides it with the rest of the HUD. A touched
/// comet is an ordinary body and has no marker.
/// </summary>
public class CometMarkers : MonoBehaviour
{
    const float Margin = 70f;
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public static readonly Color MarkerColour = new Color(0.62f, 0.86f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<CometMarkers>() != null) return;
        var go = new GameObject("Comet Markers");
        DontDestroyOnLoad(go);
        go.AddComponent<CometMarkers>();
    }

    sealed class Marker
    {
        public RectTransform Root;
        public TMP_Text Label;
        public UnityEngine.UI.Image Diamond;
        public int Shown = -1;
    }

    readonly List<Marker> markers = new List<Marker>();
    readonly WaypointSource waypoints = new WaypointSource();
    Canvas canvas;
    RectTransform canvasRect;
    Camera cam;

    void Awake()
    {
        var go = new GameObject("Comet Markers UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 12; // under the part panels and windows; the map hides canvases under 15
        canvasRect = (RectTransform)go.transform;
    }

    void OnEnable() => Waypoints.Register(waypoints);
    void OnDisable() => Waypoints.Unregister(waypoints);

    void LateUpdate()
    {
        int used = 0;
        waypoints.Begin();
        Ship ship = Pilot.Ship;
        if (ship != null && CometSpawner.All.Count > 0)
        {
            if (cam == null) cam = Camera.main;
            if (cam != null) used = Draw(ship);
        }
        for (int i = used; i < markers.Count; i++)
            if (markers[i].Root.gameObject.activeSelf) markers[i].Root.gameObject.SetActive(false);
    }

    int Draw(Ship ship)
    {
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        GalacticPosition shipAt = WorldOrigin.ToGalactic(ship.transform.position);
        Vector3 camPos = cam.transform.position;
        float width = Screen.width, height = Screen.height;
        int used = 0;
        bool mapOpen = MapScreen.IsOpen; // the map covers the HUD, but lists the waypoints: they are reported and not drawn
        var comets = CometSpawner.All;
        for (int k = 0; k < comets.Count; k++)
        {
            CometSpawner.Comet c = comets[k];
            if (c.Touched || c.Visibility <= 0.05) continue;
            double distance = (c.Position - shipAt).Length;
            if (!CometRules.Seen(distance)) continue;
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Comet), "Comet", MarkerColour, c.Position); // one switch for all of them
            if (!waypoint.On || waypoint.KeptOff || mapOpen) continue;
            Vector3 world = WorldOrigin.ToUnity(c.Position); // converted now, not kept: the origin may move between frames
            Vector3 direction = (world - camPos).normalized;
            Vector3 screen = cam.WorldToScreenPoint(camPos + direction * 1000f);
            bool behind = screen.z <= 0f;
            if (behind)
            {
                float cx = width * 0.5f, cy = height * 0.5f;
                screen.x = cx + (width - screen.x - cx) * 1e4f;
                screen.y = cy + (height - screen.y - cy) * 1e4f;
            }
            JobMarkerMath.EdgePin(screen.x, screen.y, width, height, Margin, out float x, out float y, out _);

            while (markers.Count <= used) markers.Add(Make());
            Marker m = markers[used++];
            if (!m.Root.gameObject.activeSelf) m.Root.gameObject.SetActive(true);
            m.Root.anchoredPosition = new Vector2(x, y) / scale;
            waypoint.Drawn(m.Root, m.Label, 9f);
            // Metres under a kilometre, tenths of a kilometre above: the label only changes when what it shows does.
            int shown = distance < 1000.0 ? (int)distance : 10000 + (int)(distance / 100.0);
            if (shown != m.Shown)
            {
                m.Shown = shown;
                string away = distance < 1000.0 ? ((int)distance).ToString(Culture) + " m" : (distance / 1000.0).ToString("0.0", Culture) + " km";
                m.Label.text = "Comet  " + away;
            }
        }
        return used;
    }

    Marker Make()
    {
        var go = new GameObject("Marker", typeof(RectTransform));
        go.transform.SetParent(canvasRect, false);
        var m = new Marker { Root = (RectTransform)go.transform };
        m.Root.anchorMin = m.Root.anchorMax = Vector2.zero;
        m.Root.sizeDelta = Vector2.zero;
        RectTransform diamond = Ui.Node("Diamond", m.Root);
        diamond.anchorMin = diamond.anchorMax = new Vector2(0.5f, 0.5f);
        diamond.sizeDelta = new Vector2(12f, 12f);
        diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
        m.Diamond = Ui.Flat(diamond, MarkerColour);
        m.Label = Ui.Label(m.Root, "", 15f, MarkerColour, UiWeight.SemiBold, TextAlignmentOptions.Top);
        m.Label.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform lr = m.Label.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.pivot = new Vector2(0.5f, 1f);
        lr.sizeDelta = new Vector2(320f, 40f);
        lr.anchoredPosition = new Vector2(0f, -12f);
        return m;
    }
}
