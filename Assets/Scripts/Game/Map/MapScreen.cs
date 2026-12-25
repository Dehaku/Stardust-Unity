using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>What the pointer is on, or what is selected, on the region map.</summary>
public enum MapPickKind { None, Star, Body, Station, Ship, Vessel, Derelict, Giant, Field, Engine, Waypoint, Rock }

/// <summary>One thing on the map: a star, a planet or moon, a station, the player's ship or a fleet vessel. Stars and bodies are data (their position never changes), the rest are looked up again each frame.</summary>
public struct MapPick
{
    public MapPickKind Kind;
    public Star Star;
    /// <summary>A gas giant (Kind Giant).</summary>
    public GasGiant Giant;
    /// <summary>An asteroid field the Observatory found (Kind Field).</summary>
    public GalaxyField Field;
    public GeneratedAsteroid Body;
    /// <summary>A generated station that is not loaded (Kind Station with no Station).</summary>
    public GeneratedStation Gen;
    public MapBodyKind BodyKind;
    public Station Station;
    /// <summary>A derelict ship the player has seen or scanned (Kind Derelict).</summary>
    public GeneratedDerelict Wreck;
    public int VesselId;
    public string VesselName;
    /// <summary>A waypoint on something the map can't select itself: a comet, a job's rock, or a place of the player's (Kind Waypoint). Its key, name and radius.</summary>
    public WaypointKey Way;
    public string WayName;
    public double WayRadius;
    /// <summary>An asteroid pointed at in the flight view (Kind Rock): the map doesn't draw those, but it can go to one.</summary>
    public RockFacts Rock;
    /// <summary>Where it was last seen (the truth for Star and Body).</summary>
    public GalacticPosition At;

    public bool Valid => Kind != MapPickKind.None;

    public bool Same(MapPick o)
    {
        if (Kind != o.Kind) return false;
        switch (Kind)
        {
            case MapPickKind.Star: return Star == o.Star;
            case MapPickKind.Giant: return Giant == o.Giant;
            case MapPickKind.Body: return Body.Id == o.Body.Id;
            case MapPickKind.Waypoint: return Way == o.Way && (Way.Kind == WaypointKind.Player || GalacticPosition.Distance(At, o.At) < 8.0); // a job has several rocks
            case MapPickKind.Rock: return Rock != null && o.Rock != null && Rock.Id == o.Rock.Id;
            case MapPickKind.Field: return Field != null && o.Field != null && Field.Cell == o.Field.Cell;
            case MapPickKind.Station: return Station == o.Station && (Gen == null ? o.Gen == null : o.Gen != null && Gen.Id == o.Gen.Id);
            case MapPickKind.Vessel: return VesselId == o.VesselId;
            case MapPickKind.Derelict: return Wreck != null && o.Wreck != null && Wreck.Key == o.Wreck.Key;
            default: return true;
        }
    }
}

/// <summary>
/// The in-game region map (M): a full-screen view of the stars (sized by their real radius), every planet and moon in range as tiny dots, stations, the
/// ship the player flies, the fleet's vessels and the trail the ship has left, with grids, rulers, star links, a gizmo, edge pins, a hover cube and card,
/// and a panel with the selected thing, Align, and the map's toggles. You fly the map itself (WASD across, Q/E along, Shift faster, drag to orbit, wheel to
/// zoom, double-click to glide, F to centre, H back to the ship). The game keeps running underneath; while the map is open the Ship action maps are off
/// (ShipControls.MapBlock), so the ship gets no key input and flight assist holds it, and the map reads its own exempt copy of the Map action map.
///
/// Floating origin (CLAUDE.md): the map keeps only a MapCamera (a GalacticPosition and an orientation) and a selection of stars/bodies (data). Everything
/// drawn is worked out every frame from galactic positions in MAP SPACE (km from the map centre) and drawn by the map's own camera, whose pose is set every
/// LateUpdate, so an origin shift moves nothing. Created at run time by the streamer (MapScreen.Ensure); partial files: Data, Pick, Draw, Ui, Marks (the waypoints' marks), Waypoints (their drawer), Menu, Flight (the same menu in the flight view), Observatory.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(950)]
public sealed partial class MapScreen : MonoBehaviour
{
    public static MapScreen Active { get; private set; }
    public static bool IsOpen => Active != null && Active.open;

