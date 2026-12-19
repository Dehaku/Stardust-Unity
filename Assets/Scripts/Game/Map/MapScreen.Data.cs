using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

/// <summary>The region map's data: the stars and links around the map centre, the planets and moons (swept a few cells a frame), and the live things (ship, vessels, stations).</summary>
public sealed partial class MapScreen
{
    /// <summary>Stars are looked up this far beyond the shown range, and again when the centre has moved a quarter of it, so the edge never pops.</summary>
    const double StarMarginMetres = 30000.0, StarRelookMetres = 25000.0;
    /// <summary>Planets and moons are swept out to the scan range, but no further than this (thousands of dots sit in 330 km), and swept again when the centre has moved this far.</summary>
    const float BodyRangeKm = 330f;
    const double BodyRecentreMetres = 30000.0;
    /// <summary>Milliseconds a frame may spend sweeping cells.</summary>
    const double BodyBudgetMs = 2.5;
    const int CellsPerStep = 2;

    public struct VesselMark { public int Id; public string Name; public GalacticPosition At; }

    // Live things (rebuilt every frame from the game).
    bool haveShip;
    GalacticPosition shipAt;
    readonly List<VesselMark> vessels = new List<VesselMark>();
    readonly List<Station> stations = new List<Station>();
    readonly List<GalacticPosition> stationAt = new List<GalacticPosition>();

    // Generated stations (the layout's, within the scan range), minus any that are loaded as a live Station.
    readonly List<GeneratedStation> genAll = new List<GeneratedStation>();
    readonly List<GeneratedStation> genShown = new List<GeneratedStation>();
    StationLayout genLayout;
    // Derelict ships the player has seen or scanned, within the scan range (the streamer keeps the full list).
    readonly List<GeneratedDerelict> derelictShown = new List<GeneratedDerelict>();
    /// <summary>The marker colour of an Exchange station on the map and the HUD (green).</summary>
    public static readonly Color ExchangeColour = new Color(0.45f, 1f, 0.55f);
    GalacticPosition genAt;
    double genRange;
    bool genStale = true;

    // Stars.
    readonly List<Star> stars = new List<Star>();
    readonly List<(int a, int b)> links = new List<(int a, int b)>();
    GalacticPosition starsAt;
    double starsRange;
    bool starsStale = true;
    StarLayout starLayout;

    // Planets and moons.
    sealed class BodySet
    {
        public GalacticPosition Centre;
        public double RangeMetres;
        public readonly List<GeneratedAsteroid> List = new List<GeneratedAsteroid>();
        public readonly List<MapBodyKind> Kinds = new List<MapBodyKind>();
        public Vector3[] Rel = new Vector3[1024];
        public readonly MapBatch Batch = new MapBatch("Map bodies", true);
        public bool Dirty;

        public void Add(GeneratedAsteroid body)
        {
            MapBodyKind kind = BodySweep.KindOf(body);
            Vector3 rel = MapScreen.ToKm(body.Position - Centre);
            if (List.Count == Rel.Length) System.Array.Resize(ref Rel, Rel.Length * 2);
            Rel[List.Count] = rel;
            List.Add(body);
            Kinds.Add(kind);
            MapScreen.DotStyle(kind, out float radius, out Color colour, out float alpha);
            Batch.Sprite(rel, radius + 1f, MapBatch.SpriteDot, radius / (radius + 1f), 0f, MapBatch.Pack(colour, alpha));
            Dirty = true;
        }

        public void Destroy() => Batch.Destroy();
    }

    BigBodyLayout bodyLayout;
    long bodySeed;
    BodySweep sweep;
    BodySet shown, building;
    bool sweepDone;
    readonly List<GeneratedAsteroid> sweepTemp = new List<GeneratedAsteroid>();
    public float BodyProgress => building != null && sweep != null && sweep.CellsTotal > 0 ? (float)sweep.CellsDone / sweep.CellsTotal : 1f;
    public int BodyCount => shown != null ? shown.List.Count : (building != null ? building.List.Count : 0);

    public static Vector3 ToKm(Double3 metres) => new Vector3((float)(metres.X * 0.001), (float)(metres.Y * 0.001), (float)(metres.Z * 0.001));

