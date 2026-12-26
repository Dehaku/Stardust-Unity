using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The hold drawer: a slim "HOLD" tab on the right screen edge (with a tiny fill bar, and a dot when something came in while it was shut) that slides a
/// panel out: the credits on top, a grid of squares (each a fixed Mass, HoldGrid) coloured by matter, a row per matter (biggest first),
/// the Send strip (HoldDrawer.Send: the Transport bays of this ship and the ships that share its hold, launched from here, and what is queued for them), and the cargo doors' key. It reads the flown ship's storage network, as the Operations window's Cargo tab does, a few times a second,
/// and rebuilds only when something changed. Click the tab, or press the Hold key (Hud map, P), to slide it; the choice is remembered. Clicking a matter row
/// opens the Cargo tab with that matter picked. Made at start (no scene setup). Its canvas sits under the windows (order 14), so the map hides it like the rest of the HUD.
/// </summary>
public partial class HoldDrawer : MonoBehaviour
{
    const string OpenPref = "Stardust.HoldDrawerOpen";
    const float Width = 300f, TabWidth = 34f, TabHeight = 132f, Pad = 14f, RowHeight = 24f, SlideSeconds = 0.2f, PollSeconds = 0.25f;
    const float GridTop = 74f, HomeY = 24f, DoorLine = 20f, MaxHeight = 960f, Gap = 3f;
    const int Columns = 10;

    static HoldDrawer instance;

    /// <summary>The drawer is slid out.</summary>
    public static bool IsOpen => instance != null && instance.open;
    /// <summary>The pointer is over the drawer or its tab: the HUD should treat it like a panel (fire and the wheel do nothing to the game).</summary>
    public static bool PointerOver { get; private set; }

    /// <summary>The drawer is out.</summary>
    public static bool AnyOpen => instance != null && instance.open;
    /// <summary>Slides the drawer back in if it is out.</summary>
    public static void CloseOpen() { if (instance != null) instance.SetOpen(false); }

