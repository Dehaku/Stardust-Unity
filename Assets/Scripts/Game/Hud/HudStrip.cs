using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The HUD strip: one thin bar across the top of the screen (or the bottom: Settings, Interface) holding credits, the hold with a colour bar,
/// power, fuel, heat, speed and the rank, plus a plain job tracker list under it (above it at the bottom; the First Hour's hint wraps) and a centred
/// toast for events (short, or long and clicked away).
/// This is only the view, built in code (Ui, UiSkin) on a screen-space overlay canvas of its own that is a root canvas under the windows (11: above the
/// HUD's 10, below the part panels 12, the map 12-15 and the windows 15-30), so the region map, which hides the overlay canvases under 15, hides it too.
/// GameHud (GameHud.Strip.cs) reads the ship and fills it in a few times a second. The strip is fixed: the HUD arranger doesn't move it.
/// It keeps no world position.
/// </summary>
public sealed partial class HudStrip : MonoBehaviour
{
    /// <summary>The bar's height in canvas units (1920 x 1080 reference).</summary>
    public const float BarHeight = 42f;
    const float TrackerLineHeight = 26f, TrackerWidth = 760f, TrackerPad = 14f, EdgeGap = 8f;
    const int TrackerPool = HudStripRules.MaxTrackerLines + 1;
    public const int HoldSegments = 6;

    /// <summary>The Settings > Interface choice: the bar at the bottom of the screen instead of the top.</summary>
    public static bool AtBottom = true; // the settings' default: the bar along the bottom
    public static HudStrip Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { AtBottom = true; Instance = null; holdToggle = null; holdLooked = false; }

    // ------------------------------------------------------------------ what GameHud fills in

    public TMP_Text Credits, HoldText, PowerText, FuelText, HeatText, SpeedText;
    public GameObject PowerSection, FuelSection, HeatSection;
    public const float PowerBarWidth = 150f, PowerBarNub = 4f, PowerBarHeight = 9f;
    readonly Image[] batteryTracks = new Image[HudStripRules.MaxBatterySegments];
    readonly Image[] batteryFills = new Image[HudStripRules.MaxBatterySegments];
    int batterySegments = -1;
    public Chip CreativeChip, RadChip, ViewChip, AssistChip, ModeChip;
    public Canvas Canvas => canvas;
    public RectTransform BarRect => bar;
    public RectTransform TrackerRect => tracker;

    /// <summary>The pointer (screen pixels) is over the bar or a toast that can be clicked: a click there is the HUD's, not the world's.</summary>
    public static bool PointerOver(Vector2 screen) =>
        Instance != null && Instance.isActiveAndEnabled && Instance.canvas.enabled
        && (RectTransformUtility.RectangleContainsScreenPoint(Instance.bar, screen, null)
            || (Instance.toastClickable && Instance.toastRect.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(Instance.toastRect, screen, null)));

    /// <summary>The area holding the First Hour's title and hint in the tracker; inactive while they aren't shown.</summary>
    public RectTransform FirstHourRect => firstHourArea;

