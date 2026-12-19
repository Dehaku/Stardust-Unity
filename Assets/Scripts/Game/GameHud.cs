using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The game's HUD (uGUI + TextMeshPro): credits, storage bar and what's in it, rank, a marker and edge pointer for each
/// station (own colour and label), dock, sale and delivery prompts, the tractor's target readout, the Quest station's
/// current request, a storage-full warning and the last sale's or delivery's receipt. In build mode it also shows the part palette,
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
    [SerializeField] TMP_Text buildHelp;
    [Tooltip("The flight controls reminder, hidden while building. Its text is set from ControlsHintText when the HUD starts.")]
    [SerializeField] TMP_Text controlsHint;
    /// <summary>The flight controls reminder at the bottom of the screen (set at start, so a key change needs no scene rebuild).</summary>
    public const string ControlsHintText = "W S A D move   Space / C up, down   Q E roll   Hold right mouse and move to steer   Shift boost   X brake   Z assist   F latch / release tether   R G reel in / out   Caps Lock camera   T cargo or deliver   B build   J or Tab crafting   N radiators   O heat view   M map   K cargo doors   L clamps   H hyperdrive   1 to 6 tools   Left mouse use tool";

    void Start() { if (controlsHint != null) controlsHint.text = ControlsHintText; }

    [Tooltip("HUD panels the station markers are kept out of (credits, cargo, quest, speed).")]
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
    }

    Ship ship;
    Player player;
    OrbitCamera orbit;
    ShipBuildMode build;
    float noticeUntil, toastUntil;
    readonly StringBuilder sb = new StringBuilder(256);
    readonly StringBuilder sb2 = new StringBuilder(256);
    readonly List<KeyValuePair<Matter, float>> top = new List<KeyValuePair<Matter, float>>();
    readonly Dictionary<Station, MarkerView> markers = new Dictionary<Station, MarkerView>();
    readonly BodyContents targetContents = new BodyContents();
    readonly List<KeyValuePair<Matter, float>> bodyLines = new List<KeyValuePair<Matter, float>>();
    int shownCredits = int.MinValue, shownUsed = int.MinValue, shownCapacity = int.MinValue, shownRank = -1;
    float shownRankProgress = -1f, shownListStamp = -1f, shownTextStamp = -1f;
    string listCache = "";
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    void OnDisable() => Unhook();

    void Unhook()
    {
        if (ship == null || player == null) { ship = null; return; }
        player.Sold -= OnSold;
        player.BodyDelivered -= OnBodyDelivered;
        player.QuestCompleted -= OnQuestCompleted;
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
        player.Sold += OnSold;
        player.BodyDelivered += OnBodyDelivered;
        player.QuestCompleted += OnQuestCompleted;
        player.Notice += OnNotice;
        BuildCatalog.Ensure(); // build mode's part catalog window, made in code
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

    void OnSold(SaleReceipt receipt)
    {
        sb.Clear();
        sb.Append("<color=#").Append(Hex(accent)).Append("><b>SALE COMPLETE</b></color>   <size=70%>station pays ")
          .Append(Mathf.RoundToInt(receipt.BuyRate * 100f)).Append("% of price</size>\n");
        foreach (SaleReceipt.Line line in receipt.Lines)
            sb.Append("<color=#").Append(Hex(AsteroidOres.UiColor(line.Matter))).Append('>').Append(MatterInfo.DisplayName(line.Matter)).Append("</color>")
              .Append("<pos=45%>").Append(line.Mass.ToString("0.0", Culture)).Append(" Mass<pos=78%>+").Append(line.Credits.ToString("N0", Culture)).Append('\n');
        sb.Append("<b>TOTAL</b><pos=45%>").Append(receipt.TotalMass.ToString("0.0", Culture)).Append(" Mass<pos=78%><color=#")
          .Append(Hex(good)).Append("><b>+").Append(receipt.TotalCredits.ToString("N0", Culture)).Append("</b></color>");
        if (saleText != null) Put(saleText, sb);
    }

    void OnBodyDelivered(BodyReceipt receipt)
    {
        bool quest = receipt.Kind == DeliveryKind.Quest;
        Color head = quest ? questColor : receipt.Kind == DeliveryKind.Cargo ? new Color(1f, 0.78f, 0.35f) : accent;
        sb.Clear();
        sb.Append("<color=#").Append(Hex(head)).Append("><b>").Append(quest ? "QUEST COMPLETE" : "BODY SOLD").Append("</b></color>   <size=70%>")
          .Append(receipt.BodyName).Append(" delivered, ").Append(receipt.Multiplier.ToString("0.0#", Culture)).Append("x its value</size>\n");
        int shown = 0;
        foreach (BodyReceipt.Line line in receipt.Lines)
        {
            if (shown++ >= 6) break;
            sb.Append("<color=#").Append(Hex(AsteroidOres.UiColor(line.Matter))).Append('>').Append(MatterInfo.DisplayName(line.Matter)).Append("</color>")
              .Append("<pos=45%>").Append(line.Mass.ToString("0.0", Culture)).Append(" Mass<pos=78%>").Append(Economy.Credits(line.Value * receipt.Multiplier).ToString("N0", Culture)).Append('\n');
        }
        if (receipt.Lines.Count > 6) sb.Append("<size=70%>... and ").Append(receipt.Lines.Count - 6).Append(" more</size>\n");
        sb.Append("<b>TOTAL</b><pos=45%>").Append(receipt.TotalMass.ToString("0.0", Culture)).Append(" Mass<pos=78%><color=#")
          .Append(Hex(good)).Append("><b>+").Append(receipt.TotalCredits.ToString("N0", Culture)).Append("</b></color>\n<size=70%>value ")
          .Append(receipt.BaseValue.ToString("N0", Culture)).Append(" x ").Append(receipt.Multiplier.ToString("0.0#", Culture)).Append(" = ")
          .Append(receipt.TotalCredits.ToString("N0", Culture)).Append(" credits</size>");
        if (saleText != null) Put(saleText, sb);
    }

    void OnQuestCompleted(BodyReceipt receipt)
    {
        if (toast == null) return;
        sb2.Clear();
        sb2.Append("QUEST COMPLETE   +").Append(receipt.TotalCredits.ToString("N0", Culture)).Append(" CR");
        Put(toast, sb2);
        toast.color = questColor;
        toastUntil = Time.unscaledTime + toastSeconds;
    }

    void OnNotice(string message)
    {
        if (notice == null) return;
        // A refused delivery's reason is already under the prompt's title: don't say it twice.
        if (ship != null && player.Delivery.State == DeliveryState.Refused && message == player.Delivery.Message) return;
        notice.text = message;
        noticeUntil = Time.unscaledTime + noticeSeconds;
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

        UpdateCredits(state);
        UpdateRank(state);
        UpdateCargo(state);
        UpdatePrompts(state);
        UpdateMarkers();
        UpdateSale();
        UpdateTractor();
        UpdateQuest();
        UpdateFlight();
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
        if (notice != null) notice.gameObject.SetActive(Time.unscaledTime < noticeUntil);
        if (toast != null) toast.gameObject.SetActive(Time.unscaledTime < toastUntil);
    }

    void UpdateCredits(PlayerState state)
    {
        if (creditsValue == null || state.Credits == shownCredits) return;
        shownCredits = state.Credits;
        sb.Clear();
        sb.Append(state.Credits.ToString("N0", Culture)).Append(" <size=50%>CR</size>");
        Put(creditsValue, sb);
    }

    void UpdateRank(PlayerState state)
    {
        RankStatus rank = PlayerState.RankOf(ship.Body.mass, ship.Storage);
        int percent = Mathf.RoundToInt(rank.Progress * 100f);
        if (rank.Index != shownRank || percent != Mathf.RoundToInt(shownRankProgress * 100f))
        {
            shownRank = rank.Index;
            shownRankProgress = rank.Progress;
            sb.Clear();
            sb.Append("<size=70%>RANK</size>  <b>").Append(rank.Title.ToUpperInvariant()).Append("</b>");
            if (rank.IsTop) sb.Append("  <size=70%>top rank</size>");
            else sb.Append("   <size=70%>").Append(percent).Append("% to ").Append(rank.NextTitle.ToUpperInvariant()).Append("</size>");
            if (rankText != null) Put(rankText, sb);
            if (rankFill != null) rankFill.anchorMax = new Vector2(rank.Progress, 1f);
        }
    }

    void UpdateCargo(PlayerState state)
    {
        IMatterStore storage = ship.Storage;
        int used = Mathf.RoundToInt(storage.Used), capacity = Mathf.RoundToInt(storage.Capacity);
        if (used != shownUsed || capacity != shownCapacity)
        {
            shownUsed = used;
            shownCapacity = capacity;
            sb.Clear();
            sb.Append("<size=70%>").Append(ship.Net != null && ship.Net.Shared ? "CARGO NETWORK" : "CARGO").Append("</size>  <b>").Append(used.ToString("N0", Culture)).Append("</b> / ").Append(capacity.ToString("N0", Culture)).Append(" <size=70%>Mass</size>");
            if (cargoLabel != null) Put(cargoLabel, sb);
            if (cargoFill != null) cargoFill.anchorMax = new Vector2(storage.Fraction, 1f);
        }
        if (cargoFillImage != null) cargoFillImage.color = storage.IsFull ? alert : accent;

        // The list changes with every step of grinding: refresh it a few times a second.
        if (cargoList != null && Time.unscaledTime - shownListStamp > 0.2f)
        {
            shownListStamp = Time.unscaledTime;
            storage.Top(top, listedMatters);
            sb.Clear();
            if (top.Count == 0) sb.Append("<color=#7B8794>Empty. Grind an asteroid.</color>");
            foreach (var entry in top)
                sb.Append("<color=#").Append(Hex(AsteroidOres.UiColor(entry.Key))).Append('>').Append(MatterInfo.DisplayName(entry.Key))
                  .Append("</color><pos=62%>").Append(entry.Value.ToString("0.0", Culture)).Append('\n');
            string text = sb.ToString();
            if (text != listCache) { listCache = text; cargoList.SetText(text); }
        }
    }

    void UpdatePrompts(PlayerState state)
    {
        // Only a ship with a grinder has a grinder to go offline (a tug or a clamp ship with no storage isn't warned).
        bool grinds = ship.Assembly == null || ship.Assembly.Stats == null || ship.Assembly.Stats.HasGrinder;
        bool full = grinds && ship.Storage.IsFull;
        if (warning != null)
        {
            warning.gameObject.SetActive(full);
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
        switch (player.Dock)
        {
            case DockStatus.Ready when station is TradeStation trade:
                main = "[T]  OPEN CARGO";
                int worth = PlayerState.QuoteSellAll(ship.Storage, trade.BuyRate);
                sub = ship.Storage.IsEmpty ? "Cargo hold is empty: buy here in the Cargo tab"
                                           : $"Sell or buy in the Cargo tab. Your cargo is worth {worth.ToString("N0", Culture)} credits here ({Mathf.RoundToInt(trade.BuyRate * 100f)}% of price)";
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
            prompt.raycastTarget = player.Dock == DockStatus.Ready;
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

    /// <summary>The prompt at a Cargo or Quest station, from what delivering the best body inside the dock radius would do.</summary>
    void BodyPrompt(Station station, out string main, out string sub, out Color color)
    {
        DeliveryQuote quote = player.Delivery;
        bool quest = station.Kind == StationKind.Quest;
        color = accent;
        switch (quote.State)
        {
            case DeliveryState.Ready:
                main = $"[T]  DELIVER {quote.BodyName.ToUpperInvariant()}";
                sub = quest
                    ? $"Pays {quote.Credits.ToString("N0", Culture)} credits: 2x its value of {quote.Value.ToString("N0", Culture)}"
                    : $"Pays {quote.Credits.ToString("N0", Culture)} credits: {Mathf.RoundToInt(Economy.CargoBuyRate * 100f)}% of its value of {quote.Value.ToString("N0", Culture)}";
                color = good;
                break;
            case DeliveryState.Scanning:
                main = "SCANNING...";
                sub = $"{quote.BodyName}: counting what it's made of";
                break;
            case DeliveryState.Refused:
                main = "THIS BODY WON'T DO";
                sub = quote.Message;
                color = alert;
                break;
            case DeliveryState.BodyFar:
                main = "BRING THE BODY INSIDE THE DOCK RADIUS";
                sub = $"{quote.BodyName} is still outside {station.StationName.ToLowerInvariant()}'s range     tether [F] or clamp [L] it in";
                break;
            default:
                BodyRequest request = quest ? (station as QuestStation)?.Request : null;
                main = quest ? "BRING A BODY FOR THE REQUEST" : "BRING A BODY INSIDE THE DOCK RADIUS";
                sub = request != null ? $"Wanted: {request.Describe()}     bring a body inside the dock radius" : "Bring a body inside the dock radius to sell it whole";
                break;
        }
    }

    // ------------------------------------------------------------------ station markers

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
        foreach (Station station in Station.All)
        {
            if (station == null) continue;
            MarkerView view = ViewFor(station);
            if (view == null) continue;
            if (cam == null || canvas == null) { view.root.gameObject.SetActive(false); continue; }
            view.root.gameObject.SetActive(true);

            Vector3 world = station.MarkerPosition;
            PlaceMarker(view, world, cam, out _);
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
        UpdateFieldMarker(cam);
        UpdateBodyMarkers(cam);
        UpdateStarMarkers(cam);
        SpreadMarkers();
    }

    partial void UpdateFieldMarker(Camera cam);
    partial void UpdateBodyMarkers(Camera cam);
    partial void UpdateStarMarkers(Camera cam);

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
        if (avoidRects == null) return screen;
        const float pad = 40f;
        for (int pass = 0; pass < 2; pass++)
            foreach (RectTransform rect in avoidRects)
            {
                if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                rect.GetWorldCorners(corners); // an overlay canvas: world corners are screen pixels
                float xMin = corners[0].x - pad, yMin = corners[0].y - pad, xMax = corners[2].x + pad, yMax = corners[2].y + pad;
                if (screen.x < xMin || screen.x > xMax || screen.y < yMin || screen.y > yMax) continue;
                float left = screen.x - xMin, right = xMax - screen.x, down = screen.y - yMin, up = yMax - screen.y;
                float least = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
                if (least == left) screen.x = xMin;
                else if (least == right) screen.x = xMax;
                else if (least == down) screen.y = yMin;
                else screen.y = yMax;
            }
        return new Vector2(Mathf.Clamp(screen.x, 20f, Screen.width - 20f), Mathf.Clamp(screen.y, 20f, Screen.height - 20f));
    }

    // ------------------------------------------------------------------ tractor target, quest

    const float TargetBoxHeight = 340f; // the target readout's height in canvas units (the builder makes the box this tall)
    bool receiptVisible;

    void UpdateTractor()
    {
        if (targetRoot == null) return;
        TowingTether beam = ship.Tether;
        SensorArray sensor = ship.Sensor;
        Camera cam = Camera.main;
        bool tetherOn = beam != null && beam.Installed, sensorOn = sensor != null && sensor.Installed;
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
               .Append(Economy.Credits(targetContents.Value).ToString("N0", Culture)).Append(" cr</color>").Append(ready ? "" : " <size=70%>(recounting)</size>");
        if (latched)
        {
            sb.Append("\n<size=70%>tether ").Append(beam.TetherLength.ToString("0", Culture)).Append(" m, ends ").Append(beam.Distance.ToString("0", Culture))
              .Append(" m, tension ").Append(Mathf.RoundToInt(beam.Tension * 100f)).Append("%");
            sb.Append(beam.Held > 0.5f ? "  (held to the grinder)" : "").Append("\n[R] reel in   [G] reel out   [F] release</size>");
        }
        else
        {
            float shown = bySensor ? sensor.TargetDistance : tetherOn ? Vector3.Distance(beam.EmitterPosition, beam.TargetPoint) : 0f;
            sb.Append("\n<size=70%>").Append(shown.ToString("0", Culture)).Append(" m");
            // What the sensor's aim is on (a reticle for the other tools): the element of the rock under it.
            if (known && sensorOn && sensor.Target == body && sensor.TargetMatterKnown)
                sb.Append("   aim on <color=#").Append(Hex(AsteroidOres.UiColor(sensor.TargetMatter))).Append("><b>").Append(MatterInfo.DisplayName(sensor.TargetMatter)).Append("</b></color>");
            sb.Append(tetherOn ? "   [F] latch" : "").Append("</size>");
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

    void UpdateQuest()
    {
        if (questPanel == null || questText == null) return;
        // A few times a second is plenty, and building the text every frame was garbage every frame.
        if (Time.unscaledTime < nextQuestText) return;
        nextQuestText = Time.unscaledTime + 0.25f;
        QuestStation station = QuestStation.Active;
        questPanel.gameObject.SetActive(station != null);
        if (station == null) return;

        sb.Clear();
        sb.Append("<color=#").Append(Hex(questColor)).Append("><size=70%>QUEST</size>  <b>").Append(station.StationName.ToUpperInvariant()).Append("</b></color>\n");
        BodyRequest request = station.Request;
        if (request == null) sb.Append("<color=#7B8794>Waiting for a survey of the bodies...</color>");
        else
        {
            sb.Append("Deliver a body of at least <b>").Append(request.MinMass.ToString("N0", Culture)).Append(" Mass</b> containing <b><color=#")
              .Append(Hex(AsteroidOres.UiColor(request.Wanted))).Append('>').Append(MatterInfo.DisplayName(request.Wanted)).Append("</color></b>\n");
            TowingTether beam = ship.Tether;
            AsteroidBody body = beam != null ? (beam.Latched ? beam.LatchedBody : beam.Target) : null;
            if (body == null && ship.Sensor != null) body = ship.Sensor.Target;
            if (body != null && body.HasComposition && ship.Sensor != null && ship.Sensor.Why(body) == null)
            {
                BodyLedger.Read(body, targetContents);
                string why = request.WhyNot(targetContents);
                if (why == null) sb.Append("<color=#").Append(Hex(good)).Append('>').Append(body.name).Append(" qualifies: pays ")
                                   .Append(Economy.QuestPayout(targetContents).ToString("N0", Culture)).Append(" credits</color>");
                else sb.Append("<size=80%><color=#9AA7B3>").Append(body.name).Append(": ").Append(why).Append("</color></size>");
            }
            else sb.Append("<size=80%><color=#9AA7B3>Pays 2x the whole body's value</color></size>");
        }
        if (station.CompletedCount > 0) sb.Append("\n<size=70%><color=#9AA7B3>completed ").Append(station.CompletedCount).Append("</color></size>");
        string text = sb.ToString();
        if (text == questShown) return;
        questShown = text;
        questText.text = text;
        // The panel is as tall as its text.
        float height = questText.GetPreferredValues(text, questText.rectTransform.rect.width, 0f).y;
        questText.rectTransform.sizeDelta = new Vector2(questText.rectTransform.sizeDelta.x, height);
        questPanel.sizeDelta = new Vector2(questPanel.sizeDelta.x, height + 30f);
    }

    string questShown;
    string promptShown, promptSubShown;
    float nextQuestText;

    void UpdateSale()
    {
        receiptVisible = false;
        if (salePanel == null) return;
        float latest = Mathf.Max(player.LastSaleTime, player.LastDeliveryTime);
        float age = Time.time - latest;
        bool show = (player.LastSale != null || player.LastDelivery != null) && age < saleSeconds;
        salePanel.gameObject.SetActive(show);
        receiptVisible = show;
        if (show) salePanel.alpha = Mathf.Clamp01((saleSeconds - age) / 1.5f);
    }

    void UpdateFlight()
    {
        if (flightText == null) return;
        sb.Clear();
        AppendSpeed(sb);
        if (build != null && build.Active) sb.Append("\n<size=70%><color=#").Append(Hex(accent)).Append(">BUILD MODE</color></size>");
        else if (ship.Flight != null)
            sb.Append("\n<size=70%>ASSIST ").Append(ship.Flight.AssistPaused ? (ship.Flight.FlightAssist ? "PAUSED: DOCKING" : "OFF") : ship.Flight.FlightAssist ? "ON" : "OFF").Append("</size>");
        if (ship.Tether != null && ship.Tether.Latched)
        {
            bool readable = ship.Sensor != null && ship.Sensor.Why(ship.Tether.LatchedBody) == null;
            sb.Append("\n<size=70%>TOWING");
            if (readable) sb.Append(' ').Append(ship.Tether.LatchedBody.VisibleMass.ToString("N0", Culture)).Append(" Mass");
            sb.Append("</size>");
        }
        Put(flightText, sb);
    }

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
        if (buildHelp != null) buildHelp.gameObject.SetActive(on);
        if (controlsHint != null) controlsHint.gameObject.SetActive(!on);
        if (build == null) return;
        BuildCatalog.StatsLeft = 0f;
        if (on && buildStats != null && buildStats.gameObject.activeInHierarchy)
        {
            buildStats.GetWorldCorners(statsCorners); // screen pixels: the HUD canvas is Screen Space Overlay
            BuildCatalog.StatsLeft = statsCorners[0].x;
        }
        Vector2 pointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        build.PointerOverUi = HudArranger.Arranging || CraftingWindow.PointerOver || (on && (BuildCatalog.PointerOver || PointerIn(buildStats, pointer)));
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
