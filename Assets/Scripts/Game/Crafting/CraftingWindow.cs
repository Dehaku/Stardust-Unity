using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Operations window (J / Tab; it was the crafting window), in the Shift look (Ui, UiSkin): tabs for Make (the orders, the stock rules and what the cargo can make now),
/// Parts (every part and what it costs; the Part makers come later), Machines (every crafting machine, Manual ones with their own recipe and
/// limits, Auto ones with what they work for) and Cargo (what the ship's storage network holds, where, how fast it changes, and the matter
/// shop at a Trade station), Scan (the Sensor Array's scan pulse for a matter) Archives (every matter and part, and how to get it) and Jobs (what the Quest stations ask for: Delivery and Clearing jobs, and the Body delivery request; and the blueprints they sell). It works on the ship that is flown; ShipCrafting.PanelOpen opens it. Drag its title bar to move it and its
/// edges to resize it (WindowFrame); the contents follow its size. Each part of a page is a region, made again when what it lists changes
/// (its signature), and its texts follow the game about 5 times a second. While a field or a list has focus the game's keys are off
/// (ShipControls.CraftingBlock); the pointer over the window keeps the mouse from steering, zooming, building or firing (PointerOver).
/// </summary>
public partial class CraftingWindow : MonoBehaviour
{
    enum Tab { Make, Parts, Machines, Cargo, Scan, Archives, Jobs }
    const int TabCount = 7;

    const float DefaultW = 1680f, DefaultH = 880f, MinW = 1280f, MinH = 640f, Bar = 60f;

    /// <summary>The pointer is over the open window: the wheel scrolls its lists, and clicks don't steer, zoom, build or fire.</summary>
    public static bool PointerOver { get; private set; }

    /// <summary>The window is open.</summary>
    public static bool Showing { get; private set; }

    /// <summary>A part of a page made again when its signature changes, with the texts that follow the game.</summary>
    sealed class Region
    {
        public RectTransform Root;
        public Func<int> Sig;
        public Action<Region> Build;
        public int Built = int.MinValue;
        public readonly List<Action> Refresh = new List<Action>();
    }

    GameObject root;
    Canvas canvas;
    RectTransform panel;
    readonly RectTransform[] pages = new RectTransform[TabCount];
    readonly Button[] tabButtons = new Button[TabCount];
    readonly RectTransform[] chipRows = new RectTransform[TabCount];
    readonly List<Region>[] regions = MakeLists<Region>();
    readonly List<Action>[] tabRefresh = MakeLists<Action>();
    readonly List<SearchDropdown> dropdowns = new List<SearchDropdown>();
    readonly List<TMP_InputField> fields = new List<TMP_InputField>();
    Tab tab = Tab.Make;
    ShipCrafting crafting;
    float nextRefresh;
    bool open;

