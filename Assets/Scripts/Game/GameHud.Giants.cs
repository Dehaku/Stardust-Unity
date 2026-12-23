using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Markers for the gas giants near the ship (GasGiantView.Nearby, within 200 km), done exactly like the stars' (GameHud.Stars.cs): over the giant when it
/// is on screen, on the screen's edge with a pointer when it is not, in the giant's haze colour. The nearest always shows its name and the distance to its
/// cloud tops; the others only when aimed at. Called from UpdateStarMarkers. Targets are galactic: the marker is put along the direction to the giant's
/// centre a fixed distance from the camera, so an origin shift moves nothing.
/// </summary>
public partial class GameHud
{
    const int GiantMarkerCount = WaypointRules.GiantSlots;

    readonly MarkerView[] giantViews = new MarkerView[GiantMarkerCount];

    void UpdateGiantMarkers(Camera cam, bool showStars, GalacticPosition from)
    {
        bool show = showStars && GasGiantView.Active != null;
        var list = GasGiantView.Nearby;
        float scaleFactor = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        float reach = BodyLabelReach * scaleFactor;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasMouse = Mouse.current != null;
        Vector2 mouse = hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero;

        for (int i = 0; i < giantViews.Length; i++)
        {
            MarkerView view = giantViews[i];
            if (!show || i >= list.Count)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            GasGiant giant = list[i];
            Double3 toGiant = giant.Centre - from;
            double distance = toGiant.Length;
            Color tint = GasGiantView.MarkerColour(giant);
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Giant, i), giant.Name, tint, giant.Centre);
            waypoint.Radius = giant.Radius;
            waypoint.Thing = giant;
            if (!waypoint.Drawable || distance < 1e-3) { if (view != null) view.root.gameObject.SetActive(false); continue; }
            if (view == null)
            {
                view = giantViews[i] = NewMarkerView("Gas giant " + i);
                if (view == null) return;
            }
            view.root.gameObject.SetActive(true);

            Vector3 world = cam.transform.position + WorldOrigin.ToVector3(toGiant / distance) * StarMarkerDistance;
            Vector2 screen = PlaceMarker(view, world, cam, out bool offScreen);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, tint);

            bool aimed = i == 0 || (!offScreen && ((screen - centre).sqrMagnitude <= reach * reach || (hasMouse && (screen - mouse).sqrMagnitude <= reach * reach)));
            if (view.label == null) continue;
            if (view.label.gameObject.activeSelf != aimed) view.label.gameObject.SetActive(aimed);
            if (!aimed) continue;

            double surface = Math.Max(0.0, distance - giant.Radius);
            int shown = surface >= 1000.0 ? (int)(Math.Round(surface / 100.0) * 100.0) : (int)(Math.Round(surface / 10.0) * 10.0);
            int stamp = shown ^ (giant.Id.GetHashCode() * 31);
            if (stamp == view.shownDistance) continue;
            view.shownDistance = stamp;
            sb.Clear();
            sb.Append(giant.Name.ToUpperInvariant()).Append("\n<size=80%>").Append(giant.KindName).Append("   ");
            if (surface >= 1000.0) sb.Append((shown / 1000.0).ToString("0.0", Culture)).Append(" km");
            else sb.Append(shown.ToString("N0", Culture)).Append(" m");
            sb.Append("</size>");
            Put(view.label, sb);
        }
    }
}
