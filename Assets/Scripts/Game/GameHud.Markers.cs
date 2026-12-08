using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps markers apart. A marker for something off screen sits on the screen's edge in the direction of it, so two things in the same
/// direction (two stations, a station and a field) land on the same spot, and markers over things that are close together on screen
/// (the home stations seen from a distance) sit on each other: their labels are drawn over each other and none can be read. After every
/// marker has been placed for the frame, the ones whose footprints overlap are pushed apart: two on the screen's edge slide along it (a
/// marker on the top or bottom edge sideways, on the left or right edge up or down), so they stay on the edge; otherwise they separate
/// along the axis that needs the least movement, kept inside the screen. A marker keeps its pointer, which still shows the real direction.
/// The result is worked out afresh every frame from the placed positions, so nothing accumulates and a marker that stops overlapping goes
/// back to its true spot.
/// </summary>
public partial class GameHud
{
    /// <summary>The size a marker takes on screen, in canvas units: its icon alone, or its icon and label while the label shows.</summary>
    static readonly Vector2 MarkerIconSize = new Vector2(56f, 56f), MarkerLabelSize = new Vector2(200f, 76f);
    /// <summary>Space kept between two markers, in canvas units.</summary>
    const float MarkerSpacing = 6f;

    struct PlacedMarker
    {
        public MarkerView View;
        public Vector2 Screen;
        public bool OffScreen;
        /// <summary>On the top or bottom edge (it slides sideways), not on the left or right one.</summary>
        public bool HorizontalEdge;
        public bool Nudged;
    }

    readonly List<PlacedMarker> placedMarkers = new List<PlacedMarker>(16);

    void BeginMarkerPass() => placedMarkers.Clear();

    void NoteMarker(MarkerView view, Vector2 screen, bool offScreen, bool horizontalEdge)
        => placedMarkers.Add(new PlacedMarker { View = view, Screen = screen, OffScreen = offScreen, HorizontalEdge = horizontalEdge });

    Vector2 MarkerExtent(MarkerView view)
    {
        bool label = view.label != null && view.label.gameObject.activeSelf;
        return (label ? MarkerLabelSize : MarkerIconSize) * Mathf.Max(0.01f, canvas.scaleFactor);
    }

    /// <summary>Pushes overlapping markers apart, then moves the ones that were nudged.</summary>
    void SpreadMarkers()
    {
        int n = placedMarkers.Count;
        if (n < 2 || canvas == null) return;
        float scaleFactor = Mathf.Max(0.01f, canvas.scaleFactor);
        float spacing = MarkerSpacing * scaleFactor;
        float lowX = markerMargin, highX = Screen.width - markerMargin, lowY = markerMargin, highY = Screen.height - markerMargin;
        bool anyNudged = false;
        for (int i = 0; i < n; i++) { PlacedMarker m = placedMarkers[i]; m.Nudged = false; placedMarkers[i] = m; }

        for (int pass = 0; pass < 12; pass++)
        {
            bool moved = false;
            for (int i = 0; i < n; i++)
            {
                PlacedMarker a = placedMarkers[i];
                if (a.View.root == null || !a.View.root.gameObject.activeSelf) continue;
                Vector2 ea = MarkerExtent(a.View);
                for (int j = i + 1; j < n; j++)
                {
                    PlacedMarker b = placedMarkers[j];
                    if (b.View.root == null || !b.View.root.gameObject.activeSelf) continue;
                    Vector2 eb = MarkerExtent(b.View);
                    float dx = b.Screen.x - a.Screen.x, dy = b.Screen.y - a.Screen.y;
                    float overlapX = (ea.x + eb.x) * 0.5f + spacing - Mathf.Abs(dx);
                    float overlapY = (ea.y + eb.y) * 0.5f + spacing - Mathf.Abs(dy);
                    if (overlapX <= 0f || overlapY <= 0f) continue;

                    // Two on the edge slide along it; anything else separates where it is cheaper.
                    bool bothEdge = a.OffScreen && b.OffScreen && a.HorizontalEdge == b.HorizontalEdge;
                    bool alongX = bothEdge ? a.HorizontalEdge : overlapX < overlapY;
                    float push = (alongX ? overlapX : overlapY) * 0.5f + 0.5f;
                    float d = alongX ? dx : dy;
                    float sign = d > 0f ? 1f : d < 0f ? -1f : (i % 2 == 0 ? 1f : -1f);
                    if (alongX)
                    {
                        a.Screen.x = ClampMarker(a, a.Screen.x - sign * push, true, lowX, highX);
                        b.Screen.x = ClampMarker(b, b.Screen.x + sign * push, true, lowX, highX);
                    }
                    else
                    {
                        a.Screen.y = ClampMarker(a, a.Screen.y - sign * push, false, lowY, highY);
                        b.Screen.y = ClampMarker(b, b.Screen.y + sign * push, false, lowY, highY);
                    }
                    a.Nudged = b.Nudged = true;
                    placedMarkers[i] = a;
                    placedMarkers[j] = b;
                    moved = anyNudged = true;
                }
            }
            if (!moved) break;
        }

        if (!anyNudged) return;
        for (int i = 0; i < n; i++)
        {
            PlacedMarker m = placedMarkers[i];
            if (m.Nudged && m.View.root != null) m.View.root.anchoredPosition = m.Screen / scaleFactor;
        }
    }

    /// <summary>Keeps a nudged marker on the screen: edge markers inside the margin, the others a little in from the edge.</summary>
    static float ClampMarker(PlacedMarker m, float value, bool x, float low, float high)
        => m.OffScreen ? Mathf.Clamp(value, low, high) : Mathf.Clamp(value, 20f, (x ? Screen.width : Screen.height) - 20f);
}
