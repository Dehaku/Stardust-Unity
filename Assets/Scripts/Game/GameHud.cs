using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The game's HUD (uGUI + TextMeshPro): a marker and edge pointer for each station (own colour and label), dock, sale and delivery prompts,
/// the tractor's target readout and a storage-full warning. Credits, the hold, power, fuel, heat, speed and rank are the HUD strip's
/// (HudStrip, filled in by GameHud.Strip.cs, with the job tracker and the toasts for notices and receipts); the old panels for them stay in the
/// scene but are switched off (RetirePanels). In build mode it also shows the part palette,
/// the ship's stats (Mass, acceleration each way, turning), what the build ghost's colour means and the build keys. The scene builder makes the canvas and
/// fills in the references below; this only updates them. It finds the ship through PlayerShip.Active.
/// </summary>
public partial class GameHud : MonoBehaviour
{
    [Header("Wiring (set by Stardust/Build Game Scene)")]
    [SerializeField] Canvas canvas;
    [SerializeField] TMP_Text creditsValue;
    [SerializeField] TMP_Text rankText;
    [SerializeField] RectTransform rankFill;
    [SerializeField] TMP_Text cargoLabel;
    [SerializeField] RectTransform cargoFill;
    [SerializeField] UnityEngine.UI.Image cargoFillImage;
    [SerializeField] TMP_Text cargoList;
    [SerializeField] TMP_Text warning;
    [SerializeField] TMP_Text prompt;
    [SerializeField] TMP_Text promptSub;
    UnityEngine.UI.Button promptButton;
    [SerializeField] TMP_Text notice;
    [SerializeField] CanvasGroup salePanel;
    [SerializeField] TMP_Text saleText;
    [SerializeField] TMP_Text flightText;
    [Tooltip("The station marker to copy: one is made for each station (kept switched off itself).")]
    [SerializeField] RectTransform marker;
    [SerializeField] RectTransform markerPointer;
    [SerializeField] TMP_Text markerLabel;
    [Tooltip("The tether's reticle and readout: follows the targeted body, or where the nose points.")]
    [SerializeField] RectTransform targetRoot;
    [SerializeField] TMP_Text reticleText;
    [SerializeField] TMP_Text targetText;
    [SerializeField] RectTransform questPanel;
    [SerializeField] TMP_Text questText;
    [SerializeField] TMP_Text toast;
    [Header("Build mode (set by Stardust/Build Game Scene)")]
    [Tooltip("The part palette panel: left side, shown only while building.")]
    [SerializeField] RectTransform buildPalette;
    [SerializeField] TMP_Text paletteText;
    [SerializeField] TMP_Text partInfoText;
    [Tooltip("The ship's stats panel: right side, shown only while building.")]
    [SerializeField] RectTransform buildStats;
    [SerializeField] TMP_Text statsText;
    [Tooltip("Why the ghost is green, amber or red, above the key help.")]
    [SerializeField] TMP_Text buildReason;
    [Tooltip("Retired like controlsHint: hidden always.")]
    [SerializeField] TMP_Text buildHelp;
    [Tooltip("Retired: the bottom hint bar is gone (the Keys page of the settings menu replaced it). An old scene may still hold the object; it is hidden when the HUD starts.")]
    [SerializeField] TMP_Text controlsHint;

    void Start()
    {
        if (controlsHint != null) controlsHint.gameObject.SetActive(false);
        RetirePanels();
    }

    /// <summary>
    /// The panels the HUD strip took over are switched off: credits and rank, the cargo panel, the power, fuel and heat panels, the speed text,
    /// the quest panel, the toast, the notice line and the sale receipt. The fields stay (the scene wires them); nothing shows them again.
    /// </summary>
    void RetirePanels()
    {
        Retire(creditsValue); Retire(rankText); Retire(cargoLabel); // children of the "Credits and rank" and "Storage" panels
        if (flightText != null) flightText.gameObject.SetActive(false);
        if (questPanel != null) questPanel.gameObject.SetActive(false);
        if (powerPanel != null) powerPanel.gameObject.SetActive(false);
        if (fuelPanel != null) fuelPanel.gameObject.SetActive(false);
        if (heatPanel != null) heatPanel.gameObject.SetActive(false);
        if (toast != null) toast.gameObject.SetActive(false);
        if (notice != null) notice.gameObject.SetActive(false);
        if (salePanel != null) salePanel.gameObject.SetActive(false);
    }

    /// <summary>Switches off the panel a text lives in (never the HUD's own canvas, when an old scene put the text straight on it).</summary>
    void Retire(TMP_Text text)
    {
        if (text == null) return;
        Transform parent = text.transform.parent;
        if (parent != null && parent != transform && parent.GetComponent<GameHud>() == null) parent.gameObject.SetActive(false);
        else text.gameObject.SetActive(false);
    }

    [Tooltip("HUD panels the station markers are kept out of (the strip's bar and tracker are added in code).")]
    [SerializeField] RectTransform[] avoidRects;

    [Header("Look")]
    [SerializeField] Color accent = new Color(0.5f, 0.89f, 1f);
    [SerializeField] Color good = new Color(0.55f, 1f, 0.7f);
    [SerializeField] Color alert = new Color(1f, 0.55f, 0.3f);
    [SerializeField] Color questColor = new Color(0.82f, 0.58f, 1f);
    [Tooltip("Kinds of matter listed under the storage bar.")]
    [SerializeField, Range(1, 8)] int listedMatters = 5;
    [Tooltip("Pixels the station markers keep from the screen edge.")]
    [SerializeField, Range(10, 200)] float markerMargin = 70f;
    [SerializeField, Range(1f, 20f)] float saleSeconds = 7f;
    [SerializeField, Range(0.5f, 10f)] float noticeSeconds = 2.5f;
    [SerializeField, Range(1f, 10f)] float toastSeconds = 4f;

    sealed class MarkerView
    {
        public RectTransform root, pointer;
        public TMP_Text label;
        public Graphic[] graphics;
        public int shownDistance = -1;
        public Color shownColor;
        // A station marker's waypoint key, and what it was made from (a station gets its layout id after it is made).
        public string stationKey, keyName;
        public long keyId;
        public int frame;
    }

