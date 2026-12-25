using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The harvest strip: a slim panel low in the middle of the screen while the ship flown (or a ship docked with it) drills, grinds or collects chips,
/// showing what came in over the last HarvestWindow.Seconds (3 s): the total Mass, then each matter in its colour, the biggest first. It fades out
/// once that long has passed without anything coming in. Hold Tab to move it like the other panels ("Harvest strip").
/// </summary>
public partial class GameHud
{
    const int HarvestShown = 5;
    RectTransform harvestPanel;
    TMP_Text harvestText;
    CanvasGroup harvestGroup;
    readonly Dictionary<Matter, float> harvestTotals = new Dictionary<Matter, float>();
    readonly List<KeyValuePair<Matter, float>> harvestSorted = new List<KeyValuePair<Matter, float>>();
    readonly StringBuilder harvestSb = new StringBuilder();
    string harvestLast;

    partial void UpdateHarvest(PlayerState state)
    {
        if (harvestPanel == null && !BuildHarvest()) return;
        float last = HarvestLog.CollectGroup(Pilot.Ship, harvestTotals);
        float shown = harvestTotals.Count == 0 ? 0f : HarvestWindow.Visibility(Time.time, last);
        bool on = shown > 0f;
        if (harvestPanel.gameObject.activeSelf != on) harvestPanel.gameObject.SetActive(on);
        if (!on) return;
        harvestGroup.alpha = shown;

        HarvestWindow.Sorted(harvestTotals, harvestSorted);
        float total = 0f;
        foreach (var pair in harvestSorted) total += pair.Value;
        harvestSb.Clear();
        harvestSb.Append("<color=#").Append(Hex(FleetUi.Accent)).Append("><b>+").Append(Amount(total)).Append(" Mass</b></color>");
        for (int i = 0; i < harvestSorted.Count && i < HarvestShown; i++)
        {
            Matter m = harvestSorted[i].Key;
            harvestSb.Append("<color=#3d5566>   |   </color><color=#").Append(Hex(AsteroidOres.UiColor(m))).Append("><b>+").Append(Amount(harvestSorted[i].Value))
                     .Append("</b> ").Append(MatterInfo.DisplayName(m)).Append("</color>");
        }
        if (harvestSorted.Count > HarvestShown) harvestSb.Append("<color=#8ca6b8>   +").Append(harvestSorted.Count - HarvestShown).Append(" more</color>");
        string text = harvestSb.ToString();
        if (text == harvestLast) return;
        harvestLast = text;
        harvestText.text = text;
        float width = harvestText.GetPreferredValues(text).x + 36f;
        harvestPanel.sizeDelta = new Vector2(Mathf.Max(160f, width), harvestPanel.sizeDelta.y);
    }

    /// <summary>Small amounts with two decimals, bigger ones with one (0.05, 0.25, 1.3, 12.4).</summary>
    static string Amount(float v) => v < 1f ? v.ToString("0.0#", Culture) : v.ToString("0.0", Culture);

    bool BuildHarvest()
    {
        Canvas canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return false;
        canvas = canvas.rootCanvas;
        harvestPanel = FleetUi.Rect("Harvest strip", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 158f), new Vector2(400f, 36f), new Vector2(0.5f, 0f));
        FleetUi.Box(harvestPanel, FleetUi.PanelColor, false);
        FleetUi.Box(FleetUi.Rect("Accent line", harvestPanel, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 2f)), new Color(FleetUi.Accent.r, FleetUi.Accent.g, FleetUi.Accent.b, 0.6f), false);
        harvestGroup = harvestPanel.gameObject.AddComponent<CanvasGroup>();
        harvestGroup.blocksRaycasts = false;
        harvestGroup.interactable = false;
        RectTransform textRect = FleetUi.Rect("Text", harvestPanel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        var tmp = textRect.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.fontSize = 19f; tmp.color = Color.white; tmp.alignment = TextAlignmentOptions.Center; tmp.richText = true;
        tmp.textWrappingMode = TextWrappingModes.NoWrap; tmp.overflowMode = TextOverflowModes.Overflow; tmp.raycastTarget = false;
        harvestText = tmp;
        UseUiFont(tmp);
        Reback(harvestPanel);
        harvestPanel.gameObject.SetActive(false);
        HudArranger.AddPanel(harvestPanel, canvas);
        return true;
    }
}