    /// <summary>The pointer is over the First Hour's title and hint (and no window is). Worked out from where the pointer is: the area takes no clicks.</summary>
    public bool FirstHourHovered
    {
        get
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || firstHourArea == null || !firstHourArea.gameObject.activeInHierarchy || !canvas.enabled) return false;
            Vector2 at = mouse.position.ReadValue();
            return RectTransformUtility.RectangleContainsScreenPoint(firstHourArea, at, null) && !WindowFrame.Over(at);
        }
    }

    /// <summary>A small rounded label: a tinted back with the text in the tint.</summary>
    public sealed class Chip
    {
        public GameObject Root;
        Image back;
        TMP_Text text;
        string shown;
        Color shownTint;
        bool clickable, hovered;
        System.Action onClick;

        internal Chip(Transform parent, float width, string name)
        {
            RectTransform rt = Item(parent, width, 22f);
            rt.name = name;
            Root = rt.gameObject;
            back = Ui.Frame(rt, new Color(1f, 1f, 1f, 0.12f), new Color(0f, 0f, 0f, 0f), false, 0.35f);
            text = Ui.Label(rt, "", 13f, Color.white, UiWeight.Bold, TextAlignmentOptions.Midline);
            text.characterSpacing = 2f;
            back.raycastTarget = true;
            var pointer = Root.AddComponent<ChipPointer>();
            pointer.Chip = this;
            Root.SetActive(false);
        }

        /// <summary>What a click does (nothing while the chip is not Clickable).</summary>
        public void OnClick(System.Action action) => onClick = action;

        /// <summary>Whether a click does anything: only a clickable chip lights up under the pointer.</summary>
        public bool Clickable { get => clickable; set { if (clickable == value) return; clickable = value; Paint(); } }

        internal void Hover(bool on) { if (hovered == on) return; hovered = on; Paint(); }

        internal void Click()
        {
            if (!clickable || HudArranger.Arranging) return;
            onClick?.Invoke();
        }

        void Paint() => back.color = new Color(shownTint.r, shownTint.g, shownTint.b, clickable && hovered ? 0.4f : 0.2f);

        /// <summary>Shows or hides the chip.</summary>
        public void Show(bool on) { if (Root.activeSelf != on) Root.SetActive(on); }

        /// <summary>Shows it with this text in this tint (only changed values touch the UI).</summary>
        public void Set(string label, Color tint)
        {
            if (!Root.activeSelf) Root.SetActive(true);
            if (label != shown) { shown = label; text.text = label; }
            if (tint != shownTint) { shownTint = tint; text.color = tint; Paint(); }
        }
    }

    /// <summary>The pointer events of a chip: hover (a brighter back) and click.</summary>
    sealed class ChipPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Chip Chip;
        public void OnPointerEnter(PointerEventData e) => Chip.Hover(true);
        public void OnPointerExit(PointerEventData e) => Chip.Hover(false);
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Chip.Click(); }
        void OnDisable() => Chip.Hover(false);
    }

    // ------------------------------------------------------------------ building

    Canvas canvas;
    RectTransform bar, tracker, toastRect;
    Image barBack, barEdge;
    RectTransform holdBar;
    readonly Image[] holdSegments = new Image[HoldSegments];
    CanvasGroup toastGroup;
    TMP_Text toastHead, toastDetail;
    float toastUntil;
    bool placedAtBottom, placed;
    CanvasScaler scaler;

    sealed class TrackerLine
    {
        public RectTransform Root;
        public TMP_Text Main, Back;
        public Image Diamond;
        public string Shown;
        public bool Wraps;
        public float Top = -1f, Height = -1f;
    }
    const int HintLines = 4;
    RectTransform firstHourArea;
    bool firstHourShown, trackerDirty;
    float laidWidth = -1f, trackerHeight;

    /// <summary>A long toast waiting behind a newer one.</summary>
    struct Parked { public string Head, Detail; public Color Color; public float Left; }
    readonly List<Parked> parked = new List<Parked>(MaxParked + 1);
    const int MaxParked = 3;
    const float FadeSeconds = 0.6f, DismissSeconds = 0.2f, ParkedLeast = 4f;
    bool toastClickable;
    float toastFade = FadeSeconds;
    readonly TrackerLine[] lines = new TrackerLine[TrackerPool];
    int linesShown;

    static readonly Regex ColorTags = new Regex("</?color[^>]*>", RegexOptions.Compiled);

    /// <summary>Makes the strip (a root object of its own: its canvas must be a root canvas so the map can hide it). Call once.</summary>
    public static HudStrip Create()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("HUD Strip", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var strip = go.AddComponent<HudStrip>();
        Instance = strip;
        strip.Build(go);
        return strip;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    /// <summary>Gives a layout child a fixed size.</summary>
    static RectTransform Item(Transform parent, float width, float height)
    {
        RectTransform rt = Ui.Node("Item", parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);
        LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        le.preferredHeight = le.minHeight = height;
        return rt;
    }

    static HorizontalLayoutGroup Row(GameObject go, float spacing, int left = 0, int right = 0)
    {
        HorizontalLayoutGroup h = go.AddComponent<HorizontalLayoutGroup>();
        h.spacing = spacing;
        h.padding = new RectOffset(left, right, 0, 0);
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        return h;
    }

    const float SectionSpacing = 8f, SectionPadLeft = 16f, SectionPadRight = 4f;

    /// <summary>A section of the bar, as wide as the items (their widths) it will hold, laid out left to right.</summary>
    RectTransform Section(string name, params float[] items)
    {
        float width = SectionPadLeft + SectionPadRight + SectionSpacing * (items.Length - 1);
        foreach (float w in items) width += w;
        RectTransform rt = Item(bar, width, BarHeight);
        rt.name = name;
        Row(rt.gameObject, SectionSpacing, (int)SectionPadLeft, (int)SectionPadRight);
        return rt;
    }

    void Separator()
    {
        RectTransform sep = Item(bar, 1f, 22f);
        sep.name = "Separator";
        Ui.Flat(sep, new Color(1f, 1f, 1f, 0.09f));
    }

    TMP_Text Value(Transform parent, float width, float size = 19f, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        RectTransform rt = Item(parent, width, BarHeight - 4f);
        TMP_Text t = Ui.Label(rt, "", size, Ui.Text, UiWeight.SemiBold, align);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    void Build(GameObject go)
    {
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 11;
        scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // The bar.
        bar = Ui.Node("Bar", go.transform);
        bar.anchorMin = new Vector2(0f, 1f); bar.anchorMax = new Vector2(1f, 1f); bar.pivot = new Vector2(0.5f, 1f);
        bar.sizeDelta = new Vector2(0f, BarHeight);
        barBack = Ui.Flat(bar, new Color(0.02f, 0.035f, 0.055f, 0.9f), true);
        RectTransform edgeNode = Ui.Node("Edge", bar);
        edgeNode.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; // the bar lays its sections out; the line is not one
        barEdge = Ui.Flat(edgeNode, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.35f));
        Row(bar.gameObject, 0f, 4, 14);

        // Credits.
        RectTransform s = Section("Credits", 130f);
        Credits = Value(s, 130f, 21f);

        Separator();
        // Hold: a stacked colour bar of what is in it, and the numbers.
        s = Section("Hold", 46f, 84f, 110f);
        RectTransform label = Item(s, 46f, 24f);
        Ui.Label(label, "HOLD", 14f, Ui.Dim, UiWeight.SemiBold).characterSpacing = 3f;
        holdBar = Item(s, 84f, 8f);
        Ui.Flat(holdBar, Ui.Track);
        for (int i = 0; i < HoldSegments; i++)
        {
            RectTransform seg = Ui.Node("Segment", holdBar);
            seg.anchorMin = new Vector2(0f, 0f); seg.anchorMax = new Vector2(0f, 1f); seg.pivot = new Vector2(0f, 0.5f);
            seg.offsetMin = seg.offsetMax = Vector2.zero;
            holdSegments[i] = Ui.Flat(seg, Ui.Accent);
            seg.gameObject.SetActive(false);
        }
        HoldText = Value(s, 110f);
        // A click on the hold opens the hold drawer, if the build has one (found by name: nothing here depends on it).
        var holdClick = s.gameObject.AddComponent<Image>();
        holdClick.color = new Color(0f, 0f, 0f, 0f);
        holdClick.raycastTarget = true;
        Button hold = s.gameObject.AddComponent<Button>();
        hold.transition = Selectable.Transition.None;
        hold.targetGraphic = holdClick;
        hold.onClick.AddListener(OpenHold);

        Separator();
        RectTransform power = Section("Power", 280f);
        PowerSection = power.gameObject;
        PowerText = Value(power, 280f, 17f);
        // The text sits in the upper part of the bar, the battery under it (both placed by hand: the section's layout leaves them).
        RectTransform powerLine = PowerText.transform.parent as RectTransform;
        powerLine.GetComponent<LayoutElement>().ignoreLayout = true;
        powerLine.anchorMin = powerLine.anchorMax = Vector2.zero; powerLine.pivot = Vector2.zero;
        powerLine.sizeDelta = new Vector2(280f, 24f); powerLine.anchoredPosition = new Vector2(SectionPadLeft, 15f);
        BuildBattery(power);

        Separator();
        RectTransform fuel = Section("Fuel", 96f, 76f);
        FuelSection = fuel.gameObject;
        FuelText = Value(fuel, 96f);
        CreativeChip = new Chip(fuel, 76f, "Creative");

        Separator();
        RectTransform heat = Section("Heat", 150f, 74f, 124f);
        HeatSection = heat.gameObject;
        HeatText = Value(heat, 150f);
        RadChip = new Chip(heat, 74f, "Radiators");
        ViewChip = new Chip(heat, 124f, "Heat view");

        Separator();
        s = Section("Speed", 92f, 92f, 100f);
        SpeedText = Value(s, 92f);
        AssistChip = new Chip(s, 92f, "Assist");
        ModeChip = new Chip(s, 100f, "Mode");

        BuildTracker(go.transform);
        BuildToast(go.transform);
        Place();
    }

    /// <summary>The power bar: a battery on its side (a body and a small terminal on the right) of segments, drawn under the power text.</summary>
    void BuildBattery(RectTransform parent)
    {
        RectTransform root = Ui.Node("Battery", parent);
        root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        root.anchorMin = root.anchorMax = Vector2.zero; root.pivot = Vector2.zero;
        root.sizeDelta = new Vector2(PowerBarWidth + PowerBarNub, PowerBarHeight); root.anchoredPosition = new Vector2(SectionPadLeft, 5f);
        RectTransform body = Ui.Node("Body", root);
        body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one; body.offsetMin = Vector2.zero; body.offsetMax = new Vector2(-PowerBarNub, 0f);
        Ui.Frame(body, new Color(0.03f, 0.05f, 0.07f, 0.9f), new Color(1f, 1f, 1f, 0.38f), false, 0.25f);
        RectTransform nub = Ui.Node("Nub", root);
        nub.anchorMin = nub.anchorMax = new Vector2(1f, 0.5f); nub.pivot = new Vector2(1f, 0.5f);
        nub.sizeDelta = new Vector2(PowerBarNub, PowerBarHeight * 0.5f); nub.anchoredPosition = Vector2.zero;
        Ui.Flat(nub, new Color(1f, 1f, 1f, 0.38f));
        RectTransform cells = Ui.Node("Cells", body);
        cells.anchorMin = Vector2.zero; cells.anchorMax = Vector2.one; cells.offsetMin = new Vector2(1.5f, 1.5f); cells.offsetMax = new Vector2(-1.5f, -1.5f);
        for (int i = 0; i < batteryTracks.Length; i++)
        {
            RectTransform seg = Ui.Node("Segment", cells);
            batteryTracks[i] = Ui.Flat(seg, new Color(1f, 1f, 1f, 0.07f));
            RectTransform fill = Ui.Node("Fill", seg);
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            batteryFills[i] = Ui.Flat(fill, Color.white);
            seg.gameObject.SetActive(false);
        }
    }

    // ---- the low power warning

    static readonly Color WarnRed = new Color(1f, 0.25f, 0.18f), WarnOrange = new Color(1f, 0.62f, 0.15f);
    RectTransform powerAlarm;
    Image powerWash;
    TMP_Text powerAlarmText;
    float alarmUntil;

    /// <summary>The power section pulses red and orange for this long, with the words floating beside the bar (over it when the bar is at the bottom).</summary>
    public void WarnPower(string words, float seconds)
    {
        if (powerAlarm == null)
        {
            RectTransform wash = Ui.Node("Low power wash", PowerSection.transform).Stretch(2f, 3f, 2f, 3f);
            wash.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            powerWash = Ui.Flat(wash, WarnRed);
            wash.SetAsFirstSibling();
            powerAlarm = Ui.Node("Low power", PowerSection.transform);
            powerAlarm.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Frame(powerAlarm, new Color(0.16f, 0.03f, 0.02f, 0.94f), WarnOrange, false, 0.5f);
            powerAlarmText = Ui.Label(powerAlarm, "", 19f, Color.white, UiWeight.Bold, TextAlignmentOptions.Midline);
            powerAlarmText.characterSpacing = 4f;
        }
        powerAlarmText.text = words;
        powerAlarm.sizeDelta = new Vector2(powerAlarmText.GetPreferredValues(words).x + 34f, 32f);
        alarmUntil = Time.unscaledTime + seconds;
        powerAlarm.gameObject.SetActive(true);
        powerWash.gameObject.SetActive(true);
    }

    void TickPowerAlarm()
    {
        if (powerAlarm == null || !powerAlarm.gameObject.activeSelf) return;
        float left = alarmUntil - Time.unscaledTime;
        if (left <= 0f) { powerAlarm.gameObject.SetActive(false); powerWash.gameObject.SetActive(false); return; }
        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f), fade = Mathf.Clamp01(left / 0.5f);
        Color c = Color.Lerp(WarnRed, WarnOrange, wave);
        powerWash.color = new Color(c.r, c.g, c.b, (0.16f + 0.26f * wave) * fade);
        powerAlarmText.color = new Color(c.r, Mathf.Lerp(c.g, 1f, 0.35f), Mathf.Lerp(c.b, 1f, 0.35f), fade);
        bool b = placedAtBottom;
        powerAlarm.anchorMin = powerAlarm.anchorMax = new Vector2(0f, b ? 1f : 0f);
        powerAlarm.pivot = new Vector2(0f, b ? 0f : 1f);
        powerAlarm.anchoredPosition = new Vector2(SectionPadLeft, (b ? 1f : -1f) * (8f + 3f * wave));
    }

    /// <summary>The power bar: Segments cells (one per battery), the whole bar holding this fraction of its charge, in this colour.</summary>
    public void SetBattery(int segments, float fraction, Color color)
    {
        segments = Mathf.Clamp(segments, 1, batteryTracks.Length);
        const float gap = 1.5f;
        bool relayout = segments != batterySegments;
        batterySegments = segments;
        for (int i = 0; i < batteryTracks.Length; i++)
        {
            RectTransform seg = batteryTracks[i].rectTransform;
            bool on = i < segments;
            if (seg.gameObject.activeSelf != on) seg.gameObject.SetActive(on);
            if (!on) continue;
            if (relayout)
            {
                seg.anchorMin = new Vector2((float)i / segments, 0f); seg.anchorMax = new Vector2((float)(i + 1) / segments, 1f);
                seg.offsetMin = new Vector2(i == 0 ? 0f : gap * 0.5f, 0f); seg.offsetMax = new Vector2(i == segments - 1 ? 0f : -gap * 0.5f, 0f);
            }
            float f = HudStripRules.SegmentFill(fraction, segments, i);
            RectTransform fill = batteryFills[i].rectTransform;
            if (!Mathf.Approximately(fill.anchorMax.x, f)) fill.anchorMax = new Vector2(f, 1f);
            if (batteryFills[i].color != color) batteryFills[i].color = color;
        }
    }

    /// <summary>The violet of jobs and the rank.</summary>
    public static readonly Color Quest = new Color(0.82f, 0.58f, 1f);

    void BuildTracker(Transform parent)
    {
        tracker = Ui.Node("Tracker", parent);
        tracker.sizeDelta = new Vector2(TrackerWidth, TrackerLineHeight);
        // Under the lines: a dark back so the hint can be read over anything, and what the First Hour's guiding points at (FirstHourRect).
        firstHourArea = Ui.Node("First Hour", tracker);
        firstHourArea.anchorMin = firstHourArea.anchorMax = firstHourArea.pivot = new Vector2(0f, 1f);
        Image firstHourBack = firstHourArea.gameObject.AddComponent<Image>();
        firstHourBack.color = new Color(0.02f, 0.035f, 0.055f, 0.72f);
        firstHourBack.raycastTarget = false;
        firstHourArea.gameObject.SetActive(false);
        for (int i = 0; i < TrackerPool; i++)
        {
            var line = new TrackerLine { Root = Ui.Node("Line", tracker) };
            line.Root.anchorMin = new Vector2(0f, 1f); line.Root.anchorMax = new Vector2(1f, 1f); line.Root.pivot = new Vector2(0.5f, 1f);
            line.Root.offsetMin = new Vector2(0f, -(i + 1) * TrackerLineHeight); line.Root.offsetMax = new Vector2(0f, -i * TrackerLineHeight);
            line.Back = Ui.Label(line.Root, "", 18f, new Color(0f, 0f, 0f, 0.85f), UiWeight.SemiBold, TextAlignmentOptions.MidlineLeft);
            // The shadow: the same text a pixel and a half down and right, in black.
            RectTransform back = line.Back.rectTransform;
            back.offsetMin = new Vector2(1.5f + TrackerPad + 22f, -1.5f);
            back.offsetMax = new Vector2(1.5f, -1.5f);
            line.Main = Ui.Label(line.Root, "", 18f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.MidlineLeft);
            line.Main.rectTransform.Stretch(TrackerPad + 22f, 0f, 0f, 0f);
            RectTransform d = Ui.Node("Diamond", line.Root);
            d.anchorMin = d.anchorMax = new Vector2(0f, 1f); d.pivot = new Vector2(0.5f, 0.5f); // by the first line of a wrapped one
            d.anchoredPosition = new Vector2(TrackerPad + 5f, -TrackerLineHeight * 0.5f); d.sizeDelta = new Vector2(8f, 8f);
            d.localRotation = Quaternion.Euler(0f, 0f, 45f);
            line.Diamond = Ui.Flat(d, Quest);
            line.Root.gameObject.SetActive(false);
            lines[i] = line;
        }
    }

    void BuildToast(Transform parent)
    {
        toastRect = Ui.Node("Toast", parent);
        toastRect.sizeDelta = new Vector2(300f, 46f);
        Ui.Frame(toastRect, new Color(0.02f, 0.035f, 0.055f, 0.92f), new Color(1f, 1f, 1f, 0.12f), false, 0.5f);
        toastGroup = toastRect.gameObject.AddComponent<CanvasGroup>();
        toastGroup.blocksRaycasts = false; toastGroup.interactable = false;
        toastRect.GetComponent<Image>().raycastTarget = true; // only a clickable toast's group lets it take the pointer
        toastRect.gameObject.AddComponent<ToastPointer>().Strip = this;
        toastHead = Ui.Label(toastRect, "", 20f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.Midline);
        toastHead.textWrappingMode = TextWrappingModes.NoWrap; toastHead.overflowMode = TextOverflowModes.Overflow;
        toastDetail = Ui.Label(toastRect, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline);
        toastDetail.textWrappingMode = TextWrappingModes.NoWrap; toastDetail.overflowMode = TextOverflowModes.Overflow;
        toastGroup.alpha = 0f;
        toastRect.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ placing (top or bottom)

    void Place()
    {
        placed = true;
        placedAtBottom = AtBottom;
        bool b = AtBottom;
        float y = BarHeight + EdgeGap;
        bar.anchorMin = new Vector2(0f, b ? 0f : 1f); bar.anchorMax = new Vector2(1f, b ? 0f : 1f); bar.pivot = new Vector2(0.5f, b ? 0f : 1f);
        bar.anchoredPosition = Vector2.zero;
        // The accent line is on the edge facing the screen.
        RectTransform edge = barEdge.rectTransform;
        edge.anchorMin = new Vector2(0f, b ? 1f : 0f); edge.anchorMax = new Vector2(1f, b ? 1f : 0f); edge.pivot = new Vector2(0.5f, b ? 1f : 0f);
        edge.offsetMin = edge.offsetMax = Vector2.zero; edge.sizeDelta = new Vector2(0f, 2f); edge.anchoredPosition = Vector2.zero;

        tracker.anchorMin = tracker.anchorMax = new Vector2(0f, b ? 0f : 1f); tracker.pivot = new Vector2(0f, b ? 0f : 1f);
        PlaceTracker();
        toastRect.anchorMin = toastRect.anchorMax = new Vector2(0.5f, b ? 0f : 1f); toastRect.pivot = new Vector2(0.5f, b ? 0f : 1f);
        PlaceToast();
    }

    float trackerEnd, toastAt; // see MakeRoom

    /// <summary>Room for the tools bar on the strip's edge: the tracker ends at TrackerEnd (canvas units from the left) and toasts stand ToastAt from the screen's edge. 0: as usual.</summary>
    public void MakeRoom(float trackerEnd, float toastAt)
    {
        if (!Mathf.Approximately(trackerEnd, this.trackerEnd)) { this.trackerEnd = trackerEnd; PlaceTracker(); }
        if (!Mathf.Approximately(toastAt, this.toastAt)) { this.toastAt = toastAt; PlaceToast(); }
    }

    void PlaceToast()
    {
        float y = toastAt > 0f ? toastAt : BarHeight + EdgeGap;
        toastRect.anchoredPosition = new Vector2(0f, placedAtBottom ? y : -y);
    }

    /// <summary>The tracker's x in canvas units: at the left edge, or just right of the build catalog while it is open and in the tracker's way.</summary>
    void PlaceTracker()
    {
        bool b = placedAtBottom;
        float y = BarHeight + EdgeGap, x = EdgeGap + 4f;
        float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        if (BuildCatalog.TryGetScreenRect(out Rect catalog))
        {
            float trackerH = Mathf.Max(1f, trackerHeight) * scale, edge = y * scale;
            bool inWayVertically = b ? catalog.yMin < edge + trackerH : catalog.yMax > Screen.height - edge - trackerH;
            if (inWayVertically && catalog.xMax + (EdgeGap + 4f) * scale < Screen.width * 0.6f) x = catalog.xMax / scale + EdgeGap + 4f;
        }
        Vector2 at = new Vector2(x, b ? y : -y);
        if (tracker.anchoredPosition != at) tracker.anchoredPosition = at;
        float width = trackerEnd > 0f ? Mathf.Clamp(trackerEnd - x, 240f, TrackerWidth) : TrackerWidth;
        if (tracker.sizeDelta.x != width) tracker.sizeDelta = new Vector2(width, tracker.sizeDelta.y);
        if (trackerDirty || width != laidWidth) LayoutTracker(width);
    }

    /// <summary>Stacks the lines: each one row, but the First Hour's hint as many as it needs (up to HintLines), and the rest make room.</summary>
    void LayoutTracker(float width)
    {
        if (!tracker.gameObject.activeInHierarchy) { trackerDirty = true; return; } // text can't be measured yet: at the next look
        trackerDirty = false;
        laidWidth = width;
        float textWidth = width - TrackerPad - 22f, y = 0f, areaHeight = 0f, areaWidth = 0f;
        for (int i = 0; i < linesShown; i++)
        {
            TrackerLine line = lines[i];
            bool wrap = firstHourShown && i == 1;
            if (line.Wraps != wrap)
            {
                line.Wraps = wrap;
                line.Main.textWrappingMode = line.Back.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            }
            float height = TrackerLineHeight;
            if (wrap)
            {
                float one = line.Main.GetPreferredValues("Ag", textWidth, 0f).y;
                float most = line.Main.GetPreferredValues(HintProbe, textWidth, 0f).y;
                height += Mathf.Clamp(line.Main.GetPreferredValues(line.Shown, textWidth, 0f).y, one, most) - one;
            }
            if (line.Top != y || line.Height != height)
            {
                line.Top = y; line.Height = height;
                line.Root.offsetMin = new Vector2(0f, -y - height); line.Root.offsetMax = new Vector2(0f, -y);
            }
            y += height;
            if (firstHourShown && i < 2)
            {
                areaHeight = y;
                areaWidth = Mathf.Max(areaWidth, Mathf.Min(textWidth, line.Main.GetPreferredValues(line.Shown).x));
            }
        }
        trackerHeight = y;
        float h = Mathf.Max(1f, y);
        if (tracker.sizeDelta.y != h) tracker.sizeDelta = new Vector2(tracker.sizeDelta.x, h);
        bool area = firstHourShown && linesShown >= 2;
        if (area) firstHourArea.sizeDelta = new Vector2(Mathf.Min(width, areaWidth + TrackerPad + 34f), areaHeight);
        if (firstHourArea.gameObject.activeSelf != area) firstHourArea.gameObject.SetActive(area);
    }

    static readonly string HintProbe = "Ag" + string.Concat(System.Linq.Enumerable.Repeat("\nAg", HintLines - 1));

    // ------------------------------------------------------------------ the parts GameHud drives

    /// <summary>Sets a text only when it changed.</summary>
    public static void Put(TMP_Text text, string value)
    {
        if (text != null && text.text != value) text.text = value;
    }

    /// <summary>The hold's colour bar: Count segments of these colours and widths (0 to 1 of the bar, left to right).</summary>
    public void SetHold(Color[] colors, float[] widths, int count)
    {
        float x = 0f;
        for (int i = 0; i < HoldSegments; i++)
        {
            Image seg = holdSegments[i];
            float w = i < count ? widths[i] : 0f;
            bool on = w > 0.002f;
            if (seg.gameObject.activeSelf != on) seg.gameObject.SetActive(on);
            if (!on) continue;
            seg.color = colors[i];
            RectTransform r = seg.rectTransform;
            r.anchorMin = new Vector2(x, 0f); r.anchorMax = new Vector2(Mathf.Min(1f, x + w), 1f);
            r.offsetMin = r.offsetMax = Vector2.zero;
            x += w;
        }
    }

    /// <summary>
    /// The tracker: these rich-text lines (at most the pool's size), each with a violet diamond; with FirstHour the first two are its title and its hint,
    /// which wraps. Only a changed line touches its text.
    /// </summary>
    public void SetTracker(IReadOnlyList<string> text, bool firstHour = false)
    {
        int count = Mathf.Min(text.Count, TrackerPool);
        if (firstHour != firstHourShown) { firstHourShown = firstHour; trackerDirty = true; }
        for (int i = 0; i < TrackerPool; i++)
        {
            TrackerLine line = lines[i];
            bool on = i < count;
            if (line.Root.gameObject.activeSelf != on) line.Root.gameObject.SetActive(on);
            if (!on) { line.Shown = null; continue; }
            string t = text[i];
            if (t == line.Shown) continue;
            line.Shown = t;
            line.Main.text = t;
            line.Back.text = ColorTags.Replace(t, "");
            trackerDirty = true;
        }
        if (tracker.gameObject.activeSelf != (count > 0)) tracker.gameObject.SetActive(count > 0);
        if (count != linesShown) { linesShown = count; trackerDirty = true; }
        PlaceTracker();
    }

    /// <summary>
    /// Shows a toast just under the bar (above it at the bottom), replacing the one showing. Detail is a smaller second line (may be empty). With
    /// ClickToDismiss a click fades it away at once, and it may stay long: a newer toast shows over it, and it comes back when that one has gone.
    /// </summary>
    public void Toast(string head, string detail, Color color, float seconds, bool clickToDismiss = false)
    {
        // Every toast is kept for F1's Messages tab. A tinted one is a receipt or a goal; a white one is a notice, read by its words.
        MessageLog.Add(head, detail, color == Color.white ? MessageHistory.Classify(head) : MessageKind.Good);
        float left = toastUntil - Time.unscaledTime;
        if (toastClickable && toastFade == FadeSeconds && toastRect.gameObject.activeSelf && left > 1f)
        {
            parked.Add(new Parked { Head = toastHead.text, Detail = toastDetail.text, Color = toastHead.color, Left = left });
            if (parked.Count > MaxParked) parked.RemoveAt(0);
        }
        ShowToast(head, detail, color, seconds, clickToDismiss);
    }

    void ShowToast(string head, string detail, Color color, float seconds, bool clickToDismiss)
    {
        toastClickable = clickToDismiss;
        toastFade = FadeSeconds;
        toastGroup.blocksRaycasts = clickToDismiss;
        toastHead.text = head;
        toastHead.color = color;
        bool two = !string.IsNullOrEmpty(detail);
        toastDetail.text = two ? detail : "";
        float width = Mathf.Max(toastHead.GetPreferredValues(head).x, two ? toastDetail.GetPreferredValues(detail).x : 0f) + 44f;
        float height = two ? 62f : 42f;
        toastRect.sizeDelta = new Vector2(Mathf.Clamp(width, 160f, 1100f), height);
        RectTransform h = toastHead.rectTransform, d = toastDetail.rectTransform;
        if (two)
        {
            h.anchorMin = new Vector2(0f, 0.5f); h.anchorMax = new Vector2(1f, 1f); h.offsetMin = h.offsetMax = Vector2.zero;
            d.anchorMin = new Vector2(0f, 0f); d.anchorMax = new Vector2(1f, 0.5f); d.offsetMin = d.offsetMax = Vector2.zero;
        }
        else h.Stretch();
        toastDetail.gameObject.SetActive(two);
        toastUntil = Time.unscaledTime + seconds;
        toastRect.gameObject.SetActive(true);
        toastGroup.alpha = 1f;
        Juice.PopIn(toastRect, 0.8f);
    }

    /// <summary>A click on a clickable toast: it fades away now.</summary>
    void DismissToast()
    {
        if (!toastClickable || toastFade == DismissSeconds || HudArranger.Arranging) return;
        toastFade = DismissSeconds;
        toastUntil = Time.unscaledTime + DismissSeconds;
    }

    sealed class ToastPointer : MonoBehaviour, IPointerClickHandler
    {
        public HudStrip Strip;
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Strip.DismissToast(); }
    }

    // ------------------------------------------------------------------ per frame

    /// <summary>Whether the strip is drawn (off with no ship to read).</summary>
    public void SetVisible(bool on)
    {
        if (canvas != null && canvas.gameObject.activeSelf != on) canvas.gameObject.SetActive(on);
    }

    void Update()
    {
        if (!placed || placedAtBottom != AtBottom) Place();
        TickPowerAlarm();
        TickCredits();
        // The bar needs 1920 canvas units across: on a screen narrower than 16:9 the canvas matches the width, else the usual half and half of the HUD.
        float match = Screen.width * 9f < Screen.height * 16f ? 0f : 0.5f;
        if (!Mathf.Approximately(scaler.matchWidthOrHeight, match)) scaler.matchWidthOrHeight = match;
        if (toastRect.gameObject.activeSelf)
        {
            float left = toastUntil - Time.unscaledTime;
            if (left > 0f) toastGroup.alpha = Mathf.Clamp01(left / toastFade);
            else if (parked.Count > 0)
            {
                Parked p = parked[parked.Count - 1];
                parked.RemoveAt(parked.Count - 1);
                ShowToast(p.Head, p.Detail, p.Color, Mathf.Max(ParkedLeast, p.Left), true);
            }
            else { toastRect.gameObject.SetActive(false); toastGroup.alpha = 0f; }
        }
    }

    // ------------------------------------------------------------------ the hold drawer (another file; looked up by name)

    static System.Action holdToggle;
    static bool holdLooked;

    static void OpenHold()
    {
        if (HudArranger.Arranging) return;
        if (!holdLooked)
        {
            holdLooked = true;
            MethodInfo m = null;
            foreach (System.Reflection.Assembly a in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                System.Type t = a.GetType("HoldDrawer", false);
                if (t == null) continue;
                m = t.GetMethod("Toggle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, System.Type.EmptyTypes, null);
                if (m != null) break;
            }
            if (m != null) holdToggle = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), m);
        }
        holdToggle?.Invoke();
    }
}
