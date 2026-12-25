using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One open part panel (milestone 18 step 4): a title (the part's name and tier), the ship's name, a close X and a stack of rows that the ship's
/// IPartPanelSource components add when the panel opens. Rows read their values through delegates and refresh about 5 times a second, writing a text
/// only when it changed. Row kinds: Section, Readout, Toggle, Button, Choice, and Dynamic (a group of rows rebuilt whenever its signature changes,
/// for lists like a bay's matter). The panel is made with the Fleet menu's widgets (FleetUi) in the HUD's look and placed by PartPanels each frame
/// from the part's transform (nothing about where it is is kept in world space).
/// </summary>
public sealed class PartPanel
{
    public const float Width = 440f, RowHeight = 30f, HeaderHeight = 62f, Pad = 12f;
    const float RowGap = 3f;
    static readonly Color SolidColor = new Color(0.03f, 0.06f, 0.09f, 1f);
    static readonly Color HeaderColor = new Color(0.08f, 0.15f, 0.21f, 1f);
    static readonly Color ValueColor = new Color(0.92f, 0.96f, 1f);

    readonly PartPanels owner;
    readonly List<Row> rows = new List<Row>();
    RefreshClock refresh;
    RectTransform body;
    Transform parent;
    List<Row> into;
    bool built;
    RectTransform pilotTab; // the little "Pilot" tab that hangs under the panel while its ship isn't the one flown
    Button pilotButton;
    const float TabWidth = 120f, TabHeight = 36f;

    /// <summary>The ship the part is on.</summary>
    public Ship Ship { get; }
    public ShipPart Part { get; }
    public RectTransform Root { get; private set; }
    /// <summary>How far the player dragged it from where it stands by default, in screen pixels (y up).</summary>
    public Vector2 UserOffset;
    /// <summary>The player dragged it: it stands where they put it (UserOffset from the default spot) instead of where PartPanels finds room.</summary>
    public bool Dragged;
    /// <summary>The side of its part it stood on last frame (PanelPlacement.Side...): tried first, so it does not hop between sides.</summary>
    internal int PlacedSide = PanelPlacement.SideRight;
    /// <summary>Where it was drawn this frame (screen pixels), for the panels placed after it.</summary>
    internal PanelPlacement.Box Placed;
    /// <summary>Something a row source keeps with the panel (the transfer rows keep their choices here).</summary>
    public object Tag;
    /// <summary>The panel is shown (it is hidden while its part is behind the camera).</summary>
    public bool Shown => Root != null && Root.gameObject.activeSelf;

    internal PartPanel(PartPanels owner, Ship ship, ShipPart part)
    {
        this.owner = owner;
        Ship = ship;
        Part = part;
    }

    // ------------------------------------------------------------------ the rows (what IPartPanelSource calls)

    /// <summary>A heading that groups the rows below it.</summary>
    public void Section(string title)
    {
        var row = new SectionRow();
        row.Root = NewRow("Section", RowHeight - 4f);
        row.Text = Text("Title", row.Root, title.ToUpperInvariant(), 17f, FleetUi.Accent, TextAlignmentOptions.BottomLeft, FontStyles.Bold, 0f, 1f);
        Add(row);
    }

    /// <summary>A label and a value that follows the game (the delegate is read about 5 times a second).</summary>
    public void Readout(string label, Func<string> value)
    {
        var row = new ReadoutRow { Read = value };
        row.Root = NewRow("Readout", RowHeight);
        Text("Label", row.Root, label, 19f, FleetUi.Dim, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, 0f, 0.4f);
        row.Text = Text("Value", row.Root, "", 19f, ValueColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal, 0.4f, 1f);
        Add(row);
    }

    /// <summary>A tick box. get is read about 5 times a second (the box follows it); set is called when the player clicks it. enabled (optional) greys it out.</summary>
    public void Toggle(string label, Func<bool> get, Action<bool> set, Func<bool> enabled = null)
    {
        var row = new ToggleRow { Get = get, Enabled = enabled };
        row.Root = NewRow("Toggle", RowHeight);
        row.Toggle = FleetUi.MakeToggle("Toggle", row.Root, label, Vector2.zero, new Vector2(Width - 2f * Pad, RowHeight), 19f);
        Stretch((RectTransform)row.Toggle.transform);
        row.Toggle.SetIsOnWithoutNotify(get != null && get());
        row.Toggle.onValueChanged.AddListener(on => { set?.Invoke(on); row.Refresh(); });
        Add(row);
    }

    /// <summary>A button with a fixed label. enabled (optional) greys it out; visible (optional) hides the row.</summary>
    public void Button(string label, Action click, Func<bool> enabled = null, Func<bool> visible = null, string guide = null) => Button(() => label, click, enabled, visible, guide);

    /// <summary>A button whose label follows the game (a refusal's reason can be the text of a disabled button). guide names it for the First Hour's guiding (GuideTag).</summary>
    public void Button(Func<string> label, Action click, Func<bool> enabled = null, Func<bool> visible = null, string guide = null)
    {
        var row = new ButtonRow { LabelOf = label, Enabled = enabled, Visible = visible };
        row.Root = NewRow("Button", RowHeight);
        row.Button = FleetUi.MakeButton("Button", row.Root, label(), Vector2.zero, new Vector2(Width - 2f * Pad, RowHeight - 2f), out row.Label, 19f);
        Stretch((RectTransform)row.Button.transform);
        row.Label.alignment = TextAlignmentOptions.Midline;
        if (guide != null) GuideTag.Set(row.Button, guide);
        row.Button.onClick.AddListener(() => { click?.Invoke(); row.Refresh(); });
        Add(row);
    }

    /// <summary>A label with a "<" value ">" stepper over a list of options (the list may change).</summary>
    public void Choice(string label, Func<IReadOnlyList<string>> options, Func<int> get, Action<int> set)
    {
        var row = new ChoiceRow { Options = options, Get = get };
        row.Root = NewRow("Choice", RowHeight);
        Text("Label", row.Root, label, 19f, FleetUi.Dim, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, 0f, 0.4f);
        RectTransform controls = FleetUi.Rect("Controls", row.Root, new Vector2(0.4f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        controls.offsetMin = Vector2.zero; controls.offsetMax = Vector2.zero;
        Button prev = FleetUi.MakeButton("Prev", controls, "<", Vector2.zero, new Vector2(32f, 0f), out TMP_Text prevLabel, 19f);
        Button next = FleetUi.MakeButton("Next", controls, ">", Vector2.zero, new Vector2(32f, 0f), out TMP_Text nextLabel, 19f);
        Side((RectTransform)prev.transform, prevLabel, true);
        Side((RectTransform)next.transform, nextLabel, false);
        row.Text = Text("Value", controls, "", 19f, ValueColor, TextAlignmentOptions.Midline, FontStyles.Normal, 0f, 1f);
        row.Text.rectTransform.offsetMin = new Vector2(36f, 0f);
        row.Text.rectTransform.offsetMax = new Vector2(-36f, 0f);
        prev.onClick.AddListener(() => Step(row, set, -1));
        next.onClick.AddListener(() => Step(row, set, 1));
        Add(row);
    }

    /// <summary>Puts a small button at the left or right end of its row, as tall as the row (less 2 pixels).</summary>
    static void Side(RectTransform rt, TMP_Text label, bool left)
    {
        float x = left ? 0f : 1f;
        rt.anchorMin = new Vector2(x, 0f); rt.anchorMax = new Vector2(x, 1f);
        rt.pivot = new Vector2(x, 0.5f);
        rt.sizeDelta = new Vector2(32f, -2f);
        rt.anchoredPosition = Vector2.zero;
        label.alignment = TextAlignmentOptions.Midline;
        label.rectTransform.offsetMin = Vector2.zero; label.rectTransform.offsetMax = Vector2.zero;
    }

    static void Step(ChoiceRow row, Action<int> set, int by)
    {
        IReadOnlyList<string> list = row.Options();
        if (list == null || list.Count == 0) return;
        int i = ((row.Get() + by) % list.Count + list.Count) % list.Count;
        set?.Invoke(i);
        row.Refresh();
    }

    /// <summary>
    /// Rows that depend on what the part holds (a bay's matter list): describe adds them now and again whenever signature changes (it is read with the
    /// other rows, about 5 times a second). The old rows are dropped and the new ones made in the same frame, so nothing flickers.
    /// </summary>
    public void Dynamic(Func<int> signature, Action<PartPanel> describe)
    {
        var row = new GroupRow { Sig = signature, Describe = describe, Panel = this };
        row.Root = NewRow("Group", 0f);
        var layout = row.Root.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = RowGap; layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        Add(row);
        row.Rebuild();
    }

    // ------------------------------------------------------------------ building and updating (PartPanels)

    internal void Build(RectTransform canvasRoot, string title, string shipName)
    {
        Root = FleetUi.Rect("Part panel", canvasRoot, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(Width, 100f), new Vector2(0f, 1f));
        FleetUi.Box(Root, SolidColor, true); // solid, so panels over each other don't show through
        var rootLayout = Root.gameObject.AddComponent<VerticalLayoutGroup>();
        rootLayout.spacing = 0f; rootLayout.childControlWidth = true; rootLayout.childControlHeight = true; rootLayout.childForceExpandWidth = true; rootLayout.childForceExpandHeight = false;
        Root.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        RectTransform header = FleetUi.At("Header", Root, Vector2.zero, new Vector2(Width, HeaderHeight));
        FleetUi.Box(header, HeaderColor, true);
        header.gameObject.AddComponent<LayoutElement>().preferredHeight = HeaderHeight;
        // Dragged, it keeps its place beside its part (this and PartPanels place it, not the HUD layout); a double-click lets it find its own again.
        WindowFrame.DragBy(header, (step, done) => { if (done) return; UserOffset += step; Dragged = true; }, () => { UserOffset = Vector2.zero; Dragged = false; });
        FleetUi.Box(FleetUi.Rect("Accent line", header, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f)), FleetUi.Accent, false);
        // Boxes a little taller than a line of the UI font: Truncate drops a line that is taller than its box.
        FleetUi.Label("Title", header, title, 25f, Color.white, new Vector2(14f, -3f), new Vector2(Width - 70f, 34f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold).overflowMode = TextOverflowModes.Truncate;
        FleetUi.Label("Ship", header, shipName, 19f, FleetUi.Dim, new Vector2(14f, -34f), new Vector2(Width - 70f, 27f)).overflowMode = TextOverflowModes.Truncate;
        Button close = FleetUi.MakeButton("Close", header, "X", Vector2.zero, new Vector2(36f, 36f), out _, 20f);
        var closeRect = (RectTransform)close.transform;
        closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
        closeRect.pivot = new Vector2(1f, 1f);
        closeRect.anchoredPosition = new Vector2(-8f, -9f);
        close.onClick.AddListener(() => owner.Close(this));

        // The Pilot tab: hangs below the panel's bottom-left corner (outside the layout), shown while the ship isn't the one flown.
        pilotTab = FleetUi.Rect("Pilot tab", Root, Vector2.zero, Vector2.zero, new Vector2(Pad, 0f), new Vector2(TabWidth, TabHeight), new Vector2(0f, 1f));
        pilotTab.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        FleetUi.Box(pilotTab, SolidColor, true);
        pilotButton = FleetUi.MakeButton("Pilot", pilotTab, "Pilot", new Vector2(4f, 0f), new Vector2(TabWidth - 8f, TabHeight - 4f), out TMP_Text pilotLabel, 19f);
        pilotLabel.alignment = TextAlignmentOptions.Midline;
        pilotButton.onClick.AddListener(() =>
        {
            if (Pilot.Request(Ship, out string why)) owner.Close(this); // the view goes to that ship: the panel is done with
            else if (Ship != null && Pilot.Ship != null) Pilot.Ship.Assembly.Announce(why);
        });
        if (Ship != null) GuideTag.Set(pilotButton, FirstHourGuide.PilotKey(Ship.Id));
        RefreshPilotTab();

        body = FleetUi.At("Body", Root, Vector2.zero, new Vector2(Width, 10f));
        var layout = body.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset((int)Pad, (int)Pad, 4, 10);
        layout.spacing = RowGap; layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        parent = body;
        into = rows;
        built = true;
    }

    /// <summary>Called when every source has added its rows: the first read of every value, then the layout is made so the panel has its size at once.</summary>
    internal void Finish()
    {
        RefreshRows();
        refresh.Reset();
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(Root);
    }

    /// <summary>Refreshes the rows when they are due (about 5 times a second).</summary>
    internal void Tick(float now)
    {
        if (!built || !refresh.Due(now)) return;
        RefreshRows();
    }

    void RefreshRows()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Update();
        RefreshPilotTab();
    }

    /// <summary>How far the Pilot tab hangs below the panel (0 while it is hidden), in canvas units: placing the panel counts it in.</summary>
    internal float HangBelow => pilotTab != null && pilotTab.gameObject.activeSelf ? TabHeight : 0f;

    /// <summary>The tab shows while the ship isn't the one flown, and is greyed out while it can't be flown now (Pilot.Refusal).</summary>
    void RefreshPilotTab()
    {
        if (pilotTab == null || Ship == null) return;
        bool show = !Ship.IsPiloted;
        if (pilotTab.gameObject.activeSelf != show) pilotTab.gameObject.SetActive(show);
        if (show) pilotButton.interactable = Pilot.Refusal(Ship) == null;
    }

    /// <summary>The point is over the panel or its Pilot tab.</summary>
    internal bool Contains(Vector2 screenPoint) => Root != null && Root.gameObject.activeInHierarchy &&
        (RectTransformUtility.RectangleContainsScreenPoint(Root, screenPoint, null) ||
         (pilotTab != null && pilotTab.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(pilotTab, screenPoint, null)));

    internal void Destroy() { if (Root != null) UnityEngine.Object.Destroy(Root.gameObject); Root = null; }

    // ------------------------------------------------------------------ pieces

    RectTransform NewRow(string name, float height)
    {
        RectTransform rt = FleetUi.Rect(name, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, height));
        if (height > 0f) rt.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        return rt;
    }

    void Add(Row row) => into.Add(row);

    static TMP_Text Text(string name, RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, FontStyles style, float xMin, float xMax)
    {
        RectTransform rt = FleetUi.Rect(name, parent, new Vector2(xMin, 0f), new Vector2(xMax, 1f), Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.alignment = align; tmp.fontStyle = style;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Truncate; // the font has no ellipsis glyph
        tmp.richText = true;
        return tmp;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    // ------------------------------------------------------------------ row classes

    abstract class Row
    {
        public RectTransform Root;
        public Func<bool> Visible;

        public void Update()
        {
            if (Root == null) return;
            if (Visible != null)
            {
                bool show = Visible();
                if (show != Root.gameObject.activeSelf) Root.gameObject.SetActive(show);
            }
            if (Root.gameObject.activeSelf) Refresh();
        }

        public abstract void Refresh();
        public virtual void Drop() { if (Root != null) { Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(Root.gameObject); Root = null; } }
    }

    sealed class SectionRow : Row
    {
        public TMP_Text Text;
        public override void Refresh() { }
    }

    sealed class ReadoutRow : Row
    {
        public Func<string> Read;
        public TMP_Text Text;
        string shown;

        public override void Refresh()
        {
            string s = Read != null ? Read() : "";
            if (s == null) s = "";
            if (string.Equals(s, shown, StringComparison.Ordinal)) return;
            shown = s;
            Text.text = s;
        }
    }

    sealed class ToggleRow : Row
    {
        public Func<bool> Get, Enabled;
        public Toggle Toggle;

        public override void Refresh()
        {
            if (Get != null) { bool on = Get(); if (Toggle.isOn != on) Toggle.SetIsOnWithoutNotify(on); }
            if (Enabled != null) { bool e = Enabled(); if (Toggle.interactable != e) Toggle.interactable = e; }
        }
    }

    sealed class ButtonRow : Row
    {
        public Func<string> LabelOf;
        public Func<bool> Enabled;
        public Button Button;
        public TMP_Text Label;
        string shown;

        public override void Refresh()
        {
            string s = LabelOf != null ? LabelOf() : "";
            if (!string.Equals(s, shown, StringComparison.Ordinal)) { shown = s; Label.text = s; }
            if (Enabled != null) { bool e = Enabled(); if (Button.interactable != e) Button.interactable = e; }
        }
    }

    sealed class ChoiceRow : Row
    {
        public Func<IReadOnlyList<string>> Options;
        public Func<int> Get;
        public TMP_Text Text;
        string shown;

        public override void Refresh()
        {
            IReadOnlyList<string> list = Options != null ? Options() : null;
            int i = Get != null ? Get() : 0;
            string s = list != null && i >= 0 && i < list.Count ? list[i] : "";
            if (!string.Equals(s, shown, StringComparison.Ordinal)) { shown = s; Text.text = s; }
        }
    }

    sealed class GroupRow : Row
    {
        public Func<int> Sig;
        public Action<PartPanel> Describe;
        public PartPanel Panel;
        public readonly List<Row> Children = new List<Row>();
        int last;

        public void Rebuild()
        {
            int sig = Sig();
            foreach (Row r in Children) r.Drop();
            Children.Clear();
            Transform oldParent = Panel.parent;
            List<Row> oldInto = Panel.into;
            Panel.parent = Root;
            Panel.into = Children;
            try { Describe(Panel); }
            catch (Exception e) { Debug.LogException(e); }
            finally { Panel.parent = oldParent; Panel.into = oldInto; }
            last = sig;
        }

        public override void Refresh()
        {
            if (Sig() != last) Rebuild();
            for (int i = 0; i < Children.Count; i++) Children[i].Update();
        }

        public override void Drop()
        {
            foreach (Row r in Children) r.Drop();
            base.Drop();
        }
    }
}
