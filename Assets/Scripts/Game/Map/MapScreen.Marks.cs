using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The waypoints on the map itself: every HUD marker that is switched on has a mark in its colour and its name here, whatever its kind. What the map marks
/// anyway (stations, ships, stars in range...) only gets the name; the rest (comets, a job's rocks, the First Hour's rock, fields, the nearest planet and moon,
/// things beyond the scan range) gets a mark that can be pointed at and right-clicked. A waypoint of the player's on a thing selects that thing, and its name
/// is shown instead of the automatic one's.
/// </summary>
public sealed partial class MapScreen
{
    /// <summary>A comet or a job's rock that was selected and is further than this from where it last was is gone, and another one isn't it.</summary>
    const double SameMoverMetres = 2000.0;

    /// <summary>Every waypoint there is this frame, on or off (Waypoints.All): good for the frame only.</summary>
    readonly List<Waypoint> ways = new List<Waypoint>();
    /// <summary>What the player's waypoints stand on, looked up once each while the map is open.</summary>
    readonly Dictionary<int, MapPick> ownThings = new Dictionary<int, MapPick>();
    readonly List<GasGiant> giantFound = new List<GasGiant>();

    void GatherWaypoints()
    {
        Waypoints.All(ways);
        // What moves is looked for near where it last was.
        if (selected.Kind == MapPickKind.Waypoint && WaypointAt(selected, out GalacticPosition at)) selected.At = at;
        if (MenuOpen && menuPick.Kind == MapPickKind.Waypoint && WaypointAt(menuPick, out at)) menuPick.At = at;
    }

    /// <summary>Where a waypoint pick is now. Several can share a key (a job's rocks, the comets): then the one nearest to where the pick last was.</summary>
    bool WaypointAt(MapPick pick, out GalacticPosition at)
    {
        at = pick.At;
        if (pick.Way.Kind == WaypointKind.Player) return Waypoints.Own?.Find(pick.Way.Slot) != null;
        double best = pick.Way.Kind == WaypointKind.Comet || pick.Way.Kind == WaypointKind.Job ? SameMoverMetres : double.MaxValue;
        bool found = false;
        for (int i = 0; i < ways.Count; i++)
        {
            if (ways[i].Key != pick.Way) continue;
            double d = GalacticPosition.Distance(ways[i].ThingAt, pick.At);
            if (d > best) continue;
            best = d; at = ways[i].ThingAt; found = true;
        }
        return found;
    }

    // ------------------------------------------------------------------ what a waypoint selects

    static MapPick PickOfWaypoint(WaypointKey key, string name, GalacticPosition at, double radius) =>
        new MapPick { Kind = MapPickKind.Waypoint, Way = key, WayName = name, WayRadius = radius, At = at };

    /// <summary>What the map selects for a waypoint: its thing, or the waypoint itself when the map has nothing else to select there.</summary>
    MapPick PickFor(Waypoint w)
    {
        switch (w.Key.Kind)
        {
            case WaypointKind.Player: { PlayerWaypoint own = Waypoints.Own?.Find(w.Key.Slot); if (own != null) return PickOfOwn(own); break; }
            case WaypointKind.Station: if (w.Thing is Station station && station != null) return new MapPick { Kind = MapPickKind.Station, Station = station, At = w.At }; break;
            case WaypointKind.Ship: return new MapPick { Kind = MapPickKind.Vessel, VesselId = w.Key.Slot, VesselName = w.Name, At = w.At };
            case WaypointKind.Derelict: if (w.Thing is GeneratedDerelict wreck) return new MapPick { Kind = MapPickKind.Derelict, Wreck = wreck, At = w.At }; break;
            case WaypointKind.Star: if (w.Thing is Star star) return PickOfStar(star); break;
            case WaypointKind.Giant: if (w.Thing is GasGiant giant) return PickOfGiant(giant); break;
            case WaypointKind.Planet:
            case WaypointKind.Moon: return PickOfBody(w.Body);
            case WaypointKind.Field: if (w.Thing is GalaxyField field) return PickOfField(field); break;
        }
        return PickOfWaypoint(w.Key, w.Name, w.ThingAt, w.Radius);
    }

    static MapPick PickOfStar(Star s) => new MapPick { Kind = MapPickKind.Star, Star = s, At = s.Centre };
    static MapPick PickOfGiant(GasGiant g) => new MapPick { Kind = MapPickKind.Giant, Giant = g, At = g.Centre };
    static MapPick PickOfBody(GeneratedAsteroid b) => new MapPick { Kind = MapPickKind.Body, Body = b, BodyKind = BodySweep.KindOf(b), At = b.Position };

