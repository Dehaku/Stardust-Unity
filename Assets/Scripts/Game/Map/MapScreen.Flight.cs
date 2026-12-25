using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The map's side of the flight view's right-click menu (WaypointMenu): what body the pointer is on out there, what can be done with it or with a waypoint
/// (the map's own list, OptionsOf), and opening the map on a thing for what only makes sense there. The map is closed all the while: its lists of ships,
/// stations and waypoints are filled for the moment of the question (Prime), and what is selected on it stays as it was until it is opened on something else.
/// </summary>
public sealed partial class MapScreen
{
    /// <summary>What the map was opened on from the flight view: shown whatever the filters hide, until it closes.</summary>
    MapPick asked;

    /// <summary>With the map closed: reads what it reads every frame while open, for a question or an action from the flight view.</summary>
    void Prime()
    {
        if (open) return;
        GatherLive();
        Waypoints.All(ways);
        ownThings.Clear();
    }

    /// <summary>
    /// The asteroid, moon, planet, gas giant, comet or star that way from the flight view's camera, loaded or drawn as a far stand-in. False with none,
    /// or with a station or the Celestial Engine's site in front of it. (The caller looks for panels, markers and ship parts first.)
    /// </summary>
    public static bool BodyUnder(Vector3 way, out MapPick pick)
    {
        pick = default;
        Camera cam = Camera.main;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (Active == null || cam == null || streamer == null) return false;
        var ray = new Ray(cam.transform.position, way);
        GalacticPosition eye = WorldOrigin.ToGalactic(ray.origin);
        var sky = new SkyPick(WorldOrigin.ToDouble3(ray.direction), cam.fieldOfView * Mathf.Deg2Rad / Mathf.Max(1, Screen.height));

        if (streamer.PickBody(ref sky, ray, eye, out bool kept, out GeneratedAsteroid body, out RockFacts facts))
            pick = kept ? PickOfBody(body) : new MapPick { Kind = MapPickKind.Rock, Rock = facts, At = eye };
        foreach (GasGiant giant in GasGiantView.Nearby) if (sky.Offer(giant.Centre - eye, giant.Radius)) pick = PickOfGiant(giant);
        foreach (Star star in SunView.Nearby) if (sky.Offer(star.Centre - eye, star.Radius)) pick = PickOfStar(NowOf(star));
        if (Active.TryShipAt(out GalacticPosition ship))
            for (int i = 0; i < CometSpawner.All.Count; i++)
            {
                CometSpawner.Comet c = CometSpawner.All[i];
                if (c.Touched || c.Visibility <= 0.05 || !CometRules.Seen(GalacticPosition.Distance(c.Position, ship))) continue; // as its marker (CometMarkers)
                if (sky.Offer(c.Position - eye, c.Radius)) pick = PickOfWaypoint(new WaypointKey(WaypointKind.Comet), "Comet", c.Position, c.Radius);
            }
        if (!pick.Valid) return false;
        if (pick.Kind == MapPickKind.Rock) streamer.TryGetBodyPosition(pick.Rock.Id, out pick.At);

        // What stands in front: the engine's site has its own menu, and a station is not looked through.
        float reach = (float)System.Math.Min(sky.Distance, cam.farClipPlane);
        EngineSite site = EngineRunner.Active != null ? EngineRunner.Active.Site : null;
        if (site != null && site.Hit(ray, out _, out float siteAt) && siteAt < reach && !site.BehindPlanet(ray, siteAt)) return false;
        int hits = Physics.RaycastNonAlloc(ray, inFront, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++) if (inFront[i].collider.GetComponentInParent<Station>() != null) return false;
        return true;
    }

    static readonly RaycastHit[] inFront = new RaycastHit[64];

    /// <summary>What the map would select for a waypoint of the HUD's.</summary>
    public static MapPick PickOf(Waypoint w)
    {
        if (Active == null) return default;
        Active.Prime();
        return Active.PickFor(w);
    }

    /// <summary>A thing's menu in the flight view: its options, and Named adds those for naming it and putting a waypoint on it. False when the map isn't there.</summary>
    public static bool FlightOptions(MapPick pick, bool named, List<MenuOption> into)
    {
        into.Clear();
        if (Active == null || !pick.Valid) return false;
        Active.Prime();
        Active.OptionsOf(pick, true, into);
        if (named) Active.OwnOptions(pick, false, into);
        return true;
    }

    /// <summary>A body's name for the head of its menu, and the line under it: what it is, and how far off its surface is.</summary>
    public static void Describe(MapPick pick, out string title, out string line)
    {
        title = line = "";
        if (Active == null || !pick.Valid) return;
        Active.Prime();
        string real = Active.NameOf(pick);
        title = Active.ShownName(pick);
        line = (title == real ? "" : real + "  ·  ") + Active.KindOf(pick);
        if (Active.haveShip && Active.PickAt(pick, out GalacticPosition at))
            line += "  ·  " + Distance(System.Math.Max(0.0, GalacticPosition.Distance(Active.shipAt, at) - SurfaceRadius(pick)));
    }

    static double SurfaceRadius(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Star: return pick.Star.Radius;
            case MapPickKind.Giant: return pick.Giant.Radius;
            case MapPickKind.Body: return BodyResolution.RadiusOfMass(pick.Body.Mass);
            case MapPickKind.Rock: return pick.Rock.Radius;
            case MapPickKind.Waypoint: return pick.WayRadius;
        }
        return 0.0;
    }

    /// <summary>Still there (an asteroid may be used up, or left behind, while its menu is up).</summary>
    public static bool StillThere(MapPick pick)
    {
        if (Active == null) return false;
        if (pick.Kind == MapPickKind.Waypoint) return true; // looked up again when a line is chosen
        return pick.Kind != MapPickKind.Rock || Active.PickAt(pick, out _);
    }

    /// <summary>Opens the map from the flight view on a thing: selected, and the view gliding to it. False (and it is said why) when the map can't open now.</summary>
    bool ShowThing(MapPick pick)
    {
        string why = OpenRefusal();
        if (why == null) { Open(); if (!open) why = "The map isn't ready yet"; }
        if (why != null) { Say(why); return false; }
        GatherLive();
        Waypoints.All(ways);
        checkSelection = false; // the selection is this one, wherever it is, not the one kept from the last time
        selected = asked = pick;
        lastClick = default;
        cam.GlideTo(PickAt(pick, out GalacticPosition at) ? at : pick.At);
        return true;
    }
}