    /// <summary>Slides the drawer out, or back in.</summary>
    public static void Toggle() { if (instance != null) instance.SetOpen(!instance.open); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; PointerOver = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<HoldDrawer>() != null) return;
        LoadingStage.Say("Setting up the ship's displays");
        var go = new GameObject("Hold Drawer");
        DontDestroyOnLoad(go);
        go.AddComponent<HoldDrawer>();
    }

    sealed class Row
    {
        public RectTransform Root;
        public Image Dot;
        public TMP_Text Name, Amount;
        public Button Send;
        public int Matter;
    }

    // --- the ship
    Ship ship;
    ShipCrafting crafting;
    CargoBays bays;
    MooringClamps clamps;
    float[] amounts;
    float lastMatterSum = -1f;
    bool freshDot;

    // --- state
    bool open;
    float slide;
    float nextPoll;
    int lastHash = int.MinValue;
    ShipControls hudKeys;
    InputAction aHold;

    // --- the pieces
    Canvas canvas;
    RectTransform panel, tab, grid, rowsBox, tabFill;
    Image tabDot;
    Image tabFillImage;
    TMP_Text credits, usage, unitNote, empty, doors;
    RectTransform dividerTop, dividerBottom;
    readonly List<Image> cells = new List<Image>();
    readonly List<Row> rows = new List<Row>();
    readonly List<KeyValuePair<int, float>> order = new List<KeyValuePair<int, float>>();
    int[] layout = new int[0];
    int rowScroll, rowsShown;
    RectTransform rowTrack, rowThumb, tip;
    TMP_Text tipText;
    int tipCell = -1;

    void Awake()
    {
        instance = this;
        open = Prefs.GetInt(OpenPref, 0) != 0;
        slide = open ? 1f : 0f;
        amounts = new float[MatterInfo.Count];
        Build();
        ApplySlide();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        PointerOver = false;
        hudKeys?.Dispose();
        hudKeys = null;
    }

    // ------------------------------------------------------------------ building

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var root = new GameObject("Hold Drawer UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 14; // above the HUD (10) and the part panels (12), under the build catalog (15) and the windows (16 and up); the map hides canvases under 15
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(1f, 0.5f);
        panel.pivot = new Vector2(1f, 0.5f);
        panel.sizeDelta = new Vector2(Width, 400f);
        Ui.Frame(panel, new Color(0.03f, 0.055f, 0.08f, 0.94f), new Color(0.2f, 0.34f, 0.42f, 1f), true, 0.8f);

        WindowFrame.Movable(panel, "Hold", 42f, default, true); // it slides up and down the edge

        BuildTab();
        panel.GetComponent<WindowFrame>().MoveBy(tab, false);

        TMP_Text title = Ui.Label(panel, "HOLD", 15f, Ui.Accent, UiWeight.Bold);
        title.rectTransform.TopLeft(Pad, 10f, 120f, 28f);
        title.characterSpacing = 8f;
        credits = Ui.Label(panel, "", 22f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        credits.rectTransform.TopRight(Pad, 8f, 170f, 30f);
        dividerTop = Ui.Node("Divider", panel).TopBand(Pad, Pad, 42f, 1f);
        Ui.Flat(dividerTop, new Color(1f, 1f, 1f, 0.1f));

        usage = Ui.Label(panel, "", 17f, Ui.Text, UiWeight.SemiBold);
        usage.rectTransform.TopLeft(Pad, 48f, 150f, 22f);
        unitNote = Ui.Label(panel, "", 13f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        unitNote.rectTransform.TopRight(Pad, 48f, 128f, 22f);

        grid = Ui.Node("Squares", panel).TopBand(Pad, Pad, GridTop, 10f);
        var layoutGroup = grid.gameObject.AddComponent<GridLayoutGroup>();
        float cell = (Width - Pad * 2f - Gap * (Columns - 1)) / Columns;
        layoutGroup.cellSize = new Vector2(cell, cell);
        layoutGroup.spacing = new Vector2(Gap, Gap);
        layoutGroup.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layoutGroup.constraintCount = Columns;
        layoutGroup.startCorner = GridLayoutGroup.Corner.UpperLeft;
        layoutGroup.childAlignment = TextAnchor.UpperLeft;
        GuideTag.Set(grid, FirstHourGuide.HoldSquaresKey);

        rowsBox = Ui.Node("Matters", panel).TopBand(Pad, Pad, 100f, 10f);
        empty = Ui.Label(rowsBox, "Nothing in the hold", 16f, Ui.Faint, UiWeight.Medium);
        empty.rectTransform.TopBand(0f, 0f, 0f, RowHeight);
        rowTrack = Ui.Node("Scroll track", rowsBox);
        Ui.Flat(rowTrack, new Color(1f, 1f, 1f, 0.06f));
        rowThumb = Ui.Node("Scroll thumb", rowTrack);
        Ui.Flat(rowThumb, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f));
        rowTrack.gameObject.SetActive(false);

        dividerBottom = Ui.Node("Divider", panel);
        Ui.Flat(dividerBottom, new Color(1f, 1f, 1f, 0.1f));
        doors = Ui.Label(panel, "", 14f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.BottomLeft);
        doors.textWrappingMode = TextWrappingModes.Normal;
        BuildSend();

        // The name of the matter under the pointer, over its squares.
        tip = Ui.Node("Square tip", panel);
        tip.anchorMin = tip.anchorMax = new Vector2(0.5f, 0.5f);
        tip.pivot = new Vector2(0.5f, 0f);
        Ui.Frame(tip, new Color(0.02f, 0.04f, 0.06f, 0.96f), new Color(0.2f, 0.34f, 0.42f, 1f), false, 0.6f);
        tipText = Ui.Label(tip, "", 14f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline);
        tipText.rectTransform.Stretch(6f, 0f, 6f, 0f);
        tip.gameObject.SetActive(false);
    }

    void BuildTab()
    {
        tab = Ui.Node("Tab", panel);
        tab.anchorMin = tab.anchorMax = new Vector2(0f, 0.5f);
        tab.pivot = new Vector2(1f, 0.5f);
        tab.anchoredPosition = Vector2.zero;
        tab.sizeDelta = new Vector2(TabWidth, TabHeight);
        Image back = Ui.Frame(tab, new Color(0.03f, 0.055f, 0.08f, 0.94f), new Color(0.2f, 0.34f, 0.42f, 1f), true, 0.8f);
        var button = tab.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.pressedColor = new Color(0.8f, 0.8f, 0.8f); colors.selectedColor = Color.white;
        button.colors = colors;
        button.onClick.AddListener(() => { UiSkin.Click(); SetOpen(!open); });
        GuideTag.Set(button, FirstHourGuide.HoldTabKey);

        TMP_Text word = Ui.Label(tab, "HOLD", 15f, Ui.Accent, UiWeight.Bold, TextAlignmentOptions.Midline);
        word.characterSpacing = 8f;
        RectTransform w = word.rectTransform;
        w.anchorMin = w.anchorMax = new Vector2(0.5f, 0.5f);
        w.pivot = new Vector2(0.5f, 0.5f);
        w.sizeDelta = new Vector2(92f, 26f);
        w.anchoredPosition = new Vector2(2f, 8f);
        w.localRotation = Quaternion.Euler(0f, 0f, -90f);

        RectTransform track = Ui.Node("Fill track", tab);
        track.anchorMin = track.anchorMax = new Vector2(0.5f, 0f);
        track.pivot = new Vector2(0.5f, 0f);
        track.anchoredPosition = new Vector2(0f, 10f);
        track.sizeDelta = new Vector2(22f, 5f);
        Ui.Flat(track, Ui.Track);
        tabFill = Ui.Node("Fill", track);
        tabFillImage = Ui.Flat(tabFill, Ui.Accent);
        tabFill.anchorMin = Vector2.zero; tabFill.anchorMax = new Vector2(0f, 1f);

        tabDot = Ui.Swatch(tab, Ui.Gold, 9f);
        RectTransform d = tabDot.rectTransform;
        d.anchorMin = d.anchorMax = new Vector2(0.5f, 1f);
        d.pivot = new Vector2(0.5f, 1f);
        d.anchoredPosition = new Vector2(0f, -7f);
        tabDot.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        FindShip();
        bool visible = crafting != null && crafting.Storage != null && (ship.Build == null || !ship.Build.Active);
        if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
        ReadKey(visible);
        if (!visible) { PointerOver = false; return; }

        float target = open ? 1f : 0f;
        if (!Mathf.Approximately(slide, target))
        {
            slide = Mathf.MoveTowards(slide, target, Time.unscaledDeltaTime / SlideSeconds);
            ApplySlide();
        }

        if (Time.unscaledTime >= nextPoll)
        {
            nextPoll = Time.unscaledTime + PollSeconds;
            Poll();
        }

        Mouse mouse = Mouse.current;
        Vector2 at = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        PointerOver = mouse != null && !MapScreen.IsOpen
                      && (RectTransformUtility.RectangleContainsScreenPoint(tab, at, null) || RectTransformUtility.RectangleContainsScreenPoint(panel, at, null));
        HoverRows(at, PointerOver);
        HoverSquares(at, PointerOver && open, mouse != null && mouse.leftButton.wasPressedThisFrame);
        float wheel = mouse != null && PointerOver && open ? mouse.scroll.ReadValue().y : 0f;
        if (wheel != 0f && !WheelTargets(at, wheel > 0f ? -1 : 1) && !WheelQueue(at, wheel > 0f ? -1 : 1)) WheelRows(at, wheel > 0f ? -1 : 1);
    }

    /// <summary>The mouse wheel over the matter rows scrolls them when there are more than fit.</summary>
    void WheelRows(Vector2 at, int step)
    {
        if (!RectTransformUtility.RectangleContainsScreenPoint(rowsBox, at, null)) return;
        int before = rowScroll;
        rowScroll = Mathf.Clamp(rowScroll + step, 0, Mathf.Max(0, order.Count - rowsShown));
        if (rowScroll != before) Relayout();
    }

    /// <summary>Names the matter under the pointer over its squares; a click there picks it to send alone (with a Transport bay).</summary>
    void HoverSquares(Vector2 at, bool over, bool clicked)
    {
        int index = -1;
        if (over && grid.gameObject.activeInHierarchy && RectTransformUtility.ScreenPointToLocalPointInRectangle(grid, at, null, out Vector2 local))
        {
            Rect r = grid.rect;
            float cell = (Width - Pad * 2f - Gap * (Columns - 1)) / Columns;
            float x = local.x - r.xMin, y = r.yMax - local.y;
            if (x >= 0f && y >= 0f && x < r.width && y < r.height)
            {
                int col = Mathf.Min(Columns - 1, Mathf.FloorToInt(x / (cell + Gap)));
                int line = Mathf.FloorToInt(y / (cell + Gap));
                int i = line * Columns + col;
                if (i >= 0 && i < layout.Length && i < cells.Count && cells[i].gameObject.activeSelf && layout[i] != HoldGrid.Empty) index = i;
            }
        }
        if (index != tipCell)
        {
            tipCell = index;
            tip.gameObject.SetActive(index >= 0);
            if (index >= 0)
            {
                int m = layout[index];
                string name = m >= 0 ? MatterInfo.DisplayName((Matter)m) : "Parts";
                float amount = m >= 0 ? amounts[m] : Mathf.Max(0f, crafting.Storage.Used - SumOfMatter());
                tipText.text = name + Ui.Colored("  " + Ui.Num(amount), Ui.HexDim);
                string held = m >= 0 ? HeldBy((Matter)m) : null;
                if (held != null) tipText.text += "\n<size=85%>" + Ui.Colored(held, Ui.HexDim) + "</size>";
                tip.sizeDelta = new Vector2(Mathf.Min(tipText.GetPreferredValues(tipText.text).x + 14f, Width - 8f), held != null ? 42f : 24f);
                RectTransform c = cells[index].rectTransform;
                Vector3 top = c.TransformPoint(new Vector3(c.rect.center.x, c.rect.yMax + 4f, 0f));
                tip.position = top;
                Vector2 p = tip.anchoredPosition; // keep it inside the drawer
                float half = tip.sizeDelta.x * 0.5f, edge = Width * 0.5f - 4f;
                p.x = Mathf.Clamp(p.x, -edge + half, edge - half);
                tip.anchoredPosition = p;
                tip.SetAsLastSibling();
            }
        }
        if (clicked && index >= 0 && hasBay && layout[index] >= 0) { UiSkin.Click(); PickMatter(layout[index]); }
    }

    /// <summary>"Grinder 1 1,200 · Clamp 1 80": which ship's bays hold a matter, when docked ships share the hold (else null). Made only when the pointer reaches another square.</summary>
    string HeldBy(Matter m)
    {
        ShipNet net = ship != null ? ship.Net : null;
        if (net == null || !net.Shared) return null;
        string text = null;
        int named = 0, more = 0;
        for (int i = 0; i < net.Ships.Count; i++)
        {
            Ship s = net.Ships[i];
            float held = ReserveRefill.Held(net.Bays, s.Id, m);
            if (!(held > 0.05f)) continue;
            if (named == 3) { more++; continue; }
            named++;
            text = (text != null ? text + "  ·  " : "") + s.Record.Name + " " + Ui.Num(held);
        }
        return more > 0 ? text + "  +" + more : text;
    }

    float SumOfMatter()
    {
        float t = 0f;
        for (int i = 0; i < amounts.Length; i++) t += amounts[i];
        return t;
    }

    void FindShip()
    {
        Ship now = Pilot.Ship;
        if (now == ship) return;
        ship = now;
        crafting = ship != null ? ship.GetComponent<ShipCrafting>() : null;
        bays = ship != null ? ship.GetComponent<CargoBays>() : null;
        clamps = ship != null ? ship.GetComponent<MooringClamps>() : null;
        lastMatterSum = -1f;
        lastHash = int.MinValue;
        freshDot = false;
        nextPoll = 0f;
        rowScroll = 0;
        ForgetSendShip();
    }

    void ReadKey(bool visible)
    {
        if (aHold == null && hudKeys == null)
        {
            InputActionAsset source = Pilot.Controls != null ? Pilot.Controls.Source : GameSettings.Controls;
            if (source == null) return;
            hudKeys = ShipControls.Shared(source, "Hud", true);
            aHold = hudKeys != null ? hudKeys.FindAction("Hold") : null;
        }
        if (!visible || aHold == null || !aHold.WasPressedThisFrame() || TypingInField() || ShipControls.MenuBlock || MapScreen.IsOpen) return;
        SetOpen(!open);
    }

    static bool TypingInField()
    {
        EventSystem es = EventSystem.current;
        if (es == null || es.currentSelectedGameObject == null) return false;
        return es.currentSelectedGameObject.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        if (!open) listOpen = false;
        Prefs.SetInt(OpenPref, open ? 1 : 0);
        Prefs.Save();
        if (open) GameSounds.Interface(GameSounds.WindowOpen, 0.7f);
        if (open) { freshDot = false; if (tabDot != null) tabDot.gameObject.SetActive(false); }
    }

    void ApplySlide()
    {
        float eased = slide * slide * (3f - 2f * slide);
        // The queue hangs below the rest: the drawer grows downward by it, so Send stays under the pointer while matters are queued, and the tab stays too.
        HudArranger.SetHome(panel, new Vector2((1f - eased) * Width, HomeY - queueHeight * 0.5f));
        tab.anchoredPosition = new Vector2(0f, queueHeight * 0.5f);
    }

    // ------------------------------------------------------------------ reading the hold

    void Poll()
    {
        IMatterStore store = crafting.Storage;
        int send = SendPoll();
        float matterSum = 0f;
        int hash = 17;
        unchecked
        {
            for (int i = 0; i < amounts.Length; i++)
            {
                float a = store.Amount((Matter)i);
                amounts[i] = a;
                matterSum += a;
                hash = hash * 31 + Mathf.RoundToInt(a * 10f);
            }
            hash = hash * 31 + Mathf.RoundToInt(store.Used * 10f);
            hash = hash * 31 + Mathf.RoundToInt(store.Capacity * 10f);
            PlayerState state = Player.Active != null ? Player.Active.State : null;
            hash = hash * 31 + (state != null ? state.Credits : -1);
            hash = hash * 31 + (bays != null && bays.Count > 0 ? 1 + (int)bays.State * 2 + Mathf.RoundToInt(bays.WeldedMass) * 16 : 0);
            hash = hash * 31 + (clamps != null && clamps.Count > 0 ? 1 + clamps.Holding * 2 + Mathf.RoundToInt(clamps.HeldMass) * 16 : 0);
            hash = hash * 31 + KeyHint("Ship", "CargoDoors", "K").GetHashCode();
            hash = hash * 31 + send;
            hash = hash * 31 + rowScroll;
        }

        if (lastMatterSum >= 0f && matterSum > lastMatterSum + 0.5f && !open) freshDot = true;
        lastMatterSum = matterSum;
        if (tabDot.gameObject.activeSelf != freshDot) tabDot.gameObject.SetActive(freshDot);

        float fill = store.Capacity > 0f ? Mathf.Clamp01(store.Used / store.Capacity) : 0f;
        tabFill.anchorMax = new Vector2(fill, 1f);
        tabFill.offsetMin = tabFill.offsetMax = Vector2.zero;
        tabFillImage.color = fill >= 0.999f ? Ui.Bad : fill >= 0.85f ? Ui.Amber : Ui.Accent;

        if (hash != lastHash)
        {
            lastHash = hash;
            Refill(store);
        }
        RefreshSend();
    }

    /// <summary>Everything the drawer says, redone (only when the hold, the credits or the doors changed).</summary>
    void Refill(IMatterStore store)
    {
        PlayerState state = Player.Active != null ? Player.Active.State : null;
        string cr = (state != null ? state.Credits : 0).ToString("N0", CultureInfo.InvariantCulture);
        credits.text = cr + Ui.Colored("<size=55%>  CR</size>", Ui.HexDim);

        float capacity = store.Capacity;
        float used = store.Used;
        float unit = HoldGrid.UnitFor(capacity);
        usage.text = Ui.Num(used) + Ui.Colored("<size=80%> / " + Ui.Num(capacity) + " Mass</size>", Ui.HexDim);
        unitNote.text = "each square is " + Ui.Num(unit) + " Mass";

        float matterSum = 0f;
        for (int i = 0; i < amounts.Length; i++) matterSum += amounts[i];
        float other = Mathf.Max(0f, used - matterSum); // parts: Mass that is not matter

        // The squares.
        int count = HoldGrid.CellCount(capacity, unit);
        if (layout.Length != count) layout = new int[count];
        HoldGrid.Layout(amounts, amounts.Length, other, unit, layout);
        while (cells.Count < count)
        {
            RectTransform c = Ui.Node("Square", grid);
            cells.Add(Ui.Flat(c, Color.white));
        }
        for (int i = 0; i < cells.Count; i++)
        {
            bool on = i < count;
            if (cells[i].gameObject.activeSelf != on) cells[i].gameObject.SetActive(on);
            if (!on) continue;
            int what = layout[i];
            Color c = what >= 0 ? CraftingWindow.ColorOfMatter((Matter)what) : what == HoldGrid.Other ? new Color(0.55f, 0.75f, 1f) : new Color(1f, 1f, 1f, 0.07f);
            if (sendOnly >= 0 && what != sendOnly && what != HoldGrid.Empty) c.a *= 0.28f; // a picked matter: the rest dims
            cells[i].color = c;
            GooLook.Apply(cells[i], what == (int)Matter.OrganicGoo);
        }
        int gridRows = Mathf.Max(1, Mathf.CeilToInt(count / (float)Columns));
        float cell = (Width - Pad * 2f - Gap * (Columns - 1)) / Columns;
        float gridHeight = count == 0 ? 0f : gridRows * cell + (gridRows - 1) * Gap;
        grid.offsetMin = new Vector2(Pad, -GridTop - gridHeight);
        grid.offsetMax = new Vector2(-Pad, -GridTop);

        // One row per matter, the most first (then parts), as many as fit.
        order.Clear();
        for (int i = 0; i < amounts.Length; i++) if (amounts[i] > 0.05f) order.Add(new KeyValuePair<int, float>(i, amounts[i]));
        order.Sort((a, b) => { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : a.Key.CompareTo(b.Key); });
        if (other > 0.05f) order.Add(new KeyValuePair<int, float>(HoldGrid.Other, other));
        float rowsTop = GridTop + gridHeight + 12f;
        float sendHeight = SendHeight();
        int fits = Mathf.Max(1, Mathf.FloorToInt((MaxHeight - rowsTop - FooterHeight(2) - 10f - sendHeight) / RowHeight));
        int shown = Mathf.Min(order.Count, fits);
        rowsShown = shown;
        rowScroll = Mathf.Clamp(rowScroll, 0, Mathf.Max(0, order.Count - shown));
        int hidden = order.Count - shown - rowScroll; // below the last row shown
        bool rowsScroll = order.Count > shown;
        while (rows.Count < shown) rows.Add(MakeRow());
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            bool on = i < shown;
            if (row.Root.gameObject.activeSelf != on) row.Root.gameObject.SetActive(on);
            if (!on) continue;
            int m = order[rowScroll + i].Key;
            row.Matter = m;
            if (row != hovered && row.Send.gameObject.activeSelf) ShowRowSend(row, false); // only the row under the pointer offers send
            row.Root.TopBand(0f, rowsScroll ? 8f : 0f, i * RowHeight, RowHeight);
            row.Dot.color = m >= 0 ? CraftingWindow.ColorOfMatter((Matter)m) : new Color(0.55f, 0.75f, 1f);
            GooLook.Apply(row.Dot, m == (int)Matter.OrganicGoo);
            string name = m >= 0 ? MatterInfo.DisplayName((Matter)m) : "Parts";
            row.Name.text = i == shown - 1 && hidden > 0 ? name + Ui.Colored("  +" + hidden + " more", Ui.HexDim) : name;
            row.Name.color = m >= 0 && m == sendOnly ? Ui.Accent : Ui.Text;
            row.Amount.text = Ui.Num(order[rowScroll + i].Value);
        }
        int lines = shown;
        empty.gameObject.SetActive(order.Count == 0);
        if (order.Count == 0) lines = 1;
        float rowsHeight = lines * RowHeight;
        rowsBox.offsetMin = new Vector2(Pad, -rowsTop - rowsHeight);
        rowsBox.offsetMax = new Vector2(-Pad, -rowsTop);
        rowTrack.gameObject.SetActive(rowsScroll);
        if (rowsScroll)
        {
            rowTrack.TopRight(0f, 2f, 3f, rowsHeight - 4f);
            float thumb = Mathf.Max(12f, (rowsHeight - 4f) * shown / order.Count);
            int maxScroll = Mathf.Max(1, order.Count - shown);
            rowThumb.TopBand(0f, 0f, (rowsHeight - 4f - thumb) * rowScroll / maxScroll, thumb);
        }

        // The footer: the doors.
        string doorText = DoorsLine();
        int doorLines = doorText.Length == 0 ? 0 : doorText.Split('\n').Length;
        doors.text = doorText;
        doors.gameObject.SetActive(doorLines > 0);
        float footer = FooterHeight(doorLines);
        doors.rectTransform.BottomBand(Pad, Pad, 8f, DoorLine * doorLines);
        dividerBottom.gameObject.SetActive(doorLines > 0);
        dividerBottom.BottomBand(Pad, Pad, footer, 1f);

        LayoutSend(rowsTop + rowsHeight + 10f, sendHeight);
        panel.sizeDelta = new Vector2(Width, Mathf.Min(MaxHeight, rowsTop + rowsHeight + 10f + sendHeight + footer));
        ApplySlide(); // its place depends on the queue's height
    }

    /// <summary>The room under the Send strip: the doors' lines and the divider over them, or only the edge.</summary>
    static float FooterHeight(int doorLines) => doorLines > 0 ? 14f + DoorLine * doorLines : 6f;

    string DoorsLine()
    {
        string line = "";
        if (bays != null && bays.Count > 0)
        {
            line = KeyHint("Ship", "CargoDoors", "K") + " doors  ·  " + bays.State.ToString().ToLowerInvariant();
            if (bays.WeldedCount > 0) line += "  ·  carrying " + Ui.Num(bays.WeldedMass) + " Mass";
        }
        if (clamps != null && clamps.Count > 0 && (clamps.Holding > 0 || line.Length == 0))
        {
            string c = KeyHint("Ship", "Clamp", "L") + " clamps  ·  " + (clamps.Holding > 0 ? "holding " + Ui.Num(clamps.HeldMass) + " Mass" : clamps.Engaged ? "engaged" : "off");
            line = line.Length == 0 ? c : line + "\n" + c;
        }
        return line;
    }

    /// <summary>The key an action is on now (it can be rebound), or the one it ships on.</summary>
    static string KeyHint(string map, string action, string fallback)
    {
        foreach (KeyRow row in KeyBindings.Rows)
            if (row.Map == map && row.ActionName == action) return row.Display;
        return fallback;
    }

    Row MakeRow()
    {
        RectTransform root = Ui.Node("Row", rowsBox);
        Image back = Ui.Flat(root, new Color(1f, 1f, 1f, 0.05f), true);
        var button = root.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(2.2f, 2.2f, 2.2f); colors.pressedColor = new Color(1.4f, 1.4f, 1.4f); colors.selectedColor = Color.white;
        button.colors = colors;
        var row = new Row { Root = root };
        button.onClick.AddListener(() => { if (row.Matter >= 0) { UiSkin.Click(); CraftingWindow.OpenCargo((Matter)row.Matter); } });
        row.Dot = Ui.Swatch(root, Color.white, 12f);
        row.Dot.rectTransform.TopLeft(6f, 6f, 12f, 12f);
        row.Name = Ui.Label(root, "", 16f, Ui.Text, UiWeight.SemiBold);
        row.Name.rectTransform.TopBand(26f, 74f, 0f, RowHeight);
        row.Amount = Ui.Label(root, "", 16f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        row.Amount.rectTransform.TopRight(6f, 0f, 70f, RowHeight);
        row.Send = Ui.Button(root, "send", UiButton.ChipOn, () => SendNow(row.Matter), 13f);
        ((RectTransform)row.Send.transform).TopRight(4f, 2f, RowSendWidth, RowHeight - 4f);
        row.Send.gameObject.SetActive(false);
        return row;
    }
}
