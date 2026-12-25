using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Celestial Engine's window, opened by Interact while docked at its site: the Project tab (what each section takes, and handing matter over), the
/// council's Contracts, the Vault, and the site's Works. It closes with Esc, its Close button, or when the ship leaves. Opened from anywhere else
/// (OpenRemote, the map) it stays open, and only what needs the ship at the site waits until it docks there. Built in code (no scene setup),
/// at the Exchange panel's canvas order. Rows are kept and refilled four times a second, and a text is only set when it changed.
/// </summary>
public sealed partial class EnginePanel : MonoBehaviour
{
    const float Width = 1180f, Height = 780f, Pad = 18f, TopBar = 58f, RefreshSeconds = 0.25f;

    enum Page { Project, Contracts, Vault, Works, Array }

    static EnginePanel instance;

    public static bool IsOpen => instance != null && instance.open;
    /// <summary>This frame's Escape belongs to the window: it is open, or was closed by it just now.</summary>
    public static bool UsesEscape => instance != null && (instance.open || instance.escapeFrame == Time.frameCount);
    /// <summary>Whether the screen point is over the open window (so a click there doesn't also fire the ship's tools).</summary>
    public static bool PointerOver(Vector2 pointer) => IsOpen && RectTransformUtility.RectangleContainsScreenPoint(instance.panel, pointer, null);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static void Open()
    {
        if (instance == null)
        {
            var go = new GameObject("Engine Panel");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<EnginePanel>();
            instance.Build();
        }
        instance.open = true;
        instance.remote = false;
        instance.nextRefresh = 0f;
        instance.StartOnProject();
        instance.root.gameObject.SetActive(true);
    }

    /// <summary>Opens the window from anywhere: the ship needn't be docked or near, nor the site be there. False when no game (and so no project) is loaded.</summary>
    public static bool OpenRemote()
    {
        if (Player.Active == null || EngineRunner.Project == null) return false;
        Open();
        instance.remote = true;
        return true;
    }

    public static void Close()
    {
        if (instance == null) return;
        instance.open = false;
        instance.remote = false;
        instance.CloseDropdowns();
        instance.CloseTrash();
        instance.root.gameObject.SetActive(false);
    }

    /// <summary>One row of a list: a name with a line under it, something on the right, a thin progress line and up to four buttons, refilled in place.</summary>
    sealed class Line
    {
        public RectTransform Root, Fill;
        public float Tall;
        public Image Back;
        public TMP_Text Name, Sub, Right;
        public readonly Button[] Buttons = new Button[4];
        public readonly Action[] Clicks = new Action[4];

        public void Set(string name, string sub, string right, float fill = -1f)
        {
            Put(Name, name); Put(Sub, sub); Put(Right, right);
            float nameTall = string.IsNullOrEmpty(sub) ? Tall - 10f : 24f; // alone, the name sits in the middle of the row
            RectTransform n = Name.rectTransform;
            if (!Mathf.Approximately(n.sizeDelta.y, nameTall)) n.sizeDelta = new Vector2(n.sizeDelta.x, nameTall);
            bool bar = fill >= 0f;
            if (Fill.parent.gameObject.activeSelf != bar) Fill.parent.gameObject.SetActive(bar);
            if (bar && !Mathf.Approximately(Fill.anchorMax.x, Mathf.Clamp01(fill))) Fill.anchorMax = new Vector2(Mathf.Clamp01(fill), 1f);
        }

        /// <summary>Shows button i with this label (null hides it).</summary>
        public void Button(int i, string label, Action click, bool on = true, UiButton style = UiButton.Normal)
        {
            Button b = Buttons[i];
            Clicks[i] = click;
            if (b.gameObject.activeSelf != (label != null)) b.gameObject.SetActive(label != null);
            if (label == null) return;
            TMP_Text t = Ui.LabelOf(b);
            if (t.text != label) t.text = label;
            if (b.interactable != on) b.interactable = on;
            string look = style.ToString();
            if (b.name != look) { b.name = look; Ui.Style(b, style); }
        }
    }

    /// <summary>A scroll list whose rows are kept: Begin, Next for each row wanted, End.</summary>
    sealed class LineList
    {
        readonly RectTransform content;
        readonly float height, buttonWidth;
        readonly int buttons;
        readonly List<Line> lines = new List<Line>();
        int used;

        public LineList(RectTransform view, float height, int buttons, float buttonWidth)
        {
            content = Ui.Scroll(view, 6f);
            this.height = height; this.buttons = buttons; this.buttonWidth = buttonWidth;
        }

