using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Looks of a button.</summary>
public enum UiButton { Normal, Primary, Ghost, Chip, ChipOn, Tab, TabOn, Link }

/// <summary>
/// The game's code-built UI kit in the Shift look (UiSkin): frames, text, buttons, chips, fields, switches, bars, scroll lists and grids.
/// Everything is laid out with anchors (the extension methods below), so a window's contents follow its size when the player resizes it.
/// A rect is placed by one of: Stretch (fill the parent, inset), TopLeft / TopRight (a fixed box from a top corner), TopBand (a strip across
/// the top part, inset from the sides), or Anchors (fractions of the parent, for columns).
/// </summary>
public static partial class Ui
{
    public static readonly Color Text = new Color(0.9f, 0.94f, 0.96f);
    public static readonly Color Dim = new Color(0.56f, 0.64f, 0.7f);
    public static readonly Color Faint = new Color(0.38f, 0.46f, 0.52f);
    public static readonly Color Accent = new Color(0.5f, 0.86f, 1f);
    public static readonly Color Good = new Color(0.37f, 0.88f, 0.54f);
    public static readonly Color Amber = new Color(1f, 0.7f, 0.25f);
    public static readonly Color Bad = new Color(1f, 0.42f, 0.36f);
    public static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    // Opaque: the project blends in linear colour, where even 3% see-through lets a bright label behind read clearly.
    public static readonly Color Window = new Color(0.03f, 0.055f, 0.08f, 1f);
    public static readonly Color SectionColor = new Color(0.045f, 0.08f, 0.11f, 0.95f);
    public static readonly Color Card = new Color(0.07f, 0.115f, 0.15f, 1f);
    public static readonly Color CardEdge = new Color(0.15f, 0.23f, 0.29f, 1f);
    public static readonly Color Selected = new Color(0.09f, 0.29f, 0.38f, 1f);
    public static readonly Color FieldColor = new Color(0.05f, 0.09f, 0.125f, 1f);
    public static readonly Color FieldEdge = new Color(0.2f, 0.3f, 0.37f, 1f);
    public static readonly Color ChipColor = new Color(0.1f, 0.16f, 0.2f, 1f);
    public static readonly Color Track = new Color(0.12f, 0.18f, 0.22f, 1f);
    public const string HexDim = "8FA3B3", HexFaint = "61757F", HexGood = "5FE08A", HexAmber = "FFB340", HexBad = "FF6B5B", HexGold = "FFD24D", HexAccent = "80DBFF";
    public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------ rects

    /// <summary>A new rect filling its parent.</summary>
    public static RectTransform Node(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    /// <summary>Fills the parent, inset by Left, Top, Right and Bottom.</summary>
    public static RectTransform Stretch(this RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
        return rt;
    }

    /// <summary>A W x H box whose top left is X right of and Y down from the parent's top left.</summary>
    public static RectTransform TopLeft(this RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    /// <summary>A W x H box whose top right is X left of and Y down from the parent's top right.</summary>
    public static RectTransform TopRight(this RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    /// <summary>A strip H tall, Y down from the parent's top, from Left to Right in from its sides.</summary>
    public static RectTransform TopBand(this RectTransform rt, float left, float right, float y, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, -y - h); rt.offsetMax = new Vector2(-right, -y);
        return rt;
    }

    /// <summary>A strip H tall at the parent's bottom, Y up from it.</summary>
    public static RectTransform BottomBand(this RectTransform rt, float left, float right, float y, float h)
    {
        rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, y); rt.offsetMax = new Vector2(-right, y + h);
        return rt;
    }

    /// <summary>Between fractions of the parent (Min and Max, 0 to 1), then inset by the offsets (OffsetMin added, OffsetMax added).</summary>
    public static RectTransform Anchors(this RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin = default, Vector2 offsetMax = default)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        return rt;
    }

