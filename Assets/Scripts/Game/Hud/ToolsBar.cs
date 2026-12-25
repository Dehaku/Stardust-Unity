using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The tools bar: a row of small square buttons hanging off the HUD strip, one per ship tool the flown ship has (ToolSlot), and the plate of the tool in
/// hand over it. This is only its look and its clicks; GameHud.Tools.cs says what each button shows and does. It is on the strip's canvas, so the map
/// and the menus hide it with the strip. Hold Tab to move it like the other HUD panels ("Tools bar"). Values touch the UI only when they change.
/// </summary>
public sealed class ToolsBar : MonoBehaviour
{
    /// <summary>What one button shows.</summary>
    public struct Look
    {
        /// <summary>In hand, or at work: a bright edge and a glow.</summary>
        public bool Active;
        /// <summary>Switched on or ready (a lit edge); off is dim-edged.</summary>
        public bool On;
        /// <summary>It can't be used now: the icon is faint.</summary>
        public bool Dim;
        /// <summary>What is left of its wait, 0 to 1: a dark sweep over the button.</summary>
        public float Sweep;
        /// <summary>Its hottest part's way to shutdown, 0 to 1: a line along the bottom.</summary>
        public float Heat;
        /// <summary>How many are built (shown from 2).</summary>
        public int Count;
        /// <summary>A few letters in the lower left corner (a mode, what is loaded), or null.</summary>
        public string Tag;
    }

    sealed class Slot
    {
        public RectTransform Root;
        public Image Back, Edge, Glow, Icon, Sweep, Heat;
        public TMP_Text Key, Count, Tag;
        public Look Shown;
        public bool Hovered, Painted;
        public string KeyShown;
    }

    const float PlateWidth = 640f, PlateHeight = 50f, PlateGap = 4f, PlateLeft = 250f;
    const int IconPixels = 64, AtlasColumns = 4;

    readonly Slot[] slots = new Slot[ToolsBarRules.Slots];
    static readonly Sprite[] icons = new Sprite[ToolsBarRules.Slots];
    static Sprite solid;
    static readonly Vector3[] corners = new Vector3[4];

    HudStrip strip;
    RectTransform bar, plate, tip;
    GameObject back;
    TMP_Text plateTitle, plateUse, plateStatus, tipText;
    int mask = -1;
    bool placed, atBottom, plateAbove;
    string titleShown, useShown, statusShown, tipShown;

    /// <summary>A button was clicked.</summary>
    public event Action<ToolSlot> Clicked;
    /// <summary>The button under the pointer, or -1.</summary>
    public int Hovered { get; private set; } = -1;
    /// <summary>The bar's rect, for keeping markers and the job tracker off it.</summary>
    public RectTransform Bar => bar;
    public RectTransform Plate => plate;
    /// <summary>There are buttons on it, and it is drawn.</summary>
    public bool Showing => bar != null && bar.gameObject.activeInHierarchy && mask > 0;

    public static ToolsBar Create(HudStrip strip)
    {
        var made = strip.gameObject.AddComponent<ToolsBar>();
        made.strip = strip;
        made.Build();
        return made;
    }

    /// <summary>The pointer (screen pixels) is over the buttons: a click there is the bar's, never the tool's.</summary>
    public bool PointerOver(Vector2 pointer) =>
        Showing && strip.Canvas.enabled && RectTransformUtility.RectangleContainsScreenPoint(bar, pointer, null);

    // ------------------------------------------------------------------ building

    void Build()
    {
        bar = Ui.Node("Tools bar", strip.transform);
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 0f);
        bar.sizeDelta = new Vector2(ToolsBarRules.Height, ToolsBarRules.Height);
        RectTransform behind = Ui.Node("Back", bar);
        Ui.Frame(behind, new Color(0.02f, 0.035f, 0.055f, 0.9f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.35f), true, 0.5f);
        back = behind.gameObject;
        MakeIcons();
        for (int i = 0; i < slots.Length; i++) slots[i] = BuildSlot(i);

