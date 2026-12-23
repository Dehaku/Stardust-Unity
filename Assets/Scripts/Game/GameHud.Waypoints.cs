using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The markers of the waypoints the player made (PlayerWaypoints), drawn like the station markers in each one's own colour, always with their name and the
/// distance. A waypoint is a galactic place: the marker is put along the direction to it from the camera, a fixed distance away, so an origin shift moves
/// nothing and a waypoint hundreds of kilometres off is never a far float.
/// </summary>
public partial class GameHud
{
    readonly List<MarkerView> ownViews = new List<MarkerView>();

    partial void UpdateOwnMarkers(Camera cam)
    {
        PlayerWaypoints own = Waypoints.Own;
        int count = own != null ? own.Count : 0;
        bool show = cam != null && canvas != null && ship != null;
        bool building = build != null && build.Active; // the station, wreck and job markers stay on then, so a waypoint that stands in for one does too
        GalacticPosition from = ship != null ? WorldOrigin.ToGalactic(ship.transform.position) : GalacticPosition.Zero;
        GalacticPosition eye = show ? WorldOrigin.ToGalactic(cam.transform.position) : GalacticPosition.Zero;
        for (int i = 0; i < count; i++)
        {
            PlayerWaypoint mine = own[i];
            Color tint = Waypoints.ColourOf(mine);
            Waypoint waypoint = waypoints.Add(mine.Key, mine.Name, tint, mine.At);
            waypoint.Radius = mine.Radius;
            MarkerView view = i < ownViews.Count ? ownViews[i] : null;
            Double3 to = mine.At - eye;
            double length = to.Length;
            bool hidden = building && mine.Thing != WaypointKind.Station && mine.Thing != WaypointKind.Derelict && mine.Thing != WaypointKind.Job;
            if (!show || hidden || !waypoint.On || length < 1e-3) { if (view != null && view.root.gameObject.activeSelf) view.root.gameObject.SetActive(false); continue; }
            if (view == null)
            {
                while (ownViews.Count <= i)
                {
                    MarkerView made = NewMarkerView("Waypoint " + ownViews.Count);
                    if (made == null) return;
                    made.root.gameObject.SetActive(false);
                    ownViews.Add(made);
                }
                view = ownViews[i];
            }
            view.root.gameObject.SetActive(true);
            PlaceMarker(view, cam.transform.position + WorldOrigin.ToVector3(to / length) * StarMarkerDistance, cam, out _);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, tint);
            if (view.label == null) continue;
            if (!view.label.gameObject.activeSelf) view.label.gameObject.SetActive(true);

            // Kilometres in tenths, metres close by; the text is written again only when it says something else.
            double away = waypoint.DistanceFrom(from);
            int shown = away >= 1000.0 ? 1000 + (int)Math.Min(1e9, Math.Round(away / 100.0)) : (int)away;
            if (shown == view.shownDistance && ReferenceEquals(view.keyName, mine.Name)) continue;
            view.shownDistance = shown;
            view.keyName = mine.Name;
            sb.Clear();
            sb.Append(mine.Name.ToUpperInvariant()).Append("\n<size=80%>");
            if (away <= 0.0 && mine.Thing == WaypointKind.Field) sb.Append("inside the field");
            else if (away >= 1000.0) sb.Append(((shown - 1000) / 10.0).ToString("N1", Culture)).Append(" km");
            else sb.Append(shown).Append(" m");
            sb.Append("</size>");
            Put(view.label, sb);
        }
        for (int i = count; i < ownViews.Count; i++) if (ownViews[i].root.gameObject.activeSelf) ownViews[i].root.gameObject.SetActive(false);
    }
}
