using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Markers for the nearest moon and the nearest planet of the generated galaxy, drawn like the field markers (GameHud.Fields.cs): over
/// the body when it is on screen, on the screen's edge with a pointer when it is not, wordless until you aim close to it with the view's
/// centre or the mouse, and then its name, its Mass and the distance to its surface (kilometres far off, metres when close).
///
/// The search is in galactic coordinates over a 5x5x5 block of field cells around the ship's, twice a second, through the streamer's
/// BigBodyLayout (which caches by cell). A region of 3x3x3 cells always holds a moon and a planet, and a 5x5x5 block always covers a whole
/// region, so there is always one of each to point at. Bodies used up (ground to nothing, sold) are skipped. Targets are kept as
/// GalacticPositions and turned into Unity positions every frame, so an origin shift never moves them. The hand-placed Moon and Planet of
/// the home area are not part of this.
/// </summary>
public partial class GameHud
{
    /// <summary>Cells searched on each side of the ship's field cell (2: a 5x5x5 block, 70 km across).</summary>
    const int BodySearchCells = 2;
    const float BodySearchSeconds = 0.5f;
    /// <summary>How close (canvas units) the view's centre or the mouse must be to a marker for it to show its label.</summary>
    const float BodyLabelReach = 90f;
    static readonly Color MoonTint = new Color(0.78f, 0.95f, 0.62f);
    static readonly Color PlanetTint = new Color(1f, 0.58f, 0.5f);

    sealed class BodyMark
    {
        public GeneratedAsteroid Body;
        public bool Found;
        /// <summary>Metres from the ship to the body's surface (a sphere of its Mass), negative when inside.</summary>
        public double Surface;
        /// <summary>The planet's name (BodyNames), built when the marker first points at this body and kept.</summary>
        public string Name;
        public BodyId NamedId;
    }

    readonly MarkerView[] bodyViews = new MarkerView[2];
    readonly BodyMark nearestMoon = new BodyMark(), nearestPlanet = new BodyMark();
    float bodySearchStamp = float.NegativeInfinity;
    long bodySearchSeed;

    /// <summary>The moon the HUD marks, or null before the galaxy has a seed.</summary>
    public GeneratedAsteroid? NearestMoon => nearestMoon.Found ? nearestMoon.Body : (GeneratedAsteroid?)null;
    /// <summary>The planet the HUD marks, or null before the galaxy has a seed.</summary>
    public GeneratedAsteroid? NearestPlanet => nearestPlanet.Found ? nearestPlanet.Body : (GeneratedAsteroid?)null;

    partial void UpdateBodyMarkers(Camera cam)
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        BigBodyLayout layout = streamer != null && streamer.Initialised ? streamer.BigBodies : null;
        bool show = layout != null && cam != null && canvas != null && ship != null && (build == null || !build.Active);
        GalacticPosition from = show ? WorldOrigin.ToGalactic(ship.transform.position) : GalacticPosition.Zero;
        if (show && Time.unscaledTime - bodySearchStamp >= BodySearchSeconds)
        {
            bodySearchStamp = Time.unscaledTime;
            if (bodySearchSeed != layout.Seed) { nearestMoon.Found = nearestPlanet.Found = false; bodySearchSeed = layout.Seed; }
            FindNearestBodies(streamer, layout, from);
        }

        float scaleFactor = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        float reach = BodyLabelReach * scaleFactor;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasMouse = Mouse.current != null;
        Vector2 mouse = hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero;

        for (int i = 0; i < bodyViews.Length; i++)
        {
            BodyMark mark = i == 0 ? nearestMoon : nearestPlanet;
            MarkerView view = bodyViews[i];
            if (!show || !mark.Found)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            if (i == 1 && (mark.Name == null || !mark.NamedId.Equals(mark.Body.Id)))
            {
                mark.Name = BodyNames.Name(BodyNames.CodeFor(layout.Seed, mark.Body.Id));
                mark.NamedId = mark.Body.Id;
            }
            double radius = BodyResolution.RadiusOfMass(mark.Body.Mass);
            Waypoint waypoint = waypoints.Add(new WaypointKey(i == 0 ? WaypointKind.Moon : WaypointKind.Planet), i == 0 ? "Moon" : mark.Name, i == 0 ? MoonTint : PlanetTint, mark.Body.Position);
            waypoint.Radius = radius;
            waypoint.Body = mark.Body;
            if (!waypoint.Drawable)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            if (view == null)
            {
                view = bodyViews[i] = NewMarkerView(i == 0 ? "Moon" : "Planet");
                if (view == null) return;
            }
            view.root.gameObject.SetActive(true);
            // The surface distance is kept up to date every frame from the galactic positions (the search only picks which body).
            mark.Surface = (mark.Body.Position - from).Length - radius;
            Vector2 screen = PlaceMarker(view, WorldOrigin.ToUnity(mark.Body.Position), cam, out bool offScreen);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, i == 0 ? MoonTint : PlanetTint);

