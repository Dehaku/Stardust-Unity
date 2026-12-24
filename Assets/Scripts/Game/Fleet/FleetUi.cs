using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu's widgets, made in code in the HUD's look (dark translucent panels, cyan accent, TextMeshPro), with the Shift kit's font and
/// cut-corner frames on buttons, fields and tick boxes when the UI skin is there (UiSkin). Newer windows use Ui.
/// </summary>
public static class FleetUi
{
    public static readonly Color Accent = new Color(0.5f, 0.89f, 1f);
    public static readonly Color Dim = new Color(0.55f, 0.65f, 0.72f);
    // Opaque: the project blends in linear colour, where 8% see-through shows text behind at about a third of its brightness.
    public static readonly Color PanelColor = new Color(0.03f, 0.06f, 0.09f, 1f);
    public static readonly Color FieldColor = new Color(0.12f, 0.2f, 0.27f, 1f);
    public static readonly Color HoverColor = new Color(0.2f, 0.34f, 0.44f, 1f);

    public static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, Vector2? pivot = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.pivot = pivot ?? new Vector2(0f, 1f);
        rt.anchoredPosition = position; rt.sizeDelta = size;
        return rt;
    }

    /// <summary>A rect anchored top left at a position (down is negative y).</summary>
    public static RectTransform At(string name, Transform parent, Vector2 position, Vector2 size) => Rect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);

    public static Image Box(RectTransform rt, Color color, bool raycast)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    public static TMP_Text Label(string name, Transform parent, string text, float size, Color color, Vector2 position, Vector2 box, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, FontStyles style = FontStyles.Normal)
    {
        RectTransform rt = At(name, parent, position, box);
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        Skin(tmp, ref style);
        tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.alignment = align; tmp.fontStyle = style;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        return tmp;
    }

    public static Button MakeButton(string name, Transform parent, string text, Vector2 position, Vector2 size, out TMP_Text label, float fontSize = 22f)
    {
        RectTransform rt = At(name, parent, position, size);
        Image image = Box(rt, FieldColor, true);
        Frame(image);
        var button = rt.gameObject.AddComponent<Ui.GreyButton>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f); colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        button.colors = colors;
        label = Label("Text", rt, text, fontSize, Color.white, Vector2.zero, Vector2.zero);
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(10f, 0f); label.rectTransform.offsetMax = new Vector2(-10f, 0f);
        return button;
    }

    /// <summary>A tick box with its label to the right (a dark square with a bright tick).</summary>
    public static Toggle MakeToggle(string name, Transform parent, string text, Vector2 position, Vector2 size, float fontSize = 20f)
    {
        RectTransform rt = At(name, parent, position, size);
        RectTransform boxRect = Rect("Box", rt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(26f, 26f), new Vector2(0f, 0.5f));
        Image box = Box(boxRect, FieldColor, true);
        Frame(box);
        RectTransform tickRect = Rect("Tick", boxRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        tickRect.offsetMin = new Vector2(5f, 5f); tickRect.offsetMax = new Vector2(-5f, -5f);
        Image tick = Box(tickRect, Accent, false);
        TMP_Text label = Label("Label", rt, text, fontSize, Dim, new Vector2(34f, 0f), new Vector2(size.x - 34f, size.y));
        label.raycastTarget = true;
        var toggle = rt.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = box;
        toggle.graphic = tick;
        toggle.isOn = true;
        return toggle;
    }

    public static TMP_InputField MakeInput(string name, Transform parent, Vector2 position, Vector2 size, string placeholder, TMP_InputField.ContentType type = TMP_InputField.ContentType.Standard, float fontSize = 22f)
    {
        RectTransform rt = At(name, parent, position, size);
        Image image = Box(rt, FieldColor, true);
        Frame(image);
        RectTransform area = Rect("Text Area", rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        area.offsetMin = new Vector2(8f, 2f); area.offsetMax = new Vector2(-8f, -2f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = StretchText("Text", area, "", fontSize, Color.white);
        TMP_Text hint = StretchText("Placeholder", area, placeholder, fontSize, new Color(1f, 1f, 1f, 0.35f));
        var input = rt.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = image;
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = hint;
        input.contentType = type;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.selectionColor = new Color(0.5f, 0.89f, 1f, 0.35f);
        input.caretColor = Color.white;
        input.customCaretColor = true;
        return input;
    }

    static TMP_Text StretchText(string name, Transform parent, string text, float size, Color color)
    {
        RectTransform rt = Rect(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        FontStyles style = FontStyles.Normal;
        Skin(tmp, ref style);
        tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }

    /// <summary>The skin's font (its bold weight for bold text, which then needs no faked bold).</summary>
    static void Skin(TMP_Text tmp, ref FontStyles style)
    {
        bool bold = (style & FontStyles.Bold) != 0;
        TMP_FontAsset font = UiSkin.Font(bold ? UiWeight.Bold : UiWeight.SemiBold);
        if (font == null) return;
        tmp.font = font;
        if (bold) style &= ~FontStyles.Bold;
    }

    /// <summary>The skin's small cut-corner frame on a button, field or tick box.</summary>
    static void Frame(Image image)
    {
        UiSkin s = UiSkin.Active;
        if (s == null || s.boxFill == null) return;
        image.sprite = s.boxFill;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 1.6f;
    }
}