    public static MapScreen Ensure(GameObject host) => host.TryGetComponent(out MapScreen own) ? own : host.AddComponent<MapScreen>();

    const float PickPixels = 14f;
    const float DoubleClickSeconds = 0.35f;
    const float OrbitDegreesPerPixel = 0.2f;
    const float RollDegreesPerSecond = 70f;

    bool open;
    readonly MapCamera cam = new MapCamera();
    MapRenderer renderer;

    // Input: an exempt copy of the Hud map (the M key) and one of the Map map (everything while open).
    ShipControls hudKeys, mapKeys;
    InputAction aMap, aFly, aDepth, aFast, aRoll, aLook, aOrbitRight, aOrbitMiddle, aZoom, aSelect, aPoint, aCentre, aHome, aAlign, aClose;
    bool dragging;
    float lastClickTime = float.NegativeInfinity;
    MapPick lastClick;

    // The game's own camera and HUD, put aside while the map covers them.
    Camera mainCamera;
    int savedMask;
    CameraClearFlags savedClear;
    Color savedBackground;
    // Screen overlays under the map's own (the HUD, fleet markers, part panels) hidden while it is open; windows above (Fleet, Crafting) stay.
    const int HideBelowOrder = 15;
    readonly List<Canvas> hiddenCanvases = new List<Canvas>();
    bool oriented, zoomLoaded;

    // What the map shows.
    bool showLinks = true, showOrbits = true, showCube;
    readonly bool[] showGrid = { true, false, false }; // x-z, x-y, z-y
    /// <summary>The scan range in km (stars, bodies, generated stations), as MapScanRules allows. Zoom, range and toggles are remembered (MapPrefs).</summary>
    float scanRangeKm = MapScanRules.DefaultOldKm;
    /// <summary>The first zoom in such a galaxy: frames the system.</summary>
    const double FirstSystemZoom = 520000.0;
    MapPick hovered, selected;
    // Filters: which kinds show, and the Mass range (log10 of Mass, MassLogMin..MassLogMax; an end at its limit is no limit). The mass filter applies to planets and
    // moons only: stars and gas giants have no Mass of their own in the game's data, so it never hides them.
    bool showStars = true, showGiants = true, showPlanets = true, showMoons = true;
    public const float MassLogMin = 5f, MassLogMax = 11f; // moons start at 100,000 Mass, planets end at 100 billion
    float massLo = MassLogMin, massHi = MassLogMax;
    /// <summary>Raised whenever a filter changes, so the planet and moon batch is rebuilt from the sweep's list.</summary>
    int filterStamp;

    void OnEnable()
    {
        Active = this;
        LoadPrefs();
    }

    void LoadPrefs()
    {
        showLinks = MapPrefs.LoadLinks(true);
        showOrbits = MapPrefs.LoadOrbits(true);
        showGrid[0] = MapPrefs.LoadGrid(0, true);
        showGrid[1] = MapPrefs.LoadGrid(1, false);
        showGrid[2] = MapPrefs.LoadGrid(2, false);
        showCube = MapPrefs.LoadCube(false);
        drawerOut = MapPrefs.LoadDrawer();
        showStars = MapPrefs.LoadShow("Stars", true);
        showGiants = MapPrefs.LoadShow("Giants", true);
        showPlanets = MapPrefs.LoadShow("Planets", true);
        showMoons = MapPrefs.LoadShow("Moons", true);
        MapPrefs.LoadMassRange(MassLogMin, MassLogMax, out massLo, out massHi);
        massLo = Mathf.Clamp(massLo, MassLogMin, MassLogMax);
        massHi = Mathf.Clamp(Mathf.Max(massHi, massLo), MassLogMin, MassLogMax);
        filterStamp++;
    }

    void OnDisable()
    {
        if (open) Close();
        if (Active == this) Active = null;
        hudKeys?.Dispose(); hudKeys = null;
        mapKeys?.Dispose(); mapKeys = null;
        aMap = null;
    }