    static List<T>[] MakeLists<T>()
    {
        var lists = new List<T>[TabCount];
        for (int i = 0; i < TabCount; i++) lists[i] = new List<T>();
        return lists;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { PointerOver = false; Showing = false; TabShown = null; cargoAsked = false; jobsAsked = false; askedMatter = -1; closeKey = null; }

    /// <summary>The name of the tab that is showing ("Parts"), or null while the window is closed.</summary>
    public static string TabShown { get; private set; }

    static bool cargoAsked, jobsAsked;
    static int askedMatter = -1; // the matter OpenCargo was asked to pick

    /// <summary>Opens the window on the Cargo tab (the Trade station prompt), next frame.</summary>
    public static void OpenCargo() => cargoAsked = true;

    /// <summary>Opens the window on the Cargo tab with this matter picked and scrolled into view (the hold drawer's rows), next frame.</summary>
    public static void OpenCargo(Matter matter) { cargoAsked = true; askedMatter = (int)matter; }

    /// <summary>Opens the window on the Jobs tab (the Quest station prompt), next frame.</summary>
    public static void OpenJobs() => jobsAsked = true;

    void Awake() => Build();

    void OnDisable()
    {
        PointerOver = false;
        TabShown = null;
        ShipControls.CraftingBlock = false;
        windowKeys?.Dispose();
        windowKeys = null;
        closeKey = null;
    }

    // ------------------------------------------------------------------ its keys

    ShipControls windowKeys;
    static InputAction closeKey;

    /// <summary>The window's own copy of the Hud keys: exempt, so they work while one of its fields or lists has the focus.</summary>
    void FindKeys()
    {
        if (windowKeys != null) return;
        InputActionAsset source = Pilot.Controls != null ? Pilot.Controls.Source : GameSettings.Controls;
        if (source == null) return;
        windowKeys = ShipControls.Shared(source, "Hud", true);
        closeKey = windowKeys.FindAction("CloseWindow");
    }

    /// <summary>The Close window key went down this frame (Escape when the controls have no such action).</summary>
    static bool ClosePressed() => closeKey != null ? closeKey.WasPressedThisFrame() : Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        JobsTick();
        Ship ship = Pilot.Ship;
        ShipCrafting c = ship != null ? ship.GetComponent<ShipCrafting>() : null;
        if (c != crafting) { crafting = c; Invalidate(); }
        TrackCargo();
        AltClickPart();
        if ((cargoAsked || jobsAsked) && crafting != null)
        {
            Tab asked = cargoAsked ? Tab.Cargo : Tab.Jobs;
            cargoAsked = jobsAsked = false;
            crafting.PanelOpen = true;
            if (!open) SetOpen(true);
            ShowTab(asked);
            if (askedMatter >= 0) { PickCargo((Matter)askedMatter); askedMatter = -1; }
        }
        bool show = crafting != null && crafting.PanelOpen && crafting.Settings != null;
        if (show != open) SetOpen(show);
        TabShown = open ? tab.ToString() : null;
        if (!open)
        {
            PointerOver = false;
            ShipControls.CraftingBlock = false;
            return;
        }
        FindKeys();

        foreach (Region r in regions[(int)tab])
        {
            int sig = r.Sig();
            if (sig != r.Built) Rebuild(r, sig);
        }
        if (cargoReveal && tab == Tab.Cargo) RevealCargoPick();
        TickOrderNote();
        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.2f;
            foreach (Action a in tabRefresh[(int)tab]) a();
            foreach (Region r in regions[(int)tab]) foreach (Action a in r.Refresh) a();
        }