    /// <summary>What a waypoint of the player's stands on: the thing, when the map knows it, or the waypoint itself.</summary>
    MapPick PickOfOwn(PlayerWaypoint own)
    {
        if (own.Thing == WaypointKind.Station) // read again each time: a station is loaded and unloaded as ships pass
        {
            for (int i = 0; i < stations.Count; i++)
                if (stations[i] != null && Near(stationAt[i], own.At)) return new MapPick { Kind = MapPickKind.Station, Station = stations[i], At = stationAt[i] };
            if (EngineMark(out GalacticPosition engineAt) && Near(engineAt, own.At)) return new MapPick { Kind = MapPickKind.Engine, At = engineAt };
            for (int i = 0; i < genShown.Count; i++)
                if (Near(genShown[i].Position, own.At)) return new MapPick { Kind = MapPickKind.Station, Gen = genShown[i], At = genShown[i].Position };
        }
        else if (own.Thing == WaypointKind.Derelict)
        {
            for (int i = 0; i < derelictShown.Count; i++)
                if (Near(derelictShown[i].Position, own.At)) return new MapPick { Kind = MapPickKind.Derelict, Wreck = derelictShown[i], At = derelictShown[i].Position };
        }
        else if (own.Thing != WaypointKind.Job)
        {
            if (!ownThings.TryGetValue(own.Id, out MapPick pick)) ownThings[own.Id] = pick = LookUp(own);
            if (pick.Valid) return pick;
        }
        return PickOfWaypoint(own.Key, own.Name, own.At, own.Radius);
    }

    static bool Near(GalacticPosition a, GalacticPosition b) => GalacticPosition.Distance(a, b) <= PlayerWaypoints.SameSpot;

