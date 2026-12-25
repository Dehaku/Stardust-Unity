using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The look of the HUD's own texts. The scene builder makes them with TextMeshPro's default font; this gives every one the UI's font when the HUD starts (so a new
/// text needs nothing), and puts a card behind the ones that float over space: the prompt at the bottom and the target readout.
/// </summary>
public partial class GameHud
{
    static readonly Color CardFill = new Color(Ui.Window.r, Ui.Window.g, Ui.Window.b, 0.86f);
    static readonly Color CardLine = new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.35f);

    RectTransform promptCard, targetCard;
    Image promptEdge;

    void Restyle()
    {
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true)) UseUiFont(t);

        // Straight on space: a dark rim, so they read against a bright nebula.
        foreach (TMP_Text t in new[] { warning, buildReason, markerLabel, reticleText, removeLabel, hyperText })
        {
            if (t == null) continue;
            t.fontSharedMaterial = Rimmed(t.font);
        }
        if (buildReason != null) { buildReason.fontSize = 26f; buildReason.rectTransform.anchoredPosition = new Vector2(0f, 168f); } // clear of the goals box
        if (hyperText != null) hyperText.fontSize = 28f;

        if (prompt != null && promptSub != null)
        {
            prompt.fontSize = 30f; prompt.characterSpacing = 2f; prompt.alignment = TextAlignmentOptions.Center;
            promptSub.fontSize = 21f; promptSub.color = Ui.Text; promptSub.alignment = TextAlignmentOptions.Center;
            promptCard = CardBehind(prompt.rectTransform, new Vector2(0.5f, 0f), "Prompt card");
            promptCard.anchorMin = promptCard.anchorMax = new Vector2(0.5f, 0f);
            promptEdge = Ui.EdgeOf(promptCard);
            promptCard.gameObject.SetActive(false);
        }
        if (targetText != null)
        {
            targetText.fontSize = 18f;
            targetText.color = Ui.Text;
            targetText.lineSpacing = 6f;
            targetText.textWrappingMode = TextWrappingModes.Normal;
            targetText.rectTransform.sizeDelta = new Vector2(TargetWidth, TargetBoxHeight);
            targetCard = CardBehind(targetText.rectTransform, new Vector2(0f, 1f), "Target card");
            targetCard.gameObject.SetActive(false);
        }
        Reback(buildersPanel);
        if (buildersPanel != null && buildersText != null)
        {
            buildersPanel.sizeDelta = new Vector2(360f, 74f);
            buildersText.rectTransform.Stretch(16f, 11f, 16f, 6f);
            buildersText.fontSize = 18f;
            buildersText.color = Ui.Text;
            buildersText.lineSpacing = 8f;
        }
    }

    static readonly System.Collections.Generic.Dictionary<TMP_FontAsset, Material> rimmed = new System.Collections.Generic.Dictionary<TMP_FontAsset, Material>();

    /// <summary>The font's material with a dark rim, one for all texts of that font (TextMeshPro's own outlineWidth fails on a text that was never shown).</summary>
    static Material Rimmed(TMP_FontAsset font)
    {
        if (rimmed.TryGetValue(font, out Material m) && m != null) return m;
        m = new Material(font.material) { name = font.name + " rimmed", hideFlags = HideFlags.DontSave };
        m.EnableKeyword("OUTLINE_ON");
        m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.16f);
        m.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0, 0, 0, 190));
        return rimmed[font] = m;
    }

    /// <summary>The UI's font on a text made with TextMeshPro's default one (bold becomes the font's own bold).</summary>
    static void UseUiFont(TMP_Text t)
    {
        bool bold = (t.fontStyle & FontStyles.Bold) != 0;
        TMP_FontAsset font = UiSkin.Font(bold ? UiWeight.Bold : UiWeight.SemiBold);
        if (font == null || t.font != TMP_Settings.defaultFontAsset) return; // no skin, or it has its look already
        t.font = font;
        t.fontStyle &= ~FontStyles.Bold;
    }

    /// <summary>A card drawn just behind a text, a sibling of it.</summary>
    static RectTransform CardBehind(RectTransform text, Vector2 pivot, string name)
    {
        RectTransform card = Ui.Node(name, text.parent);
        card.SetSiblingIndex(text.GetSiblingIndex());
        card.anchorMin = text.anchorMin; card.anchorMax = text.anchorMax;
        card.pivot = pivot;
        Ui.Frame(card, CardFill, CardLine, false, 0.6f);
        return card;
    }

    /// <summary>An old see-through panel gets the UI's card (its bright top line stays).</summary>
    static void Reback(RectTransform panel)
    {
        Image back = panel != null ? panel.GetComponent<Image>() : null;
        if (back == null) return;
        back.color = CardFill;
        if (UiSkin.Active == null || UiSkin.Active.boxFill == null) return;
        back.sprite = UiSkin.Active.boxFill;
        back.type = Image.Type.Sliced;
        back.pixelsPerUnitMultiplier = 1f / 0.6f;
    }

    static readonly Regex KeyName = new Regex(@"\[([^\[\]<>]{1,14})\]", RegexOptions.Compiled);

    /// <summary>The [K] key names in a line, in the colour key names have everywhere.</summary>
    static string WithKeys(string line, string hex) => line == null ? null : KeyName.Replace(line, "<color=#" + hex + ">[$1]</color>");

    /// <summary>The prompt's card fits its two lines; both hang from the card's middle. Called when what it says changed.</summary>
    void LayPrompt(bool title, bool detail, Color color)
    {
        if (promptCard == null) return;
        bool on = title || detail;
        if (promptCard.gameObject.activeSelf != on) promptCard.gameObject.SetActive(on);
        if (!on) return;
        float wide = Mathf.Max(title ? prompt.preferredWidth : 0f, detail ? promptSub.preferredWidth : 0f) + 56f;
        float tall = (title ? 38f : 0f) + (detail ? 30f : 0f) + 18f;
        promptCard.sizeDelta = new Vector2(Mathf.Min(wide, 1200f), tall);
        promptCard.anchoredPosition = new Vector2(0f, 196f);
        if (title) { prompt.rectTransform.sizeDelta = new Vector2(1200f, 38f); prompt.rectTransform.anchoredPosition = new Vector2(0f, 196f + tall - 9f - 38f); }
        if (detail) { promptSub.rectTransform.sizeDelta = new Vector2(1200f, 30f); promptSub.rectTransform.anchoredPosition = new Vector2(0f, 196f + 9f); }
        if (promptEdge != null) promptEdge.color = new Color(color.r, color.g, color.b, 0.45f);
    }

    const float TargetWidth = 380f;

    /// <summary>The target readout's card fits its text.</summary>
    void LayTarget()
    {
        if (targetCard == null) return;
        bool on = targetText.gameObject.activeSelf && targetText.text.Length > 0;
        if (targetCard.gameObject.activeSelf != on) targetCard.gameObject.SetActive(on);
        if (!on) return;
        targetCard.anchoredPosition = targetText.rectTransform.anchoredPosition + new Vector2(-16f, 12f);
        targetCard.sizeDelta = new Vector2(TargetWidth + 32f, targetText.preferredHeight + 24f);
    }
}