    /// <summary>Radius in pixels, colour and opacity of a planet or moon dot.</summary>
    public static void DotStyle(MapBodyKind kind, out float radius, out Color colour, out float alpha)
    {
        switch (kind)
        {
            case MapBodyKind.GasGiant: radius = 2.2f; colour = new Color(0.827f, 0.604f, 0.384f); alpha = 0.9f; break; // #d39a62
            // Tens of thousands of these fill the map, so they stay faint: the stars must still read through them.
            case MapBodyKind.Planet: radius = 0.9f; colour = new Color(0.6f, 0.78f, 1f); alpha = 0.3f; break;
            default: radius = 0.55f; colour = new Color(0.72f, 0.74f, 0.8f); alpha = 0.14f; break;
        }
    }

    // ------------------------------------------------------------------ live things

    bool TryShipAt(out GalacticPosition at)
    {
        Ship ship = Pilot.Ship;
        if (ship != null && ship.Body != null) { at = WorldOrigin.ToGalactic(ship.Body.worldCenterOfMass); return true; }
        at = GalacticPosition.Zero;
        return false;
    }

    void GatherLive()
    {
        haveShip = TryShipAt(out shipAt);
        stations.Clear(); stationAt.Clear();
        foreach (Station s in Station.All)
        {
            if (s == null) continue;
            stations.Add(s);
            stationAt.Add(WorldOrigin.ToGalactic(s.MarkerPosition));
        }
        vessels.Clear();
        FleetManager fleet = FleetManager.Active;
        if (fleet != null)
        {
            int piloted = fleet.Roster.PilotedId;
            foreach (VesselRecord r in fleet.Roster.Vessels)
            {
                if (r == null || r.Id == piloted) continue;
                Ship live = fleet.LiveShip(r.Id);
                GalacticPosition at = live != null && live.Body != null ? WorldOrigin.ToGalactic(live.Body.worldCenterOfMass) : r.Position;
                vessels.Add(new VesselMark { Id = r.Id, Name = r.Name, At = at });
            }
        }
    }

    /// <summary>Where a pick is now (stations, the ship and vessels are read again every frame). False when it is gone.</summary>
    bool PickAt(MapPick pick, out GalacticPosition at)
    {
        at = pick.At;
        switch (pick.Kind)
        {
            case MapPickKind.Star: at = pick.Star.Centre; return true;
            case MapPickKind.Body: at = pick.Body.Position; return true;
            case MapPickKind.Station:
                if (pick.Gen != null) { at = pick.Gen.Position; return true; }
                for (int i = 0; i < stations.Count; i++) if (stations[i] == pick.Station) { at = stationAt[i]; return true; }
                return false;
            case MapPickKind.Ship: at = shipAt; return haveShip;
            case MapPickKind.Derelict: at = pick.Wreck.Position; return true;
            case MapPickKind.Vessel:
                for (int i = 0; i < vessels.Count; i++) if (vessels[i].Id == pick.VesselId) { at = vessels[i].At; return true; }
                return false;
        }
        return false;
    }

    // ------------------------------------------------------------------ generated stations

    static bool IsLive(IReadOnlyList<Station> live, long generatedId)
    {
        for (int i = 0; i < live.Count; i++) if (live[i].GeneratedId == generatedId) return true;
        return false;
    }

    void RefreshGenStations()
    {
        StationLayout layout = StationStreamer.Layout;
        if (layout == null) { genAll.Clear(); genShown.Clear(); genLayout = null; genStale = true; return; }
        double range = scanRangeKm * 1000.0 + StarMarginMetres;
        if (genStale || layout != genLayout || range != genRange || GalacticPosition.Distance(genAt, cam.Centre) > StarRelookMetres)
        {
            genLayout = layout;
            genRange = range;
            genAt = cam.Centre;
            genStale = false;
            layout.WithinAll(cam.Centre, range, genAll);
        }
        // A station that is loaded is drawn as the live one; the rest only while inside the scan range.
        genShown.Clear();
        double shown = scanRangeKm * 1000.0;
        for (int i = 0; i < genAll.Count; i++)
        {
            GeneratedStation g = genAll[i];
            if (IsLive(stations, g.Id) || GalacticPosition.Distance(g.Position, cam.Centre) > shown) continue;
            genShown.Add(g);
        }
    }

