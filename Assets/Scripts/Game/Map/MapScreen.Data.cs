using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

/// <summary>The region map's data: the stars and links around the map centre, the planets and moons (swept a few cells a frame), and the live things (ship, vessels, stations).</summary>
public sealed partial class MapScreen
{
    /// <summary>Stars are looked up this far beyond the shown range, and again when the centre has moved a quarter of it, so the edge never pops.</summary>
    const double StarMarginMetres = 30000.0, StarRelookMetres = 25000.0;
    /// <summary>Planets and moons are swept again when the centre has moved this far (how far out: MapScanRules.BodiesKm).</summary>
    const double BodyRecentreMetres = 30000.0;
    /// <summary>While the map's centre moves faster than this (hyperdrive, warp, a fast pan), no new sweep starts: it would be stale before it
    /// finished, and each one makes a lot of garbage. The last finished one stays drawn; a new one starts once the centre slows.</summary>
    const double FastCentreMetresPerSecond = 2000.0;
    /// <summary>Cells the map's own planet layout keeps: a full 330 km sweep is about 56,000, and a recentre (30 km) adds a few thousand. Over the
    /// limit the layout drops only the cells farthest from the one asked for (down to 90 percent), not everything.</summary>
    const int BodyCacheCells = 70000;
    /// <summary>Milliseconds a frame may spend sweeping cells.</summary>
    const double BodyBudgetMs = 2.5;
    /// <summary>Milliseconds a frame may spend searching for stations.</summary>
    const double StationBudgetMs = 2.5;
    const int CellsPerStep = 2;

    public struct VesselMark { public int Id; public string Name; public GalacticPosition At; }

    // Live things (rebuilt every frame from the game).
    bool haveShip;
    GalacticPosition shipAt;
    readonly List<VesselMark> vessels = new List<VesselMark>();
    readonly List<Station> stations = new List<Station>();
    readonly List<GalacticPosition> stationAt = new List<GalacticPosition>();

    // Generated stations (the layout's, within the scan range), minus any that are loaded as a live Station.
    List<GeneratedStation> genAll = new List<GeneratedStation>(), genNext = new List<GeneratedStation>();
    /// <summary>The station search going on (into genNext), or null. A big one takes several frames; the last finished list stays drawn meanwhile.</summary>
    StationLayout.Sweep genSweep;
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

    // Gas giants.
    readonly List<GasGiant> giants = new List<GasGiant>();
    GalacticPosition giantsAt;
    double giantsRange;
    bool giantsStale = true;
    GasGiantLayout giantLayout;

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
        /// <summary>The galaxy has solar systems: a few hundred bodies at the most, so their dots can stand out.</summary>
        public bool Few;
        /// <summary>The filterStamp the batch was built for, and how many of the bodies pass the filters (the batch holds only those).</summary>
        public int Stamp, Visible;

        public void Add(GeneratedAsteroid body, MapScreen owner)
        {
            MapBodyKind kind = BodySweep.KindOf(body);
            Vector3 rel = MapScreen.ToKm(body.Position - Centre);
            if (List.Count == Rel.Length) System.Array.Resize(ref Rel, Rel.Length * 2);
            Rel[List.Count] = rel;
            List.Add(body);
            Kinds.Add(kind);
            Dirty = true;
            if (!owner.BodyVisible(kind, body.Mass)) return;
            AddSprite(kind, rel);
        }

        void AddSprite(MapBodyKind kind, Vector3 rel)
        {
            MapScreen.DotStyle(kind, out float radius, out Color colour, out float alpha);
            if (Few) { radius *= kind == MapBodyKind.Planet ? 2.4f : 1.9f; alpha = kind == MapBodyKind.Planet ? 0.95f : 0.6f; }
            Batch.Sprite(rel, radius + 1f, MapBatch.SpriteDot, radius / (radius + 1f), 0f, MapBatch.Pack(colour, alpha));
            Visible++;
        }