    void OnDestroy()
    {
        renderer?.Destroy();
        lines?.Destroy(); sprites?.Destroy();
        DisposeData();
    }

    void EnsureInput()
    {
        if (aMap != null) return;
        InputActionAsset source = Pilot.Controls != null ? Pilot.Controls.Source : null;
        if (source == null) return;
        hudKeys = new ShipControls(source, "Hud", true);
        aMap = hudKeys.FindAction("Map");
        hudKeys.Enable();
        mapKeys = new ShipControls(source, "Map", true);
        aFly = mapKeys.FindAction("Fly"); aDepth = mapKeys.FindAction("Depth"); aFast = mapKeys.FindAction("Fast"); aRoll = mapKeys.FindAction("RollKey");
        aLook = mapKeys.FindAction("Look"); aOrbitRight = mapKeys.FindAction("OrbitRight"); aOrbitMiddle = mapKeys.FindAction("OrbitMiddle");
        aZoom = mapKeys.FindAction("Zoom"); aSelect = mapKeys.FindAction("Select"); aPoint = mapKeys.FindAction("Point");
        aCentre = mapKeys.FindAction("Centre"); aHome = mapKeys.FindAction("Home"); aAlign = mapKeys.FindAction("Align"); aClose = mapKeys.FindAction("Close");
        if (aFly == null || aClose == null || aPoint == null || aSelect == null) { aMap = null; hudKeys.Dispose(); hudKeys = null; mapKeys.Dispose(); mapKeys = null; }
    }

    static bool TypingInField()
    {
        EventSystem es = EventSystem.current;
        if (es == null || es.currentSelectedGameObject == null) return false;
        return es.currentSelectedGameObject.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    /// <summary>Why the map can't open now (null when it can).</summary>
    static string OpenRefusal()
    {
        if (Envelopes.Stars == null) return "The galaxy isn't ready yet";
        Ship ship = Pilot.Ship;
        if (ship != null && ship.Build != null && ship.Build.Active) return "Leave build mode first";
        return null;
    }

    void Update()
    {
        EnsureInput();
        if (aMap == null) return;
        bool dialog = ConfirmDialog.UsesEscape; // a waypoint's name is being typed over the map: its keys are for the name
        bool toggle = aMap.WasPressedThisFrame() && !dialog && !TypingInField();
        if (!open)
        {
            if (toggle && OpenRefusal() == null) Open();
            return;
        }
        if (dialog) { dragging = false; cam.Step(Time.unscaledDeltaTime); return; }
        if (aClose.WasPressedThisFrame() && MenuOpen) { CloseMenu(); return; } // Escape closes the menu first
        if (toggle || aClose.WasPressedThisFrame()) { Close(); return; }
        ReadInput();
    }

    void LateUpdate()
    {
        if (!open) return;
        if (Envelopes.Stars == null) { Close(); return; }
        Frame();
    }

    static bool HasSystems => Envelopes.Stars != null && Envelopes.Stars.HasSystems;

    /// <summary>The kind of galaxy the scan slider was last fitted to.</summary>
    bool? fittedSystems;

    /// <summary>Each time the map opens: the scan slider's ends for this galaxy, and the range remembered for its kind.</summary>
    void FitScanRange()
    {
        bool systems = HasSystems;
        if (fittedSystems == systems) return;
        fittedSystems = systems;
        if (scanSlider != null) scanSlider.SetRange(MapScanRules.LeastKm, MapScanRules.MostKm(systems));
        SetRange(MapPrefs.LoadRange(systems));
    }

    /// <summary>A place the map shows: within the scan range (or less, for what is not looked for so far) of its centre, or in the solar system the centre is in.</summary>
    bool InRange(GalacticPosition at) => InRange(at, scanRangeKm);
    bool InRange(GalacticPosition at, float km) => MapScanRules.Shows(at, cam.Centre, km * 1000.0, HasSystems);

    /// <summary>The map's centre is in another solar system than this place: what was gathered from there lacks the one it is in now.</summary>
    bool OtherSystem(GalacticPosition from) => HasSystems && SolarSystems.CellOf(from) != SolarSystems.CellOf(cam.Centre);

    // ------------------------------------------------------------------ open and close

    public void Open()
    {
        if (open || mapKeys == null) return;
        open = true;
        renderer ??= new MapRenderer(transform);
        BuildUi();
        FitScanRange();

        GalacticPosition at;
        if (!TryShipAt(out at)) at = FocusAt();
        cam.Centre = at;
        if (!zoomLoaded) { cam.Distance = MapPrefs.LoadZoom(HasSystems ? FirstSystemZoom : MapPrefs.FirstZoom); zoomLoaded = true; } // later opens keep the zoom they closed with
        // The first time, look in from above and to one side so all three grids read as planes; later opens keep the last view.
        if (!oriented) { cam.Look(new Double3(-0.42, -0.45, 0.79), new Double3(0, 1, 0)); oriented = true; }
        hovered = default; lastClick = default; checkSelection = selected.Valid; // the selection is kept from the last time the map was open, and checked once the live things are gathered
        starsStale = true;

        ShipControls.MapBlock = true;
        mapKeys.Enable();

        mainCamera = Camera.main;
        if (mainCamera != null)
        {
            savedMask = mainCamera.cullingMask; savedClear = mainCamera.clearFlags; savedBackground = mainCamera.backgroundColor;
            mainCamera.cullingMask = 0; mainCamera.clearFlags = CameraClearFlags.SolidColor; mainCamera.backgroundColor = Color.black;
        }
        hiddenCanvases.Clear();
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.isRootCanvas || !c.enabled || c == canvas || c.renderMode != RenderMode.ScreenSpaceOverlay || c.sortingOrder >= HideBelowOrder) continue;
            c.enabled = false;
            hiddenCanvases.Add(c);
        }

