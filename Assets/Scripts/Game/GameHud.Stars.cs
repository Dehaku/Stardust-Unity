using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Markers for the stars near the ship (SunView.Nearby: the stars of the star cells around the camera, within 200 km), drawn like the body
/// markers (GameHud.Bodies.cs): over the star when it is on screen, on the screen's edge with a pointer when it is not, in the kind's colour.
/// The nearest star always shows its name and the distance to its surface (kilometres, metres when close); the others only when aimed at.
/// Targets are galactic: the marker is put along the direction to the star's centre, a fixed distance from the camera, so a star 100 km away
/// is never a far float and an origin shift moves nothing.
/// While a solar flare is coming or blowing the home star's marker blinks and says to look there, even if the marker is switched off.
/// </summary>
public partial class GameHud
{
    const int StarMarkerCount = WaypointRules.StarSlots;
    /// <summary>How far in front of the camera a star's marker is placed (only its direction matters).</summary>
    const float StarMarkerDistance = 1000f;

    readonly MarkerView[] starViews = new MarkerView[StarMarkerCount];

    partial void UpdateStarMarkers(Camera cam)
    {
        bool show = cam != null && canvas != null && ship != null && (build == null || !build.Active) && SunView.Active != null;
        var list = SunView.Nearby;
        GalacticPosition from = show ? WorldOrigin.ToGalactic(ship.transform.position) : GalacticPosition.Zero;
        float scaleFactor = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        float reach = BodyLabelReach * scaleFactor;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasMouse = Mouse.current != null;
        Vector2 mouse = hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero;
        UpdateGiantMarkers(cam, show, from);

        for (int i = 0; i < starViews.Length; i++)
        {
            MarkerView view = starViews[i];
            if (!show || i >= list.Count)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            Star star = list[i];
            Double3 toStar = star.Centre - from;
            double distance = toStar.Length;
            StarKindDef def = star.Def;
            var tint = new Color(def.R, def.G, def.B, 1f);
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Star, i), star.Name, tint, star.Centre);
            waypoint.Radius = star.Radius;
            waypoint.Thing = star;
            SunClock clock = SunRunner.IsHome(star) && SunRunner.FlareMatters(from) ? SunRunner.Clock : null; // null: no flare
            if ((!waypoint.Drawable && clock == null) || distance < 1e-3) { if (view != null) view.root.gameObject.SetActive(false); continue; }
            if (view == null)
            {
                view = starViews[i] = NewMarkerView("Star " + i);
                if (view == null) return;
            }
            view.root.gameObject.SetActive(true);

            Vector3 world = cam.transform.position + WorldOrigin.ToVector3(toStar / distance) * StarMarkerDistance;
            Vector2 screen = PlaceMarker(view, world, cam, out bool offScreen);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, clock != null && Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? Color.white : tint);

            bool aimed = i == 0 || clock != null || (!offScreen && ((screen - centre).sqrMagnitude <= reach * reach || (hasMouse && (screen - mouse).sqrMagnitude <= reach * reach)));
            if (view.label == null) continue;
            if (view.label.gameObject.activeSelf != aimed) view.label.gameObject.SetActive(aimed);
            if (!aimed) continue;

            if (clock != null)
            {
                int left = Mathf.CeilToInt((float)(clock.Striking ? clock.FlareIn + FlareRules.Seconds : clock.FlareIn));
                int flare = int.MinValue + left + (clock.Striking ? 1000 : 0);
                if (flare == view.shownDistance) continue;
                view.shownDistance = flare;
                sb.Clear();
                sb.Append(star.Name.ToUpperInvariant()).Append("\n<size=80%>").Append(clock.Striking ? "Solar flare now: look here   " : "Solar flare: look here   ").Append(left).Append(" s</size>");
                Put(view.label, sb);
                continue;
            }

            double surface = Math.Max(0.0, distance - star.Radius);
            int shown = surface >= 1000.0 ? (int)(Math.Round(surface / 100.0) * 100.0) : (int)(Math.Round(surface / 10.0) * 10.0);
            int stamp = shown ^ (star.Id.GetHashCode() * 31) ^ (def.Name.GetHashCode() * 17);
            if (stamp == view.shownDistance) continue;
            view.shownDistance = stamp;
            sb.Clear();
            sb.Append(star.Name.ToUpperInvariant()).Append("\n<size=80%>").Append(def.Name).Append("   ");
            if (surface >= 1000.0) sb.Append((shown / 1000.0).ToString("0.0", Culture)).Append(" km");
            else sb.Append(shown.ToString("N0", Culture)).Append(" m");
            sb.Append("</size>");
            Put(view.label, sb);
        }
    }
}