        plate = Ui.Node("Tool plate", bar);
        plate.sizeDelta = new Vector2(PlateWidth, PlateHeight);
        Ui.Frame(plate, new Color(0.02f, 0.035f, 0.055f, 0.92f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.3f), false, 0.5f);
        plateTitle = Ui.Label(plate, "", 19f, Ui.Text, UiWeight.Bold);
        plateTitle.rectTransform.Stretch(14f, 4f, PlateWidth - PlateLeft, 22f);
        plateTitle.overflowMode = TextOverflowModes.Overflow; // a line a hair taller than its box would be left out whole
        plateUse = Ui.Label(plate, "", 13f, Ui.Dim);
        plateUse.rectTransform.Stretch(14f, 27f, PlateWidth - PlateLeft, 4f);
        Ui.Flat(Ui.Node("Line", plate).Anchors(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(PlateLeft + 6f, 8f), new Vector2(PlateLeft + 7f, -8f)), new Color(1f, 1f, 1f, 0.12f));
        plateStatus = Ui.Para(plate, "", 16f, Ui.Text);
        plateStatus.alignment = TextAlignmentOptions.MidlineLeft;
        plateStatus.enableAutoSizing = true; plateStatus.fontSizeMin = 10f; plateStatus.fontSizeMax = 16f; // two lines at full size, long ones a little smaller
        plateStatus.rectTransform.Stretch(PlateLeft + 18f, 3f, 12f, 3f);
        plate.gameObject.SetActive(false);

