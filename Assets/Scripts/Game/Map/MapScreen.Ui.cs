using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The region map's screen furniture, built in code in the Crafting window's style (Ui, the Shift kit): the bar along the top (map centre, Find fields, Centre on my ship), the hint
/// box, the Active waypoints drawer on the left (MapScreen.Waypoints.cs), the panel on the right (selected card, Align, toggles, scan range), the scoop card beside it for a selected star, the gizmo, the hover card, and pooled labels and edge pins. Everything is placed from
/// the map's projection each frame, so it follows the map and never holds a Unity world position.
/// </summary>
public sealed partial class MapScreen
{
    const float PanelWidth = 360f, PanelRight = 24f, PanelTop = 170f, PanelHeight = 884f, ScoopCardWidth = 440f;
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    sealed class PinItem { public GameObject Go; public RectTransform Rt, Arrow, Tick; public TMP_Text Text; }

    GameObject uiRoot;
    Canvas canvas;
    RectTransform overlay, panel, hoverCard, gizmo, scoopCard;
    TMP_Text scoopText;
    BodyEnvelope scoopEnvelope;
    TMP_Text centreText, selName, selKind, selInfo, alignStatus, bodyStatus, hoverTitle, hoverInfo;
    Button alignButton, warpButton;
    // Scan range: the slider moves a pending value; the Scan button applies it (and lights up while they differ).
    Ui.SliderControl scanSlider;
    Button scanButton;
    TMP_Text scanValueText, massLoText, massHiText;
    float pendingRangeKm;
    string lastScanText, lastLoText, lastHiText;
    MapRangeSlider massSlider;
    readonly List<TMP_Text> labelPool = new List<TMP_Text>();
    readonly List<PinItem> pinPool = new List<PinItem>();
    int labelsUsed, pinsUsed;
    readonly RectTransform[] gizmoLines = new RectTransform[3];
    readonly TMP_Text[] gizmoLabels = new TMP_Text[3];
    float uiScale = 1f;
    float nextTextUpdate;
    string lastCentreText;

    void SetUiVisible(bool on) { if (uiRoot != null) uiRoot.SetActive(on); }

