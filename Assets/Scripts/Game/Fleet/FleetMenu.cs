using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu (U, the Hud map's Fleet action): a roster table on the left, one row per ship (the player's first, docked ships under
/// the ship they are docked to), with its HUD marker, name, order, status, distance and cargo; and an order panel on the right for the
/// ship picked in the table. The panel renames it, gives it an order (Follow, Hold, Harvest, Dock) with that order's settings, pilots it,
/// shows or hides its marker and undocks it; for the player's own ship it switches Autopilot and holds the Transport bay's manual launch.
/// The cursor is always free in this game, so the menu just takes clicks. While a text field has focus (or the pointer is over the menu)
/// every game action is switched off (ShipControls.Blocked), so typing "w" or "b" in a name flies nothing. The UI is made in code (FleetUi).
/// </summary>
public partial class FleetMenu : MonoBehaviour
{
    [Tooltip("Input Actions asset (StardustControls): the Hud map's Fleet action (U) opens and closes the menu.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField, Range(0f, 1f)] float releaseDelay = 0.25f;

    const float PanelWidth = 1320f, PanelHeight = 860f;
    const float TableWidth = 820f, SideX = 844f, SideWidth = 444f, Top = 116f, RowHeight = 48f;
    /// <summary>The pages keep this far in from the window's left and right edges, clear of its glowing outline (the Crafting window's look).</summary>
    const float PageInset = 10f, PageWidth = PanelWidth - 2f * PageInset;
    const float SideInner = SideWidth - 32f;

    // The table's columns: left edge and width.
    const float ColDot = 10f, ColName = 38f, NameWidth = 196f, ColOrder = 244f, OrderWidth = 132f, ColStatus = 390f, StatusWidth = 262f;
    const float ColDist = 656f, DistWidth = 72f, ColCargo = 740f, CargoWidth = 70f;

    static readonly Color RowPicked = new Color(0.07f, 0.16f, 0.23f, 1f);
    static readonly Color RowLine = new Color(1f, 1f, 1f, 0.06f);
    static readonly Color OrderPicked = new Color(0.11f, 0.35f, 0.44f, 1f);
    static readonly Color Muted = new Color(0.31f, 0.42f, 0.49f);
    static readonly Color Warm = new Color(1f, 0.72f, 0.45f);
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    sealed class Row
    {
        public int Id, Depth;
        public GameObject Root;
        public Image Back, Dot, Chip, CargoFill;
        public TMP_Text Name, Order, Status, Dist, Cargo;
    }

    enum Tab { Ships, Transport, Groups, Catalog }

    ShipControls actions;
    InputAction aFleet;
    GameObject root;
    RectTransform panel, content;
    RectTransform shipsPage, transportPage, groupsPage;
    Tab tab = Tab.Ships;
    readonly Button[] tabButtons = new Button[4];
    readonly TMP_Text[] tabLabels = new TMP_Text[4];
    readonly List<Row> rows = new List<Row>();
    readonly List<(int id, int depth)> listing = new List<(int, int)>();
    readonly List<int> group = new List<int>();
    readonly HashSet<int> listed = new HashSet<int>();
    int builtSignature = int.MinValue;
    bool open;
    float blockedUntil;

    // The order panel, for the ship picked in the table.
    int picked = -1;
    int sideFor = -1;
    /// <summary>An order picked that needs a target (Follow, Dock with) or an unload choice (Harvest) first: shown, not given, until one is picked.</summary>
    OrderKind? pending;
    bool sendShown;
    TMP_InputField nameField;
    TMP_Text sideStatus, targetLabel, minLabel, maxLabel, unloadLabel, sendLabel, sendHint, sideHint, cargoLabel;
    readonly Button[] orderButtons = new Button[5];
    SearchDropdown target, unload;
    TMP_InputField min, max, send;
    Image cargoFill;
    Button pilot, undock, scuttle;
    Toggle autopilot, marker;
    // The Transport bay's manual launch (the flown ship only): the vessel or station to send to, the Launch button and the estimate.
    GameObject transport;
    SearchDropdown manualTarget;
    Button manualLaunch;
    TMP_Text manualLine;
    UnloadTarget manualDest = UnloadTarget.None;
    readonly List<UnloadTarget> manualDests = new List<UnloadTarget>();
    readonly List<string> manualNames = new List<string>();

    public bool IsOpen => open;

    static FleetMenu current;
    /// <summary>The Fleet menu is open (Escape closes it before it opens Settings).</summary>
    public static bool AnyOpen => current != null && current.open;
    /// <summary>The screen point is over the open Fleet menu's panel: the game's mouse (fire, look, zoom) leaves it alone.</summary>
    public static bool PointerOver(Vector2 pointer) => AnyOpen && current.panel != null && RectTransformUtility.RectangleContainsScreenPoint(current.panel, pointer, null);
    /// <summary>Closes the Fleet menu if it is open.</summary>
    public static void CloseOpen() { if (AnyOpen) current.SetOpen(false); }

    void OnEnable()
    {
        current = this;
        if (controls == null) return;
        actions = new ShipControls(controls, "Hud", true);
        aFleet = actions.FindAction("Fleet");
        actions.Enable();
    }

    void OnDisable()
    {
        if (current == this) current = null;
        actions?.Dispose();
        actions = null;
        ShipControls.Blocked = false;
    }

    void Awake() => Build();

    // ------------------------------------------------------------------ building

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            var module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
        root = new GameObject("Fleet Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = FleetUi.Rect("Fleet menu", root.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -90f), new Vector2(PanelWidth, PanelHeight), new Vector2(1f, 1f));
        // The Crafting window's look (Ui, the Shift kit): the window frame, a title bar with the tabs on it, a glowing line under it.
        // Drag the title bar to move it, an edge or corner to make it bigger (never smaller than it was made).
        RectTransform bar = Ui.MakeWindow(panel, "Fleet menu", Bar, new Vector2(PanelWidth, PanelHeight));
        TMP_Text title = Ui.Label(bar, "FLEET", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopLeft(28f, 0f, 120f, Bar);
        for (int i = 0; i < tabButtons.Length; i++)
        {
            Tab t = (Tab)i;
            tabButtons[i] = Ui.Button(bar, t.ToString(), UiButton.Tab, () => ShowTab(t), 21f);
            tabLabels[i] = Ui.LabelOf(tabButtons[i]);
        }
        Ui.TabRow(tabButtons, 150f, 12f, Bar - 12f, 8f, 64f, 150f);
        Button close = Ui.Button(bar, UiSkin.Active != null && UiSkin.Active.iconClose != null ? "" : "X", UiButton.Ghost, () => SetOpen(false));
        ((RectTransform)close.transform).TopRight(14f, 12f, 36f, 36f);
        if (UiSkin.Active != null && UiSkin.Active.iconClose != null)
        {
            Image icon = Ui.Flat(Ui.Node("Icon", close.transform).Stretch(9f, 9f, 9f, 9f), Ui.Dim);
            icon.sprite = UiSkin.Active.iconClose; icon.preserveAspect = true;
        }
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(14f, 14f, Bar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f));
        hint = Ui.Label(panel, "", 18f, Ui.Dim);
        hint.rectTransform.TopBand(28f, 28f, Bar + 12f, 30f);
        shipsPage = Page("Ships");
        transportPage = Page("Transport");
        groupsPage = Page("Groups");
        catalogTab = Page("Catalog");
        BuildTable();
        BuildSide();
        BuildTransport();
        BuildGroups();
        BuildCatalog();
        ShowTab(SavedTab());
        panel.gameObject.SetActive(false);
        Reflow();
    }

    TMP_Text hint;
    const float Bar = 60f;

    // ------------------------------------------------------------------ the Shift look (Ui), placed like FleetUi (top left, y down negative)

    /// <summary>A Ui button at a FleetUi position.</summary>
    static Button Btn(string name, Transform parent, string text, Vector2 position, Vector2 size, out TMP_Text label, float fontSize = 20f)
    {
        Button b = Ui.Button(parent, text, UiButton.Normal, () => { }, fontSize); // an empty action: Ui.Button plays the click
        b.name = name;
        ((RectTransform)b.transform).TopLeft(position.x, -position.y, size.x, size.y);
        label = Ui.LabelOf(b);
        return b;
    }

    /// <summary>A Ui text field at a FleetUi position.</summary>
    static TMP_InputField Field(string name, Transform parent, Vector2 position, Vector2 size, string placeholder,
                                TMP_InputField.ContentType type = TMP_InputField.ContentType.Standard, float fontSize = 20f)
    {
        TMP_InputField f = Ui.Field(parent, placeholder, type, fontSize);
        f.name = name;
        ((RectTransform)f.transform).TopLeft(position.x, -position.y, size.x, size.y);
        return f;
    }

    /// <summary>A Ui tick box at a FleetUi position, its label to the right (a click on the label ticks it too).</summary>
    static Toggle Tick(string name, Transform parent, string text, Vector2 position, Vector2 size, float fontSize = 20f)
    {
        RectTransform rt = FleetUi.At(name, parent, position, size);
        Toggle t = Ui.Check(rt, true, null);
        ((RectTransform)t.transform).TopLeft(0f, (size.y - 26f) * 0.5f, 26f, 26f);
        TMP_Text label = Ui.Label(t.transform, text, fontSize, Ui.Text, UiWeight.SemiBold);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        label.rectTransform.pivot = new Vector2(0f, 0.5f);
        label.rectTransform.anchoredPosition = new Vector2(36f, 0f);
        label.rectTransform.sizeDelta = new Vector2(size.x - 36f, size.y);
        label.raycastTarget = true;
        t.onValueChanged.AddListener(_ => UiSkin.Click());
        return t;
    }

    /// <summary>A section panel behind a part of a page (Ui.Section's frame and top line, no header).</summary>
    static void SectionBack(RectTransform rt)
    {
        Ui.Frame(rt, Ui.SectionColor, new Color(1f, 1f, 1f, 0.05f), true, 0.6f);
        Ui.Flat(Ui.Node("Top line", rt).TopBand(0f, 0f, 0f, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.85f));
    }

    /// <summary>A section panel at a FleetUi position, made first so the page's contents lie on it.</summary>
    static void SectionAt(string name, RectTransform page, Vector2 position, Vector2 size) => SectionBack(FleetUi.At(name, page, position, size));

    // ------------------------------------------------------------------ a bigger window

    /// <summary>
    /// The pages are laid out at the window's made size (PanelWidth by PanelHeight); this makes them follow a bigger one: the right-hand panels
    /// widen, the panels and lists reach down to the bottom, and what sits at the bottom of a page or panel stays at the bottom.
    /// </summary>
    void Reflow()
    {
        RectTransform Part(RectTransform page, string name) => page.Find(name) as RectTransform;
        Follow(Part(shipsPage, "Table back"), down: true);
        Follow(Part(shipsPage, "Order panel"), right: true, down: true);
        PinBelow(shipsPage, 600f);
        PinBelow(Part(shipsPage, "Order panel"), 470f);

        Follow(Part(transportPage, "Recent back"), down: true);
        Follow(Part(transportPage, "Send now"), right: true, down: true);
        PinBelow(Part(transportPage, "Send now"), 580f);

        Follow(Part(groupsPage, "List back"), down: true);
        Follow(Part(groupsPage, "Group detail"), right: true, down: true);
        PinBelow(groupsPage, 760f);
        PinBelow(Part(groupsPage, "Group detail"), 560f);

        Follow(Part(catalogTab, "List back"), down: true);
        Follow(Part(catalogTab, "Catalog detail"), right: true, down: true);
        PinBelow(catalogTab, 600f);

        // What runs the full width of a right-hand panel widens with it.
        Widen(Part(shipsPage, "Order panel"), SideWidth - 16f);
        Widen(Part(transportPage, "Send now"), SideWidth - 16f);
        Widen(Part(groupsPage, "Group detail"), DetailWidth - 16f);
        Widen(Part(catalogTab, "Catalog detail"), DetailWidth - 16f);
        Widen(catalogTab, DetailX + DetailWidth - 16f);
    }

    /// <summary>Every child of Parent that is wide (over half of it) and ends at RightEdge: its right edge follows the parent's.</summary>
    static void Widen(RectTransform parent, float rightEdge)
    {
        if (parent == null) return;
        float width = ((RectTransform)parent).rect.width;
        foreach (Transform child in parent)
        {
            var rt = (RectTransform)child;
            if (rt.anchorMax.x != 0f) continue;
            float right = rt.offsetMax.x, w = rt.offsetMax.x - rt.offsetMin.x;
            if (Mathf.Abs(right - rightEdge) < 2f && w > width * 0.5f) Follow(rt, right: true);
        }
    }

    /// <summary>A part laid out from its parent's top left: its right edge follows the parent's right edge, its bottom the parent's bottom, or all of it the bottom.</summary>
    static void Follow(RectTransform rt, bool right = false, bool down = false, bool bottom = false)
    {
        if (rt == null || rt.anchorMin.x != 0f || rt.anchorMax.x != 0f || (bottom || down ? rt.anchorMin.y != 1f || rt.anchorMax.y != 1f : false)) return;
        Vector2 size = ((RectTransform)rt.parent).rect.size;
        Vector2 min = rt.offsetMin, max = rt.offsetMax, aMin = rt.anchorMin, aMax = rt.anchorMax;
        if (right) { aMax.x = 1f; max.x -= size.x; }
        if (bottom) { aMin.y = 0f; aMax.y = 0f; min.y += size.y; max.y += size.y; }
        else if (down) { aMin.y = 0f; min.y += size.y; }
        // (right alone works on a part already pinned to the bottom too)
        rt.anchorMin = aMin; rt.anchorMax = aMax;
        rt.offsetMin = min; rt.offsetMax = max;
    }

    /// <summary>Everything in a page or panel whose top is this far down or more stays that far from its bottom.</summary>
    static void PinBelow(RectTransform parent, float fromTop)
    {
        if (parent == null) return;
        foreach (Transform child in parent)
        {
            var rt = (RectTransform)child;
            if (rt.anchorMin != new Vector2(0f, 1f) || rt.anchorMax != new Vector2(0f, 1f)) continue;
            if (-rt.offsetMax.y >= fromTop - 0.5f) Follow(rt, bottom: true);
        }
    }

    /// <summary>Shows a button as the picked choice (or not).</summary>
    static void Picked(Button b, bool on) => Ui.Style(b, on ? UiButton.ChipOn : UiButton.Normal);

    /// <summary>A page: the whole panel under the tabs (positions in it are from the panel's top left, as before the tabs).</summary>
    RectTransform Page(string name)
    {
        RectTransform page = FleetUi.Rect(name + " page", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        page.offsetMin = new Vector2(PageInset, 0f); page.offsetMax = new Vector2(-PageInset, 0f);
        return page;
    }

    /// <summary>The tab the player left open last time (the first one if the saved number is out of range).</summary>
    Tab SavedTab()
    {
        int saved = FleetPrefs.LoadTab((int)Tab.Ships);
        return saved >= 0 && saved < tabButtons.Length ? (Tab)saved : Tab.Ships;
    }

    void ShowTab(Tab t)
    {
        tab = t;
        FleetPrefs.SaveTab((int)t);
        shipsPage.gameObject.SetActive(t == Tab.Ships);
        transportPage.gameObject.SetActive(t == Tab.Transport);
        groupsPage.gameObject.SetActive(t == Tab.Groups);
        catalogTab.gameObject.SetActive(t == Tab.Catalog);
        if (t == Tab.Catalog && FleetManager.Active != null) { catalogFromId = FleetManager.Active.Roster.PilotedId; saveableShown = ""; } // Save a ship: the flown one
        for (int i = 0; i < tabButtons.Length; i++) Ui.Style(tabButtons[i], i == (int)t ? UiButton.TabOn : UiButton.Tab);
        hint.text = t == Tab.Ships ? "U closes   Click a ship to give it orders   Click its square to show it on the HUD"
            : t == Tab.Transport ? "U closes   Every drone in the air, every Transport bay, and a launch from any ship nearby"
            : t == Tab.Groups ? "U closes   Order several ships at once   Docked ships form a group by themselves"
            : "U closes   Ships kept as blueprints: save one, share it as text, import one from another game";
        CloseDropdowns();
        sideFor = -1;
    }

    /// <summary>The tabs' names with a count: ships, drones in the air, groups.</summary>
    void UpdateTabs(FleetManager fleet)
    {
        int flying = TransportDrones.Active != null ? TransportDrones.Active.Drones.Count : 0;
        Set(tabLabels[0], $"Ships  {fleet.Roster.Vessels.Count + 1}");
        Set(tabLabels[1], flying > 0 ? $"Transport  {flying} in flight" : "Transport");
        Set(tabLabels[2], $"Groups  {GroupCount(fleet)}");
        Set(tabLabels[3], $"Catalog  {ShipCatalogStore.Ships.Count}");
    }

    void BuildTable()
    {
        SectionAt("Table back", shipsPage, new Vector2(8f, -Top + 10f), new Vector2(TableWidth + 8f, PanelHeight - Top - 6f));
        RectTransform head = FleetUi.At("Table head", shipsPage, new Vector2(12f, -Top), new Vector2(TableWidth, 30f));
        Header(head, "SHIP", ColName, NameWidth);
        Header(head, "ORDER", ColOrder, OrderWidth);
        Header(head, "STATUS", ColStatus, StatusWidth);
        Header(head, "DIST", ColDist, DistWidth, TextAlignmentOptions.MidlineRight);
        Header(head, "CARGO", ColCargo, CargoWidth + 10f);
        FleetUi.Box(FleetUi.At("Head line", shipsPage, new Vector2(12f, -Top - 32f), new Vector2(TableWidth, 1f)), new Color(1f, 1f, 1f, 0.14f), false);

        RectTransform view = FleetUi.At("List", shipsPage, new Vector2(12f, -Top - 34f), new Vector2(TableWidth, PanelHeight - Top - 34f - 56f));
        view.gameObject.AddComponent<RectMask2D>();
        content = FleetUi.Rect("Content", view, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 0f; layout.childControlWidth = true; layout.childControlHeight = false; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        FleetUi.Box(view, new Color(0f, 0f, 0f, 0.01f), true); // lets the wheel scroll over the gaps too
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content; scroll.horizontal = false; scroll.scrollSensitivity = 40f;
        FleetUi.Label("Table note", shipsPage, "Docked ships sit under the ship they are docked to. A filled square: its marker shows on the HUD.", 17, FleetUi.Dim,
            new Vector2(24f, -(PanelHeight - 48f)), new Vector2(TableWidth - 12f, 36f));
    }

    static void Header(RectTransform head, string text, float x, float width, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft) =>
        FleetUi.Label(text, head, text, 15, FleetUi.Dim, new Vector2(x, 0f), new Vector2(width, 30f), align, FontStyles.Bold).characterSpacing = 8f;

    /// <summary>Wrapping text, top left (FleetUi.Label is one line).</summary>
    static TMP_Text Para(string name, Transform parent, string text, float size, Color color, Vector2 position, Vector2 box)
    {
        TMP_Text t = FleetUi.Label(name, parent, text, size, color, position, box, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    /// <summary>Text that wraps, and shrinks between two sizes until all of it fits its box.</summary>
    static void FitText(TMP_Text t, float smallest, float largest)
    {
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.enableAutoSizing = true;
        t.fontSizeMin = smallest;
        t.fontSizeMax = largest;
        t.lineSpacing = -12f;
    }

    void BuildSide()
    {
        RectTransform side = FleetUi.At("Order panel", shipsPage, new Vector2(SideX, -Top), new Vector2(SideWidth, PanelHeight - Top - 16f));
        SectionBack(side);
        FleetManager Fleet() => FleetManager.Active;

        nameField = Field("Name", side, new Vector2(16f, -16f), new Vector2(SideInner, 46f), "Name", TMP_InputField.ContentType.Standard, 26);
        nameField.characterLimit = FleetRoster.MaxNameLength;
        nameField.onEndEdit.AddListener(text =>
        {
            FleetManager fleet = Fleet();
            if (fleet == null || picked < 0) return;
            nameField.SetTextWithoutNotify(fleet.Roster.Rename(picked, text));
            fleet.MarkDirty();
        });
        sideStatus = Para("Status", side, "", 19, FleetUi.Dim, new Vector2(16f, -68f), new Vector2(SideInner, 52f));
        FitText(sideStatus, 14f, 19f);

        FleetUi.Label("Order title", side, "ORDER", 15, FleetUi.Dim, new Vector2(16f, -126f), new Vector2(200f, 24f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold).characterSpacing = 8f;
        for (int i = 0; i < OrderInfo.All.Length && i < orderButtons.Length; i++)
        {
            OrderKind kind = OrderInfo.All[i];
            float cell = (SideInner + 4f) / 3f; // three to a row: five orders fit in two rows
            var at = new Vector2(16f + (i % 3) * cell, -152f - (i / 3) * 48f);
            orderButtons[i] = Btn("Order " + kind, side, ShortName(kind), at, new Vector2(cell - 4f, 42f), out TMP_Text label, 18f);
            label.alignment = TextAlignmentOptions.Center;
            orderButtons[i].onClick.AddListener(() => ChooseOrder(kind));
        }

        // What the order needs (only the parts for the order shown are on).
        targetLabel = FleetUi.Label("Target label", side, "Follow", 17, FleetUi.Dim, new Vector2(16f, -256f), new Vector2(SideInner, 24f));
        target = SearchDropdown.Create("Target", side, new Vector2(16f, -282f), new Vector2(SideInner, 40f));
        minLabel = FleetUi.Label("Min label", side, "Min m", 17, FleetUi.Dim, new Vector2(16f, -330f), new Vector2(60f, 40f));
        min = Field("Min", side, new Vector2(78f, -330f), new Vector2(130f, 40f), "30", TMP_InputField.ContentType.DecimalNumber);
        maxLabel = FleetUi.Label("Max label", side, "Max m", 17, FleetUi.Dim, new Vector2(232f, -330f), new Vector2(60f, 40f));
        max = Field("Max", side, new Vector2(294f, -330f), new Vector2(130f, 40f), "80", TMP_InputField.ContentType.DecimalNumber);
        min.onEndEdit.AddListener(_ => ApplyBand());
        max.onEndEdit.AddListener(_ => ApplyBand());
        unloadLabel = FleetUi.Label("Unload label", side, "Unload at", 17, FleetUi.Dim, new Vector2(16f, -256f), new Vector2(SideInner, 24f));
        unload = SearchDropdown.Create("Unload", side, new Vector2(16f, -282f), new Vector2(SideInner, 40f));
        sendLabel = FleetUi.Label("Send label", side, "Transport when Mass is above", 17, FleetUi.Dim, new Vector2(16f, -330f), new Vector2(270f, 40f));
        send = Field("Send at", side, new Vector2(294f, -330f), new Vector2(130f, 40f), "100", TMP_InputField.ContentType.DecimalNumber);
        send.onEndEdit.AddListener(_ => ApplySend());
        sendHint = FleetUi.Label("Send hint", side, "", 16, FleetUi.Dim, new Vector2(16f, -374f), new Vector2(SideInner, 26f));
        sideHint = Para("Order hint", side, "", 18, FleetUi.Dim, new Vector2(16f, -400f), new Vector2(SideInner, 74f));

        // The Transport bay's manual launch: the flown ship only.
        RectTransform strip = FleetUi.At("Transport", side, new Vector2(16f, -476f), new Vector2(SideInner, 132f));
        transport = strip.gameObject;
        Ui.Frame(strip, Ui.Card, Ui.CardEdge, false, 0.6f);
        FleetUi.Label("Transport title", strip, "TRANSPORT BAY", 15, FleetUi.Accent, new Vector2(10f, -4f), new Vector2(200f, 26f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold).characterSpacing = 8f;
        FleetUi.Label("Transport what", strip, "send or sell your cargo", 15, FleetUi.Dim, new Vector2(170f, -4f), new Vector2(SideInner - 180f, 26f));
        manualTarget = SearchDropdown.Create("Transport target", strip, new Vector2(10f, -32f), new Vector2(SideInner - 150f, 40f), true);
        manualLaunch = Btn("Launch", strip, "Launch", new Vector2(SideInner - 132f, -32f), new Vector2(122f, 40f), out TMP_Text launchLabel, 20f);
        launchLabel.alignment = TextAlignmentOptions.Center;
        manualLaunch.onClick.AddListener(() =>
        {
            FleetManager fleet = Fleet();
            if (fleet != null && !fleet.ManualLaunch(manualDest, out string why) && why != null) Debug.Log("[Stardust] " + why);
        });
        manualLine = Para("Transport line", strip, "", 16, Color.white, new Vector2(10f, -78f), new Vector2(SideInner - 20f, 50f));

        // Cargo, then what can be done with the ship.
        float bottom = PanelHeight - Top - 16f;
        cargoLabel = FleetUi.Label("Cargo", side, "", 15, FleetUi.Dim, new Vector2(16f, -(bottom - 92f)), new Vector2(SideInner, 22f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        cargoLabel.characterSpacing = 6f;
        RectTransform track = FleetUi.At("Cargo bar", side, new Vector2(16f, -(bottom - 66f)), new Vector2(SideInner, 8f));
        FleetUi.Box(track, new Color(0.12f, 0.2f, 0.27f, 1f), false);
        RectTransform fill = FleetUi.Rect("Fill", track, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Vector2(0f, 0.5f));
        cargoFill = FleetUi.Box(fill, FleetUi.Accent, false);

        // One row: Pilot (Autopilot on the flown ship), Scuttle, Marker, Undock (only while docked).
        float buttonY = -(bottom - 52f), third = 118f;
        pilot = Btn("Pilot", side, "Pilot", new Vector2(16f, buttonY), new Vector2(third, 44f), out TMP_Text pilotLabel, 20f);
        pilotLabel.alignment = TextAlignmentOptions.Center;
        pilot.onClick.AddListener(() =>
        {
            FleetManager fleet = Fleet();
            if (fleet != null && !fleet.RequestPilot(picked, out string why)) Announce(why);
        });
        scuttle = Btn("Scuttle", side, "Scuttle", new Vector2(16f + third + 4f, buttonY), new Vector2(98f, 44f), out TMP_Text scuttleLabel, 20f);
        scuttleLabel.alignment = TextAlignmentOptions.Center;
        scuttleLabel.color = new Color(0.86f, 0.52f, 0.48f); // a dull red: it destroys the ship
        ((Image)scuttle.targetGraphic).color = new Color(0.27f, 0.1f, 0.1f, 1f);
        Image scuttleEdge = Ui.EdgeOf((RectTransform)scuttle.transform);
        if (scuttleEdge != null) scuttleEdge.color = new Color(0.5f, 0.2f, 0.19f, 1f);
        scuttle.onClick.AddListener(AskScuttle);
        autopilot = Tick("Autopilot", side, "Autopilot", new Vector2(16f, buttonY), new Vector2(third + 20f, 44f), 19f);
        autopilot.onValueChanged.AddListener(on =>
        {
            FleetManager fleet = Fleet();
            if (fleet == null) return;
            Ship ship = fleet.LiveShip(picked);
            string why = ship == null ? "That ship isn't here" : null;
            if (ship != null && ship.SetAutopilot(on, out why)) { RefreshSide(fleet); return; }
            if (why != null) Announce(why);
            VesselRecord r = fleet.Roster.Find(picked);
            autopilot.SetIsOnWithoutNotify(r != null && r.Autopilot);
        });
        marker = Tick("Marker", side, "Marker", new Vector2(16f + 2f * third + 4f, buttonY), new Vector2(94f, 44f), 18f);
        marker.onValueChanged.AddListener(on =>
        {
            FleetManager fleet = Fleet();
            VesselRecord r = fleet != null ? fleet.Roster.Find(picked) : null;
            if (r != null) fleet.SetMarker(r, on);
        });
        undock = Btn("Undock", side, "Undock", new Vector2(16f + 2f * third + 4f + 94f + 4f, buttonY), new Vector2(SideInner - (2f * third + 4f + 94f + 4f), 44f), out TMP_Text undockLabel, 18f);
        undockLabel.alignment = TextAlignmentOptions.Center;
        undockLabel.color = Warm;
        undock.onClick.AddListener(() => Fleet()?.Undock(picked));
    }

    static string ShortName(OrderKind kind)
    {
        switch (kind)
        {
            case OrderKind.Follow: return "Follow";
            case OrderKind.MaintainPosition: return "Hold position";
            case OrderKind.DockWith: return "Dock with";
            case OrderKind.FetchForGrinder: return "Fetch rocks";
            default: return "Harvest";
        }
    }

    // ------------------------------------------------------------------ the table

    /// <summary>
    /// The rows in order: the flown ship, then the roster; a docked ship comes right under the first ship of its dock group to be listed,
    /// one step in. Returns a number that changes whenever the listing does.
    /// </summary>
    int BuildListing(FleetManager fleet)
    {
        listing.Clear();
        listed.Clear();
        DockGroups docks = DockGroups.Active;
        void Add(int id)
        {
            if (!listed.Add(id)) return;
            listing.Add((id, 0));
            if (docks == null || !docks.IsDocked(id)) return;
            group.Clear();
            docks.GroupOf(id, group);

                foreach (VesselRecord v in fleet.Roster.Vessels)
                    if (group.Contains(v.Id) && listed.Add(v.Id)) listing.Add((v.Id, 1));
            if (group.Contains(fleet.Roster.PilotedId) && listed.Add(fleet.Roster.PilotedId)) listing.Add((fleet.Roster.PilotedId, 1));
        }
        Add(fleet.Roster.PilotedId);
        foreach (VesselRecord v in fleet.Roster.Vessels) Add(v.Id);
        int signature = 17 * 31 + fleet.Roster.Revision;
        foreach ((int id, int depth) in listing) signature = signature * 31 + id * 2 + depth;
        return signature * 31 + fleet.Roster.PilotedId;
    }

    // ------------------------------------------------------------------ dragging rows to reorder

    RectTransform dropLine;

    /// <summary>Where a row dragged to this screen point would go: the vessel list index, and the line's height in the table (null: nowhere).</summary>
    int DropIndex(Vector2 screen, Camera cam, out float lineY)
    {
        lineY = 0f;
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || rows.Count == 0) return -1;
        var corners = new Vector3[4];
        for (int i = 0; i < rows.Count; i++)
        {
            var rt = (RectTransform)rows[i].Root.transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, cam, out Vector2 local)) continue;
            Rect r = rt.rect;
            bool last = i == rows.Count - 1;
            if (local.y < r.yMin && !last) continue;
            if (local.y > r.yMax && i > 0) continue;
            bool after = local.y < r.center.y;
            rt.GetWorldCorners(corners); // 0 bottom left, 1 top left
            Vector3 edge = after ? corners[0] : corners[1];
            lineY = ((RectTransform)content.parent).InverseTransformPoint(edge).y;
            int id = rows[i].Id;
            if (id == fleet.Roster.PilotedId) { lineY = ((RectTransform)content.parent).InverseTransformPoint(corners[0]).y; return 0; } // nothing goes above the flown ship
            int index = fleet.Roster.IndexOfVessel(id);
            if (index < 0) return -1;
            return after ? index + 1 : index;
        }
        return -1;
    }

    internal void DragRow(int id, Vector2 screen, Camera cam)
    {
        if (dropLine == null)
        {
            dropLine = FleetUi.Rect("Drop line", (RectTransform)content.parent, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f), new Vector2(0.5f, 0.5f));
            FleetUi.Box(dropLine, FleetUi.Accent, false);
            dropLine.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        }
        int index = DropIndex(screen, cam, out float y);
        dropLine.gameObject.SetActive(index >= 0);
        if (index >= 0) { dropLine.anchoredPosition = new Vector2(0f, y - ((RectTransform)content.parent).rect.yMax); dropLine.SetAsLastSibling(); }
    }

    internal void DropRow(int id, Vector2 screen, Camera cam)
    {
        if (dropLine != null) dropLine.gameObject.SetActive(false);
        FleetManager fleet = FleetManager.Active;
        int index = DropIndex(screen, cam, out _);
        if (fleet == null || index < 0) return;
        if (fleet.Roster.MoveVessel(id, index)) { fleet.MarkDirty(); picked = id; }
    }

    void RebuildRows(FleetManager fleet)
    {
        foreach (Row r in rows) Destroy(r.Root);
        rows.Clear();
        foreach ((int id, int depth) in listing) rows.Add(MakeRow(fleet, id, depth));
        if (fleet.Roster.Find(picked) == null && picked != fleet.Roster.PilotedId) picked = fleet.Roster.PilotedId;
        sideFor = -1; // the panel's choices (follow targets and so on) may have changed too
    }

    Row MakeRow(FleetManager fleet, int id, int depth)
    {
        var row = new Row { Id = id, Depth = depth };
        RectTransform rt = FleetUi.Rect("Row " + id, content, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, RowHeight));
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        row.Root = rt.gameObject;
        row.Back = FleetUi.Box(rt, new Color(0f, 0f, 0f, 0f), true);
        var pick = rt.gameObject.AddComponent<Button>();
        pick.transition = Selectable.Transition.None;
        pick.onClick.AddListener(() => Pick(id));
        GuideTag.Set(pick, FirstHourGuide.FleetRowKey(id));
        if (id != fleet.Roster.PilotedId) rt.gameObject.AddComponent<FleetRowDrag>().Init(this, id); // drag with LMB to reorder
        FleetUi.Box(FleetUi.Rect("Line", rt, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), new Vector2(0.5f, 0f)), RowLine, false);

        // The HUD marker: a square to click (the flown ship has none).
        RectTransform dot = FleetUi.At("Marker", rt, new Vector2(ColDot, -(RowHeight - 16f) / 2f), new Vector2(16f, 16f));
        row.Dot = FleetUi.Box(dot, Color.clear, id != fleet.Roster.PilotedId);
        dot.gameObject.AddComponent<Outline>().effectColor = Muted;
        if (id != fleet.Roster.PilotedId)
        {
            var toggle = dot.gameObject.AddComponent<Button>();
            toggle.transition = Selectable.Transition.None;
            toggle.onClick.AddListener(() =>
            {
                FleetManager f = FleetManager.Active;
                VesselRecord r = f != null ? f.Roster.Find(id) : null;
                if (r == null) return;
                f.SetMarker(r, !r.ShowMarker);
                if (picked == id) marker.SetIsOnWithoutNotify(r.ShowMarker);
            });
        }
        else dot.gameObject.SetActive(false);

        float indent = depth * 20f;
        row.Name = FleetUi.Label("Name", rt, "", 21, Color.white, new Vector2(ColName + indent, 0f), new Vector2(NameWidth - indent, RowHeight), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        RectTransform chip = FleetUi.At("Order", rt, new Vector2(ColOrder, -11f), new Vector2(OrderWidth, 26f));
        row.Chip = FleetUi.Box(chip, FleetUi.FieldColor, false);
        if (UiSkin.Active != null && UiSkin.Active.pillFill != null) { row.Chip.sprite = UiSkin.Active.pillFill; row.Chip.type = Image.Type.Sliced; row.Chip.pixelsPerUnitMultiplier = 2f; }
        row.Order = FleetUi.Label("Text", chip, "", 16, Color.white, Vector2.zero, new Vector2(OrderWidth, 26f), TextAlignmentOptions.Center, FontStyles.Bold);
        row.Status = FleetUi.Label("Status", rt, "", 18, new Color(0.79f, 0.84f, 0.87f), new Vector2(ColStatus, 0f), new Vector2(StatusWidth, RowHeight));
        FitText(row.Status, 13f, 18f); // a long status wraps, and gets smaller rather than cut off
        row.Dist = FleetUi.Label("Dist", rt, "", 18, new Color(0.79f, 0.84f, 0.87f), new Vector2(ColDist, 0f), new Vector2(DistWidth, RowHeight), TextAlignmentOptions.MidlineRight);
        RectTransform track = FleetUi.At("Cargo bar", rt, new Vector2(ColCargo, -14f), new Vector2(CargoWidth, 6f));
        FleetUi.Box(track, new Color(0.12f, 0.2f, 0.27f, 1f), false);
        row.CargoFill = FleetUi.Box(FleetUi.Rect("Fill", track, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Vector2(0f, 0.5f)), FleetUi.Accent, false);
        row.Cargo = FleetUi.Label("Cargo", rt, "", 14, FleetUi.Dim, new Vector2(ColCargo, -22f), new Vector2(CargoWidth + 10f, 20f));
        return row;
    }

    /// <summary>The order chip's colours: back and text.</summary>
    static void ChipColours(OrderKind kind, out Color back, out Color text)
    {
        switch (kind)
        {
            case OrderKind.Follow: back = new Color(0.09f, 0.24f, 0.29f); text = FleetUi.Accent; break;
            case OrderKind.HarvestNearestAsteroids: back = new Color(0.29f, 0.2f, 0.09f); text = Warm; break;
            case OrderKind.DockWith: back = new Color(0.18f, 0.15f, 0.31f); text = new Color(0.78f, 0.72f, 1f); break;
            case OrderKind.FetchForGrinder: back = new Color(0.12f, 0.26f, 0.18f); text = new Color(0.7f, 0.95f, 0.78f); break;
            default: back = new Color(0.12f, 0.2f, 0.27f); text = new Color(0.79f, 0.84f, 0.87f); break;
        }
    }

    void UpdateRow(FleetManager fleet, Row row, Ship player)
    {
        bool own = row.Id == fleet.Roster.PilotedId;
        VesselRecord r = fleet.Roster.Find(row.Id);
        string name = fleet.Roster.NameOf(row.Id);
        if (row.Depth > 0) name = "<color=#4F6A7D>└</color> " + name;
        if (own) name += " <size=70%><color=#80E3FF>YOU</color></size>";
        Set(row.Name, name);
        row.Back.color = row.Id == picked ? RowPicked : new Color(0f, 0f, 0f, 0f);
        if (!own && r != null)
        {
            row.Dot.color = r.ShowMarker ? FleetUi.Accent : Color.clear;
            row.Dot.GetComponent<Outline>().effectColor = r.ShowMarker ? FleetUi.Accent : Muted;
        }

        if (r != null)
        {
            bool manual = own && !r.Autopilot;
            ChipColours(r.Order.Kind, out Color back, out Color text);
            row.Chip.color = manual ? new Color(0.08f, 0.13f, 0.17f) : back;
            row.Order.color = manual ? FleetUi.Dim : text;
            Set(row.Order, manual ? "You fly" : ShortName(r.Order.Kind));
        }
        Set(row.Status, StatusOf(fleet, row.Id, player));
        Set(row.Dist, DistanceOf(fleet, row.Id, player));
        CargoOf(fleet, row.Id, player, out float used, out float capacity);
        Set(row.Cargo, capacity > 0f ? $"{used:0}/{capacity:0}" : "no bays");
        row.CargoFill.rectTransform.anchorMax = new Vector2(capacity > 0f ? Mathf.Clamp01(used / capacity) : 0f, 1f);
    }

    static void Set(TMP_Text text, string value)
    {
        if (text.text != value) text.text = value;
    }

    string StatusOf(FleetManager fleet, int id, Ship player)
    {
        string dockLine = fleet.DockLabel(id);
        if (id == fleet.Roster.PilotedId)
        {
            VesselRecord pr = fleet.Roster.Find(id);
            string flying = pr != null && pr.Autopilot && player != null ? "Autopilot: " + player.Status() : "You are flying this ship";
            return dockLine != null ? flying + ". " + dockLine : flying;
        }
        Ship v = fleet.LiveShip(id);
        if (v != null) return v.Status();
        return fleet.IsCarried(id) ? "Jumping with you" : "Frozen (far away)";
    }

    static string DistanceOf(FleetManager fleet, int id, Ship player)
    {
        if (id == fleet.Roster.PilotedId) return "here";
        if (fleet.IsCarried(id)) return "with you";
        VesselRecord r = fleet.Roster.Find(id);
        if (player == null || player.Body == null || r == null) return "";
        Ship v = fleet.LiveShip(id);
        GalacticPosition at = v != null && v.Body != null ? WorldOrigin.ToGalactic(v.Body.position) : r.Position;
        double metres = (at - WorldOrigin.ToGalactic(player.Body.position)).Length;
        return metres < 1000.0 ? $"{metres:0} m" : $"{metres / 1000.0:0.0} km";
    }

    /// <summary>The flown ship's storage as it flies (docked bays shared); any other ship's own bays.</summary>
    static void CargoOf(FleetManager fleet, int id, Ship player, out float used, out float capacity)
    {
        used = capacity = 0f;
        if (id == fleet.Roster.PilotedId)
        {
            if (player != null && player.Storage != null) { used = player.Storage.Used; capacity = player.Storage.Capacity; }
            return;
        }
        VesselRecord r = fleet.Roster.Find(id);
        if (r != null) NetworkBuild.OwnCargo(r.Design, r.Parts, out used, out capacity);
    }

    void Pick(int id)
    {
        if (picked == id) return;
        picked = id;
        FleetPrefs.SaveShip(id);
        pending = null;
        sideFor = -1;
        EventSystem.current?.SetSelectedGameObject(null);
    }

    /// <summary>Picks the ship the player picked last time, if it is still in the roster (or is the flown one); otherwise nothing is picked here.</summary>
    void RestoreShip(FleetManager fleet)
    {
        int saved = FleetPrefs.LoadShip();
        if (saved < 0 || (fleet.Roster.Find(saved) == null && saved != fleet.Roster.PilotedId)) return;
        picked = saved;
        sideFor = -1;
    }

    // ------------------------------------------------------------------ the order panel

    /// <summary>A line on the ship's notice board (why an order can't be given).</summary>
    static void Announce(string message)
    {
        if (Pilot.Ship != null && Pilot.Ship.Assembly != null) Pilot.Ship.Assembly.Announce(message);
        Debug.Log("[Stardust] " + message);
    }

    static float Parse(string text, float fallback) => float.TryParse(text, NumberStyles.Float, Culture, out float f) ? f : fallback;

    void ApplyBand()
    {
        FleetManager fleet = FleetManager.Active;
        VesselRecord r = fleet != null ? fleet.Roster.Find(picked) : null;
        if (r == null || r.Order.Kind != OrderKind.Follow) return;
        r.Order.SetBand(Parse(min.text, r.Order.MinFollow), Parse(max.text, r.Order.MaxFollow));
        fleet.MarkDirty();
        RefreshSide(fleet);
    }

    /// <summary>"Transport when Mass is above": the number typed is kept between 1 and the bays' load (empty: back to the default).</summary>
    void ApplySend()
    {
        FleetManager fleet = FleetManager.Active;
        VesselRecord r = fleet != null ? fleet.Roster.Find(picked) : null;
        if (r == null || r.Order.Kind != OrderKind.HarvestNearestAsteroids) return;
        float load = TransportPlanner.TotalLoad(r.Design.Parts);
        if (!(load > 0f)) return;
        float typed = string.IsNullOrWhiteSpace(send.text) ? 0f : Parse(send.text, 0f);
        r.Order.SetTransportAbove(typed > 0f ? TransportPlanner.Threshold(typed, load) : 0f);
        fleet.MarkDirty();
        RefreshSide(fleet);
    }

    /// <summary>
    /// An order button. Hold position is given at once (hold here). Follow, Dock with and Harvest wait: the panel shows them with "..." in
    /// their target (or unload) dropdown, and the order is given only when one is picked, so the ship never sets off towards a default.
    /// </summary>
    void ChooseOrder(OrderKind kind)
    {
        FleetManager fleet = FleetManager.Active;
        VesselRecord r = fleet != null ? fleet.Roster.Find(picked) : null;
        if (r == null) return;
        if (kind == OrderKind.MaintainPosition) { fleet.OrderMaintain(r); pending = null; }
        else pending = kind == r.Order.Kind ? (OrderKind?)null : kind;
        RefreshSide(fleet);
    }

    /// <summary>Sets what the order panel shows and what its dropdowns offer, from the roster.</summary>
    void RefreshSide(FleetManager fleet)
    {
        sideFor = picked;
        VesselRecord r = fleet.Roster.Find(picked);
        if (r == null) return;
        bool own = picked == fleet.Roster.PilotedId;
        if (!nameField.isFocused) nameField.SetTextWithoutNotify(fleet.Roster.NameOf(picked));
        if (pending == r.Order.Kind) pending = null; // given meanwhile (by its panel, a load...)
        OrderKind shown = pending ?? r.Order.Kind;
        bool waiting = pending != null;
        for (int i = 0; i < orderButtons.Length; i++)
            if (orderButtons[i] != null) { Picked(orderButtons[i], OrderInfo.All[i] == shown); GuideTag.Set(orderButtons[i], FirstHourGuide.FleetOrderKey(OrderInfo.All[i], r.Id)); }
        GuideTag.Set(target, FirstHourGuide.FleetTargetKey(shown, r.Id));
        GuideTag.Set(pilot, FirstHourGuide.FleetPilotKey(r.Id));

        bool follow = shown == OrderKind.Follow, harvest = shown == OrderKind.HarvestNearestAsteroids, dock = shown == OrderKind.DockWith, fetch = shown == OrderKind.FetchForGrinder;
        targetLabel.gameObject.SetActive(follow || dock || fetch);
        target.gameObject.SetActive(follow || dock || fetch);
        minLabel.gameObject.SetActive(follow); maxLabel.gameObject.SetActive(follow);
        min.gameObject.SetActive(follow); max.gameObject.SetActive(follow);
        unloadLabel.gameObject.SetActive(harvest); unload.gameObject.SetActive(harvest);
        if (follow || dock || fetch)
        {
            targetLabel.text = follow ? "Follow" : dock ? "Dock with" : "Fetch asteroids for";
            List<int> ids;
            if (fetch) { ids = new List<int>(); fleet.FetchChoices(r.Id, ids); } // ships with a grinder, or docked with one
            else ids = fleet.Roster.FollowChoices(r.Id);
            var names = new List<string>();
            foreach (int i in ids) names.Add(ShipLabel(fleet.Roster, i));
            target.Set(names, waiting ? -1 : ids.IndexOf(r.Order.FollowTargetId), index =>
            {
                string why;
                bool given = follow ? fleet.OrderFollow(r, ids[index], out why) : dock ? fleet.OrderDock(r, ids[index], out why) : fleet.OrderFetch(r, ids[index], out why);
                if (given) pending = null; else Announce(why);
                RefreshSide(fleet);
            }, fetch && ids.Count == 0 ? "No ship with a grinder" : "...");
        }
        if (follow)
        {
            if (!min.isFocused) min.SetTextWithoutNotify(r.Order.MinFollow.ToString("0.#", Culture));
            if (!max.isFocused) max.SetTextWithoutNotify(r.Order.MaxFollow.ToString("0.#", Culture));
        }
        float bayLoad = harvest ? TransportPlanner.TotalLoad(r.Design.Parts) : 0f;
        sendShown = bayLoad > 0f;
        sendLabel.gameObject.SetActive(sendShown); send.gameObject.SetActive(sendShown); sendHint.gameObject.SetActive(sendShown);
        if (harvest)
        {
            var targets = new List<UnloadTarget>();
            var names = new List<string>();
            foreach (int i in fleet.Roster.OtherVessels(r.Id)) { targets.Add(UnloadTarget.Vessel(i)); names.Add(ShipLabel(fleet.Roster, i)); }
            TransportTargets.AddPlaces(fleet.PlaceOf(r.Id), targets, names);
            targets.Insert(0, UnloadTarget.None); names.Insert(0, "(nowhere yet)");
            unload.Set(names, waiting ? -1 : targets.IndexOf(r.Order.Unload), index =>
            {
                if (pending == OrderKind.HarvestNearestAsteroids) { fleet.OrderHarvest(r); pending = null; } // the unload choice starts the harvest
                r.Order.SetUnload(targets[index]);
                fleet.MarkDirty();
                RefreshSide(fleet);
            }, "...");
            if (sendShown)
            {
                float at = TransportPlanner.Threshold(r.Order.TransportAbove, bayLoad);
                send.placeholder.GetComponent<TMP_Text>().text = at.ToString("0.#", Culture);
                if (!send.isFocused) send.SetTextWithoutNotify(at.ToString("0.#", Culture));
                sendHint.text = $"1 to {bayLoad:0.#}: a launch carries up to {bayLoad:0.#}";
            }
        }

        string hint;
        if (waiting) hint = harvest ? "Pick where it unloads: the harvest starts then." : "Pick a ship: the order is given then.";
        else if (shown == OrderKind.MaintainPosition) hint = "Holds this spot, and flies back if it is pushed away.";
        else if (fetch) hint = "Needs a Towing Tether. Tows loose asteroids to the grinder's face, where its clamps weld them, then waits for the grinder to finish.";
        else if (harvest && !sendShown) hint = "No Transport bay: it flies to unload when its bays are full.";
        else hint = "";
        if (own) hint = (hint.Length > 0 ? hint + "\n" : "") + "<color=#8FA3B3>To scuttle this ship, pilot another one first.</color>";
        if (own && !r.Autopilot) hint = (hint.Length > 0 ? hint + "\n" : "") + "<color=#FFB873>You fly this ship: turn Autopilot on for orders.</color>";
        sideHint.text = hint;
        // Right under what the order needs (or under the order buttons when it needs nothing).
        float hintY = follow ? -382f : harvest ? (sendShown ? -406f : -334f) : dock || fetch ? -334f : -256f;
        sideHint.rectTransform.anchoredPosition = new Vector2(16f, hintY);

        pilot.gameObject.SetActive(!own);
        scuttle.gameObject.SetActive(!own); // the flown ship can't be scuttled: pilot another first
        marker.gameObject.SetActive(!own);
        autopilot.gameObject.SetActive(own);
        autopilot.SetIsOnWithoutNotify(r.Autopilot);
        marker.SetIsOnWithoutNotify(r.ShowMarker);
        transport.SetActive(own);
        if (own) RefreshStrip(fleet);
    }

    /// <summary>The Scuttle button: asks first. Destroying the ship can't be undone.</summary>
    void AskScuttle()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || ConfirmDialog.IsOpen) return;
        int id = picked;
        string why = fleet.ScuttleRefusal(id);
        if (why != null) { Announce(why); return; }
        string name = fleet.NameOf(id);
        ConfirmDialog.Confirm("Scuttle " + name + "?",
            $"This destroys {name}: every part still on it blows up and its cargo is lost. This can't be undone.",
            "Destroy ship", () =>
            {
                FleetManager f = FleetManager.Active;
                if (f != null && !f.Scuttle(id, out string refused) && refused != null) Announce(refused);
            });
    }

    /// <summary>Every frame: the status, cargo and what can be pressed now.</summary>
    void UpdateSide(FleetManager fleet, Ship player)
    {
        VesselRecord r = fleet.Roster.Find(picked);
        if (r == null) return;
        bool own = picked == fleet.Roster.PilotedId;
        string dist = DistanceOf(fleet, picked, player);
        Set(sideStatus, StatusOf(fleet, picked, player) + (own || dist.Length == 0 ? "" : " · " + dist));
        CargoOf(fleet, picked, player, out float used, out float capacity);
        Set(cargoLabel, capacity > 0f ? $"CARGO  {used:0} / {capacity:0} Mass" : "CARGO  no bays");
        cargoFill.rectTransform.anchorMax = new Vector2(capacity > 0f ? Mathf.Clamp01(used / capacity) : 0f, 1f);
        if (!own) { pilot.interactable = fleet.PilotRefusal(picked) == null; scuttle.interactable = fleet.ScuttleRefusal(picked) == null; }
        else if (autopilot.isOn != r.Autopilot) RefreshSide(fleet);
        bool docked = fleet.DockLabel(picked) != null;
        if (undock.gameObject.activeSelf != docked) undock.gameObject.SetActive(docked);
        if (r.Order.Kind == OrderKind.HarvestNearestAsteroids && pending == null && sendShown != TransportPlanner.TotalLoad(r.Design.Parts) > 0f) RefreshSide(fleet); // a bay was built or taken off
        if (own) UpdateStrip(fleet);
    }

    /// <summary>The strip's choices: FleetManager.ManualTargets.</summary>
    void RefreshStrip(FleetManager fleet)
    {
        fleet.ManualTargets(manualDests, manualNames);
        if (!manualDests.Contains(manualDest)) manualDest = UnloadTarget.None;
        manualTarget.Set(new List<string>(manualNames), manualDests.IndexOf(manualDest), index => { manualDest = manualDests[index]; RefreshStrip(fleet); }, "Choose a vessel or station...");
    }

    /// <summary>The estimate, or why it can't go; Launch is live only when it can.</summary>
    void UpdateStrip(FleetManager fleet)
    {
        ManualLaunchPlan plan = fleet.PlanManualLaunch(manualDest);
        manualLaunch.interactable = plan.CanLaunch;
        Set(manualLine, plan.CanLaunch ? plan.Line : plan.Why);
        manualLine.color = plan.CanLaunch ? Color.white : Warm;
    }

    /// <summary>A follow or unload target in a dropdown: Me, or a ship's name (the one the player flies says so).</summary>
    static string ShipLabel(FleetRoster roster, int id) => id == FleetRoster.Me ? "Me" : id == roster.PilotedId ? roster.NameOf(id) + " (piloting)" : roster.NameOf(id);

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        FleetManager fleet = FleetManager.Active;
        bool typing = IsTyping();
        if (aFleet != null && aFleet.WasPressedThisFrame() && !typing) SetOpen(!open);
        if (open && fleet != null)
        {
            UpdateTabs(fleet);
            Ship player = Pilot.Ship;
            if (tab == Tab.Ships)
            {
                int signature = BuildListing(fleet);
                if (signature != builtSignature) { RebuildRows(fleet); builtSignature = signature; }
                if (picked < 0) RestoreShip(fleet);
                if (picked < 0 || (fleet.Roster.Find(picked) == null && picked != fleet.Roster.PilotedId)) Pick(fleet.Roster.PilotedId);
                foreach (Row row in rows) UpdateRow(fleet, row, player);
                if (sideFor != picked) RefreshSide(fleet);
                UpdateSide(fleet, player);
            }
            else if (tab == Tab.Transport) UpdateTransport(fleet, player);
            else if (tab == Tab.Groups) UpdateGroups(fleet, player);
            else UpdateCatalog(fleet);
        }

        bool block = open && (typing || PointerOverMenu() || AnyDropdownOpen());
        if (block) blockedUntil = Time.unscaledTime + releaseDelay; // a little after, so Enter ending an edit isn't read by the game
        ShipControls.Blocked = open && Time.unscaledTime < blockedUntil;
    }

    bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    bool PointerOverMenu()
    {
        Mouse mouse = Mouse.current;
        return mouse != null && RectTransformUtility.RectangleContainsScreenPoint(panel, mouse.position.ReadValue(), null);
    }

    bool AnyDropdownOpen() => (target != null && target.IsOpen) || (unload != null && unload.IsOpen) || (manualTarget != null && manualTarget.IsOpen)
        || TransportDropdownOpen() || GroupDropdownOpen() || CatalogDropdownOpen();

    void CloseDropdowns()
    {
        target?.Close(); unload?.Close(); manualTarget?.Close();
        CloseTransportDropdowns(); CloseGroupDropdowns(); CloseCatalogDropdowns();
    }

    void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        if (on) { builtSignature = int.MinValue; sideFor = -1; }
        else { ShipControls.Blocked = false; blockedUntil = 0f; CloseDropdowns(); }
    }
}

/// <summary>A Ships table row that can be dragged with the left button to a new place in the list (the flown ship's row stays on top).</summary>
public sealed class FleetRowDrag : MonoBehaviour, UnityEngine.EventSystems.IBeginDragHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IEndDragHandler
{
    FleetMenu menu;
    int id;
    bool dragging;

    public void Init(FleetMenu owner, int vesselId) { menu = owner; id = vesselId; }

    public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData e) => dragging = e.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left;

    public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { if (dragging && menu != null) menu.DragRow(id, e.position, e.pressEventCamera); }

    public void OnEndDrag(UnityEngine.EventSystems.PointerEventData e)
    {
        if (dragging && menu != null) menu.DropRow(id, e.position, e.pressEventCamera);
        dragging = false;
    }
}