        /// <summary>Builds the batch again from the bodies swept so far, for the current filters.</summary>
        public void Rebuild(MapScreen owner)
        {
            Batch.Clear();
            Visible = 0;
            Stamp = owner.filterStamp;
            for (int i = 0; i < List.Count; i++)
                if (owner.BodyVisible(Kinds[i], List[i].Mass)) AddSprite(Kinds[i], Rel[i]);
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
    GalacticPosition sweepSpeedFrom;
    float sweepSpeedAt;
    double centreSpeed;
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
            if (s == null || (s is EngineSite && FirstHourRunner.HidesEngine)) continue;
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
            case MapPickKind.Giant: at = pick.Giant.Centre; return true;
            case MapPickKind.Body: at = pick.Body.Position; return true;
            case MapPickKind.Station:
                if (pick.Gen != null) { at = pick.Gen.Position; return true; }
                for (int i = 0; i < stations.Count; i++) if (stations[i] == pick.Station) { at = stationAt[i]; return true; }
                return false;
            case MapPickKind.Ship: at = shipAt; return haveShip;
            case MapPickKind.Derelict: at = pick.Wreck.Position; return true;
            case MapPickKind.Field: at = pick.Field.Centre; return true;
            case MapPickKind.Engine: return EngineMark(out at);
            case MapPickKind.Waypoint: return WaypointAt(pick, out at);
            case MapPickKind.Rock: return AsteroidStreamer.Active != null && AsteroidStreamer.Active.TryGetBodyMarker(pick.Rock.Id, out at, out _);
            case MapPickKind.Vessel:
                for (int i = 0; i < vessels.Count; i++) if (vessels[i].Id == pick.VesselId) { at = vessels[i].At; return true; }
                return false;
        }
        return false;
    }

    /// <summary>Where the Celestial Engine's site is, while it is too far away to be a live station (then it is in the list of stations).</summary>
    static bool EngineMark(out GalacticPosition at)
    {
        EngineRunner engine = EngineRunner.Active;
        at = engine != null ? engine.SiteAt : default;
        return engine != null && engine.PlanetKnown && engine.Site == null && !FirstHourRunner.HidesEngine;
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
        if (layout == null) { genAll.Clear(); genShown.Clear(); genSweep = null; genLayout = null; genStale = true; return; }
        double range = MapScanRules.StationsKm(scanRangeKm) * 1000.0 + StarMarginMetres;
        if (genStale || layout != genLayout || range != genRange || GalacticPosition.Distance(genAt, cam.Centre) > StarRelookMetres)
        {
            if (layout != genLayout) genAll.Clear(); // another galaxy's
            genLayout = layout;
            genRange = range;
            genAt = cam.Centre;
            genStale = false;
            genSweep = new StationLayout.Sweep(layout, cam.Centre, range, genNext);
        }
        if (genSweep != null)
        {
            var watch = Stopwatch.StartNew();
            while (!genSweep.Step(1) && watch.Elapsed.TotalMilliseconds < StationBudgetMs) { }
            if (genSweep.Done) { (genAll, genNext) = (genNext, genAll); genSweep = null; }
        }
        // The first search shows as it fills in.
        List<GeneratedStation> known = genSweep != null && genAll.Count == 0 ? genNext : genAll;
        // A station that is loaded is drawn as the live one; the rest only while inside the scan range.
        genShown.Clear();
        double shown = MapScanRules.StationsKm(scanRangeKm) * 1000.0;
        for (int i = 0; i < known.Count; i++)
        {
            GeneratedStation g = known[i];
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

    int starsVersion;

    void RefreshStars()
    {
        StarLayout layout = Envelopes.Stars;
        if (layout == null) return;
        double range = scanRangeKm * 1000.0 + StarMarginMetres;
        if (starsStale || layout != starLayout || layout.Version != starsVersion || range != starsRange || OtherSystem(starsAt) || GalacticPosition.Distance(starsAt, cam.Centre) > StarRelookMetres)
        {
            starLayout = layout;
            starsVersion = layout.Version;
            starsRange = range;
            starsAt = cam.Centre;
            starsStale = false;
            MapQuery.StarsWithin(layout, cam.Centre, range, stars, true);
            MapQuery.Links(stars, links, layout.HasSystems ? MapQuery.SystemLinkMaxLength : MapQuery.LinkMaxLength);
        }
    }

    // ------------------------------------------------------------------ gas giants

    void RefreshGiants()
    {
        GasGiantLayout layout = Envelopes.GasGiants;
        if (layout == null) { giants.Clear(); giantLayout = null; giantsStale = true; return; }
        double range = MapScanRules.GiantsKm(scanRangeKm, layout.HasSystems) * 1000.0 + StarMarginMetres;
        if (giantsStale || layout != giantLayout || range != giantsRange || OtherSystem(giantsAt) || GalacticPosition.Distance(giantsAt, cam.Centre) > StarRelookMetres)
        {
            giantLayout = layout;
            giantsRange = range;
            giantsAt = cam.Centre;
            giantsStale = false;
            giants.Clear();
            layout.GiantsNear(cam.Centre, range, giants);
            if (layout.HasSystems && starLayout != null) // the system the map is on, whole
                foreach (GasGiant g in SolarSystems.At(starLayout.Seed, cam.Centre).Giants) if (!giants.Contains(g)) giants.Add(g);
        }
    }

    /// <summary>The map colour of a gas giant's dot: its haze colour, a little brighter.</summary>
    static Color GiantColour(GasGiant g) => Color.Lerp(GasGiantView.MarkerColour(g), Color.white, 0.1f);

    // ------------------------------------------------------------------ planets and moons

    /// <summary>Whether a planet or moon passes the filters: its kind is on and its Mass is inside the range (an end of the slider at its limit is no limit).</summary>
    internal bool BodyVisible(MapBodyKind kind, double mass)
    {
        if (kind == MapBodyKind.Planet ? !showPlanets : !showMoons) return false;
        if (massLo <= MassLogMin && massHi >= MassLogMax) return true;
        float log = (float)System.Math.Log10(System.Math.Max(1.0, mass));
        return (massLo <= MassLogMin || log >= massLo - 0.001f) && (massHi >= MassLogMax || log <= massHi + 0.001f);
    }

    /// <summary>Applies the mass slider once the knob is let go (rebuilding tens of thousands of dots on every step of a drag would stutter).</summary>
    void ApplyMassFilter()
    {
        if (massSlider == null || massSlider.Dragging) return;
        if (Mathf.Approximately(massSlider.Low, massLo) && Mathf.Approximately(massSlider.High, massHi)) return;
        massLo = massSlider.Low; massHi = massSlider.High;
        MapPrefs.SaveMassRange(massLo, massHi);
        filterStamp++;
    }

    /// <summary>Drops the selection when its kind has just been filtered out, so no ring, label or pin is left on something hidden.</summary>
    /// <summary>True just after the map opens with something still selected from last time: checked once (see CheckKeptSelection).</summary>
    bool checkSelection;

    /// <summary>The selection kept from the last open is dropped when its thing is gone (a station or vessel that no longer exists) or lies outside the scan range around the new map centre.</summary>
    void CheckKeptSelection()
    {
        if (!checkSelection) return;
        checkSelection = false;
        if (!selected.Valid) return;
        bool gone = !PickAt(selected, out GalacticPosition at);
        if (!gone && selected.Kind != MapPickKind.Ship && selected.Kind != MapPickKind.Vessel && selected.Kind != MapPickKind.Station && selected.Kind != MapPickKind.Engine
            && selected.Kind != MapPickKind.Waypoint && !HasWaypoint(selected))
            gone = !InRange(at);
        if (gone) selected = default;
    }

    void DropFilteredSelection()
    {
        if (!selected.Valid) return;
        bool hidden = (selected.Kind == MapPickKind.Star && !showStars) || (selected.Kind == MapPickKind.Giant && !showGiants)
            || (selected.Kind == MapPickKind.Body && !BodyVisible(selected.BodyKind, selected.Body.Mass));
        if (hidden && !HasWaypoint(selected) && !selected.Same(asked)) { selected = default; lastClick = default; }
    }

    void SweepBodies()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || streamer.Seed == 0) return;
        if (bodyLayout == null || bodySeed != streamer.Seed)
        {
            DisposeBodies();
            bodySeed = streamer.Seed;
            bodyLayout = new BigBodyLayout(bodySeed, BodyCacheCells);
            sweep = new BodySweep(bodyLayout);
        }

        double wantRange = MapScanRules.BodiesKm(scanRangeKm, HasSystems) * 1000.0;
        GalacticPosition centre = cam.Centre;
        // How fast the centre moves, from galactic positions (not Unity ones), smoothed a little over frames.
        float now = Time.unscaledTime;
        if (sweepSpeedAt > 0f && now > sweepSpeedAt)
            centreSpeed = centreSpeed * 0.7 + 0.3 * GalacticPosition.Distance(centre, sweepSpeedFrom) / (now - sweepSpeedAt);
        sweepSpeedFrom = centre;
        sweepSpeedAt = now;
        if (centreSpeed > FastCentreMetresPerSecond && shown != null) return;
        if (building != null && (GalacticPosition.Distance(building.Centre, centre) > BodyRecentreMetres || building.RangeMetres != wantRange || OtherSystem(building.Centre)))
        {
            building.Destroy();
            building = null;
        }
        // A filter change rebuilds the shown dots from the swept list (before the early return below: a finished sweep has nothing stale).
        if (shown != null && shown.Stamp != filterStamp) { shown.Rebuild(this); shown.Batch.Upload(); shown.Dirty = false; }
        if (building == null)
        {
            bool stale = shown == null || shown.RangeMetres != wantRange || OtherSystem(shown.Centre) || GalacticPosition.Distance(shown.Centre, centre) > BodyRecentreMetres;
            if (!stale) return;
            building = new BodySet { Few = bodyLayout.HasSystems, Centre = centre, RangeMetres = wantRange, Stamp = filterStamp };
            // Sized like the last set, so tens of thousands of bodies don't grow the lists by doubling (each doubling is a big new array).
            int expect = shown != null ? shown.List.Count : 0;
            if (expect > building.List.Capacity)
            {
                building.List.Capacity = expect;
                building.Kinds.Capacity = expect;
                if (expect > building.Rel.Length) building.Rel = new Vector3[expect];
            }
            sweep.Restart(centre, wantRange);
            sweepDone = false;
        }

        if (building != null && building.Stamp != filterStamp) building.Rebuild(this);

        var watch = Stopwatch.StartNew();
        while (!sweepDone && watch.Elapsed.TotalMilliseconds < BodyBudgetMs)
        {
            sweepTemp.Clear();
            sweepDone = sweep.Step(CellsPerStep, sweepTemp);
            for (int i = 0; i < sweepTemp.Count; i++) building.Add(sweepTemp[i], this);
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
        genAll.Clear(); genNext.Clear(); genShown.Clear(); genSweep = null; genLayout = null; genStale = true;
        vessels.Clear(); stations.Clear(); stationAt.Clear();
        DisposeFields();
        ways.Clear();
        ownThings.Clear();
    }
}
