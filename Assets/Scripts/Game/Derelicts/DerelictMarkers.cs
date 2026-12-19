using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>
/// The HUD markers of derelict ships: a live, unlooted wreck within Derelict.MarkerRange (about 5 km) of the ship gets an orange diamond and its name
/// and distance, at its place on screen, or pinned to the screen's edge when it is off screen or behind. Where a wreck is is read from its object each
/// frame, so a shift of the origin changes nothing and nothing is kept between frames. Made at start (no scene setup); its canvas is under the
/// windows (order 12), so the map hides it with the rest of the HUD.
/// </summary>
public class DerelictMarkers : MonoBehaviour
{
    const float Margin = 70f;
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<DerelictMarkers>() != null) return;
        var go = new GameObject("Derelict Markers");
        DontDestroyOnLoad(go);
        go.AddComponent<DerelictMarkers>();
    }

    sealed class Marker
    {
        public RectTransform Root;
        public TMP_Text Label;
        public UnityEngine.UI.Image Diamond;
        public int Shown = -1;
    }

    readonly List<Marker> markers = new List<Marker>();
    Canvas canvas;
    RectTransform canvasRect;
    Camera cam;

    void Awake()
    {
        var go = new GameObject("Derelict Markers UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 12; // under the part panels and windows; the map hides canvases under 15
        canvasRect = (RectTransform)go.transform;
    }

    void LateUpdate()
    {
        int used = 0;
        Ship ship = Pilot.Ship;
        if (ship != null && !MapScreen.IsOpen)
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
        Vector3 eye = ship.transform.position;
        Vector3 camPos = cam.transform.position;
        float width = Screen.width, height = Screen.height;
        int used = 0;
        foreach (Derelict d in Derelict.All)
        {
            if (d == null) continue;
            Vector3 to = d.transform.position - eye;
            float distance = to.magnitude;
            if (distance > Derelict.MarkerRange || d.Looted) continue;
            Vector3 direction = (d.transform.position - camPos).normalized;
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
            int metres = Mathf.RoundToInt(distance);
            if (metres != m.Shown)
            {
                m.Shown = metres;
                m.Label.text = d.WreckName.ToUpperInvariant() + "\n<size=80%>" + metres.ToString("N0", Culture) + " m</size>";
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
        m.Diamond = Ui.Flat(diamond, Derelict.MarkerColour);
        m.Label = Ui.Label(m.Root, "", 15f, Derelict.MarkerColour, UiWeight.SemiBold, TextAlignmentOptions.Top);
        m.Label.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform lr = m.Label.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.pivot = new Vector2(0.5f, 1f);
        lr.sizeDelta = new Vector2(320f, 40f);
        lr.anchoredPosition = new Vector2(0f, -12f);
        return m;
    }
}