        public void Begin() => used = 0;

        public Line Next()
        {
            if (used == lines.Count) lines.Add(Make());
            Line l = lines[used++];
            if (!l.Root.gameObject.activeSelf) l.Root.gameObject.SetActive(true);
            return l;
        }

        public void End() { for (int i = used; i < lines.Count; i++) if (lines[i].Root.gameObject.activeSelf) lines[i].Root.gameObject.SetActive(false); }

        Line Make()
        {
            var l = new Line { Root = Ui.Row(content, height, Ui.Card, Ui.CardEdge), Tall = height };
            l.Back = l.Root.GetComponent<Image>();
            float buttonsWide = buttons * (buttonWidth + 6f);
            l.Name = Ui.Label(l.Root, "", 18f, Ui.Text, UiWeight.SemiBold);
            l.Name.rectTransform.TopBand(12f, 12f + (height < 60f ? buttonsWide + 130f : 200f), 5f, 24f);
            l.Right = Ui.Label(l.Root, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
            l.Right.rectTransform.TopRight(12f + (height < 60f ? buttonsWide : 0f), 5f, height < 60f ? 126f : 190f, height < 60f ? height - 10f : 24f);
            l.Sub = Ui.Para(l.Root, "", 14f, Ui.Dim);
            l.Sub.rectTransform.TopBand(12f, 12f + buttonsWide + (height < 60f && buttons > 1 ? 130f : 0f), 28f, height - 32f); // two lines on the right (the vault's rows): clear of them
            RectTransform track = Ui.Node("Track", l.Root).BottomBand(8f, 8f, 2f, 3f);
            Ui.Flat(track, Ui.Track);
            l.Fill = Ui.Node("Fill", track).Anchors(Vector2.zero, new Vector2(0f, 1f));
            Ui.Flat(l.Fill, Ui.Accent);
            for (int i = 0; i < l.Buttons.Length; i++)
            {
                int at = i;
                l.Buttons[i] = Ui.Button(l.Root, "", UiButton.Normal, () => { l.Clicks[at]?.Invoke(); instance.nextRefresh = 0f; }, 15f);
                float y = height < 60f ? (height - 30f) * 0.5f : height - 40f;
                l.Buttons[i].GetComponent<RectTransform>().TopRight(10f + i * (buttonWidth + 6f), y, buttonWidth, 30f);
                l.Buttons[i].gameObject.SetActive(false);
            }
            return l;
        }
    }

    bool open;
    /// <summary>Opened from afar: it doesn't close because the ship isn't at the site.</summary>
    bool remote;
    /// <summary>The ship is docked at the site: matter, parts and new ships can change hands.</summary>
    bool here;
    bool typingBefore;
    int escapeFrame = -1;
    const string DockFirst = "Dock at the site for this";
    static readonly string DockFirstAmber = $"<color=#{Ui.HexAmber}>{DockFirst}</color>";
    Page page;
    Canvas canvas;
    RectTransform root, panel;
    TMP_Text status;
    readonly Button[] tabs = new Button[5];
    readonly RectTransform[] pages = new RectTransform[5];
    float nextRefresh;

    static void Put(TMP_Text t, string text) { text ??= ""; if (t.text != text) t.text = text; }
    static string N(double v) => Ui.Num((float)Math.Round(v, v < 100.0 ? 1 : 0));

    // ------------------------------------------------------------------ building

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var go = new GameObject("Engine Panel UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 17;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)go.transform;

        panel = Ui.Node("Panel", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, Height);
        RectTransform bar = Ui.MakeWindow(panel, "Celestial Engine", TopBar);
        TMP_Text title = Ui.Label(bar, "CELESTIAL ENGINE", 22f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 4f;
        title.rectTransform.TopLeft(Pad, 14f, 290f, 32f);
        string[] names = { "Project", "Contracts", "Vault", "Works", "Array" };
        for (int i = 0; i < tabs.Length; i++)
        {
            int at = i;
            tabs[i] = Ui.Button(bar, names[i], UiButton.Tab, () => Show((Page)at), 18f);
        }
        Ui.TabRow(tabs, Pad + 300f, 14f, TopBar - 14f);
        Ui.Button(bar, "Close", UiButton.Ghost, Close, 17f).GetComponent<RectTransform>().TopRight(Pad, 14f, 90f, 32f);
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(0f, 0f, TopBar, 1f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.4f));
        for (int i = 0; i < pages.Length; i++) pages[i] = Ui.Node(names[i] + " page", panel).Stretch(Pad, TopBar + 14f, Pad, 46f);
        BuildProject(pages[0]);
        BuildContracts(pages[1]);
        BuildVault(pages[2]);
        BuildWorks(pages[3]);
        BuildArray(pages[4]);
        status = Ui.Label(panel, "", 15f, Ui.Dim);
        status.rectTransform.BottomBand(Pad, Pad, 10f, 28f);
        BuildTrash();
        Show(Page.Project);
    }