    /// <summary>Sets a fixed height for a list row (the list's layout reads it).</summary>
    public static RectTransform Height(this RectTransform rt, float h)
    {
        if (!rt.TryGetComponent(out LayoutElement le)) le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = h; le.minHeight = h;
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, h);
        return rt;
    }

    // ------------------------------------------------------------------ frames

    static Image Image(RectTransform rt, Color color, Sprite sprite, bool raycast, float corner = 1f)
    {
        if (!rt.TryGetComponent(out Image image)) image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        if (sprite != null)
        {
            image.sprite = sprite;
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.05f, corner);
            image.fillCenter = true;
        }
        return image;
    }

    /// <summary>A plain coloured rect.</summary>
    public static Image Flat(RectTransform rt, Color color, bool raycast = false) => Image(rt, color, null, raycast);

    /// <summary>A card: a cut-corner fill with a thin outline (Edge's alpha 0: none). Corner scales the cut.</summary>
    public static Image Frame(RectTransform rt, Color fill, Color edge, bool raycast = false, float corner = 1f)
    {
        UiSkin s = UiSkin.Active;
        Image back = Image(rt, fill, s != null ? s.boxFill : null, raycast, corner);
        if (edge.a > 0f && s != null && s.boxEdge != null)
        {
            RectTransform line = Node("Edge", rt);
            Image(line, edge, s.boxEdge, false, corner);
        }
        return back;
    }

    /// <summary>The outline image of a Frame (to recolour it), or null.</summary>
    public static Image EdgeOf(RectTransform rt)
    {
        Transform e = rt.Find("Edge");
        return e != null ? e.GetComponent<Image>() : null;
    }

    /// <summary>
    /// The one way to make a window: the window's back (WindowBack) on a rect already placed and sized, and a title bar the player drags it by. It stays on
    /// the screen, its place is remembered in the HUD layout under Name (unique, never renamed), a double-click on the bar puts it back, and the pointer
    /// over it never fires a tool (WindowFrame.Over). Returns the title bar, TitleHeight tall: put the title, tabs and close button on it, or over it. Give
    /// MinSize when the contents follow the window's size (anchors), and its edges resize it too. Code that places the window anew uses HudArranger.SetHome.
    /// </summary>
    public static RectTransform MakeWindow(RectTransform rt, string name, float titleHeight, Vector2 minSize = default)
    {
        WindowBack(rt);
        return WindowFrame.Movable(rt, name, titleHeight, minSize);
    }

    /// <summary>A window's background: the big cut-corner fill, a glowing outline, and a soft glow along the top. A window is made with MakeWindow, not with this
    /// (this alone is for full-screen pages and notices that take no clicks).</summary>
    public static void WindowBack(RectTransform rt)
    {
        UiSkin s = UiSkin.Active;
        RectTransform shadow = Node("Shadow", rt).Stretch(-22f, -22f, -22f, -22f);
        if (s != null && s.shadow != null) Image(shadow, new Color(0f, 0f, 0f, 0.6f), s.shadow, false);
        else UnityEngine.Object.Destroy(shadow.gameObject);
        Image(rt, Window, s != null ? s.windowFill : null, true, 0.75f);
        if (s != null && s.gradientTop != null)
        {
            // The glow is clipped to the window's own cut-corner shape, just inside its outline, so its corners never show past the frame.
            RectTransform clip = Node("Top glow", rt).Stretch(5f, 5f, 5f, 5f);
            Image(clip, Color.white, s.windowFill, false, 0.75f); // the mask's shape (no fill sprite: the plain rect)
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            RectTransform top = Node("Glow", clip).TopBand(0f, 0f, 0f, 66f);
            Image glow = Image(top, new Color(Accent.r, Accent.g, Accent.b, 0.07f), null, false);
            glow.sprite = s.gradientTop; glow.type = UnityEngine.UI.Image.Type.Simple;
        }
        if (s != null && s.windowEdge != null) Image(Node("Edge", rt), new Color(Accent.r, Accent.g, Accent.b, 0.55f), s.windowEdge, false, 0.75f);
    }

    /// <summary>A section of a window: a panel with a bright line along its top and a header (Title in capitals, then a dim note). Returns the body, below the header.</summary>
    public static RectTransform Section(RectTransform rt, string title, string note, float headerHeight = 40f)
    {
        Frame(rt, SectionColor, new Color(1f, 1f, 1f, 0.05f), true, 0.6f);
        Flat(Node("Top line", rt).TopBand(0f, 0f, 0f, 2f), new Color(Accent.r, Accent.g, Accent.b, 0.85f));
        if (!string.IsNullOrEmpty(title))
        {
            TMP_Text h = Label(rt, "<b>" + title + "</b>  <size=80%><color=#" + HexDim + ">" + note + "</color></size>", 19f, Accent, UiWeight.SemiBold);
            h.characterSpacing = 4f;
            h.rectTransform.TopBand(16f, 16f, 8f, 28f);
        }
        return Node("Body", rt).Stretch(0f, string.IsNullOrEmpty(title) ? 10f : headerHeight, 0f, 0f);
    }

    /// <summary>A thin dividing line across the parent at Y.</summary>
    public static void Divider(RectTransform parent, float y, float inset = 12f) =>
        Flat(Node("Divider", parent).TopBand(inset, inset, y, 1f), new Color(1f, 1f, 1f, 0.08f));

    // ------------------------------------------------------------------ text

    /// <summary>A label filling a new rect in Parent (place it with the rect helpers). Rich text, one line, an ellipsis when it doesn't fit.</summary>
    public static TMP_Text Label(Transform parent, string text, float size, Color color, UiWeight weight = UiWeight.Medium,
                                 TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        RectTransform rt = Node("Text", parent);
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = UiSkin.Font(weight);
        if (font != null) tmp.font = font;
        else if (weight >= UiWeight.SemiBold) tmp.fontStyle = FontStyles.Bold;
        tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.alignment = align;
        tmp.raycastTarget = false;
        tmp.richText = true;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        return tmp;
    }

    /// <summary>A label that wraps onto more lines (top aligned).</summary>
    public static TMP_Text Para(Transform parent, string text, float size, Color color, UiWeight weight = UiWeight.Medium)
    {
        TMP_Text t = Label(parent, text, size, color, weight, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    /// <summary>A number as the UI shows it: whole above 100 or when whole, else one decimal.</summary>
    public static string Num(float v) =>
        Mathf.Abs(v) >= 100f || Mathf.Approximately(v, Mathf.Round(v)) ? v.ToString("#,0", Culture) : v.ToString("0.#", Culture);

    public static string Colored(string text, string hex) => "<color=#" + hex + ">" + text + "</color>";

    // ------------------------------------------------------------------ buttons

    /// <summary>
    /// A Button that looks greyed out as a whole (back, outline, label and anything else on it) while it can't be used, whoever sets `interactable` and
    /// whatever its Style. The dimming is a CanvasGroup's, added the first time it is needed, so it never touches the colours Style gives.
    /// </summary>
    public sealed class GreyButton : Button
    {
        /// <summary>Low, as the project blends in linear colour: white at 0.3 still reads as a middle grey.</summary>
        const float GreyAlpha = 0.3f;
        CanvasGroup group;

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            bool grey = state == SelectionState.Disabled;
            if (group == null)
            {
                if (!grey) return;
                if (!TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
            }
            group.alpha = grey ? GreyAlpha : 1f;
        }
    }

    /// <summary>A button with a label (place it with the rect helpers).</summary>
    public static Button Button(Transform parent, string label, UiButton style, Action click, float size = 19f)
    {
        RectTransform rt = Node("Button " + label, parent);
        Image back = Frame(rt, Color.white, Color.white, true, style == UiButton.Chip || style == UiButton.ChipOn ? 0.6f : 0.8f);
        var b = rt.gameObject.AddComponent<GreyButton>();
        b.targetGraphic = back;
        ColorBlock colors = b.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f); colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        colors.selectedColor = Color.white; colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 1f); colors.colorMultiplier = 1.5f;
        b.colors = colors;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        rt.gameObject.AddComponent<JuiceButton>();
        TMP_Text text = Label(rt, label, size, Text, UiWeight.SemiBold, TextAlignmentOptions.Midline);
        text.rectTransform.Stretch(8f, 0f, 8f, 0f);
        text.overflowMode = TextOverflowModes.Ellipsis;
        if (click != null) b.onClick.AddListener(() => { UiSkin.Click(); click(); });
        Style(b, style);
        return b;
    }

    /// <summary>The label of a Button.</summary>
    public static TMP_Text LabelOf(Button b) => b.GetComponentInChildren<TMP_Text>(true);

    /// <summary>Gives a button a look (to show a choice as picked, say).</summary>
    public static void Style(Button b, UiButton style)
    {
        var back = (Image)b.targetGraphic;
        Image edge = EdgeOf((RectTransform)b.transform);
        TMP_Text text = LabelOf(b);
        Color fill, line, ink;
        switch (style)
        {
            case UiButton.Primary: fill = new Color(0.08f, 0.26f, 0.34f, 1f); line = Accent; ink = Color.white; break;
            case UiButton.Ghost: fill = new Color(1f, 1f, 1f, 0f); line = new Color(1f, 1f, 1f, 0f); ink = Dim; break;
            case UiButton.Link: fill = new Color(1f, 1f, 1f, 0f); line = new Color(1f, 1f, 1f, 0f); ink = Accent; break;
            case UiButton.Chip: fill = ChipColor; line = new Color(1f, 1f, 1f, 0f); ink = Dim; break;
            case UiButton.ChipOn: fill = new Color(0.12f, 0.36f, 0.46f, 1f); line = new Color(Accent.r, Accent.g, Accent.b, 0.6f); ink = Color.white; break;
            case UiButton.Tab: fill = new Color(0.06f, 0.11f, 0.15f, 0.85f); line = new Color(Accent.r, Accent.g, Accent.b, 0.28f); ink = Dim; break;
            case UiButton.TabOn: fill = new Color(0.08f, 0.24f, 0.32f, 1f); line = Accent; ink = Color.white; break;
            default: fill = new Color(0.08f, 0.14f, 0.18f, 1f); line = FieldEdge; ink = Text; break;
        }
        back.color = fill;
        if (edge != null) edge.color = line;
        if (text != null) text.color = ink;
        // Tabs centre their word on the font's line, not on its own letters, so "Cargo" sits level with "Machines".
        if (text != null && (style == UiButton.Tab || style == UiButton.TabOn)) text.alignment = TextAlignmentOptions.Center;
        Transform under = b.transform.Find("Underline");
        if (style == UiButton.TabOn && under == null) Flat(Node("Underline", b.transform).BottomBand(10f, 10f, 0f, 3f), Accent);
        else if (style != UiButton.TabOn && under != null) UnityEngine.Object.Destroy(under.gameObject);
    }

    /// <summary>
    /// Lays a row of tab buttons along a window's title bar: each as wide as its word plus padding, an even gap between them, all the same
    /// height and standing on the bar's bottom edge (where the window's bar line runs), so they read as tabs. Returns the x after the last.
    /// </summary>
    public static float TabRow(Button[] tabs, float x, float top, float height, float gap = 8f, float padding = 40f, float minWidth = 96f)
    {
        foreach (Button b in tabs)
        {
            if (b == null) continue;
            TMP_Text label = LabelOf(b);
            float w = Mathf.Max(minWidth, (label != null ? label.GetPreferredValues(label.text, 2000f, height).x : 80f) + padding);
            ((RectTransform)b.transform).TopLeft(x, top, w, height);
            x += w + gap;
        }
        return x;
    }

    /// <summary>A row of joined buttons, one of them picked (Manual | Auto). Returns its rect; place it with the rect helpers.</summary>
    public static RectTransform Segment(Transform parent, string[] names, int picked, Action<int> pick, float size = 16f)
    {
        RectTransform rt = Node("Segment", parent);
        Frame(rt, FieldColor, FieldEdge, false, 0.6f);
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            Button b = Button(rt, names[i], i == picked ? UiButton.ChipOn : UiButton.Ghost, () => { if (index != picked) pick(index); }, size);
            ((RectTransform)b.transform).Anchors(new Vector2((float)i / names.Length, 0f), new Vector2((float)(i + 1) / names.Length, 1f), new Vector2(2f, 2f), new Vector2(-2f, -2f));
        }
        return rt;
    }

    // ------------------------------------------------------------------ fields

    /// <summary>A text field (place it with the rect helpers).</summary>
    public static TMP_InputField Field(Transform parent, string placeholder, TMP_InputField.ContentType type = TMP_InputField.ContentType.Standard,
                                       float size = 19f, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        RectTransform rt = Node("Field", parent);
        Image back = Frame(rt, FieldColor, FieldEdge, true, 0.6f);
        RectTransform area = Node("Text Area", rt).Stretch(8f, 2f, 8f, 2f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = Label(area, "", size, Color.white, UiWeight.SemiBold, align);
        text.overflowMode = TextOverflowModes.Overflow;
        TMP_Text hint = Label(area, placeholder, size, new Color(1f, 1f, 1f, 0.3f), UiWeight.Medium, align);
        var input = rt.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = back;
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = hint;
        input.contentType = type;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.35f);
        input.caretColor = Color.white;
        input.customCaretColor = true;
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = input.colors;
        colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.selectedColor = new Color(1.4f, 1.4f, 1.4f); colors.colorMultiplier = 1.5f;
        input.colors = colors;
        return input;
    }

    /// <summary>A search field (Field) with a faint X at its end that empties it; the X shows only while the field holds text.</summary>
    public static TMP_InputField Search(Transform parent, string placeholder, float size = 19f) => Clearable(Field(parent, placeholder, TMP_InputField.ContentType.Standard, size));

    /// <summary>The X every window closes with, in the top right corner of its title bar.</summary>
    public static Button CloseButton(Transform bar, Action close, float right = 14f, float top = 12f)
    {
        Sprite icon = UiSkin.Active != null ? UiSkin.Active.iconClose : null;
        Button b = Button(bar, icon != null ? "" : "X", UiButton.Ghost, close);
        ((RectTransform)b.transform).TopRight(right, top, 36f, 36f);
        if (icon == null) return b;
        Image image = Flat(Node("Icon", b.transform).Stretch(9f, 9f, 9f, 9f), Dim);
        image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false;
        return b;
    }

    /// <summary>Gives a text field a faint X at its end that empties it (shown only while it holds text). The text area makes room for it.</summary>
    public static TMP_InputField Clearable(TMP_InputField f)
    {
        if (f == null) return f;
        if (f.textViewport != null) f.textViewport.offsetMax = new Vector2(f.textViewport.offsetMax.x - 26f, f.textViewport.offsetMax.y);
        RectTransform x = Node("Clear", f.transform);
        x.anchorMin = new Vector2(1f, 0f); x.anchorMax = new Vector2(1f, 1f); x.pivot = new Vector2(1f, 0.5f);
        x.offsetMin = new Vector2(-30f, 0f); x.offsetMax = new Vector2(-2f, 0f);
        var hit = x.gameObject.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0f);
        Color faint = new Color(1f, 1f, 1f, 0.35f);
        Sprite icon = UiSkin.Active != null ? UiSkin.Active.iconClose : null;
        Graphic mark;
        if (icon != null)
        {
            RectTransform rt = Node("Icon", x);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(12f, 12f);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false; image.color = faint;
            mark = image;
        }
        else
        {
            TMP_Text t = Label(x, "x", 18f, faint, UiWeight.SemiBold, TextAlignmentOptions.Midline);
            t.rectTransform.Stretch();
            t.raycastTarget = false;
            mark = t;
        }
        var button = x.gameObject.AddComponent<Button>();
        button.targetGraphic = mark;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(2f, 2f, 2f); colors.pressedColor = new Color(1.5f, 1.5f, 1.5f);
        colors.colorMultiplier = 2f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { f.text = ""; UiSkin.Click(); });
        x.gameObject.SetActive(!string.IsNullOrEmpty(f.text));
        f.onValueChanged.AddListener(s => x.gameObject.SetActive(!string.IsNullOrEmpty(s)));
        return f;
    }

    /// <summary>A number field: Set gets the typed number (0 to Max) when the player finishes typing.</summary>
    public static TMP_InputField Number(Transform parent, Action<float> set, float max, float size = 19f)
    {
        TMP_InputField f = Field(parent, "0", TMP_InputField.ContentType.DecimalNumber, size, TextAlignmentOptions.Midline);
        f.onEndEdit.AddListener(text =>
        {
            if (float.TryParse(text, NumberStyles.Float, Culture, out float v) && !float.IsNaN(v) && !float.IsInfinity(v)) set(Mathf.Clamp(v, 0f, max));
        });
        return f;
    }

    /// <summary>Shows a number in a field, unless the player is typing in it.</summary>
    public static void SetNumber(TMP_InputField f, float value)
    {
        if (f == null || f.isFocused) return;
        string text = Num(value).Replace(",", "");
        if (f.text != text) f.SetTextWithoutNotify(text);
    }

    /// <summary>A tick box (22 x 22; place it with the rect helpers).</summary>
    public static Toggle Check(Transform parent, bool on, Action<bool> changed)
    {
        RectTransform rt = Node("Check", parent);
        Image back = Frame(rt, FieldColor, FieldEdge, true, 0.5f);
        RectTransform tickRect = Node("Tick", rt).Stretch(5f, 5f, 5f, 5f);
        Image tick = Frame(tickRect, Accent, new Color(0f, 0f, 0f, 0f), false, 0.3f);
        var t = rt.gameObject.AddComponent<Toggle>();
        t.targetGraphic = back; t.graphic = tick;
        t.navigation = new Navigation { mode = Navigation.Mode.None };
        t.SetIsOnWithoutNotify(on);
        tick.canvasRenderer.SetAlpha(on ? 1f : 0f);
        if (changed != null) t.onValueChanged.AddListener(v => { UiSkin.Click(); changed(v); });
        return t;
    }

    /// <summary>An on / off switch: a pill with a knob (44 x 22; place it with the rect helpers).</summary>
    public static Toggle Switch(Transform parent, bool on, Action<bool> changed)
    {
        UiSkin s = UiSkin.Active;
        RectTransform rt = Node("Switch", parent);
        Image back = Image(rt, Track, s != null ? s.pillFill : null, true, 0.2f);
        RectTransform knob = Node("Knob", rt);
        knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
        knob.pivot = new Vector2(0.5f, 0.5f);
        knob.sizeDelta = new Vector2(16f, 16f);
        Image k = Image(knob, Dim, s != null ? s.circle : null, false);
        k.type = UnityEngine.UI.Image.Type.Simple;
        var t = rt.gameObject.AddComponent<Toggle>();
        t.targetGraphic = back;
        t.navigation = new Navigation { mode = Navigation.Mode.None };
        void Show(bool v)
        {
            knob.anchorMin = knob.anchorMax = new Vector2(v ? 1f : 0f, 0.5f);
            knob.anchoredPosition = new Vector2(v ? -11f : 11f, 0f);
            k.color = v ? Color.white : Dim;
            back.color = v ? new Color(0.15f, 0.52f, 0.66f, 1f) : Track;
        }
        t.SetIsOnWithoutNotify(on);
        Show(on);
        t.onValueChanged.AddListener(v => { Show(v); UiSkin.Click(); changed?.Invoke(v); });
        return t;
    }

    /// <summary>Shows a switch's state without telling anyone (it follows the game).</summary>
    public static void SetSwitch(Toggle t, bool on)
    {
        if (t.isOn == on) return;
        t.SetIsOnWithoutNotify(on);
        Transform knob = t.transform.Find("Knob");
        if (knob == null) { Graphic g = t.graphic; if (g != null) g.canvasRenderer.SetAlpha(on ? 1f : 0f); return; }
        var k = (RectTransform)knob;
        k.anchorMin = k.anchorMax = new Vector2(on ? 1f : 0f, 0.5f);
        k.anchoredPosition = new Vector2(on ? -11f : 11f, 0f);
        knob.GetComponent<Image>().color = on ? Color.white : Dim;
        ((Image)t.targetGraphic).color = on ? new Color(0.15f, 0.52f, 0.66f, 1f) : Track;
    }

    // ------------------------------------------------------------------ lists

    /// <summary>
    /// Makes View (placed already) a vertical scroll list, with a slim scroll bar when the rows overflow; rows go in the content it returns
    /// (each with a Height). The mouse wheel scrolls it.
    /// </summary>
    public static RectTransform Scroll(RectTransform view, float spacing = 6f, float pad = 0f)
    {
        RectTransform viewport = Node("Viewport", view).Stretch(0f, 0f, 10f, 0f);
        Flat(viewport, new Color(0f, 0f, 0f, 0f), true); // takes the wheel between rows
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Node("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;
        scroll.verticalScrollbar = ScrollBar(view);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        return content;
    }

    /// <summary>Like Scroll, the rows a grid of cards: as many columns of at least MinWidth as fit, each Height tall.</summary>
    public static RectTransform ScrollGrid(RectTransform view, float minWidth, float height, float spacing = 8f)
    {
        RectTransform content = Scroll(view, spacing);
        UnityEngine.Object.DestroyImmediate(content.GetComponent<VerticalLayoutGroup>());
        var grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.spacing = new Vector2(spacing, spacing);
        grid.cellSize = new Vector2(minWidth, height);
        var fit = view.gameObject.AddComponent<FitGrid>();
        fit.grid = grid; fit.minWidth = minWidth; fit.view = (RectTransform)content.parent;
        return content;
    }

    static Scrollbar ScrollBar(RectTransform view)
    {
        RectTransform track = Node("Scroll bar", view);
        track.anchorMin = new Vector2(1f, 0f); track.anchorMax = new Vector2(1f, 1f); track.pivot = new Vector2(1f, 0.5f);
        track.offsetMin = new Vector2(-5f, 2f); track.offsetMax = new Vector2(0f, -2f);
        Flat(track, new Color(1f, 1f, 1f, 0.04f), true);
        RectTransform area = Node("Area", track);
        RectTransform handle = Node("Handle", area);
        Image h = Flat(handle, new Color(Accent.r, Accent.g, Accent.b, 0.45f), true);
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle; bar.targetGraphic = h; bar.direction = Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        return bar;
    }

    /// <summary>Keeps a grid's cards as wide as the view allows: as many columns of at least MinWidth as fit, sharing the width.</summary>
    public sealed class FitGrid : MonoBehaviour
    {
        public GridLayoutGroup grid;
        public RectTransform view;
        public float minWidth;
        float lastWidth = -1f;

        void LateUpdate()
        {
            if (grid == null || view == null) return;
            float w = view.rect.width;
            if (Mathf.Approximately(w, lastWidth)) return;
            lastWidth = w;
            float gap = grid.spacing.x;
            int columns = Mathf.Max(1, Mathf.FloorToInt((w + gap) / (minWidth + gap)));
            grid.cellSize = new Vector2(Mathf.Floor((w - gap * (columns - 1)) / columns), grid.cellSize.y);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
        }
    }

    /// <summary>A row for a Scroll list, H tall (place its contents with the rect helpers; it stretches across the list).</summary>
    public static RectTransform Row(RectTransform list, float h, Color fill, Color edge)
    {
        RectTransform row = Node("Row", list);
        row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(1f, 1f); row.pivot = new Vector2(0.5f, 1f);
        row.Height(h);
        if (fill.a > 0f || edge.a > 0f) Frame(row, fill, edge, false, 0.6f);
        return row;
    }

    /// <summary>A dim note as a list row.</summary>
    public static TMP_Text Note(RectTransform list, string text, float h = 46f)
    {
        RectTransform row = Row(list, h, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        TMP_Text t = Para(row, text, 17f, Dim);
        t.rectTransform.Stretch(4f, 6f, 4f, 0f);
        return t;
    }

    // ------------------------------------------------------------------ pieces

    /// <summary>A small square of a colour (a matter's chip).</summary>
    public static Image Swatch(Transform parent, Color color, float size = 12f)
    {
        RectTransform rt = Node("Swatch", parent);
        rt.sizeDelta = new Vector2(size, size);
        return Frame(rt, color, new Color(0f, 0f, 0f, 0f), false, 0.25f);
    }

    static readonly Dictionary<Color32, Sprite> cubes = new Dictionary<Color32, Sprite>();

    /// <summary>A little block in a colour (drawn in code: three shaded faces), for a machine or a part.</summary>
    public static Image Cube(Transform parent, Color color)
    {
        RectTransform rt = Node("Cube", parent);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = CubeSprite(color);
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    static Sprite CubeSprite(Color color)
    {
        var key = (Color32)color;
        if (cubes.TryGetValue(key, out Sprite s) && s != null) return s;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        Color top = Color.Lerp(color, Color.white, 0.35f), left = color, right = Color.Lerp(color, Color.black, 0.3f);
        var c = new Vector2(32f, 32f);
        const float r = 28f; // the hexagon's corner distance
        float h = r * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Supersample 3 x 3 for smooth edges.
                Color sum = Color.clear;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                    {
                        float px2 = x + (sx + 0.5f) / 3f - c.x, py2 = y + (sy + 0.5f) / 3f - c.y;
                        float ax = Mathf.Abs(px2) / (r * 0.866f);
                        if (ax > 1f) continue;
                        // Hexagon (pointy top): |y| + 0.5 * |x| / cos30... inside when |py| <= r - h * ax
                        if (Mathf.Abs(py2) > r - h * ax) continue;
                        // Top face: above the two lines from the centre to the side corners.
                        Color face = py2 > h * ax ? top : (px2 < 0f ? left : right);
                        sum += face;
                    }
                sum /= 9f;
                px[y * n + x] = sum;
            }
        tex.SetPixels32(px);
        tex.Apply();
        s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        s.hideFlags = HideFlags.DontSave;
        cubes[key] = s;
        return s;
    }

    /// <summary>
    /// A stock bar: a track with a fill, and for limits, a band between two ticks with their numbers under them. Show updates it.
    /// </summary>
    public sealed class Bar
    {
        public RectTransform Track;
        Image fill;
        RectTransform lo, hi, band;
        TMP_Text loText, hiText;
        readonly bool marks;

        public Bar(Transform parent, bool marks, bool numbers, float thickness = 8f)
        {
            this.marks = marks;
            Track = Node("Bar", parent);
            Frame(Track, Track_, new Color(0f, 0f, 0f, 0f), false, 0.2f);
            band = Node("Band", Track);
            band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(0f, 1f); band.pivot = new Vector2(0f, 0.5f);
            Flat(band, new Color(Accent.r, Accent.g, Accent.b, 0.16f));
            RectTransform f = Node("Fill", Track);
            fill = Frame(f, Good, new Color(0f, 0f, 0f, 0f), false, 0.2f);
            f.anchorMin = Vector2.zero; f.anchorMax = new Vector2(0f, 1f); f.offsetMin = f.offsetMax = Vector2.zero;
            lo = Tick("Min"); hi = Tick("Max");
            if (numbers)
            {
                loText = Label(lo, "", 14f, Accent, UiWeight.SemiBold, TextAlignmentOptions.Top);
                loText.rectTransform.anchorMin = loText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                loText.rectTransform.pivot = new Vector2(0.5f, 1f);
                loText.rectTransform.sizeDelta = new Vector2(60f, 18f); loText.rectTransform.anchoredPosition = new Vector2(0f, -1f);
                hiText = Label(hi, "", 14f, Accent, UiWeight.SemiBold, TextAlignmentOptions.Top);
                hiText.rectTransform.anchorMin = hiText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                hiText.rectTransform.pivot = new Vector2(0.5f, 1f);
                hiText.rectTransform.sizeDelta = new Vector2(60f, 18f); hiText.rectTransform.anchoredPosition = new Vector2(0f, -1f);
                loText.overflowMode = hiText.overflowMode = TextOverflowModes.Overflow;
            }
            lo.gameObject.SetActive(marks); hi.gameObject.SetActive(marks); band.gameObject.SetActive(marks);
        }

        static readonly Color Track_ = new Color(0.12f, 0.18f, 0.22f, 1f);

        RectTransform Tick(string name)
        {
            RectTransform t = Node(name, Track);
            t.anchorMin = t.anchorMax = new Vector2(0f, 0.5f);
            t.pivot = new Vector2(0.5f, 0.5f);
            t.sizeDelta = new Vector2(2f, 18f);
            Flat(t, Accent);
            return t;
        }

        /// <summary>Value against limits Lo and Hi; the bar spans Top (by default a little past Hi). Below Lo the fill is amber.</summary>
        public void Show(float value, float lo, float hi, float top = -1f, Color? color = null)
        {
            if (top <= 0f) top = Mathf.Max(hi * 1.15f, value, 1f);
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(value / top), 1f);
            fill.color = color ?? (!marks || value >= lo ? Good : Amber);
            if (!marks) return;
            float a = Mathf.Clamp01(lo / top), b = Mathf.Clamp01(hi / top);
            this.lo.anchorMin = this.lo.anchorMax = new Vector2(a, 0.5f);
            this.hi.anchorMin = this.hi.anchorMax = new Vector2(b, 0.5f);
            band.anchorMin = new Vector2(a, 0f); band.anchorMax = new Vector2(b, 1f);
            band.offsetMin = band.offsetMax = Vector2.zero;
            if (loText != null) { loText.text = Num(lo); hiText.text = Num(hi); }
        }
    }
}