    /// <summary>Finds the star, giant, planet, moon or field at a waypoint's place: they follow from the galaxy seed, so one cell is enough to look in.</summary>
    MapPick LookUp(PlayerWaypoint own)
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        switch (own.Thing)
        {
            case WaypointKind.Star:
                Star star = Envelopes.Stars?.InCell(StarLayout.CellOf(own.At));
                return star != null && Near(star.Centre, own.At) ? PickOfStar(star) : default;
            case WaypointKind.Giant:
                giantFound.Clear();
                Envelopes.GasGiants?.GiantsNear(own.At, PlayerWaypoints.SameSpot, giantFound);
                for (int i = 0; i < giantFound.Count; i++) if (Near(giantFound[i].Centre, own.At)) return PickOfGiant(giantFound[i]);
                return default;
            case WaypointKind.Planet:
            case WaypointKind.Moon:
                if (streamer == null || streamer.BigBodies == null) return default;
                foreach (GeneratedAsteroid body in streamer.BigBodies.BodiesOfCell(GalaxyLayout.CellOf(own.At.Sector))) if (Near(body.Position, own.At)) return PickOfBody(body);
                return default;
            case WaypointKind.Field:
                if (streamer == null || streamer.Seed == 0) return default;
                GalaxyField field = GalaxyLayout.FieldOfCell(streamer.Seed, GalaxyLayout.CellOf(own.At.Sector));
                return field != null && Near(field.Centre, own.At) ? PickOfField(field) : default;
        }
        return default;
    }

    // ------------------------------------------------------------------ the player's waypoint of a pick

    /// <summary>What a pick is as something to put a waypoint on: its sort, place and radius. False for a ship.</summary>
    bool ThingOf(MapPick pick, out WaypointKind thing, out GalacticPosition at, out double radius)
    {
        thing = WaypointKind.Station; radius = 0.0;
        if (!PickAt(pick, out at)) return false;
        switch (pick.Kind)
        {
            case MapPickKind.Star: thing = WaypointKind.Star; radius = pick.Star.Radius; return true;
            case MapPickKind.Giant: thing = WaypointKind.Giant; radius = pick.Giant.Radius; return true;
            case MapPickKind.Body: thing = pick.BodyKind == MapBodyKind.Planet ? WaypointKind.Planet : WaypointKind.Moon; radius = BodyResolution.RadiusOfMass(pick.Body.Mass); return true;
            case MapPickKind.Field: thing = WaypointKind.Field; radius = pick.Field.Reach; return true;
            case MapPickKind.Derelict: thing = WaypointKind.Derelict; return true;
            case MapPickKind.Station:
            case MapPickKind.Engine: return true;
            case MapPickKind.Rock: thing = WaypointKind.Job; radius = pick.Rock.Radius; return true; // the sort for a rock
            case MapPickKind.Waypoint: thing = pick.Way.Kind; radius = pick.WayRadius; return thing != WaypointKind.Player;
        }
        return false;
    }

    /// <summary>The player's waypoint on a pick, or null.</summary>
    PlayerWaypoint OwnOf(MapPick pick, bool shownOnly = false)
    {
        PlayerWaypoints own = Waypoints.Own;
        if (own == null || own.Count == 0) return null;
        if (pick.Kind == MapPickKind.Waypoint && pick.Way.Kind == WaypointKind.Player)
        {
            PlayerWaypoint w = own.Find(pick.Way.Slot);
            return w != null && (w.Shown || !shownOnly) ? w : null;
        }
        return ThingOf(pick, out WaypointKind thing, out GalacticPosition at, out _) ? own.On(thing, at, shownOnly) : null;
    }

    /// <summary>A pick's name as the map says it: the player's, when a waypoint of theirs is on it and shown.</summary>
    string ShownName(MapPick pick)
    {
        PlayerWaypoint own = OwnOf(pick, true);
        return own != null ? own.Name : NameOf(pick);
    }

    static void OwnLabel(WaypointKind thing, GalacticPosition at, ref string name, ref Color colour)
    {
        PlayerWaypoint own = Waypoints.Own?.On(thing, at, true);
        if (own == null) return;
        name = own.Name; colour = Waypoints.ColourOf(own);
    }

    /// <summary>A switched-on waypoint is on this pick, so it stays selectable whatever the filters and the scan range hide.</summary>
    bool HasWaypoint(MapPick pick)
    {
        for (int i = 0; i < ways.Count; i++) if (ways[i].On && PickFor(ways[i]).Same(pick)) return true;
        return false;
    }

    // ------------------------------------------------------------------ marks, labels and pointing

    /// <summary>The map draws a mark for this pick by itself now.</summary>
    bool OnMap(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Station:
            case MapPickKind.Engine:
            case MapPickKind.Vessel: return true;
            case MapPickKind.Star: return showStars && InRange(pick.Star.Centre);
            case MapPickKind.Giant: return showGiants && InRange(pick.Giant.Centre, MapScanRules.GiantsKm(scanRangeKm, HasSystems));
            case MapPickKind.Field: return FieldsShown && FoundField(pick.Field);
            case MapPickKind.Derelict:
                for (int i = 0; i < derelictShown.Count; i++) if (derelictShown[i].Key == pick.Wreck.Key) return true;
                return false;
        }
        return false; // planets and moons are dots among thousands: theirs gets a ring
    }

    void AddWaypointMarks()
    {
        for (int i = 0; i < ways.Count; i++)
        {
            Waypoint w = ways[i];
            bool own = w.Key.Kind == WaypointKind.Player;
            if (own ? !w.On : !w.Drawable) continue;
            MapPick pick = PickFor(w);
            bool there = OnMap(pick);
            if (there && !own) continue;
            Vector3 at = Rel(w.ThingAt);
            Color32 colour = Px(w.Colour, 0.95f);
            if (there || pick.Kind == MapPickKind.Body) sprites.Sprite(at, there ? MarkerReach(pick) + 4f : 7f, MapBatch.SpriteRing, 0f, 0f, colour);
            else if (w.Key.Kind == WaypointKind.FirstHour) sprites.Sprite(at, 13f + 4f * Mathf.Sin(Time.unscaledTime * 5f), MapBatch.SpriteRing, 0f, 0f, colour); // it breathes: the one to look at
            else if (w.Key.Kind == WaypointKind.Job) sprites.Sprite(at, 4.5f, MapBatch.SpriteSquare, 0f, 0f, colour);
            else sprites.Sprite(at, 6f, MapBatch.SpriteDiamond, 0f, 0f, colour);
        }
    }

    void OfferWaypoints()
    {
        for (int i = 0; i < ways.Count; i++)
        {
            Waypoint w = ways[i];
            if (w.Key.Kind == WaypointKind.Station || w.Key.Kind == WaypointKind.Ship || (w.Key.Kind == WaypointKind.Player ? !w.On : !w.Drawable)) continue; // the first two are offered as themselves
            Offer(Rel(w.ThingAt), -0.5f, 6f, PickFor(w));
        }
    }

    /// <summary>The names, the player's first; one that would sit on another label is left out, and a job's rocks share one.</summary>
    void LabelWaypoints()
    {
        for (int pass = 0; pass < 2; pass++)
        {
            WaypointKey lastJob = default;
            for (int i = 0; i < ways.Count; i++)
            {
                Waypoint w = ways[i];
                bool own = w.Key.Kind == WaypointKind.Player;
                if (own != (pass == 0) || w.Key.Kind == WaypointKind.Station || (own ? !w.On : !w.Drawable)) continue; // a station's label is made with the stations
                if (w.Key.Kind == WaypointKind.Job && w.Key == lastJob) continue;
                if (!Project(Rel(w.ThingAt), out float sx, out float sy, out bool _) || !OnScreen(sx, sy) || Crowded(sx, sy)) continue;
                if (selected.Valid && PickFor(w).Same(selected)) continue; // it has its label already
                PlaceLabel(w.ListName ?? w.Name, sx, sy, new Vector2(14f, 0f), w.Colour);
                if (w.Key.Kind == WaypointKind.Job) lastJob = w.Key;
            }
        }
    }
}