        tip = Ui.Node("Tool tip", bar);
        Ui.Frame(tip, new Color(0.02f, 0.035f, 0.055f, 0.98f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f), false, 0.5f);
        tipText = Ui.Label(tip, "", 15f, Ui.Text, UiWeight.Medium, TextAlignmentOptions.TopLeft);
        tipText.overflowMode = TextOverflowModes.Overflow;
        tipText.rectTransform.Stretch(12f, 8f, 12f, 8f);
        tip.gameObject.SetActive(false);
        HudArranger.AddPanel(bar, strip.Canvas);
    }

    Slot BuildSlot(int index)
    {
        var s = new Slot { Root = Ui.Node(((ToolSlot)index).ToString(), bar) };
        s.Root.anchorMin = s.Root.anchorMax = s.Root.pivot = new Vector2(0f, 0.5f);
        s.Root.sizeDelta = new Vector2(ToolsBarRules.Button, ToolsBarRules.Button);
        UiSkin skin = UiSkin.Active;
        RectTransform glow = Ui.Node("Glow", s.Root).Stretch(-12f, -12f, -12f, -12f);
        s.Glow = Ui.Flat(glow, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.35f));
        if (skin != null) s.Glow.sprite = skin.glow;
        s.Glow.enabled = false;
        RectTransform box = Ui.Node("Box", s.Root);
        s.Back = Ui.Frame(box, Color.white, Color.white, true, 0.4f);
        s.Edge = Ui.EdgeOf(box);
        s.Icon = Ui.Flat(Ui.Node("Icon", s.Root).Stretch(9f, 9f, 9f, 9f), Color.white);
        s.Icon.sprite = icons[index];
        s.Sweep = Ui.Flat(Ui.Node("Sweep", s.Root).Stretch(2f, 2f, 2f, 2f), new Color(0f, 0f, 0f, 0.62f));
        s.Sweep.sprite = solid;
        s.Sweep.type = Image.Type.Filled;
        s.Sweep.fillMethod = Image.FillMethod.Radial360;
        s.Sweep.fillOrigin = (int)Image.Origin360.Top;
        s.Sweep.fillClockwise = false; // what is left shrinks clockwise, like a clock's hand passing
        s.Sweep.enabled = false;
        s.Heat = Ui.Flat(Ui.Node("Heat", s.Root), Ui.Amber);
        s.Heat.enabled = false;
        s.Key = Corner(s.Root, TextAlignmentOptions.TopLeft, 13f, Ui.Text);
        s.Count = Corner(s.Root, TextAlignmentOptions.BottomRight, 12f, Ui.Text);
        s.Tag = Corner(s.Root, TextAlignmentOptions.BottomLeft, 11f, Ui.Gold);
        var pointer = box.gameObject.AddComponent<SlotPointer>();
        pointer.bar = this;
        pointer.index = index;
        box.gameObject.AddComponent<JuiceButton>();
        s.Root.gameObject.SetActive(false);
        return s;
    }

    static TMP_Text Corner(Transform parent, TextAlignmentOptions align, float size, Color color)
    {
        TMP_Text t = Ui.Label(parent, "", size, color, UiWeight.Bold, align);
        t.rectTransform.Stretch(5f, 2f, 5f, 3f);
        return t;
    }

    /// <summary>Draws the icons (ToolIconShapes) into one texture, once.</summary>
    static void MakeIcons()
    {
        if (solid != null) return;
        int rows = (ToolsBarRules.Slots + AtlasColumns) / AtlasColumns; // one cell more than the slots: solid white, for the sweep
        int w = AtlasColumns * IconPixels, h = rows * IconPixels;
        var pixels = new Color32[w * h];
        for (int i = 0; i <= ToolsBarRules.Slots; i++)
        {
            int x0 = i % AtlasColumns * IconPixels, y0 = i / AtlasColumns * IconPixels;
            for (int y = 0; y < IconPixels; y++)
                for (int x = 0; x < IconPixels; x++)
                {
                    float a = 1f;
                    if (i < ToolsBarRules.Slots)
                        a = Mathf.Clamp01(0.5f - ToolIconShapes.Distance((ToolSlot)i, (x + 0.5f) * 2f / IconPixels - 1f, (y + 0.5f) * 2f / IconPixels - 1f) * IconPixels * 0.5f);
                    pixels[(y0 + y) * w + x0 + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
        }
        var atlas = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Tool icons", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        atlas.SetPixels32(pixels);
        atlas.Apply(false, true);
        for (int i = 0; i <= ToolsBarRules.Slots; i++)
        {
            float inset = i < ToolsBarRules.Slots ? 0f : 8f;
            var rect = new Rect(i % AtlasColumns * IconPixels + inset, i / AtlasColumns * IconPixels + inset, IconPixels - 2f * inset, IconPixels - 2f * inset);
            Sprite sprite = Sprite.Create(atlas, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            if (i < ToolsBarRules.Slots) icons[i] = sprite; else solid = sprite;
        }
    }

    // ------------------------------------------------------------------ what GameHud drives

    /// <summary>Shows or hides the whole bar with its plate.</summary>
    public void Show(bool on)
    {
        if (bar.gameObject.activeSelf == on) return;
        bar.gameObject.SetActive(on);
        if (!on) { Hovered = -1; Tip(null); }
    }

    /// <summary>Which slots are on the bar (bit n: slot n), on the strip's edge at the bottom or the top of the screen.</summary>
    public void Place(int shown, bool bottom)
    {
        if (!placed || bottom != atBottom)
        {
            placed = true;
            atBottom = bottom;
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, bottom ? 0f : 1f);
            HudArranger.SetHome(bar, new Vector2(0f, bottom ? HudStrip.BarHeight : -HudStrip.BarHeight));
        }
        if (shown == mask) return;
        mask = shown;
        for (int i = 0; i < slots.Length; i++)
        {
            bool on = (mask & (1 << i)) != 0;
            if (slots[i].Root.gameObject.activeSelf != on) slots[i].Root.gameObject.SetActive(on);
            if (on) slots[i].Root.anchoredPosition = new Vector2(ToolsBarRules.Left(mask, i), 0f);
        }
        back.SetActive(mask != 0);
        bar.sizeDelta = new Vector2(Mathf.Max(ToolsBarRules.Height, ToolsBarRules.Width(mask)), ToolsBarRules.Height); // never empty: the plate hangs on it, too
    }

    /// <summary>The key in a button's corner ("" for none).</summary>
    public void SetKey(ToolSlot slot, string key)
    {
        Slot s = slots[(int)slot];
        if (s.KeyShown == key) return;
        s.KeyShown = key;
        s.Key.text = key;
    }

    /// <summary>What a button shows now.</summary>
    public void Set(ToolSlot slot, in Look look)
    {
        Slot s = slots[(int)slot];
        Look was = s.Shown;
        s.Shown = look;
        if (s.Painted && look.Active && !was.Active) Juice.Punch(s.Root, 0.16f);
        if (!s.Painted || was.Active != look.Active || was.On != look.On || was.Dim != look.Dim) Paint(s);
        if (!s.Painted || was.Count != look.Count) s.Count.text = look.Count > 1 ? "x" + look.Count : "";
        if (!s.Painted || was.Tag != look.Tag) s.Tag.text = look.Tag ?? "";
        s.Painted = true;
        bool sweeping = look.Sweep > 0.005f;
        if (s.Sweep.enabled != sweeping) s.Sweep.enabled = sweeping;
        if (sweeping && s.Sweep.fillAmount != look.Sweep) s.Sweep.fillAmount = look.Sweep;
        bool hot = look.Heat >= ToolsBarRules.HeatShown;
        if (s.Heat.enabled != hot) s.Heat.enabled = hot;
        if (!hot || Mathf.Abs(s.Heat.rectTransform.anchorMax.x - look.Heat) < 0.004f) return; // a fifth of a pixel
        s.Heat.rectTransform.Anchors(new Vector2(0f, 0f), new Vector2(Mathf.Clamp01(look.Heat), 0f), new Vector2(3f, 2f), new Vector2(-3f, 5f));
        StripLevel level = HudStripRules.HeatLevel(look.Heat);
        s.Heat.color = level == StripLevel.Bad ? Ui.Bad : level == StripLevel.Warn ? Ui.Amber : new Color(0.75f, 0.62f, 0.4f, 0.8f);
    }

    static void Paint(Slot s)
    {
        Look k = s.Shown;
        Color fill = k.Active ? new Color(0.08f, 0.26f, 0.34f, 1f) : new Color(0.06f, 0.1f, 0.14f, 0.95f);
        if (s.Hovered) fill = new Color(fill.r + 0.07f, fill.g + 0.1f, fill.b + 0.12f, 1f);
        s.Back.color = fill;
        if (s.Edge != null) s.Edge.color = k.Active ? Ui.Accent : new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, k.On ? 0.5f : 0.16f);
        s.Glow.enabled = k.Active;
        s.Icon.color = k.Dim ? new Color(0.6f, 0.68f, 0.74f, 0.35f) : k.Active ? Color.white : k.On ? Ui.Text : Ui.Dim;
    }

    /// <summary>The plate of the tool in hand: its name, what the mouse does, and its status. Null title: none.</summary>
    public void SetPlate(string title, string use, string status)
    {
        bool on = title != null;
        if (plate.gameObject.activeSelf != on) plate.gameObject.SetActive(on);
        if (!on) return;
        PutBeside(plate, 0f);
        if (title != titleShown) { titleShown = title; plateTitle.text = title; }
        if (use != useShown) { useShown = use; plateUse.text = use; }
        if (status != statusShown) { statusShown = status; plateStatus.text = status; }
    }

    /// <summary>The tooltip over the hovered button (it covers the plate). Null: none.</summary>
    public void Tip(string text)
    {
        bool on = text != null && Hovered >= 0;
        if (tip.gameObject.activeSelf != on) tip.gameObject.SetActive(on);
        if (!on) return;
        if (text != tipShown)
        {
            tipShown = text;
            tipText.text = text;
            Vector2 size = tipText.GetPreferredValues(text, 2000f, 2000f);
            tip.sizeDelta = new Vector2(size.x + 26f, size.y + 16f);
        }
        PutBeside(tip, ToolsBarRules.Left(mask, Hovered) + ToolsBarRules.Button * 0.5f - bar.rect.width * 0.5f);
    }

    /// <summary>Puts a piece on the bar's side that faces the middle of the screen, X from the bar's middle.</summary>
    void PutBeside(RectTransform piece, float x)
    {
        bar.GetWorldCorners(corners); // an overlay canvas: screen pixels
        plateAbove = ToolsBarRules.PlateAbove((corners[0].y + corners[1].y) * 0.5f, Screen.height);
        var side = new Vector2(0.5f, plateAbove ? 1f : 0f);
        var pivot = new Vector2(0.5f, plateAbove ? 0f : 1f);
        var at = new Vector2(x, plateAbove ? PlateGap : -PlateGap);
        if (piece.anchorMin != side) piece.anchorMin = piece.anchorMax = side;
        if (piece.pivot != pivot) piece.pivot = pivot;
        if (piece.anchoredPosition != at) piece.anchoredPosition = at;
    }

    // ------------------------------------------------------------------ the pointer

    void Hover(int index, bool on)
    {
        Slot s = slots[index];
        if (s == null || s.Hovered == on || s.Back == null || tip == null) return; // (still being built, or gone with the HUD)
        s.Hovered = on;
        if (on) Hovered = index; else if (Hovered == index) { Hovered = -1; Tip(null); }
        Paint(s);
    }

    /// <summary>A button's pointer events. Not a uGUI Button: a clicked one stays selected, and Space or Enter would press it again.</summary>
    sealed class SlotPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public ToolsBar bar;
        public int index;
        public void OnPointerEnter(PointerEventData e) => bar.Hover(index, true);
        public void OnPointerExit(PointerEventData e) => bar.Hover(index, false);
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || HudArranger.Arranging) return;
            UiSkin.Click();
            bar.Clicked?.Invoke((ToolSlot)index);
        }
        void OnDisable() { if (bar != null) bar.Hover(index, false); }
    }
}