    /// <summary>Whether the player has emptied a derelict (it is drawn dim then).</summary>
    static bool DerelictLooted(GeneratedDerelict d) => Player.Active != null && Player.Active.State != null && Player.Active.State.Stations.DerelictLooted(d.Key);

    /// <summary>Fills the shown derelicts: the seen and scanned ones within the scan range of the map's centre.</summary>
    void RefreshDerelicts()
    {
        derelictShown.Clear();
        double shown = scanRangeKm * 1000.0;
        foreach (GeneratedDerelict d in DerelictStreamer.Seen)
            if (GalacticPosition.Distance(d.Position, cam.Centre) <= shown) derelictShown.Add(d);
    }

    /// <summary>The colour of a generated station's marker: the same as the station prefabs' (Trade cyan, Cargo amber, Quest violet, Exchange green).</summary>
    public static Color RoleColour(StationRole role) =>
        role == StationRole.Exchange ? ExchangeColour : role == StationRole.Cargo ? new Color(1f, 0.74f, 0.28f) : role == StationRole.Quest ? new Color(0.82f, 0.58f, 1f) : new Color(0.5f, 0.89f, 1f);

    // ------------------------------------------------------------------ stars

    void RefreshStars()
    {
        StarLayout layout = Envelopes.Stars;
        if (layout == null) return;
        double range = scanRangeKm * 1000.0 + StarMarginMetres;
        if (starsStale || layout != starLayout || range != starsRange || GalacticPosition.Distance(starsAt, cam.Centre) > StarRelookMetres)
        {
            starLayout = layout;
            starsRange = range;
            starsAt = cam.Centre;
            starsStale = false;
            MapQuery.StarsWithin(layout, cam.Centre, range, stars);
            MapQuery.Links(stars, links);
        }
    }

    // ------------------------------------------------------------------ planets and moons

    void SweepBodies()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || streamer.Seed == 0) return;
        if (bodyLayout == null || bodySeed != streamer.Seed)
        {
            DisposeBodies();
            bodySeed = streamer.Seed;
            bodyLayout = new BigBodyLayout(bodySeed);
            sweep = new BodySweep(bodyLayout);
        }

        double wantRange = Mathf.Min(scanRangeKm, BodyRangeKm) * 1000.0;
        GalacticPosition centre = cam.Centre;
        if (building != null && (GalacticPosition.Distance(building.Centre, centre) > BodyRecentreMetres || building.RangeMetres != wantRange))
        {
            building.Destroy();
            building = null;
        }
        if (building == null)
        {
            bool stale = shown == null || shown.RangeMetres != wantRange || GalacticPosition.Distance(shown.Centre, centre) > BodyRecentreMetres;
            if (!stale) return;
            building = new BodySet { Centre = centre, RangeMetres = wantRange };
            sweep.Restart(centre, wantRange);
            sweepDone = false;
        }

        var watch = Stopwatch.StartNew();
        while (!sweepDone && watch.Elapsed.TotalMilliseconds < BodyBudgetMs)
        {
            sweepTemp.Clear();
            sweepDone = sweep.Step(CellsPerStep, sweepTemp);
            for (int i = 0; i < sweepTemp.Count; i++) building.Add(sweepTemp[i]);
        }
        if (sweepDone)
        {
            building.Batch.Upload();
            building.Dirty = false;
            shown?.Destroy();
            shown = building;
            building = null;
        }
        else if (shown == null && building.Dirty && Time.frameCount % 2 == 0)
        {
            // The first sweep shows as it fills in.
            building.Batch.Upload();
            building.Dirty = false;
        }
    }

    /// <summary>The set that is drawn: the finished one, or the first while it is still filling in.</summary>
    BodySet DrawnBodies => shown ?? building;

    void DisposeBodies()
    {
        shown?.Destroy(); shown = null;
        building?.Destroy(); building = null;
        sweep = null;
        bodyLayout?.Trim();
        bodyLayout = null;
    }

    /// <summary>Lets go of everything the map built while open (the body cells are cached by the layout; Trim drops them).</summary>
    void DisposeData()
    {
        DisposeBodies();
        stars.Clear(); links.Clear();
        starLayout = null;
        starsStale = true;
        genAll.Clear(); genShown.Clear(); genLayout = null; genStale = true;
        vessels.Clear(); stations.Clear(); stationAt.Clear();
    }
}