    Ship ship;
    Player player;
    OrbitCamera orbit;
    ShipBuildMode build;
    readonly StringBuilder sb = new StringBuilder(256);
    readonly StringBuilder sb2 = new StringBuilder(256);
    readonly List<KeyValuePair<Matter, float>> top = new List<KeyValuePair<Matter, float>>();
    readonly Dictionary<Station, MarkerView> markers = new Dictionary<Station, MarkerView>();
    readonly BodyContents targetContents = new BodyContents();
    readonly List<KeyValuePair<Matter, float>> bodyLines = new List<KeyValuePair<Matter, float>>();
    float shownTextStamp = -1f;
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    void OnDisable() => Unhook();

    void OnDestroy()
    {
        Waypoints.Unregister(waypoints);
        if (strip != null) Destroy(strip.gameObject);
        strip = null;
    }

    void Unhook()
    {
        if (ship == null || player == null) { ship = null; return; }
        player.Sold -= OnSold;
        player.BodyDelivered -= OnBodyDelivered;
        player.Notice -= OnNotice;
        ship = null;
    }

    /// <summary>The HUD reads another ship: what it cached from the old one is looked up again.</summary>
    void Rebind(Ship s)
    {
        ship = s;
        orbit = s.GetComponent<OrbitCamera>();
        build = s.Build;
        if (heat != null) heat.Notice -= OnNotice;
        cargoBays = null; clampSet = null; heat = null; hyper = null; power = null; tools = null;
    }

    void Hook(Ship s)
    {
        ship = s;
        player = Player.Active;
        orbit = s.GetComponent<OrbitCamera>();
        build = s.Build;
        // Once each, even when the ship it was hooked to went without an Unhook.
        player.Sold -= OnSold; player.Sold += OnSold;
        player.BodyDelivered -= OnBodyDelivered; player.BodyDelivered += OnBodyDelivered;
        player.Notice -= OnNotice; player.Notice += OnNotice;
        BuildCatalog.Ensure(); // build mode's part catalog window, made in code
        if (strip == null) strip = HudStrip.Create();
        if (marker != null) marker.gameObject.SetActive(false); // the template
    }

    string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

    /// <summary>
    /// Sets a text from a builder, only when it changed. (TMP's SetText(StringBuilder) kept stale characters of a longer
    /// earlier text, e.g. fragments of an old quest line, so a whole string is set instead.)
    /// </summary>
    static void Put(TMP_Text text, StringBuilder builder)
    {
        if (text == null) return;
        string s = builder.ToString();
        if (text.text != s) text.text = s;
    }

    /// <summary>A sale as a toast: the total on top, what sold (the biggest few kinds) and the station's rate under it.</summary>
    void OnSold(SaleReceipt receipt)
    {
        if (strip == null) return;
        sb.Clear();
        int shown = 0;
        foreach (SaleReceipt.Line line in receipt.Lines)
        {
            if (shown++ >= 3) break;
            if (shown > 1) sb.Append("   ");
            sb.Append("<color=#").Append(Hex(AsteroidOres.UiColor(line.Matter))).Append('>').Append(MatterInfo.DisplayName(line.Matter)).Append("</color> ").Append(line.Mass.ToString("0.0", Culture));
        }
        if (receipt.Lines.Count > 3) sb.Append("   +").Append(receipt.Lines.Count - 3).Append(" more");
        sb.Append("   <color=#").Append(Hex(dimColor)).Append(">station pays ").Append(Mathf.RoundToInt(receipt.BuyRate * 100f)).Append("%</color>");
        strip.Toast("SALE COMPLETE   <color=#" + Hex(good) + ">+" + receipt.TotalCredits.ToString("N0", Culture) + " CR</color>", sb.ToString(), accent, saleSeconds * 0.7f);
    }

    /// <summary>A body delivery (sold whole, or a Quest) as a toast, like a sale.</summary>
    void OnBodyDelivered(BodyReceipt receipt)
    {
        if (strip == null) return;
        bool quest = receipt.Kind == DeliveryKind.Quest;
        Color head = receipt.Kind == DeliveryKind.Cargo ? new Color(1f, 0.78f, 0.35f) : accent;
        sb.Clear();
        bool ground = receipt.Kind == DeliveryKind.Ground;
        if (receipt.Note != null) sb.Append(receipt.BodyName).Append(": ").Append(receipt.Note);
        else if (ground) sb.Append(receipt.BodyName).Append(": ").Append(receipt.TotalMass.ToString("N0", Culture)).Append(" Mass into the vault");
        else sb.Append(receipt.BodyName).Append(" delivered, ").Append(receipt.Multiplier.ToString("0.0#", Culture)).Append("x its value of ").Append(receipt.BaseValue.ToString("N0", Culture));
        if (quest)
        {
            // A job's news stays up long, with the level or blueprint it brought (they would take its place a moment later).
            var lines = new List<string> { sb.ToString() };
            List<string> news = player.State != null ? player.State.TakeQuestNews() : null;
            if (news != null) lines.AddRange(news);
            QuestDesk.ShowDone("QUEST COMPLETE", receipt.TotalCredits, lines);
            return;
        }
        int shown = 0;
        foreach (BodyReceipt.Line line in receipt.Lines)
        {
            if (shown++ >= 3) break;
            sb.Append(shown == 1 ? "   " : "  ").Append("<color=#").Append(Hex(AsteroidOres.UiColor(line.Matter))).Append('>').Append(MatterInfo.DisplayName(line.Matter)).Append("</color> ").Append(line.Mass.ToString("0", Culture));
        }
        if (receipt.Lines.Count > 3) sb.Append("  +").Append(receipt.Lines.Count - 3).Append(" more");
        if (ground) strip.Toast(receipt.TotalCredits > 0 ? "SWALLOWED   <color=#" + Hex(good) + ">+" + receipt.TotalCredits.ToString("N0", Culture) + " CR</color>" : "SWALLOWED", sb.ToString(), EngineSite.Marker, saleSeconds * 0.7f);
        else strip.Toast("BODY SOLD   <color=#" + Hex(good) + ">+" + receipt.TotalCredits.ToString("N0", Culture) + " CR</color>", sb.ToString(), head, saleSeconds * 0.7f);
    }