    /// <summary>The game the window was last opened in. This window outlives a game, so its tab would too.</summary>
    WeakReference<PlayerState> openedIn;

    /// <summary>The first time it opens in a game it shows the Project tab; after that, the tab it was left on.</summary>
    void StartOnProject()
    {
        PlayerState state = Player.Active != null ? Player.Active.State : null;
        if (state == null || (openedIn != null && openedIn.TryGetTarget(out PlayerState last) && ReferenceEquals(last, state))) return;
        openedIn = new WeakReference<PlayerState>(state);
        Show(Page.Project);
    }

    partial void BuildWorks(RectTransform into);
    partial void RefreshWorks(Player player, EngineProject project);

    void Show(Page p)
    {
        page = p;
        CloseDropdowns();
        CloseTrash();
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].gameObject.SetActive(i == (int)p);
            Ui.Style(tabs[i], i == (int)p ? UiButton.TabOn : UiButton.Tab);
        }
        nextRefresh = 0f;
    }

    // ------------------------------------------------------------------ running

    void Update()
    {
        if (!open) return;
        Player player = Player.Active;
        EngineProject project = EngineRunner.Project;
        bool docked = Docked;
        if (docked != here) { here = docked; nextRefresh = 0f; }
        bool may = project != null && player != null && (docked || remote);
        bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        if (escape) escapeFrame = Time.frameCount;
        if (may && escape && DropdownOpen) { CloseDropdowns(); return; }
        if (may && escape && TrashOpen) { CloseTrash(); return; }
        if (may && escape && (typingBefore || Typing)) return; // in a text field it only leaves the field
        if (!may || escape) { Close(); return; }
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
        switch (page)
        {
            case Page.Project: RefreshProject(player, project); break;
            case Page.Contracts: RefreshContracts(player, project); break;
            case Page.Vault: RefreshVault(player, project); break;
            case Page.Works: RefreshWorks(player, project); break;
            default: RefreshArray(project); break;
        }
    }

    void LateUpdate() => typingBefore = open && Typing;

    static bool Typing
    {
        get
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
        }
    }

    /// <summary>The flown ship is docked at the site now. A button that needs it asks again when it is clicked.</summary>
    static bool Docked => Player.Active != null && Player.Active.Station is EngineSite && Player.Active.Dock == DockStatus.Ready;

    static IMatterStore Hold(Player player) => player.Ship != null ? player.Ship.Storage : null;

    /// <summary>Where matter goes into the flown ship: by its cockpit (the nearest bay with room takes it).</summary>
    static Vec3 Door(Player player)
    {
        ShipPart cockpit = player.Ship != null && player.Ship.Assembly != null ? player.Ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        return cockpit != null ? cockpit.Center : Vec3.Zero;
    }

    // ------------------------------------------------------------------ the amount picker, shared by the Project and Vault pages

    static readonly double[] amounts = { 10, 100, 1000, 10000, double.MaxValue };
    static readonly string[] amountNames = { "10", "100", "1,000", "10,000", "All" };
    int amount = 4;
    readonly List<Button> amountChips = new List<Button>();

    double Amount => amounts[amount];
    string AmountName => amount == 4 ? "all" : amountNames[amount];

    /// <summary>A row of chips to pick how much each button moves; every page's row shows the same pick.</summary>
    void AmountRow(RectTransform parent, float right, float y)
    {
        for (int i = amounts.Length - 1; i >= 0; i--)
        {
            int at = i;
            Button b = Ui.Button(parent, amountNames[i], UiButton.Chip, () => { amount = at; PaintAmounts(); nextRefresh = 0f; }, 14f);
            float w = i == 3 ? 66f : 52f;
            b.GetComponent<RectTransform>().TopRight(right, y, w, 26f);
            right += w + 5f;
            amountChips.Add(b); // in groups of five, All first
        }
        PaintAmounts();
    }

    void PaintAmounts() { for (int i = 0; i < amountChips.Count; i++) Ui.Style(amountChips[i], amounts.Length - 1 - i % amounts.Length == amount ? UiButton.ChipOn : UiButton.Chip); }
}