    static void BottomLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    void BuildUi()
    {
        if (uiRoot != null) return;
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        uiRoot = new GameObject("Region Map", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        uiRoot.transform.SetParent(transform, false);
        canvas = uiRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 12;
        var scaler = uiRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        overlay = Ui.Node("Overlay", uiRoot.transform);

        RectTransform bar = BuildTopBar();
        BuildHint();
        BuildPanel();
        BuildWaypointPanel();
        BuildFieldPanel(bar);
        BuildGizmo();
        BuildHoverCard();
        BuildGoal();
        BuildMenu();
    }

    RectTransform BuildTopBar()
    {
        // As wide as the hint box at the bottom, with the same room round its buttons on every side.
        RectTransform bar = Ui.Node("Top bar", uiRoot.transform).TopLeft(24f, 24f, 900f, 60f);
        Ui.Frame(bar, new Color(0.03f, 0.055f, 0.08f, 0.94f), Ui.CardEdge, true, 0.8f);
        TMP_Text title = Ui.Label(bar, "MAP CENTRE", 14f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 8f;
        title.rectTransform.TopLeft(20f, 7f, 300f, 20f);
        centreText = Ui.Label(bar, "", 19f, Ui.Text, UiWeight.Medium);
        centreText.rectTransform.Stretch(20f, 27f, 402f, 7f);
        Button back = Ui.Button(bar, "Centre on my ship  [" + KeyBindings.KeyText("Map", "Home", "H") + "]", UiButton.Normal, BackToShip, 19f);
        ((RectTransform)back.transform).TopRight(10f, 10f, 230f, 40f);
        return bar;
    }

    void BuildHint()
    {
        RectTransform box = Ui.Node("Hint", uiRoot.transform);
        BottomLeft(box, 24f, 24f, 900f, 96f);
        Ui.Frame(box, new Color(0.03f, 0.055f, 0.08f, 0.9f), Ui.CardEdge, false, 0.8f);
        TMP_Text text = Ui.Para(box,
            "<color=#80dbff>W A S D</color> fly across the view    <color=#80dbff>Q E</color> along it (with Ctrl: roll)    <color=#80dbff>Shift</color> faster\n" +
            "<color=#80dbff>Right or middle drag</color> orbit    <color=#80dbff>Wheel</color> zoom    <color=#80dbff>Double-click</color> glide to it    <color=#80dbff>Right-click</color> what can be done\n" +
            "<color=#80dbff>F</color> centre on hovered    <color=#80dbff>H</color> centre on your ship    <color=#80dbff>T</color> align to the selection    <color=#80dbff>M</color> or <color=#80dbff>Esc</color> close the map",
            17f, Ui.Dim, UiWeight.Medium);
        text.rectTransform.Stretch(18f, 10f, 18f, 8f);
    }

    void BuildPanel()
    {
        panel = Ui.Node("Panel", uiRoot.transform).TopRight(PanelRight, PanelTop, PanelWidth, PanelHeight);
        Ui.MakeWindow(panel, "Map panel", 52f);
        TMP_Text title = Ui.Label(panel, "REGION MAP", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 8f;
        title.rectTransform.TopLeft(24f, 14f, 300f, 32f);

        RectTransform card = Ui.Node("Selected", panel).TopLeft(16f, 56f, 328f, 232f);
        Ui.Frame(card, Ui.Card, Ui.CardEdge, false, 0.8f);
        selName = Ui.Label(card, "Nothing selected", 26f, Ui.Text, UiWeight.SemiBold);
        selName.rectTransform.TopLeft(16f, 10f, 296f, 36f);
        selKind = Ui.Label(card, "Click a star, body or station", 17f, Ui.Dim, UiWeight.Medium);
        selKind.rectTransform.TopLeft(16f, 46f, 296f, 26f);
        selInfo = Ui.Para(card, "", 18f, Ui.Text, UiWeight.Medium);
        selInfo.rectTransform.TopLeft(16f, 80f, 296f, 144f);

        alignButton = Ui.Button(panel, "Align · T", UiButton.Primary, ToggleAlign, 21f);
        ((RectTransform)alignButton.transform).TopLeft(16f, 300f, 160f, 46f);
        GuideTag.Set(alignButton, FirstHourGuide.MapAlignKey);
        warpButton = Ui.Button(panel, "Warp", UiButton.Primary, WarpToSelection, 18f);
        ((RectTransform)warpButton.transform).TopLeft(184f, 300f, 160f, 46f);
        TMP_Text warpLabelInit = Ui.LabelOf(warpButton);
        warpLabelInit.enableAutoSizing = true;
        warpLabelInit.fontSizeMin = 11f;
        warpLabelInit.fontSizeMax = 18f;
        alignStatus = Ui.Label(panel, "", 17f, Ui.Dim, UiWeight.Medium);
        alignStatus.rectTransform.TopLeft(20f, 350f, 320f, 26f);

        Ui.Divider(panel, 388f);
        AddToggleAt("Star links", 20f, 132f, 400f, showLinks, v => { showLinks = v; MapPrefs.SaveLinks(v); });
        AddToggleAt("Orbits", 190f, 296f, 400f, showOrbits, v => { showOrbits = v; MapPrefs.SaveOrbits(v); });
        AddToggle("Grid  x–z", 436f, showGrid[0], v => { showGrid[0] = v; MapPrefs.SaveGrid(0, v); });
        AddToggle("Grid  x–y", 472f, showGrid[1], v => { showGrid[1] = v; MapPrefs.SaveGrid(1, v); });
        AddToggle("Grid  z–y", 508f, showGrid[2], v => { showGrid[2] = v; MapPrefs.SaveGrid(2, v); });
        AddToggle("Cell cube on hover", 544f, showCube, v => { showCube = v; MapPrefs.SaveCube(v); });
        Ui.Divider(panel, 582f);

        // What the map shows: two kinds a row, then the mass range.
        AddToggleAt("Stars", 20f, 132f, 592f, showStars, v => { showStars = v; MapPrefs.SaveShow("Stars", v); });
        AddToggleAt("Gas giants", 190f, 296f, 592f, showGiants, v => { showGiants = v; MapPrefs.SaveShow("Giants", v); });
        AddToggleAt("Planets", 20f, 132f, 628f, showPlanets, v => { showPlanets = v; MapPrefs.SaveShow("Planets", v); filterStamp++; });
        AddToggleAt("Moons", 190f, 296f, 628f, showMoons, v => { showMoons = v; MapPrefs.SaveShow("Moons", v); filterStamp++; });
        Ui.Divider(panel, 668f);

        TMP_Text massTitle = Ui.Label(panel, "Mass of planets and moons", 19f, Ui.Text, UiWeight.Medium);
        massTitle.rectTransform.TopLeft(20f, 676f, 320f, 26f);
        massSlider = MapRangeSlider.Create(panel, MassLogMin, MassLogMax, 0.1f, massLo, massHi, null);
        ((RectTransform)massSlider.transform).TopLeft(16f, 704f, 328f, 28f);
        massLoText = Ui.Label(panel, "", 16f, Ui.Accent, UiWeight.SemiBold);
        massLoText.rectTransform.TopLeft(20f, 734f, 150f, 24f);
        massHiText = Ui.Label(panel, "", 16f, Ui.Accent, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        massHiText.rectTransform.TopLeft(190f, 734f, 150f, 24f);
        Ui.Divider(panel, 766f);

        TMP_Text range = Ui.Label(panel, "Scan range", 19f, Ui.Text, UiWeight.Medium);
        range.rectTransform.TopLeft(20f, 774f, 160f, 28f);
        scanValueText = Ui.Label(panel, "", 19f, Ui.Accent, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        scanValueText.rectTransform.TopLeft(190f, 774f, 150f, 28f);
        scanSlider = Ui.Slider(panel, MapScanRules.LeastKm, MapScanRules.MostKm(HasSystems), MapScanRules.StepKm, scanRangeKm, v => pendingRangeKm = v);
        scanSlider.GetComponent<RectTransform>().TopLeft(16f, 806f, 236f, 28f);
        scanButton = Ui.Button(panel, "Scan", UiButton.Normal, ApplyScanRange, 18f);
        ((RectTransform)scanButton.transform).TopLeft(260f, 802f, 84f, 36f);
        pendingRangeKm = scanRangeKm;
        SetRange(scanRangeKm);
        bodyStatus = Ui.Label(panel, "", 16f, Ui.Faint, UiWeight.Medium);
        bodyStatus.rectTransform.TopLeft(20f, 846f, 320f, 26f);

        // What a Scoop gathers at the selected star: a card beside the panel, shown only then.
        scoopCard = Ui.Node("Scoop card", uiRoot.transform).TopRight(PanelRight + PanelWidth + 10f, PanelTop, ScoopCardWidth, 320f);
        Ui.Frame(scoopCard, new Color(0.03f, 0.055f, 0.08f, 0.94f), Ui.CardEdge, false, 0.8f);
        TMP_Text scoopTitle = Ui.Label(scoopCard, "SCOOP", 18f, Ui.Accent, UiWeight.Bold);
        scoopTitle.characterSpacing = 6f;
        scoopTitle.rectTransform.TopLeft(16f, 10f, 300f, 28f);
        scoopText = Ui.Para(scoopCard, "", 17f, Ui.Text, UiWeight.Medium);
        scoopText.rectTransform.TopLeft(16f, 44f, ScoopCardWidth - 32f, 260f);
        WindowFrame.Movable(scoopCard, "Map scoop card", 42f);
        scoopCard.gameObject.SetActive(false);
    }

    void AddToggle(string label, float y, bool on, System.Action<bool> changed)
    {
        TMP_Text text = Ui.Label(panel, label, 19f, Ui.Text, UiWeight.Medium);
        text.rectTransform.TopLeft(20f, y, 220f, 30f);
        Toggle t = Ui.Switch(panel, on, changed);
        ((RectTransform)t.transform).TopLeft(296f, y + 4f, 44f, 22f);
    }

    void AddToggleAt(string label, float labelX, float switchX, float y, bool on, System.Action<bool> changed)
    {
        TMP_Text text = Ui.Label(panel, label, 19f, Ui.Text, UiWeight.Medium);
        text.rectTransform.TopLeft(labelX, y, 106f, 30f);
        Toggle t = Ui.Switch(panel, on, changed);
        ((RectTransform)t.transform).TopLeft(switchX, y + 4f, 44f, 22f);
    }

    void SetRange(float km)
    {
        scanRangeKm = km;
        pendingRangeKm = km;
        starsStale = true;
        if (scanSlider != null) scanSlider.SetWithoutNotify(km);
    }

    /// <summary>The Scan button: applies the slider's value as the scan range (the map rescans), and remembers it.</summary>
    void ApplyScanRange()
    {
        if (Mathf.Approximately(pendingRangeKm, scanRangeKm)) return;
        SetRange(pendingRangeKm);
        MapPrefs.SaveRange(scanRangeKm, HasSystems);
    }

    /// <summary>A Mass shown to two figures, from its log10 (the mass slider's scale).</summary>
    static string MassAtLog(float log)
    {
        double m = System.Math.Pow(10.0, log);
        double unit = System.Math.Pow(10.0, System.Math.Floor(System.Math.Log10(m)) - 1.0);
        return CompactMass(System.Math.Round(m / unit) * unit);
    }

    /// <summary>Every frame: the mass ends and the scan value follow their knobs, and Scan lights up while the slider is not at the range scanned.</summary>
    void RefreshFilterUi()
    {
        if (massSlider != null)
        {
            string lo = MassAtLog(massSlider.Low), hi = MassAtLog(massSlider.High);
            if (lo != lastLoText) { lastLoText = lo; massLoText.text = lo; }
            if (hi != lastHiText) { lastHiText = hi; massHiText.text = hi; }
        }
        if (scanSlider != null)
        {
            string text = pendingRangeKm.ToString("0", Culture) + " km";
            if (text != lastScanText) { lastScanText = text; scanValueText.text = text; }
            bool differs = !Mathf.Approximately(pendingRangeKm, scanRangeKm);
            if (scanButton.interactable != differs)
            {
                scanButton.interactable = differs;
                Ui.Style(scanButton, differs ? UiButton.Primary : UiButton.Normal);
            }
        }
    }

    void BuildGizmo()
    {
        gizmo = Ui.Node("Gizmo", uiRoot.transform).TopRight(PanelRight, 24f, 130f, 130f);
        Ui.Frame(gizmo, new Color(0.03f, 0.055f, 0.08f, 0.6f), Ui.CardEdge, false, 0.8f);
        string[] names = { "x", "y", "z" };
        for (int i = 0; i < 3; i++)
        {
            RectTransform line = Ui.Node("Axis " + names[i], gizmo);
            Ui.Flat(line, AxisColours[i]);
            line.anchorMin = line.anchorMax = new Vector2(0.5f, 0.5f);
            line.pivot = new Vector2(0f, 0.5f);
            line.anchoredPosition = Vector2.zero;
            line.sizeDelta = new Vector2(10f, 3f);
            gizmoLines[i] = line;
            TMP_Text label = Ui.Label(gizmo, names[i], 19f, AxisColours[i], UiWeight.Bold, TextAlignmentOptions.Midline);
            RectTransform lr = label.rectTransform;
            lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
            lr.pivot = new Vector2(0.5f, 0.5f);
            lr.sizeDelta = new Vector2(26f, 26f);
            gizmoLabels[i] = label;
        }
    }

    void BuildHoverCard()
    {
        hoverCard = Ui.Node("Hover card", uiRoot.transform);
        hoverCard.anchorMin = hoverCard.anchorMax = Vector2.zero;
        hoverCard.pivot = new Vector2(0f, 1f);
        hoverCard.sizeDelta = new Vector2(300f, 124f);
        Ui.Frame(hoverCard, new Color(0.03f, 0.06f, 0.09f, 0.96f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f), false, 0.8f);
        hoverTitle = Ui.Label(hoverCard, "", 22f, Ui.Text, UiWeight.SemiBold);
        hoverTitle.rectTransform.TopLeft(14f, 8f, 272f, 30f);
        hoverInfo = Ui.Para(hoverCard, "", 17f, Ui.Dim, UiWeight.Medium);
        hoverInfo.rectTransform.TopLeft(14f, 40f, 272f, 80f);
        hoverCard.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ naming and numbers

    static string Distance(double metres)
    {
        if (metres < 1000.0) return metres.ToString("0", Culture) + " m";
        double km = metres * 0.001;
        return km < 100.0 ? km.ToString("0.0", Culture) + " km" : km.ToString("#,0", Culture) + " km";
    }

    static string BodyWord(MapBodyKind kind) => kind == MapBodyKind.GasGiant ? "Gas giant" : kind == MapBodyKind.Moon ? "Moon" : "Planet";

    // The last planet named, and its name: the panel asks every frame, and a name is a new string each time it is built.
    BodyId namedBody;
    long namedSeed;
    string namedBodyName;

    string PlanetName(GeneratedAsteroid body)
    {
        long seed = AsteroidStreamer.Active != null ? AsteroidStreamer.Active.Seed : 0;
        if (seed == 0) return "Planet";
        if (namedBodyName == null || body.Id != namedBody || seed != namedSeed)
        {
            namedBody = body.Id; namedSeed = seed;
            namedBodyName = BodyNames.Name(BodyNames.CodeFor(seed, body.Id));
        }
        return namedBodyName;
    }

    string NameOf(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Star: return pick.Star.Name;
            case MapPickKind.Giant: return pick.Giant.Name;
            case MapPickKind.Body: return pick.BodyKind == MapBodyKind.Planet ? PlanetName(pick.Body) : BodyWord(pick.BodyKind);
            case MapPickKind.Station: return pick.Gen != null ? pick.Gen.Name : pick.Station != null ? pick.Station.StationName : "Station";
            case MapPickKind.Ship: return "You";
            case MapPickKind.Vessel: return pick.VesselName;
            case MapPickKind.Derelict: return pick.Wreck.Name;
            case MapPickKind.Field: return pick.Field.Name;
            case MapPickKind.Rock: return pick.Rock.Name;
            case MapPickKind.Engine: return EngineSite.SiteName;
            case MapPickKind.Waypoint: { PlayerWaypoint own = pick.Way.Kind == WaypointKind.Player ? Waypoints.Own?.Find(pick.Way.Slot) : null; return own != null ? own.Name : pick.WayName; }
        }
        return "";
    }

    /// <summary>A star as it is now: the home star changes while the map is open.</summary>
    static Star NowOf(Star star) => (Envelopes.Stars != null ? Envelopes.Stars.InCell(star.Cell) : null) ?? star;

    /// <summary>"Blue giant"; for the dying home star its stage too.</summary>
    static string StarText(Star star)
    {
        star = NowOf(star);
        return SunRunner.IsHome(star) && SunRunner.Clock != null ? star.KindName + ", " + SunText.Short(SunRunner.Clock) : star.KindName;
    }

    string KindOf(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Star: return StarText(pick.Star);
            case MapPickKind.Giant: return "Gas giant";
            case MapPickKind.Body: return "Mass " + CompactMass(pick.Body.Mass); // the name already says planet or moon
            case MapPickKind.Rock: return pick.Rock.Mass > 0.0 ? "Mass " + CompactMass(pick.Rock.Mass) : "Already worked";
            case MapPickKind.Station: return StationKindText(pick);
            case MapPickKind.Ship: return "The ship you fly";
            case MapPickKind.Vessel: return "Fleet vessel";
            case MapPickKind.Derelict: return DerelictLooted(pick.Wreck) ? "Derelict ship, looted" : "Derelict ship";
            case MapPickKind.Field: return pick.Field.IsBelt ? "Part of the sun's asteroid belt" : "Asteroid field";
            case MapPickKind.Engine: return "The site on the home planet";
            case MapPickKind.Waypoint: return WaypointRules.TypeName(pick.Way);
        }
        return "";
    }

    /// <summary>"Mining station"; a Quest station adds its specialty (none for General) and, once docked at, its standing: "Quest station  ·  Power  ·  Known".</summary>
    static string StationKindText(MapPick pick)
    {
        if (pick.Gen != null)
            return StationNames.Kind(pick.Gen.Role) + (pick.Gen.Role == StationRole.Quest ? QuestSpecialty("g" + pick.Gen.Id, pick.Gen.Id) : "");
        if (pick.Station == null) return "Station";
        if (pick.Station is QuestStation quest) return StationNames.Kind(StationRole.Quest) + QuestSpecialty(quest.JobKey, quest.GeneratedId);
        return pick.Station.Kind == StationKind.Cargo ? StationNames.Kind(StationRole.Cargo) : pick.Station.Kind + " station";
    }

    static string QuestSpecialty(string key, long id)
    {
        string theme = StationThemes.Name(StationThemes.Of(id));
        string text = theme.Length > 0 ? "  ·  " + theme : "";
        PlayerState state = Player.Active != null ? Player.Active.State : null;
        QuestRecord q = state != null ? state.Stations.QuestOf(key) : null;
        if (q != null && q.Visited) text += "  ·  " + StandingRules.NameOf(q.Level);
        return text;
    }

    static string CompactMass(double mass) =>
        mass >= 1e9 ? (mass / 1e9).ToString("0.#", Culture) + " billion" : mass >= 1e6 ? (mass / 1e6).ToString("0.#", Culture) + " million" : mass.ToString("#,0", Culture);

    /// <summary>The card's lines: radius, distance from you, sector.</summary>
    string InfoOf(MapPick pick, GalacticPosition at, bool angle)
    {
        var sb = new System.Text.StringBuilder(160);
        double radius = pick.Kind == MapPickKind.Star ? pick.Star.Radius : pick.Kind == MapPickKind.Giant ? pick.Giant.Radius : pick.Kind == MapPickKind.Body ? pick.Body.BoundingRadius : pick.Kind == MapPickKind.Field ? pick.Field.Reach : pick.Kind == MapPickKind.Rock ? pick.Rock.Radius : pick.Kind == MapPickKind.Waypoint && pick.WayRadius > 0.0 ? pick.WayRadius : -1.0;
        if (radius >= 0.0) sb.Append("Radius   ").Append(Distance(radius)).Append('\n');
        if (haveShip) sb.Append("Distance   ").Append(Distance(GalacticPosition.Distance(shipAt, at))).Append(" from you\n");
        Long3 s = at.Sector;
        sb.Append("Sector   ").Append(s.X.ToString(Culture)).Append(", ").Append(s.Y.ToString(Culture)).Append(", ").Append(s.Z.ToString(Culture));
        if (angle && haveShip && pick.Kind != MapPickKind.Ship)
        {
            float degrees = AngleFromNose(at);
            if (degrees >= 0f) sb.Append('\n').Append(degrees.ToString("0", Culture)).Append("° from your nose");
        }
        return sb.ToString();
    }

    /// <summary>Degrees between the ship's nose and a place (negative when there is no ship).</summary>
    float AngleFromNose(GalacticPosition at)
    {
        Ship ship = Pilot.Ship;
        if (ship == null || ship.Body == null) return -1f;
        Vector3 world = WorldOrigin.ToVector3((at - shipAt).Normalized);
        Vector3 local = Quaternion.Inverse(ship.Body.rotation) * world;
        return AlignMath.AngleDegrees(new Vec3(local.x, local.y, local.z));
    }

    // ------------------------------------------------------------------ pooled labels and pins

    TMP_Text NextLabel()
    {
        if (labelsUsed == labelPool.Count)
        {
            TMP_Text t = Ui.Label(overlay, "", 18f, Ui.Text, UiWeight.Medium);
            RectTransform r = t.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.sizeDelta = new Vector2(360f, 26f);
            labelPool.Add(t);
        }
        TMP_Text label = labelPool[labelsUsed++];
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        return label;
    }

    /// <summary>A label at a screen point (pixels, y up), offset in canvas units; anchor 0 puts its left at the point, 1 its middle, 2 its right.</summary>
    void PlaceLabel(string text, float sx, float sy, Vector2 offset, Color colour, int anchor = 0)
    {
        TMP_Text t = NextLabel();
        if (t.text != text) t.text = text;
        t.color = colour;
        t.alignment = anchor == 0 ? TextAlignmentOptions.MidlineLeft : anchor == 1 ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineRight;
        RectTransform r = t.rectTransform;
        r.pivot = new Vector2(anchor * 0.5f, 0.5f);
        r.anchoredPosition = new Vector2(sx / uiScale + offset.x, sy / uiScale + offset.y);
        placedAt.Add(new Vector2(sx, sy));
    }

    /// <summary>Screen points of the labels placed this frame, so a lesser label that would sit on one is left out.</summary>
    readonly List<Vector2> placedAt = new List<Vector2>();
    const float CrowdPixels = 22f;

    bool Crowded(float sx, float sy)
    {
        float limit = CrowdPixels * uiScale;
        for (int i = 0; i < placedAt.Count; i++) if ((placedAt[i] - new Vector2(sx, sy)).sqrMagnitude < limit * limit) return true;
        return false;
    }

    PinItem NextPin()
    {
        if (pinsUsed == pinPool.Count)
        {
            var go = new GameObject("Pin", typeof(RectTransform));
            go.transform.SetParent(overlay, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(16f, 16f);
            var item = new PinItem { Go = go, Rt = rt };
            RectTransform tick = Ui.Node("Tick", rt);
            tick.anchorMin = tick.anchorMax = new Vector2(0.5f, 0.5f);
            tick.pivot = new Vector2(0f, 0.5f);
            tick.sizeDelta = new Vector2(24f, 3f);
            Ui.Flat(tick, Color.white);
            item.Tick = tick;
            RectTransform arrow = Ui.Node("Diamond", rt);
            arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.sizeDelta = new Vector2(13f, 13f);
            arrow.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Ui.Flat(arrow, Color.white);
            item.Arrow = arrow;
            TMP_Text text = Ui.Label(rt, "", 17f, Ui.Text, UiWeight.Medium);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(300f, 24f);
            item.Text = text;
            pinPool.Add(item);
        }
        PinItem pin = pinPool[pinsUsed++];
        if (!pin.Go.activeSelf) pin.Go.SetActive(true);
        return pin;
    }

    /// <summary>An edge pin for a marker when it is off the screen's inset rectangle (or behind the camera).</summary>
    void AddPin(GalacticPosition at, Color colour, string label)
    {
        Project(Rel(at), out float sx, out float sy, out bool behind);
        float left = (LeftTaken + 12f) * uiScale + 12f, right = screenW - (PanelWidth + PanelRight + 28f) * uiScale, top = 96f * uiScale, bottom = screenH - 136f * uiScale; // above the hint box
        if (!MapPins.EdgePin(sx, screenH - sy, behind, (left + right) * 0.5f, (top + bottom) * 0.5f, left, top, right, bottom, out float px, out float py, out float angle)) return;
        PinItem pin = NextPin();
        pin.Rt.anchoredPosition = new Vector2(px / uiScale, (screenH - py) / uiScale);
        float degrees = -angle * Mathf.Rad2Deg; // the UI turns anticlockwise, the angle is measured with y down
        pin.Tick.localRotation = Quaternion.Euler(0f, 0f, degrees);
        pin.Tick.GetComponent<Image>().color = colour;
        pin.Arrow.GetComponent<Image>().color = colour;
        bool onLeftHalf = px < (left + right) * 0.5f;
        TMP_Text t = pin.Text;
        if (t.text != label) t.text = label;
        t.color = colour;
        t.alignment = onLeftHalf ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
        t.rectTransform.pivot = new Vector2(onLeftHalf ? 0f : 1f, 0.5f);
        t.rectTransform.anchoredPosition = new Vector2(onLeftHalf ? 38f : -38f, 0f);
    }

    // ------------------------------------------------------------------ the per-frame refresh

    void RefreshUi()
    {
        if (canvas == null) return;
        uiScale = Mathf.Max(0.01f, canvas.scaleFactor);
        labelsUsed = 0; pinsUsed = 0;
        RefreshFilterUi();
        RefreshGoal();
        placedAt.Clear();

        // Ship, stations: labels on screen, pins off it.
        if (haveShip)
        {
            if (Project(Rel(shipAt), out float sx, out float sy, out bool _) && OnScreen(sx, sy))
            {
                // Stations right beside the ship fold into its label instead of piling on it.
                int beside = 0;
                float limit = CrowdPixels * uiScale;
                for (int i = 0; i < stations.Count; i++)
                    if (Project(Rel(stationAt[i]), out float tx, out float ty, out bool _) && (new Vector2(tx - sx, ty - sy)).sqrMagnitude < limit * limit) beside++;
                PlaceLabel(beside == 0 ? "You" : "You  <color=#8fa3b5>+ " + beside + (beside == 1 ? " station" : " stations") + "</color>", sx, sy, new Vector2(16f, 0f), ShipColour);
            }
            else AddPin(shipAt, ShipColour, "You");
        }
        for (int i = 0; i < stations.Count; i++)
        {
            Color colour = stations[i].MarkerColor;
            string name = stations[i].StationName;
            OwnLabel(WaypointKind.Station, stationAt[i], ref name, ref colour);
            if (Project(Rel(stationAt[i]), out float sx, out float sy, out bool _) && OnScreen(sx, sy)) { if (!Crowded(sx, sy)) PlaceLabel(name, sx, sy, new Vector2(14f, 0f), colour); }
            else AddPin(stationAt[i], colour, name + " · " + Distance(haveShip ? GalacticPosition.Distance(shipAt, stationAt[i]) : 0.0));
        }
        if (selected.Valid && PickAt(selected, out GalacticPosition selectedAt) && selected.Kind != MapPickKind.Ship && !(selected.Kind == MapPickKind.Station && selected.Gen == null))
        {
            string name = ShownName(selected);
            if (Project(Rel(selectedAt), out float sx, out float sy, out bool _) && OnScreen(sx, sy)) PlaceLabel(name, sx, sy, new Vector2(18f, 16f), SelectColour);
            else AddPin(selectedAt, SelectColour, name + (haveShip ? " · " + Distance(GalacticPosition.Distance(shipAt, selectedAt)) : ""));
        }
        if (hovered.Valid && (!selected.Valid || !hovered.Same(selected)) && (hovered.Kind == MapPickKind.Star || hovered.Kind == MapPickKind.Giant || hovered.Kind == MapPickKind.Derelict || hovered.Kind == MapPickKind.Field || hovered.Kind == MapPickKind.Waypoint || (hovered.Kind == MapPickKind.Station && hovered.Gen != null))
            && PickAt(hovered, out GalacticPosition hoveredAt))
        {
            if (Project(Rel(hoveredAt), out float sx, out float sy, out bool _)) PlaceLabel(ShownName(hovered), sx, sy, new Vector2(18f, 14f), Ui.Text);
        }
        LabelWaypoints();
        if (EngineMark(out GalacticPosition engineAt) && selected.Kind != MapPickKind.Engine && Project(Rel(engineAt), out float ex, out float ey, out bool _) && OnScreen(ex, ey) && !Crowded(ex, ey))
            PlaceLabel(EngineSite.SiteName, ex, ey, new Vector2(14f, 0f), EngineSite.Marker);
        // Generated stations: a label when near the middle of the view (never an edge pin; only the selected one gets that).
        for (int i = 0; i < genShown.Count; i++)
        {
            GeneratedStation g = genShown[i];
            if (selected.Valid && selected.Gen != null && selected.Gen.Id == g.Id) continue;
            if (hovered.Valid && hovered.Gen != null && hovered.Gen.Id == g.Id) continue;
            if (!Project(Rel(g.Position), out float sx, out float sy, out bool _) || !OnScreen(sx, sy)) continue;
            float cx = sx - screenW * 0.5f, cy = sy - screenH * 0.5f;
            if (cx * cx + cy * cy > 0.09f * screenH * screenH || Crowded(sx, sy)) continue;
            PlaceLabel(g.Name, sx, sy, new Vector2(14f, 0f), RoleColour(g.Role));
        }
        for (int i = 0; i < ticks.Count; i++)
        {
            TickLabel tick = ticks[i];
            if (Project(tick.Rel, out float sx, out float sy, out bool _) && OnScreen(sx, sy) && !Crowded(sx, sy)) PlaceLabel(tick.Text, sx, sy, new Vector2(4f, -8f), tick.Colour);
        }
        for (int i = labelsUsed; i < labelPool.Count; i++) if (labelPool[i].gameObject.activeSelf) labelPool[i].gameObject.SetActive(false);
        for (int i = pinsUsed; i < pinPool.Count; i++) if (pinPool[i].Go.activeSelf) pinPool[i].Go.SetActive(false);

        RefreshGizmo();
        RefreshHoverCard();
        RefreshWaypointPanel();
        RefreshFieldPanel();
        if (Time.unscaledTime >= nextTextUpdate)
        {
            nextTextUpdate = Time.unscaledTime + 0.1f;
            RefreshTexts();
        }
    }

    /// <summary>Nearer than this the map's centre is on the ship, as far as the map can show.</summary>
    const double AtShipMetres = 500.0;

    bool OnScreen(float sx, float sy) => sx > 0f && sx < screenW && sy > 0f && sy < screenH;

    void RefreshTexts()
    {
        GalacticPosition c = cam.Centre;
        double fromShip = haveShip ? GalacticPosition.Distance(shipAt, c) : -1.0;
        string centre = "Sector " + c.Sector.X.ToString(Culture) + ", " + c.Sector.Y.ToString(Culture) + ", " + c.Sector.Z.ToString(Culture)
            + (fromShip < 0.0 ? "" : "  <color=#8fa3b5>·  " + (fromShip < AtShipMetres ? "at your ship" : Distance(fromShip) + " from your ship") + "</color>");
        if (centre != lastCentreText) { lastCentreText = centre; centreText.text = centre; }

        RefreshScoopCard();
        RefreshMatterCard();
        if (selected.Valid && PickAt(selected, out GalacticPosition at))
        {
            string shownName = ShownName(selected), realName = NameOf(selected);
            selName.text = shownName;
            selKind.text = shownName == realName ? KindOf(selected) : realName + "  ·  " + KindOf(selected);
            selInfo.text = InfoOf(selected, at, true);
        }
        else
        {
            selName.text = "Nothing selected";
            selKind.text = "Click a star, body or station";
            selInfo.text = "";
        }

        ShipAlign align = Pilot.Ship != null ? Pilot.Ship.GetComponent<ShipAlign>() : null;
        bool aligning = align != null && align.IsActive;
        bool canAlign = aligning || (selected.Valid && selected.Kind != MapPickKind.Ship && haveShip);
        alignButton.interactable = canAlign;
        TMP_Text alignLabel = Ui.LabelOf(alignButton);
        string wantLabel = aligning ? "Stop aligning · T" : "Align · T";
        if (alignLabel.text != wantLabel) alignLabel.text = wantLabel;
        RefreshWarpButton();
        WarpDrive warpDrive = Pilot.Ship != null ? Pilot.Ship.Warp : null;
        string warpStatus = warpDrive != null ? warpDrive.StatusLine() : null;
        if (warpStatus != null) alignStatus.text = warpStatus;
        else if (aligning) alignStatus.text = align.AngleLeftDegrees <= AlignMath.DoneDegrees ? "Aligned · holding the facing" : "Aligning · " + align.AngleLeftDegrees.ToString("0", Culture) + "° to turn";
        else alignStatus.text = selected.Valid && selected.Kind != MapPickKind.Ship && haveShip && PickAt(selected, out GalacticPosition target) ? AngleFromNose(target).ToString("0", Culture) + "° from your nose" : "";

        BodySet set = DrawnBodies;
        int count = set != null ? set.Visible : 0;
        string bodies = "Planets and moons  " + count.ToString("#,0", Culture);
        if (building != null && sweep != null && sweep.CellsTotal > 0) bodies += "  ·  sweeping " + Mathf.RoundToInt(BodyProgress * 100f) + "%";
        else if (scanRangeKm > MapScanRules.StationKm) bodies = "Bodies  " + count.ToString("#,0", Culture) + "  ·  stations to " + MapScanRules.StationKm.ToString("0", Culture) + " km";
        bodyStatus.text = bodies;
    }

    /// <summary>The Warp button: the distance to the selection, or why it can't be pressed ("Needs tier 3", "No warp drive"); Cancel warp while a warp aligns or charges.</summary>
    void RefreshWarpButton()
    {
        WarpDrive warp = Pilot.Ship != null ? Pilot.Ship.Warp : null;
        TMP_Text label = Ui.LabelOf(warpButton);
        string text;
        bool enabled;
        if (warp != null && (warp.State == WarpState.Aligning || warp.State == WarpState.Charging)) { text = "Cancel warp"; enabled = true; }
        else if (warp == null || !haveShip) { text = "No warp drive"; enabled = false; }
        else if (!selected.Valid || selected.Kind == MapPickKind.Ship || !PickAt(selected, out GalacticPosition at)) { text = warp.Installed || (Player.Active != null && Player.Active.Creative) ? "Warp" : "No warp drive"; enabled = false; }
        else
        {
            double standoff = WarpStandOff(selected);
            string why = warp.RefusalTo(at, standoff);
            double metres = System.Math.Max(0.0, (at - shipAt).Length - standoff);
            text = why ?? "Warp · " + WarpRules.Describe(metres);
            enabled = why == null;
        }
        warpButton.interactable = enabled;
        if (label.text != text) label.text = text;
    }

    /// <summary>How far short of the selection the warp arrives: outside its mass lock zone and a margin (stars and bodies), or a few hundred metres off a station, wreck or ship.</summary>
    static double WarpStandOff(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Star: { LockZone z = MassLock.OfStar(pick.Star); return z.Reach + z.Safe + 500.0; }
            case MapPickKind.Giant: { LockZone z = MassLock.OfGiant(pick.Giant); return z.Reach + z.Safe + 500.0; }
            case MapPickKind.Body: { LockZone z = MassLock.OfBigBody(pick.Body); return z.Reach + z.Safe + 500.0; }
            case MapPickKind.Station when pick.Station is EngineSite:
            case MapPickKind.Engine: { LockZone z = MassLock.OfBigBody(EngineRunner.Active.Planet); return z.Reach + z.Safe + 500.0 + EngineRunner.Active.Planet.BoundingRadius; }
            case MapPickKind.Field: return pick.Field.Reach + 300.0;
            case MapPickKind.Station: return 400.0;
            case MapPickKind.Waypoint: return pick.Way.Kind == WaypointKind.Comet ? 500.0 : pick.WayRadius + 400.0;
            case MapPickKind.Rock: return pick.Rock.Radius + 300.0;
            case MapPickKind.Derelict: return 300.0;
            default: return 300.0; // a fleet ship
        }
    }

    /// <summary>The scoop card: what a Scoop gathers at the selected star, and at what altitudes.</summary>
    void RefreshScoopCard()
    {
        BodyEnvelope envelope = !selected.Valid ? null
            : selected.Kind == MapPickKind.Star && selected.Star != null ? NowOf(selected.Star).Envelope
            : selected.Kind == MapPickKind.Giant && selected.Giant != null ? selected.Giant.Envelope : null;
        bool on = envelope != null;
        if (scoopCard.gameObject.activeSelf != on) scoopCard.gameObject.SetActive(on);
        if (!on) return;
        if (scoopEnvelope != envelope)
        {
            scoopEnvelope = envelope;
            scoopText.text = ScoopTable.Describe(scoopEnvelope);
            scoopText.ForceMeshUpdate();
            float height = Mathf.Max(60f, scoopText.preferredHeight);
            scoopText.rectTransform.sizeDelta = new Vector2(ScoopCardWidth - 32f, height);
            scoopCard.sizeDelta = new Vector2(ScoopCardWidth, height + 60f);
        }
    }

    void RefreshHoverCard()
    {
        if (!hovered.Valid || !PickAt(hovered, out GalacticPosition at) || PointerOverUi()) { if (hoverCard.gameObject.activeSelf) hoverCard.gameObject.SetActive(false); return; }
        if (!hoverCard.gameObject.activeSelf) hoverCard.gameObject.SetActive(true);
        string title = ShownName(hovered) + "  <size=75%><color=#8fa3b3>" + KindOf(hovered) + "</color></size>";
        if (title != hoverTitle.text)
        {
            hoverTitle.text = title;
            float wide = Mathf.Clamp(hoverTitle.GetPreferredValues(title).x + 28f, 300f, 480f); // a Quest station's specialty makes a long title
            hoverCard.sizeDelta = new Vector2(wide, hoverCard.sizeDelta.y);
            hoverTitle.rectTransform.sizeDelta = new Vector2(wide - 28f, hoverTitle.rectTransform.sizeDelta.y);
        }
        hoverInfo.text = InfoOf(hovered, at, false);
        float x = mouse.x / uiScale + 20f, y = mouse.y / uiScale - 16f;
        float w = hoverCard.sizeDelta.x, h = hoverCard.sizeDelta.y, maxX = screenW / uiScale - w - 8f;
        if (x > maxX) x = mouse.x / uiScale - w - 20f;
        if (y - h < 8f) y = h + 8f;
        hoverCard.anchoredPosition = new Vector2(Mathf.Max(8f, x), y);
    }

    void RefreshGizmo()
    {
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        for (int i = 0; i < 3; i++)
        {
            Vector2 v = new Vector2(Vector3.Dot(axes[i], mapRight), Vector3.Dot(axes[i], mapUp)) * 46f;
            float depth = Vector3.Dot(axes[i], mapForward); // positive: pointing away from you
            float length = Mathf.Max(0.5f, v.magnitude);
            gizmoLines[i].sizeDelta = new Vector2(length, 3f);
            gizmoLines[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            Color c = AxisColours[i];
            c.a = depth > 0.2f ? 0.55f : 1f;
            gizmoLines[i].GetComponent<Image>().color = c;
            gizmoLabels[i].color = c;
            gizmoLabels[i].rectTransform.anchoredPosition = v * (1f + 14f / Mathf.Max(8f, v.magnitude));
        }
    }
}