        Mouse mouse = Mouse.current;
        Vector2 at = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        bool over = mouse != null && (RectTransformUtility.RectangleContainsScreenPoint(panel, at, null) || DropdownUnder(at) || WindowFrame.Dragging
                                      || EdgeNear(at));
        PointerOver = over && !HudArranger.Arranging;
        ShipControls.CraftingBlock = IsTyping() || AnyDropdownOpen();
    }

    static readonly RaycastHit[] altHits = new RaycastHit[32];

    /// <summary>Alt+click on a part of any built ship (yours or another) opens the window on that part's Archives entry.</summary>
    void AltClickPart()
    {
        Mouse mouse = Mouse.current;
        Keyboard keys = Keyboard.current;
        if (mouse == null || keys == null || crafting == null || !keys.altKey.isPressed || !mouse.leftButton.wasPressedThisFrame) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return; // over the HUD or a window: its own rows handle Alt+click
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        int count = Physics.RaycastNonAlloc(ray, altHits, 3000f, ~0, QueryTriggerInteraction.Ignore);
        PartView best = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (altHits[i].distance >= nearest) continue;
            PartView view = altHits[i].collider.GetComponentInParent<PartView>();
            if (view == null || view.Part == null) continue;
            nearest = altHits[i].distance;
            best = view;
        }
        if (best == null) return;
        crafting.PanelOpen = true;
        if (!open) SetOpen(true);
        OpenArchive(ArchivePartBase + (int)best.Part.Kind);
    }

    /// <summary>The pointer is on the grab zone just outside the window's edge.</summary>
    bool EdgeNear(Vector2 at)
    {
        Vector3[] c = new Vector3[4];
        panel.GetWorldCorners(c);
        const float m = 8f;
        return at.x >= c[0].x - m && at.x <= c[2].x + m && at.y >= c[0].y - m && at.y <= c[2].y + m;
    }

    void SetOpen(bool on)
    {
        open = on;
        Showing = on;
        panel.gameObject.SetActive(on);
        if (on) Invalidate();
        else
        {
            HideOrderNote();
            foreach (SearchDropdown d in dropdowns) if (d != null) d.Close();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            ResizeCursor.Hide();
        }
    }

    void Invalidate()
    {
        foreach (List<Region> list in regions) foreach (Region r in list) r.Built = int.MinValue;
        nextRefresh = 0f;
    }

    static bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    bool AnyDropdownOpen()
    {
        foreach (SearchDropdown d in dropdowns) if (d != null && d.IsOpen) return true;
        return false;
    }

    bool DropdownUnder(Vector2 at)
    {
        foreach (SearchDropdown d in dropdowns)
            if (d != null && d.IsOpen && RectTransformUtility.RectangleContainsScreenPoint(d.Popup, at, null)) return true;
        return false;
    }

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        root = new GameObject("Crafting Window", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 16; // above the HUD (10) and the part panels (12), under the Fleet menu (20)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Crafting", root.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -80f);
        panel.sizeDelta = new Vector2(DefaultW, DefaultH);
        // The title bar: drag it to move the window; the tabs sit on it. KEEP the name "Crafting" (the window is Operations now): it keys its place and size in the HUD layout.
        RectTransform bar = Ui.MakeWindow(panel, "Crafting", Bar, new Vector2(MinW, MinH));
        TMP_Text title = Ui.Label(bar, "OPERATIONS", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopLeft(28f, 0f, 200f, Bar);
        string[] names = { "Make", "Parts", "Machines", "Cargo", "Scan", "Archives", "Jobs" };
        for (int i = 0; i < TabCount; i++)
        {
            int index = i;
            tabButtons[i] = Ui.Button(bar, names[i], UiButton.Tab, () => ShowTab((Tab)index), 21f);
            GuideTag.Set(tabButtons[i], FirstHourGuide.OpsTabKey(((Tab)i).ToString()));
            chipRows[i] = Ui.Node("Chips " + names[i], bar);
            chipRows[i].anchorMin = new Vector2(0.5f, 0f); chipRows[i].anchorMax = new Vector2(1f, 1f);
            chipRows[i].offsetMin = new Vector2(0f, 14f); chipRows[i].offsetMax = new Vector2(-64f, -14f);
            var h = chipRows[i].gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleRight; h.spacing = 6f;
            h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
        }
        float tabsEnd = Ui.TabRow(tabButtons, 236f, 12f, Bar - 12f, 8f, 30f, 84f); // standing on the bar line below
        // "Settings" is not a page and not a member of Tab: it is built after the loop, so it is always the rightmost tab, however many are added to the enum.
        // It closes this window and opens the settings menu (the way in where the browser keeps Escape).
        Button settingsTab = Ui.Button(bar, "Settings", UiButton.Tab, () =>
        {
            if (crafting != null) crafting.PanelOpen = false;
            SettingsMenu.Open();
        }, 21f);
        Ui.TabRow(new[] { settingsTab }, tabsEnd, 12f, Bar - 12f);
        Button close = Ui.Button(bar, "", UiButton.Ghost, () => { if (crafting != null) crafting.PanelOpen = false; });
        ((RectTransform)close.transform).TopRight(14f, 12f, 36f, 36f);
        Icon(close.transform, UiSkin.Active != null ? UiSkin.Active.iconClose : null, "X", Ui.Dim, 18f);
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(14f, 14f, Bar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f));

        for (int i = 0; i < TabCount; i++)
        {
            pages[i] = Ui.Node("Page " + names[i], panel).Stretch(18f, Bar + 16f, 18f, 18f);
            pages[i].gameObject.SetActive(false);
        }
        BuildMake(pages[(int)Tab.Make]);
        BuildParts(pages[(int)Tab.Parts]);
        BuildMachines(pages[(int)Tab.Machines]);
        BuildCargo(pages[(int)Tab.Cargo]);
        BuildScan(pages[(int)Tab.Scan]);
        BuildArchives(pages[(int)Tab.Archives]);
        BuildJobs(pages[(int)Tab.Jobs]);
        ShowTab(CraftingPrefs.LoadTab(Tab.Make)); // the tab shown last; whoever opens the window on a tab (OpenCargo, Alt+click) shows theirs after
        panel.gameObject.SetActive(false);
    }

    void ShowTab(Tab t)
    {
        tab = t;
        CraftingPrefs.SaveTab(t);
        HideOrderNote();
        for (int i = 0; i < TabCount; i++)
        {
            pages[i].gameObject.SetActive(i == (int)t);
            chipRows[i].gameObject.SetActive(i == (int)t);
            Ui.Style(tabButtons[i], i == (int)t ? UiButton.TabOn : UiButton.Tab);
        }
        foreach (SearchDropdown d in dropdowns) if (d != null) d.Close();
        foreach (Region r in regions[(int)t]) r.Built = int.MinValue;
        nextRefresh = 0f;
    }

    /// <summary>True when the window is resized narrower than its default: rows that lay out side by side at full width
    /// wrap onto a second line. Every region rebuilds when this flips.</summary>
    bool Narrow => panel != null && panel.rect.width < NarrowBelow;
    const float NarrowBelow = 1560f;

    /// <summary>Adds a region to a tab's page: Build fills Root whenever Sig changes.</summary>
    Region AddRegion(Tab t, RectTransform root, Func<int> sig, Action<Region> build)
    {
        var r = new Region { Root = root, Sig = () => crafting == null || crafting.Settings == null ? 0 : unchecked(((sig() * 31 + crafting.GetHashCode()) * 31 + crafting.Settings.GetHashCode()) * 2 + (Narrow ? 1 : 0)), Build = build };
        regions[(int)t].Add(r);
        return r;
    }

    void Rebuild(Region r, int sig)
    {
        r.Built = sig;
        dropdowns.RemoveAll(d => d == null || d.transform.IsChildOf(r.Root));
        for (int i = r.Root.childCount - 1; i >= 0; i--)
        {
            GameObject child = r.Root.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
        r.Refresh.Clear();
        if (crafting == null || crafting.Settings == null) return;
        r.Build(r);
        foreach (Action a in r.Refresh) a();
    }

    // ------------------------------------------------------------------ shared pieces

    /// <summary>A chip in the title bar (a count, say): its text follows Text.</summary>
    void TopChip(Tab t, Func<string> text, Func<Color> color = null)
    {
        RectTransform chip = Ui.Node("Chip", chipRows[(int)t]);
        Ui.Frame(chip, Ui.ChipColor, new Color(1f, 1f, 1f, 0.06f), false, 0.5f);
        var le = chip.gameObject.AddComponent<LayoutElement>();
        TMP_Text label = Ui.Label(chip, "", 17f, Ui.Dim, UiWeight.SemiBold, TextAlignmentOptions.Midline);
        label.rectTransform.Stretch(10f, 0f, 10f, 0f);
        tabRefresh[(int)t].Add(() =>
        {
            string s = crafting != null && crafting.Settings != null ? text() : "";
            chip.gameObject.SetActive(!string.IsNullOrEmpty(s));
            if (label.text != s)
            {
                label.text = s;
                le.preferredWidth = label.GetPreferredValues(s).x + 22f;
            }
            label.color = color != null ? color() : Ui.Dim;
        });
    }

    static Image Icon(Transform parent, Sprite sprite, string fallback, Color color, float size)
    {
        if (sprite == null)
        {
            TMP_Text t = Ui.Label(parent, fallback, size, color, UiWeight.Bold, TextAlignmentOptions.Midline);
            t.rectTransform.Stretch();
            return null;
        }
        RectTransform rt = Ui.Node("Icon", parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite; image.color = color; image.preserveAspect = true; image.raycastTarget = false;
        return image;
    }

    /// <summary>A small icon button (the X of an order).</summary>
    static Button IconButton(Transform parent, Sprite sprite, string fallback, Action click)
    {
        Button b = Ui.Button(parent, "", UiButton.Ghost, click);
        Icon(b.transform, sprite, fallback, Ui.Dim, 14f);
        return b;
    }

    /// <summary>A dim caption in capitals (MAKES, KEEP...).</summary>
    static TMP_Text Caption(Transform parent, string text)
    {
        TMP_Text t = Ui.Label(parent, text, 14f, Ui.Faint, UiWeight.SemiBold);
        t.characterSpacing = 6f;
        return t;
    }

    /// <summary>A matter's colour chip: what bodies are made of keep their HUD colour; refined elements and made materials each get a hue of their own.</summary>
    static Color MatterColor(Matter m)
    {
        if (MatterInfo.IsOre(m)) return AsteroidOres.UiColor(m);
        if (m == Matter.OrganicGoo) return new Color(0.16f, 0.85f, 0.28f); // the warp's green (GooLook adds the swirl)
        float hue = Mathf.Repeat((int)m * 0.618034f, 1f);
        return MatterInfo.Group(m) == MatterGroup.Material ? Color.HSVToRGB(hue, 0.35f, 0.95f) : Color.HSVToRGB(hue, 0.6f, 1f);
    }

    static string MatterHex(Matter m) => ColorUtility.ToHtmlStringRGB(MatterColor(m));

    /// <summary>A matter's name after its colour chip, as rich text (a square glyph in its colour).</summary>
    static Image Swatch(Transform parent, Matter m, float x, float y, float size = 12f)
    {
        Image s = Ui.Swatch(parent, MatterColor(m), size);
        GooLook.Apply(s, m == Matter.OrganicGoo);
        s.rectTransform.TopLeft(x, y, size, size);
        return s;
    }

    static Color MachineColor(CraftMachine kind) => kind switch
    {
        CraftMachine.Fabricator => new Color(0.48f, 0.66f, 0.95f),
        CraftMachine.Assembler => new Color(0.38f, 0.46f, 0.92f),
        CraftMachine.Refinery => new Color(0.68f, 0.44f, 0.36f),
        CraftMachine.Electrolysis => new Color(0.36f, 0.76f, 0.86f),
        CraftMachine.Factory => FactoryColor,
        _ => new Color(0.6f, 0.6f, 0.6f),
    };

    /// <summary>The machines' names as the window shows them: kind and a number counting up through the ship (Fabricator 2).</summary>
    Dictionary<CraftingMachine, string> MachineNames()
    {
        var names = new Dictionary<CraftingMachine, string>();
        var counts = new Dictionary<CraftMachine, int>();
        foreach (CraftingMachine m in crafting.Machines)
        {
            counts[m.Kind] = (counts.TryGetValue(m.Kind, out int n) ? n : 0) + 1;
            names[m] = m.Kind + " " + counts[m.Kind];
        }
        return names;
    }

    bool HasMachine(CraftMachine kind)
    {
        return crafting.HasMachine(kind);
    }

    float Have(Matter m) => crafting.Storage != null ? crafting.Storage.Amount(m) : 0f;

    static string Num(float v) => Ui.Num(v);

    /// <summary>A recipe list that searches as you type (a SearchDropdown), placed at X, Y in a parent laid out from its top left.</summary>
    SearchDropdown Dropdown(RectTransform parent, float x, float y, float w, float h, IReadOnlyList<string> labels, int picked, Action<int> pick, string placeholder)
    {
        SearchDropdown d = SearchDropdown.Create("Dropdown", parent, new Vector2(x, -y), new Vector2(w, h));
        d.Set(labels, picked, pick, placeholder);
        dropdowns.Add(d);
        return d;
    }
}