        renderer.Enabled = true;
        SetUiVisible(true);
        ShowGoal();
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        dragging = false;
        MapPrefs.SaveZoom(cam.Distance);
        mapKeys?.Disable();
        ShipControls.MapBlock = false;
        if (renderer != null) renderer.Enabled = false;
        CloseMenu();
        asked = default;
        SetUiVisible(false);
        if (mainCamera != null)
        {
            mainCamera.cullingMask = savedMask; mainCamera.clearFlags = savedClear; mainCamera.backgroundColor = savedBackground;
            mainCamera = null;
        }
        foreach (Canvas c in hiddenCanvases) if (c != null) c.enabled = true;
        hiddenCanvases.Clear();
        DisposeData();
    }

    // ------------------------------------------------------------------ input

    void ReadInput()
    {
        float dt = Time.unscaledDeltaTime;
        bool overUi = PointerOverUi();
        bool fast = aFast.IsPressed();
        bool roll = aRoll.IsPressed();

        Vector2 fly = aFly.ReadValue<Vector2>();
        float depth = aDepth.ReadValue<float>();
        if (roll)
        {
            if (Mathf.Abs(depth) > 0.01f) cam.Orbit(0, 0, depth * RollDegreesPerSecond * dt);
            depth = 0f;
        }
        if (fly != Vector2.zero || Mathf.Abs(depth) > 0.01f) cam.Fly(new Double3(fly.x, fly.y, depth), dt, fast);

        bool orbitHeld = aOrbitRight.IsPressed() || aOrbitMiddle.IsPressed();
        if (!orbitHeld) dragging = false;
        else if (aOrbitRight.WasPressedThisFrame() || aOrbitMiddle.WasPressedThisFrame()) dragging = !overUi;
        if (dragging)
        {
            Vector2 delta = aLook.ReadValue<Vector2>();
            // Dragging right turns the view with the mouse; dragging up tips it up.
            cam.Orbit(-delta.x * OrbitDegreesPerPixel * ControlPrefs.MapOrbit, delta.y * OrbitDegreesPerPixel * ControlPrefs.MapOrbit * ControlPrefs.YSign); // Settings > Controls
        }

        float scroll = aZoom.ReadValue<float>();
        if (!overUi && Mathf.Abs(scroll) > 0.01f) cam.Zoom(Mathf.Sign(scroll));

        if (aCentre.WasPressedThisFrame() && hovered.Valid && PickAt(hovered, out GalacticPosition target)) cam.GlideTo(target);
        if (aHome.WasPressedThisFrame()) BackToShip();
        if (aAlign.WasPressedThisFrame()) ToggleAlign();
        cam.Step(dt);
    }

    static bool PointerOverUi() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    /// <summary>"Centre on my ship": glide the map centre to the ship the player flies.</summary>
    public void BackToShip()
    {
        if (TryShipAt(out GalacticPosition at)) cam.GlideTo(at);
    }

    /// <summary>The Warp button: WarpTo the selection.</summary>
    public void WarpToSelection() => WarpTo(selected);

    static bool WarpBusy(WarpDrive warp) => warp != null && (warp.State == WarpState.Aligning || warp.State == WarpState.Charging);

    /// <summary>Warp: the ship aligns to a thing, then charges and warps to a stand-off short of it (or cancels a warp that is aligning or charging). In Creative it warps at once.</summary>
    void WarpTo(MapPick pick)
    {
        Ship ship = Pilot.Ship;
        WarpDrive warp = ship != null ? ship.Warp : null;
        if (warp == null) return;
        if (WarpBusy(warp)) { warp.Cancel(); return; }
        if (!pick.Valid || pick.Kind == MapPickKind.Ship || !PickAt(pick, out GalacticPosition target)) return;
        System.Func<GalacticPosition?> track = null;
        if (pick.Kind == MapPickKind.Vessel)
        {
            int id = pick.VesselId;
            track = () =>
            {
                FleetManager fleet = FleetManager.Active;
                Ship live = fleet != null ? fleet.LiveShip(id) : null;
                if (live != null) return WorldOrigin.ToGalactic(live.Body.worldCenterOfMass);
                VesselRecord record = fleet != null ? fleet.Roster.Find(id) : null;
                return record != null ? record.Position : (GalacticPosition?)null;
            };
        }
        warp.RequestWarpTo(target, WarpStandOff(pick), track, ShownName(pick), out _);
    }

    /// <summary>Align (T): turn the ship toward the selection and go back to it (AlignAndLook), or stop turning when it is already doing that.</summary>
    public void ToggleAlign()
    {
        Ship ship = Pilot.Ship;
        ShipAlign align = ShipAlign.For(ship);
        if (align == null) return;
        if (align.IsActive) { align.Stop(); return; }
        if (!selected.Valid || selected.Kind == MapPickKind.Ship || !PickAt(selected, out GalacticPosition target)) return;
        AlignAndLook(ship, align, target);
    }

    /// <summary>
    /// Turns the ship to a place. From the open map it closes the map too, and the camera looks ahead with the ship, so the player sees where it is (the user, 2026-12-25).
    /// </summary>
    void AlignAndLook(Ship ship, ShipAlign align, GalacticPosition target)
    {
        align.Begin(target);
        if (!open) return;
        Close();
        if (ship.Flight != null) ship.Flight.LookAhead();
        if (ship.TryGetComponent(out OrbitCamera orbit)) orbit.LookToward(WorldOrigin.ToVector3(target - WorldOrigin.ToGalactic(ship.transform.position)));
    }

    void Frame()
    {
        ApplyMassFilter();
        GatherLive();
        GatherWaypoints();
        DropFilteredSelection();
        CheckKeptSelection();
        RefreshStars();
        RefreshGiants();
        RefreshGenStations();
        RefreshDerelicts();
        SweepBodies();
        PlaceCamera();
        UpdateHover();
        HandleMenu();
        HandleClicks();
        DrawMap();
        RefreshUi();
    }

    /// <summary>Where the camera focus is when there is no ship (the main camera).</summary>
    static GalacticPosition FocusAt()
    {
        Transform focus = WorldOrigin.CurrentFocus;
        return focus != null ? WorldOrigin.ToGalactic(focus.position) : GalacticPosition.Zero;
    }
}