    void OnNotice(string message)
    {
        if (strip == null) return;
        // A refused delivery's reason is already under the prompt's title: don't say it twice.
        if (ship != null && player.Delivery.State == DeliveryState.Refused && message == player.Delivery.Message) { MessageLog.Add(message, MessageKind.Warning); return; }
        strip.Toast(message, null, Color.white, Mathf.Max(noticeSeconds, 3f));
    }

    // Extension points, each implemented in its own file (GameHud.Economy.cs, GameHud.Power.cs, GameHud.Builders.cs). Each runs
    // once per frame after the rest of the HUD, while the ship and its state exist.
    partial void UpdateEconomy(PlayerState state);
    partial void UpdatePower(PlayerState state);
    partial void UpdateBuilders(PlayerState state);
    // Milestone 7 (GameHud.Crafting.cs, .Fuel.cs, .Heat.cs, .Cargo.cs, .Palette.cs).
    partial void UpdateFuel(PlayerState state);
    partial void UpdateHeat(PlayerState state);
    partial void UpdateCargoBays(PlayerState state);
    partial void UpdatePalettePages(PlayerState state);
    partial void UpdateTools(PlayerState state);
    partial void UpdateHyper(PlayerState state);
    partial void UpdateHarvest(PlayerState state); // GameHud.Harvest.cs: the harvest strip
    /// <summary>Extra text after a part's line in the build palette (owned count, price). Implemented by GameHud.Economy.cs.</summary>
    partial void PaletteSuffix(PartKind kind, ref string suffix);

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Hud.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (ship == null)
        {
            if (Pilot.Ship == null || Player.Active == null) return;
            Hook(Pilot.Ship);
        }
        else if (Pilot.Ship != null && ship != Pilot.Ship) Rebind(Pilot.Ship); // the player flies another ship: the HUD reads that one now
        PlayerState state = player.State;
        if (state == null) return;