            bool aimed = !offScreen && ((screen - centre).sqrMagnitude <= reach * reach || (hasMouse && (screen - mouse).sqrMagnitude <= reach * reach));
            if (view.label == null) continue;
            if (view.label.gameObject.activeSelf != aimed) view.label.gameObject.SetActive(aimed);
            if (!aimed) continue;

            // Far off in tenths of a kilometre, close in tens of metres. The body's id goes in the stamp, so a marker that moves to another
            // body is relabelled.
            double surface = Math.Max(0.0, mark.Surface);
            int shown = surface >= 1000.0 ? (int)(Math.Round(surface / 100.0) * 100.0) : (int)(Math.Round(surface / 10.0) * 10.0);
            int stamp = shown ^ (mark.Body.Id.GetHashCode() * 31);
            if (stamp == view.shownDistance) continue;
            view.shownDistance = stamp;
            sb.Clear();
            if (i == 0) sb.Append("MOON"); else sb.Append(mark.Name.ToUpperInvariant());
            sb.Append("\n<size=80%>").Append(i == 0 ? "" : "Planet   ").Append(MassText(mark.Body.Mass)).Append(" Mass   ");
            if (surface >= 1000.0) sb.Append((shown / 1000.0).ToString("0.0", Culture)).Append(" km");
            else sb.Append(shown.ToString("N0", Culture)).Append(" m");
            sb.Append("</size>");
            Put(view.label, sb);
        }
    }

    /// <summary>Mass in the short form the design uses: 120 k, 6.8 M, 6.6 B.</summary>
    static string MassText(double mass)
    {
        if (mass >= 1e9) return (mass / 1e9).ToString(mass >= 1e10 ? "0" : "0.0", Culture) + " B";
        if (mass >= 1e6) return (mass / 1e6).ToString(mass >= 1e7 ? "0" : "0.0", Culture) + " M";
        if (mass >= 1e3) return (mass / 1e3).ToString(mass >= 1e4 ? "0" : "0.0", Culture) + " k";
        return mass.ToString("0", Culture);
    }

    /// <summary>Finds the moon and the planet whose surfaces are nearest to a place, over the 5x5x5 block of field cells around it.</summary>
    void FindNearestBodies(AsteroidStreamer streamer, BigBodyLayout layout, GalacticPosition from)
    {
        Long3 home = GalaxyLayout.CellOf(from.Sector);
        double moonBest = double.MaxValue, planetBest = double.MaxValue;
        GeneratedAsteroid moon = default, planet = default;
        bool haveMoon = false, havePlanet = false;
        for (long dx = -BodySearchCells; dx <= BodySearchCells; dx++)
        for (long dy = -BodySearchCells; dy <= BodySearchCells; dy++)
        for (long dz = -BodySearchCells; dz <= BodySearchCells; dz++)
            foreach (GeneratedAsteroid body in layout.BodiesOfCell(home + new Long3(dx, dy, dz)))
            {
                if (streamer.Records != null && streamer.Records.IsConsumed(body.Id)) continue;
                double surface = (body.Position - from).Length - BodyResolution.RadiusOfMass(body.Mass);
                if (BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet)
                {
                    if (surface >= planetBest) continue;
                    planetBest = surface; planet = body; havePlanet = true;
                }
                else
                {
                    if (surface >= moonBest) continue;
                    moonBest = surface; moon = body; haveMoon = true;
                }
            }
        nearestMoon.Found = haveMoon;
        nearestPlanet.Found = havePlanet;
        if (haveMoon) { nearestMoon.Body = moon; nearestMoon.Surface = moonBest; }
        if (havePlanet) { nearestPlanet.Body = planet; nearestPlanet.Surface = planetBest; }
    }
}
