using System.Collections.Generic;
using TMPro;
using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A HUD marker for each owned vessel: a small diamond with its name and distance, like the station markers (on screen where the vessel is;
/// at the screen's edge pointing its way when it is off screen or behind). The direction and distance come from galactic doubles, so far
/// vessels (frozen, kilometres away) are placed as exactly as near ones. Ships docked together show one marker between them (MarkedBy). The Fleet menu's Marker box, the right-click menu and the map's
/// waypoint panel all switch the same thing (VesselRecord.ShowMarker).
/// </summary>
public class FleetMarkers : MonoBehaviour
{
    [SerializeField, Range(10f, 200f)] float margin = 60f;
    [SerializeField] Color color = new Color(0.55f, 1f, 0.7f);

    sealed class Marker { public RectTransform Root; public Image Diamond; public TMP_Text Label; public int Id; public bool Blinking; public int ShownKey = int.MinValue; public string ShownName; }

    /// <summary>The First Hour points at this ship: its marker blinks between its colour and white (0: none).</summary>
    public static int BlinkId { get; set; }
    /// <summary>Where the blinking marker was drawn this frame, in screen pixels; null when it isn't drawn.</summary>
    public static Vector2? BlinkAt { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { BlinkId = 0; BlinkAt = null; }

    readonly List<Marker> markers = new List<Marker>();
    readonly List<int> dockedWithMe = new List<int>(), group = new List<int>();
    readonly WaypointSource waypoints = new WaypointSource();
    RectTransform canvasRect;
    Canvas canvas;
    Camera cam;

    void Awake()
    {
        var go = new GameObject("Fleet Markers", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9;
        canvasRect = (RectTransform)go.transform;
    }

    void OnEnable() => Waypoints.Register(waypoints);
    void OnDisable() => Waypoints.Unregister(waypoints);

    void LateUpdate()
    {
        waypoints.Begin();
        BlinkAt = null;
        FleetManager fleet = FleetManager.Active;
        Ship player = Pilot.Ship;
        if (fleet == null || player == null) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        IReadOnlyList<VesselRecord> vessels = fleet.Roster.Vessels;
        while (markers.Count < vessels.Count) markers.Add(Make());
        GalacticPosition eye = WorldOrigin.ToGalactic(cam.transform.position);
        // Ships docked in the same group as the one the player flies are part of it: no marker on them.
        dockedWithMe.Clear();
        if (DockGroups.Active != null) DockGroups.Active.GroupOf(fleet.Roster.PilotedId, dockedWithMe);
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        for (int i = 0; i < markers.Count; i++)
        {
            Marker m = markers[i];
            if (i >= vessels.Count) { m.Root.gameObject.SetActive(false); continue; }
            VesselRecord r = vessels[i];
            if (dockedWithMe.Contains(r.Id) || MarkedBy(r.Id, fleet) != r.Id) { m.Root.gameObject.SetActive(false); continue; }
            Ship live = fleet.LiveShip(r.Id);
            GalacticPosition at = live != null ? WorldOrigin.ToGalactic(live.Body.worldCenterOfMass) : r.Position;
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Ship, r.Id), r.Name, color, at);
            if (!waypoint.On || MapScreen.IsOpen) { m.Root.gameObject.SetActive(false); continue; }
            Double3 offset = at - eye;
            double distance = offset.Length;
            Vector3 direction = distance > 1e-3 ? WorldOrigin.ToVector3(offset / distance) : cam.transform.forward;
            Vector3 screen = cam.WorldToScreenPoint(cam.transform.position + direction * 1000f);
            bool behind = screen.z <= 0f;
            bool off = behind || screen.x < margin || screen.x > Screen.width - margin || screen.y < margin || screen.y > Screen.height - margin;
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (off)
            {
                Vector2 d = new Vector2(screen.x, screen.y) - centre;
                if (d.sqrMagnitude < 1f) d = Vector2.down;
                float k = Mathf.Min((Screen.width * 0.5f - margin) / Mathf.Max(0.01f, Mathf.Abs(d.x)), (Screen.height * 0.5f - margin) / Mathf.Max(0.01f, Mathf.Abs(d.y)));
                screen = centre + d * k;
            }
            m.Root.gameObject.SetActive(true);
            m.Root.anchoredPosition = new Vector2(screen.x, screen.y) / scale;
            waypoint.Drawn(m.Root, m.Label, 12f);
            bool blink = BlinkId != 0 && r.Id == BlinkId;
            if (blink || m.Blinking)
            {
                Color now = blink ? Color.Lerp(color, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f)) : color;
                m.Diamond.color = now;
                m.Label.color = now;
                m.Diamond.rectTransform.localScale = Vector3.one * (blink ? 1.35f : 1f);
                m.Blinking = blink;
            }
            if (blink) BlinkAt = new Vector2(screen.x, screen.y);
            // The text only when what it says changes: building it every frame was garbage every frame.
            int key = distance < 1000.0 ? (int)Math.Round(distance) : 100000 + (int)Math.Round(distance / 100.0);
            if (key != m.ShownKey || !ReferenceEquals(r.Name, m.ShownName))
            {
                m.ShownKey = key;
                m.ShownName = r.Name;
                m.Label.text = $"{r.Name}\n{(distance < 1000.0 ? distance.ToString("0") + " m" : (distance / 1000.0).ToString("0.0") + " km")}";
            }
        }
    }

    /// <summary>
    /// The ship whose marker stands for this one: itself, or, for ships docked together (one marker for them all), the one the First Hour points at, else the
    /// grinder the others are there for, else the lowest id.
    /// </summary>
    int MarkedBy(int id, FleetManager fleet)
    {
        DockGroups docks = DockGroups.Active;
        if (docks == null || !docks.IsDocked(id)) return id;
        docks.GroupOf(id, group);
        if (BlinkId != 0 && group.Contains(BlinkId)) return BlinkId;
        int grinder = int.MaxValue;
        foreach (int g in group)
        {
            VesselRecord r = g < grinder ? fleet.Roster.Find(g) : null;
            if (r != null && r.Design != null && r.Design.Find(PartKind.Grinder) != null) grinder = g;
        }
        return DockGraph.ChooseRoot(group, grinder);
    }

    Marker Make()
    {
        RectTransform root = FleetUi.Rect("Marker", canvasRect, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        RectTransform diamond = FleetUi.Rect("Diamond", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f), new Vector2(0.5f, 0.5f));
        diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Image diamondImage = FleetUi.Box(diamond, color, false);
        TMP_Text label = FleetUi.Label("Label", root, "", 20, color, new Vector2(-100f, -16f), new Vector2(200f, 56f), TextAlignmentOptions.Top, FontStyles.Bold);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        label.rectTransform.anchoredPosition = new Vector2(0f, -14f);
        label.rectTransform.pivot = new Vector2(0.5f, 1f);
        label.textWrappingMode = TextWrappingModes.Normal;
        return new Marker { Root = root, Diamond = diamondImage, Label = label };
    }
}