        UpdatePrompts(state);
        UpdateMarkers();
        UpdateSale();
        UpdateTractor();
        UpdateBuild();
        UpdateEconomy(state);
        UpdatePower(state);
        UpdateBuilders(state);
        UpdateFuel(state);
        UpdateHeat(state);
        UpdateCargoBays(state);
        UpdatePalettePages(state);
        UpdateTools(state);
        UpdateHyper(state);
        UpdateHarvest(state);
        UpdateStrip(state);
    }

    float grinderWarnTimer;
    string grinderWarnRaw, grinderWarnShown, grinderWarnCurrent;

    /// <summary>
    /// The warning of a grinder on the flown ship or a ship docked with it that works a body no clamp or tether holds (or jams), or null. Checked
    /// four times a second; the shown strings are cached (no garbage per frame).
    /// </summary>
    string GrinderWarning()
    {
        grinderWarnTimer -= Time.unscaledDeltaTime;
        if (grinderWarnTimer > 0f) return grinderWarnCurrent;
        grinderWarnTimer = 0.25f;
        string raw = null;
        Ship root = HeldLayers.RootOf(Pilot.Ship);
        Ship me = Pilot.Ship;
        if (me != null && me.Anchor != null && me.Anchor.Anchored && me.Flight != null && (me.Flight.MoveInput.sqrMagnitude > 0.01f || me.Flight.TurnInput.sqrMagnitude > 0.01f))
            raw = "Anchored: release the anchor in the grinder's panel to fly";
        var ships = Ship.All;
        for (int i = 0; i < ships.Count && raw == null; i++)
        {
            Ship s = ships[i];
            if (s == null || s.Grinder == null) continue;
            string w = s.Grinder.HudWarning;
            if (w == null) continue;
            if (s == Pilot.Ship || (s.Docked && HeldLayers.RootOf(s) == root)) raw = w;
        }
        if (raw != grinderWarnRaw)
        {
            grinderWarnRaw = raw;
            grinderWarnShown = raw == null ? null : "<size=55%>" + raw + "</size>";
        }
        grinderWarnCurrent = grinderWarnShown;
        return grinderWarnCurrent;
    }

    void UpdatePrompts(PlayerState state)
    {
        // Only a ship with a grinder has a grinder to go offline (a tug or a clamp ship with no storage isn't warned).
        bool grinds = ship.Assembly == null || ship.Assembly.Stats == null || ship.Assembly.Stats.HasGrinder;
        bool full = grinds && ship.Storage.IsFull;
        string flareWarn = FlareWarning();
        if (flareWarn != null) full = false; // a flare comes first
        string grindWarn = full ? null : flareWarn ?? GrinderWarning();
        // Kept for F1's Messages tab too (once while it stays up).
        MessageLog.Standing("grinder", full ? (ship.Storage.Capacity <= 0f ? "NO STORAGE BAY: GRINDER OFFLINE" : "STORAGE FULL: GRINDER OFFLINE") : flareWarn == null ? grindWarn : null, MessageKind.Warning);
        if (warning != null)
        {
            warning.gameObject.SetActive(full || grindWarn != null);
            if (!full && grindWarn != null)
            {
                if (warning.text != grindWarn) warning.text = grindWarn;
                warning.color = new Color(1f, 0.82f, 0.35f, 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 4f));
            }
            if (full)
            {
                string line = ship.Storage.Capacity <= 0f ? "NO STORAGE BAY: GRINDER OFFLINE" : "STORAGE FULL: GRINDER OFFLINE";
                if (warning.text != line) warning.text = line;
                Color c = alert;
                c.a = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
                warning.color = c;
            }
        }

        string main = null, sub = null;
        Color color = accent;
        Station station = player.Station;
        bool atWreck = DerelictPrompt.Describe(player, ship, out main, out sub, out color); // a derelict in reach comes before any station
        if (!atWreck) color = accent;
        if (!atWreck) switch (player.Dock)
        {
            case DockStatus.Ready when station is EngineSite site:
                site.Prompt(player, out main, out sub);
                color = good;
                break;
            case DockStatus.Ready when station is ExchangeStation exchange:
                main = "[T]  OPEN EXCHANGE";
                sub = $"{exchange.StationName}: pay in matter from your hold for rare materials";
                color = good;
                break;
            case DockStatus.Ready when station is TradeStation trade:
                main = "[T]  OPEN CARGO";
                int worth = trade.Quote(player.State, ship.Storage); // capped by the station's credit pool
                sub = ship.Storage.IsEmpty ? "Cargo hold is empty: buy here in the Cargo tab"
                                           : $"Sell or buy in the Cargo tab. The station can pay {worth.ToString("N0", Culture)} credits for your cargo ({Mathf.RoundToInt(trade.BuyRate * 100f)}% of price)";
                color = good;
                break;
            case DockStatus.Ready when station != null && station.BuysBodies:
                BodyPrompt(station, out main, out sub, out color);
                break;
            case DockStatus.TooFast:
                main = "SLOW DOWN TO DOCK";
                sub = $"{ship.Speed:0.0} / {player.Station.MaxDockSpeed:0} m/s     [X] brake";
                color = alert;
                break;
            default:
                if (full && ship.Storage.Capacity > 0f) { main = "FLY TO THE TRADE STATION TO SELL"; color = alert; }
                break;
        }
        if (prompt != null)
        {
            // Clicking the prompt does what its key does (opens the Cargo tab at a Trade station, delivers at the others).
            if (promptButton == null)
            {
                promptButton = prompt.gameObject.AddComponent<UnityEngine.UI.Button>();
                promptButton.transition = UnityEngine.UI.Selectable.Transition.None;
                promptButton.onClick.AddListener(() => { if (Player.Active != null) Player.Active.TryInteract(); });
            }
            prompt.raycastTarget = player.Dock == DockStatus.Ready || atWreck;
            prompt.gameObject.SetActive(main != null);
            // Only when it changes: TMP's SetText makes a fresh copy of the text every call (garbage every frame).
            if (main != null) { if (main != promptShown) { promptShown = main; prompt.SetText(main); } prompt.color = color; }
        }
        if (promptSub != null)
        {
            promptSub.gameObject.SetActive(sub != null);
            if (sub != null && sub != promptSubShown) { promptSubShown = sub; promptSub.SetText(sub); }
        }
    }

    /// <summary>The prompt at a Mining or Quest station, from what delivering the best body inside the dock radius (the intake sphere, at a Mining station) would do.</summary>
    void BodyPrompt(Station station, out string main, out string sub, out Color color)
    {
        DeliveryQuote quote = player.Delivery;
        bool quest = station.Kind == StationKind.Quest;
        bool cargo = station.Kind == StationKind.Cargo;
        color = accent;
        switch (quote.State)
        {
            case DeliveryState.Ready:
                main = $"[T]  DELIVER {quote.BodyName.ToUpperInvariant()}";
                sub = quest
                    ? $"Pays {quote.Credits.ToString("N0", Culture)} credits: {((QuestStation)station).BodyPayText} of {quote.Value.ToString("N0", Culture)}"
                    : $"Pays {quote.Credits.ToString("N0", Culture)} credits: {Mathf.RoundToInt(Economy.CargoBuyRate * 100f)}% of its value of {quote.Value.ToString("N0", Culture)}";
                color = good;
                break;
            case DeliveryState.Scanning:
                main = "SCANNING...";
                sub = $"{quote.BodyName}: counting what it's made of";
                break;
            case DeliveryState.Refused:
                bool intakeBusy = station is CargoStation busyStation && busyStation.IsBusy;
                main = intakeBusy ? "INTAKE PROCESSING" : "THIS BODY WON'T DO";
                sub = quote.Message;
                color = alert;
                break;
            case DeliveryState.BodyFar:
                if (cargo)
                {
                    main = "BRING THE BODY INTO THE INTAKE SPHERE";
                    sub = $"{quote.BodyName} is still outside the intake sphere     tether [F] or clamp [L] it in";
                    break;
                }
                main = "BRING THE BODY INSIDE THE DOCK RADIUS";
                sub = $"{quote.BodyName} is still outside {station.StationName.ToLowerInvariant()}'s range     tether [F] or clamp [L] it in";
                break;
            default:
                if (cargo)
                {
                    bool processing = station is CargoStation processingStation && processingStation.IsBusy;
                    main = processing ? "INTAKE PROCESSING" : "BRING A BODY TO THE INTAKE SPHERE";
                    sub = processing ? CargoIntake.BusyMessage(((CargoStation)station).Remaining) : "Put a whole body in the green sphere at the station's opening to sell it";
                    if (processing) color = alert;
                    break;
                }
                BodyRequest request = quest ? (station as QuestStation)?.Request : null;
                main = quest ? "[T]  JOBS AND BLUEPRINTS" : "BRING A BODY INSIDE THE DOCK RADIUS";
                sub = request != null ? $"Wanted: {request.Describe()}     bring a body inside the dock radius" : quest ? "Take a job here, or buy a blueprint" : "Bring a body inside the dock radius to sell it whole";
                break;
        }
    }

    // ------------------------------------------------------------------ station markers

    /// <summary>Half the marker template's icon (its diamond, corner to corner), in canvas units.</summary>
    const float MarkerIconHalf = 16f;
    /// <summary>What the right-click menu and the map's waypoint panel know of this HUD's markers: every one is reported each frame, also the ones switched off.</summary>
    readonly WaypointSource waypoints = new WaypointSource();
    readonly List<Station> goneStations = new List<Station>();

    static string StationKeyOf(MarkerView view, Station station)
    {
        if (view.stationKey == null || view.keyId != station.GeneratedId || !ReferenceEquals(view.keyName, station.StationName))
        {
            view.keyId = station.GeneratedId;
            view.keyName = station.StationName;
            view.stationKey = station.StationKey;
        }
        return view.stationKey;
    }

    /// <summary>Takes away the markers of stations that are gone (unloaded far behind): they would stay where they last were on the screen.</summary>
    void DropGoneStations()
    {
        goneStations.Clear();
        foreach (KeyValuePair<Station, MarkerView> pair in markers)
            if (pair.Value.frame != Time.frameCount) goneStations.Add(pair.Key);
        for (int i = 0; i < goneStations.Count; i++)
        {
            MarkerView view = markers[goneStations[i]];
            markers.Remove(goneStations[i]);
            if (view.root != null) Destroy(view.root.gameObject);
        }
    }

    MarkerView ViewFor(Station station)
    {
        if (markers.TryGetValue(station, out MarkerView view)) return view;
        view = NewMarkerView(station.StationName);
        if (view == null) return null;
        markers[station] = view;
        return view;
    }

    void UpdateMarkers()
    {
        Camera cam = Camera.main;
        if (marker == null) return;
        BeginMarkerPass();
        Waypoints.Register(waypoints);
        waypoints.Begin();
        IReadOnlyList<Station> stations = Station.All;
        for (int i = 0; i < stations.Count; i++)
        {
            Station station = stations[i];
            if (station == null) continue;
            MarkerView view = ViewFor(station);
            if (view == null) continue;
            view.frame = Time.frameCount;
            Vector3 world = station.MarkerPosition;
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Station, 0, StationKeyOf(view, station)), station.StationName, station.MarkerColor, WorldOrigin.ToGalactic(world));
            waypoint.Thing = station;
            if (!waypoint.Drawable || cam == null || canvas == null) { view.root.gameObject.SetActive(false); continue; }
            view.root.gameObject.SetActive(true);

            PlaceMarker(view, world, cam, out _);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, station.MarkerColor);

            int metres = Mathf.RoundToInt(Vector3.Distance(ship.transform.position, world));
            if (view.label != null && metres != view.shownDistance)
            {
                view.shownDistance = metres;
                sb.Clear();
                sb.Append(station.StationName.ToUpperInvariant()).Append("\n<size=80%>").Append(metres.ToString("N0", Culture)).Append(" m</size>");
                Put(view.label, sb);
            }
        }
        DropGoneStations();
        UpdateFieldMarker(cam);
        UpdateBodyMarkers(cam);
        UpdateStarMarkers(cam);
        UpdateOwnMarkers(cam);
        SpreadMarkers();
    }

    partial void UpdateFieldMarker(Camera cam);
    partial void UpdateBodyMarkers(Camera cam);
    partial void UpdateStarMarkers(Camera cam);
    partial void UpdateOwnMarkers(Camera cam);

    /// <summary>A marker view copied from the station marker template.</summary>
    MarkerView NewMarkerView(string name)
    {
        if (marker == null) return null;
        RectTransform root = Instantiate(marker, marker.parent);
        root.name = "Marker: " + name;
        root.gameObject.SetActive(true);
        root.SetAsFirstSibling(); // markers are drawn under every panel
        return new MarkerView
        {
            root = root,
            pointer = root.Find("Pointer") as RectTransform,
            label = root.GetComponentInChildren<TMP_Text>(true),
            graphics = root.GetComponentsInChildren<Graphic>(true),
        };
    }

    void TintMarker(MarkerView view, Color tint)
    {
        if (view.shownColor == tint) return;
        view.shownColor = tint;
        foreach (Graphic g in view.graphics) if (g != null) g.color = tint;
    }

    /// <summary>
    /// Puts a marker over a world point, or on the screen's edge with its pointer showing the way when the point is off screen. Returns where
    /// it went, in screen pixels.
    /// </summary>
    Vector2 PlaceMarker(MarkerView view, Vector3 world, Camera cam, out bool offScreen)
    {
        Vector3 viewPoint = cam.WorldToScreenPoint(world);
        bool behind = viewPoint.z < 0f;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 offset = new Vector2(viewPoint.x, viewPoint.y) - centre;
        if (behind) offset = -offset; // WorldToScreenPoint mirrors points behind the camera
        if (offset.sqrMagnitude < 1f) offset = Vector2.up;

        float halfW = Mathf.Max(1f, centre.x - markerMargin), halfH = Mathf.Max(1f, centre.y - markerMargin);
        float scaleX = halfW / Mathf.Max(1e-3f, Mathf.Abs(offset.x)), scaleY = halfH / Mathf.Max(1e-3f, Mathf.Abs(offset.y));
        float scale = Mathf.Min(scaleX, scaleY);
        offScreen = behind || scale < 1f;
        Vector2 screen = offScreen ? centre + offset * Mathf.Min(scale, 1e6f) : centre + offset;
        screen = KeepOutOfPanels(screen);
        NoteMarker(view, screen, offScreen, scaleY <= scaleX);

        view.root.anchoredPosition = screen / Mathf.Max(0.01f, canvas.scaleFactor);
        if (view.pointer != null)
        {
            view.pointer.gameObject.SetActive(offScreen);
            if (offScreen) view.pointer.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg);
        }
        return screen;
    }

    readonly Vector3[] corners = new Vector3[4];

    /// <summary>Moves a marker's screen position (pixels) out of the HUD panels, to the nearest side of whichever it's in (with room for its label).</summary>
    Vector2 KeepOutOfPanels(Vector2 screen)
    {
        const float pad = 40f;
        for (int pass = 0; pass < 2; pass++)
            foreach (RectTransform rect in avoidRects ?? System.Array.Empty<RectTransform>())
            {
                if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                screen = PushOut(screen, rect, pad);
            }
        // The strip's bar and its job tracker (own canvas), the same way.
        if (strip != null && strip.isActiveAndEnabled)
            for (int pass = 0; pass < 2; pass++)
            {
                RectTransform bar = strip.BarRect, list = strip.TrackerRect;
                if (bar != null) screen = PushOut(screen, bar, pad);
                if (list != null && list.gameObject.activeInHierarchy) screen = PushOut(screen, list, pad);
                if (toolsBar != null && toolsBar.Showing) screen = PushOut(screen, toolsBar.Bar, pad);
                if (toolsBar != null && toolsBar.Plate.gameObject.activeInHierarchy) screen = PushOut(screen, toolsBar.Plate, pad);
            }
        return new Vector2(Mathf.Clamp(screen.x, 20f, Screen.width - 20f), Mathf.Clamp(screen.y, 20f, Screen.height - 20f));
    }

    /// <summary>A screen point moved out of a rect (grown by Pad), to its nearest side.</summary>
    Vector2 PushOut(Vector2 screen, RectTransform rect, float pad)
    {
        rect.GetWorldCorners(corners); // an overlay canvas: world corners are screen pixels
        float xMin = corners[0].x - pad, yMin = corners[0].y - pad, xMax = corners[2].x + pad, yMax = corners[2].y + pad;
        if (screen.x < xMin || screen.x > xMax || screen.y < yMin || screen.y > yMax) return screen;
        float left = screen.x - xMin, right = xMax - screen.x, down = screen.y - yMin, up = yMax - screen.y;
        float least = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
        if (least == left) screen.x = xMin;
        else if (least == right) screen.x = xMax;
        else if (least == down) screen.y = yMin;
        else screen.y = yMax;
        return screen;
    }

    // ------------------------------------------------------------------ tractor target, quest

    const float TargetBoxHeight = 340f; // the target readout's height in canvas units (the builder makes the box this tall)
    bool receiptVisible;

    // The readout's key hints, with the keys the player bound; made again only when the bindings change.
    int tetherKeysVersion = -1;
    string latchedKeys, latchKey;

    void RefreshTetherKeys()
    {
        if (latchKey != null && tetherKeysVersion == KeyBindings.Version) return;
        tetherKeysVersion = KeyBindings.Version;
        string tractor = KeyBindings.KeyText("Ship", "Tractor", "F");
        latchedKeys = "\n[" + ReelKey("positive", "R") + "] reel in   [" + ReelKey("negative", "G") + "] reel out   [" + tractor + "] release</size>";
        latchKey = "   [" + tractor + "] latch";
    }

    /// <summary>The key of one direction of the Reel axis (positive winds the tether in).</summary>
    static string ReelKey(string part, string fallback)
    {
        foreach (KeyRow row in KeyBindings.Rows)
            if (row.Map == "Ship" && row.ActionName == "Reel" && row.Action.bindings[row.BindingIndex].name == part) return row.Display;
        return fallback;
    }

    void UpdateTractor()
    {
        if (targetRoot == null) return;
        TowingTether beam = ship.Tether;
        SensorArray sensor = ship.Sensor;
        Camera cam = Camera.main;
        bool tetherOn = beam != null && beam.Installed && (beam.Latched || !beam.BeamHasKey), // a Tractor beam marks its own aim (TractorReadout)
            sensorOn = sensor != null && sensor.Installed;
        if ((!tetherOn && !sensorOn) || cam == null || canvas == null || (build != null && build.Active)) { targetRoot.gameObject.SetActive(false); return; }

        // The body: on the tether, else under the tether's aim, else under the Sensor Array's.
        AsteroidBody body = tetherOn ? (beam.Latched ? beam.LatchedBody : beam.Target) : null;
        bool latched = tetherOn && beam.Latched;
        bool bySensor = false;
        if (body == null && sensorOn && sensor.Target != null) { body = sensor.Target; bySensor = true; }
        float aimRange = tetherOn ? beam.Range : SensorRules.Range;
        Vector3 aim;
        if (body != null) aim = latched ? body.transform.position : bySensor ? sensor.TargetPoint : beam.TargetPoint;
        else if (orbit != null && orbit.Active) aim = cam.transform.position + cam.transform.forward * aimRange;
        else aim = (tetherOn ? beam.EmitterPosition : ship.transform.position) + (tetherOn ? beam.AimForward : ship.transform.forward) * aimRange;

        Vector3 view = cam.WorldToScreenPoint(aim);
        if (view.z <= 0f) { targetRoot.gameObject.SetActive(false); return; }
        targetRoot.gameObject.SetActive(true);
        float m = markerMargin, scaleFactor = Mathf.Max(0.01f, canvas.scaleFactor);
        Vector2 screen = new Vector2(Mathf.Clamp(view.x, m, Screen.width - 580f * scaleFactor), Mathf.Clamp(view.y, m, Screen.height - m));
        targetRoot.anchoredPosition = screen / scaleFactor;

        if (reticleText != null)
        {
            reticleText.color = latched ? Color.Lerp(good, alert, beam.Tension) : body != null ? accent : new Color(1f, 1f, 1f, 0.45f);
            string mark = latched ? "<b>( + )</b>" : body != null ? "<b>[ + ]</b>" : "+";
            if (reticleText.text != mark) reticleText.text = mark;
        }
        if (targetText == null) return;
        // Not while a receipt is up (it sits in the middle of the screen, where the reticle usually is).
        if (body == null || receiptVisible) { targetText.gameObject.SetActive(false); return; }
        targetText.gameObject.SetActive(true);
        // The readout hangs down from the reticle's height: near the bottom of the screen it's lifted so it stays on screen.
        float lift = Mathf.Max(0f, (TargetBoxHeight * scaleFactor - screen.y) / scaleFactor);
        targetText.rectTransform.anchoredPosition = new Vector2(50f, 24f + lift);

        // The text changes slowly: a few times a second is plenty.
        if (Time.unscaledTime - shownTextStamp < 0.1f) return;
        shownTextStamp = Time.unscaledTime;
        RefreshTetherKeys();
        // Mass, value and makeup need a Sensor Array that can read this body; sensorWhy says why not.
        string sensorWhy = SensorWhy(sensor, body, latched ? beam.Distance : bySensor ? sensor.TargetDistance : tetherOn ? Vector3.Distance(beam.EmitterPosition, beam.TargetPoint) : 0f);
        bool known = sensorWhy == null;
        bool ready = known && BodyLedger.Read(body, targetContents);
        sb.Clear();
        sb.Append("<b>").Append(body.name).Append("</b>");
        if (latched) sb.Append("  <size=70%><color=#").Append(Hex(good)).Append(">LATCHED</color></size>");
        sb.Append('\n');
        if (!known) sb.Append("<color=#7B8794>").Append(sensorWhy).Append("</color>");
        else if (!body.HasComposition) sb.Append("<color=#7B8794>scanning...</color>");
        else sb.Append(targetContents.TotalMass.ToString("N0", Culture)).Append(" Mass   <color=#").Append(Hex(good)).Append(">~")
               .Append(System.Math.Round((double)targetContents.Value).ToString("N0", Culture)).Append(" cr</color>").Append(ready ? "" : " <size=70%>(recounting)</size>");
        if (latched)
        {
            sb.Append("\n<size=70%>tether ").Append(beam.TetherLength.ToString("0", Culture)).Append(" m, ends ").Append(beam.Distance.ToString("0", Culture))
              .Append(" m, tension ").Append(Mathf.RoundToInt(beam.Tension * 100f)).Append("%");
            sb.Append(beam.Held > 0.5f ? "  (held to the grinder)" : "").Append(latchedKeys);
        }
        else
        {
            float shown = bySensor ? sensor.TargetDistance : tetherOn ? Vector3.Distance(beam.EmitterPosition, beam.TargetPoint) : 0f;
            sb.Append("\n<size=70%>").Append(shown.ToString("0", Culture)).Append(" m");
            // What the sensor's aim is on (a reticle for the other tools): the element of the rock under it.
            if (known && sensorOn && sensor.Target == body && sensor.TargetMatterKnown)
                sb.Append("   aim on <color=#").Append(Hex(AsteroidOres.UiColor(sensor.TargetMatter))).Append("><b>").Append(MatterInfo.DisplayName(sensor.TargetMatter)).Append("</b></color>");
            sb.Append(tetherOn ? latchKey : "").Append("</size>");
        }

        // What it's made of: one compact table, the biggest kinds first.
        if (known && body.HasComposition && targetContents.TotalMass > 0f)
        {
            targetContents.Lines(bodyLines);
            bodyLines.Sort((a, b) => b.Value.CompareTo(a.Value));
            float total = targetContents.TotalMass;
            sb.Append("\n<size=70%><color=#7B8794>MATTER<pos=46%>MASS<pos=74%>SHARE</color>");
            int rows = Mathf.Min(5, bodyLines.Count);
            for (int i = 0; i < rows; i++)
            {
                KeyValuePair<Matter, float> line = bodyLines[i];
                sb.Append("\n<color=#").Append(Hex(AsteroidOres.UiColor(line.Key))).Append('>').Append(MatterInfo.DisplayName(line.Key)).Append("</color><pos=46%>")
                  .Append(line.Value.ToString(line.Value < 10f ? "0.00" : "0.0", Culture)).Append("<pos=74%>").Append((line.Value / total * 100f).ToString("0.0", Culture)).Append('%');
            }
            if (bodyLines.Count > rows) sb.Append("\n<color=#7B8794>+ ").Append(bodyLines.Count - rows).Append(" more</color>");
            sb.Append("\n<b>Total</b><pos=46%><b>").Append(total.ToString("0.0", Culture)).Append("</b></size>");
        }

        // Does it meet the quest?
        QuestStation quest = QuestStation.Active;
        if (known && quest != null && quest.Request != null && body.HasComposition)
        {
            string why = quest.Request.WhyNot(targetContents);
            if (why == null) sb.Append("\n<size=75%><color=#").Append(Hex(questColor)).Append(">meets the quest: ").Append(Economy.QuestPayout(targetContents).ToString("N0", Culture)).Append(" cr</color></size>");
        }
        Put(targetText, sb);
    }

    /// <summary>Why the ship can't read this body (SensorRules texts), or null when it can.</summary>
    static string SensorWhy(SensorArray sensor, AsteroidBody body, float distance) =>
        sensor == null ? SensorRules.Unknown : sensor.Why(body, distance);

    string promptShown, promptSubShown;

    /// <summary>No receipt panel any more (sales and deliveries are toasts), so nothing hides the tractor's readout.</summary>
    void UpdateSale() => receiptVisible = false;

    // ------------------------------------------------------------------ build mode

    float buildStamp = -1f;
    readonly Vector3[] statsCorners = new Vector3[4];

    static bool PointerIn(RectTransform rect, Vector2 screen) =>
        rect != null && rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, null);

    void UpdateBuild()
    {
        bool on = build != null && build.Active;
        if (buildPalette != null) buildPalette.gameObject.SetActive(false); // the part catalog (BuildCatalog) took its place
        if (buildStats != null) buildStats.gameObject.SetActive(on);
        if (buildReason != null) buildReason.gameObject.SetActive(on);
        if (buildHelp != null) buildHelp.gameObject.SetActive(false); // the bottom key help is retired; the Keys page shows them
        if (build == null) return;
        BuildCatalog.StatsLeft = 0f;
        if (on && buildStats != null && buildStats.gameObject.activeInHierarchy)
        {
            buildStats.GetWorldCorners(statsCorners); // screen pixels: the HUD canvas is Screen Space Overlay
            BuildCatalog.StatsLeft = statsCorners[0].x;
        }
        Vector2 pointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        build.PointerOverUi = HudArranger.Arranging || CraftingWindow.PointerOver || WindowFrame.Over(pointer) || HudStrip.PointerOver(pointer) || (on && (BuildCatalog.PointerOver || PointerIn(buildStats, pointer)));
        if (!on) return;

        // The reason under the ghost (or what the last action said), coloured like the ghost.
        if (buildReason != null)
        {
            string message = build.Message;
            Color color = message != null ? accent : !build.GhostShown ? new Color(0.7f, 0.78f, 0.85f) : !build.GhostValid ? alert : build.GhostWarning ? new Color(1f, 0.82f, 0.35f) : good;
            string text = message ?? build.Reason;
            if (build.Hover != null && message == null) text += "      <size=70%>pointing at: " + build.Hover.Label.ToLowerInvariant() + "   [X] remove</size>";
            if (buildReason.text != text) buildReason.text = text;
            buildReason.color = color;
        }

        // The rest changes slowly: a few times a second is plenty.
        if (Time.unscaledTime - buildStamp < 0.1f) return;
        buildStamp = Time.unscaledTime;
        BuildStats();
    }

    void BuildStats()
    {
        if (statsText == null || ship.Assembly == null || ship.Assembly.Stats == null) return;
        ShipStats stats = ship.Assembly.Stats;
        UpdatePreview();
        sb.Clear();
        sb.Append("<size=70%><color=#7B8794>SHIP</color></size>\n");
        sb.Append("Mass <b>").Append(stats.Mass.ToString("N0", Culture)).Append("</b>");
        float cargo = ship.Assembly != null ? ship.Assembly.CargoMass : 0f;
        if (cargo > 0.5f) sb.Append(" <color=#8FA3B8>(").Append(cargo.ToString("N0", Culture)).Append(" cargo)</color>");
        if (Previewing) sb.Append(" <color=#FFB340>+").Append((previewAfter.Mass - previewBefore.Mass).ToString("N0", Culture)).Append("</color>");
        sb.Append("<pos=48%>Parts <b>").Append(stats.PartCount).Append("</b>");
        if (ship.Assembly.ScaffoldCount > 0) sb.Append(" <size=70%><color=#").Append(Hex(accent)).Append(">+").Append(ship.Assembly.ScaffoldCount).Append(" building</color></size>");
        sb.Append("\nCargo <b>").Append(stats.StorageCapacity.ToString("N0", Culture)).Append("</b><pos=48%>COM <size=80%>")
          .Append(stats.Com.X.ToString("0.0", Culture)).Append(' ').Append(stats.Com.Y.ToString("0.0", Culture)).Append(' ').Append(stats.Com.Z.ToString("0.0", Culture)).Append("</size>");

        sb.Append("\n\n<size=70%><color=#7B8794>MAX ACCELERATION  m/s²</color></size>");
        int[] order = { 4, 5, 2, 3, 1, 0 }; // forward back, up down, left right
        for (int i = 0; i < order.Length; i++)
        {
            int dir = order[i];
            float a = stats.MaxAcceleration(dir);
            sb.Append(i % 2 == 0 ? "\n" : "<pos=48%>").Append(ShipDirs.Name(dir)).Append(" <color=#").Append(Hex(a > 0f ? good : alert)).Append("><b>").Append(a.ToString("0.0", Culture)).Append("</b></color>");
            if (Previewing) sb.Append(Changed(a, PreviewAcceleration(stats, dir), "0.0"));
        }
        if (stats.PhotonCount > 0)
        {
            sb.Append("\n<size=75%><color=#7B8794>With no propellant (photon thrusters):</color>");
            for (int i = 0; i < order.Length; i++)
            {
                float a = stats.MaxPhotonAcceleration(order[i]);
                if (a > 0f) sb.Append("  ").Append(ShipDirs.Name(order[i])).Append(' ').Append(a.ToString("0.00", Culture));
            }
            sb.Append("</size>");
        }

        sb.Append("\n\n<size=70%><color=#7B8794>TURNING  deg/s²   gyros ").Append(stats.GyroCount).Append("  (").Append(stats.GyroTorque.ToString("N0", Culture)).Append(" N·m)</color></size>\n");
        string[] axes = { "pitch", "yaw", "roll" };
        for (int axis = 0; axis < 3; axis++)
        {
            float a = stats.MaxAngularAcceleration(axis) * Mathf.Rad2Deg;
            sb.Append(axis == 0 ? "" : "<pos=" + (axis * 33) + "%>").Append(axes[axis]).Append(" <color=#").Append(Hex(a > 0f ? good : alert)).Append("><b>").Append(a.ToString("0", Culture)).Append("</b></color>");
            if (Previewing) sb.Append(Changed(a, PreviewTurning(stats, axis) * Mathf.Rad2Deg, "0"));
        }

        // Power: what the generators make, and the most the parts could draw at once.
        float made = stats.SolarOutput + stats.ThermalOutput;
        sb.Append("\n\n<size=70%><color=#7B8794>POWER  kW</color></size>\nmade <b>").Append(made.ToString("N0", Culture)).Append("</b>");
        if (Previewing)
        {
            float dMade = previewAfter.SolarOutput + previewAfter.ThermalOutput - previewBefore.SolarOutput - previewBefore.ThermalOutput;
            if (Mathf.Abs(dMade) >= 0.5f) sb.Append(" <color=#FFB340>").Append(dMade > 0f ? "+" : "").Append(dMade.ToString("N0", Culture)).Append("</color>");
        }
        sb.Append("<pos=48%>peak use <b>").Append(stats.PeakPowerUse.ToString("N0", Culture)).Append("</b>");
        if (Previewing)
        {
            float dUse = previewAfter.PeakPowerUse - previewBefore.PeakPowerUse;
            if (Mathf.Abs(dUse) >= 0.5f) sb.Append(" <color=#FFB340>").Append(dUse > 0f ? "+" : "").Append(dUse.ToString("N0", Culture)).Append("</color>");
        }
        if (Previewing) sb.Append("\n<size=65%><color=#7B8794>Orange: what the part on the cursor would change</color></size>");

        // Things that won't work.
        string warn = "<color=#" + Hex(alert) + ">";
        sb.Append("\n<size=75%>");
        if (!stats.HasGrinder) sb.Append('\n').Append(warn).Append("No grinder: nothing to mine with</color>");
        if (stats.StorageCapacity <= 0f) sb.Append('\n').Append(warn).Append("No storage bay: the grinder can't harvest</color>");
        if (!stats.HasTether) sb.Append('\n').Append(warn).Append("No towing tether: nothing to tow with</color>");
        if (stats.GyroCount == 0) sb.Append('\n').Append(warn).Append("No gyroscope: the ship can't turn</color>");
        if (stats.BlockedThrusters > 0) sb.Append('\n').Append(warn).Append(stats.BlockedThrusters).Append(" thruster(s) blocked: clear the cell behind the nozzle</color>");
        for (int dir = 0; dir < ShipDirs.Count; dir++)
            if (stats.ThrustCapacity[dir] <= 0f) sb.Append('\n').Append(warn).Append("No thruster pushes ").Append(ShipDirs.Name(dir)).Append("</color>");
        sb.Append("</size>");
        Put(statsText, sb);
    }
}
