using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Sensor Array's own aim mark (a small teal diamond at the point it reads, the colour of its beam) and the scan card that hangs from it: name, Mass and value,
/// what the aim is on and the matter table. The Towing tether's mark and readout are UpdateTractor's; AimCards keeps the two cards apart and on the screen.
/// </summary>
public partial class GameHud
{
    const string SensorHex = "59FFD1"; // SensorBeam.Tint
    const float CardPadX = 16f, CardPadY = 12f, CardMargin = 16f;

    RectTransform scanRoot, scanCard;
    TMP_Text scanText;
    readonly List<Image> scanMark = new List<Image>();
    Color scanMarkColor;
    CardSide scanSide, targetSide;
    Vector2 scanSize, targetSize; // the cards' sizes, worked out when their text changes
    float shownScanStamp = -1f;

    /// <summary>Made once at start, after Restyle: the scan's text is a copy of the target readout's, so the two cards match.</summary>
    void MakeSensorReadout()
    {
        if (targetRoot == null || targetText == null) return;
        scanRoot = Ui.Node("Sensor target", targetRoot.parent);
        scanRoot.SetSiblingIndex(targetRoot.GetSiblingIndex()); // the tether's mark is drawn over it
        scanRoot.anchorMin = scanRoot.anchorMax = Vector2.zero;
        scanRoot.sizeDelta = Vector2.zero;

        RectTransform mark = Ui.Node("Diamond", scanRoot);
        mark.anchorMin = mark.anchorMax = new Vector2(0.5f, 0.5f);
        mark.sizeDelta = new Vector2(24f, 24f);
        mark.localRotation = Quaternion.Euler(0f, 0f, 45f);
        DiamondSides(mark, 5f, new Color(0f, 0f, 0f, 0.5f), null); // a dark rim, to read against a bright nebula
        DiamondSides(mark, 2.2f, SensorBeam.Tint, scanMark);

        scanText = Instantiate(targetText, scanRoot);
        scanText.name = "Scan";
        scanText.text = "";
        scanText.overflowMode = TextOverflowModes.Overflow;
        scanText.gameObject.SetActive(false);
        scanCard = CardBehind(scanText.rectTransform, new Vector2(0f, 1f), "Scan card");
        scanCard.gameObject.SetActive(false);
        Image edge = Ui.EdgeOf(scanCard);
        if (edge != null) edge.color = new Color(SensorBeam.Tint.r, SensorBeam.Tint.g, SensorBeam.Tint.b, 0.35f);
        scanRoot.gameObject.SetActive(false);
    }

    static void DiamondSides(RectTransform mark, float thick, Color color, List<Image> into)
    {
        for (int i = 0; i < 4; i++)
        {
            bool upright = i < 2;
            float at = i % 2; // the low or the high end
            RectTransform side = Ui.Node("Side", mark);
            side.anchorMin = upright ? new Vector2(at, 0f) : new Vector2(0f, at);
            side.anchorMax = upright ? new Vector2(at, 1f) : new Vector2(1f, at);
            side.sizeDelta = new Vector2(thick, thick); // as long as the diamond, corners included
            Image image = Ui.Flat(side, color);
            into?.Add(image);
        }
    }

    /// <summary>Puts a mark over a world point, kept a margin inside the screen. False (and hidden) when the point is behind the camera.</summary>
    bool PlaceMark(RectTransform root, Vector3 world, Camera cam, out Vector2 at)
    {
        Vector3 view = cam.WorldToScreenPoint(world);
        bool on = view.z > 0f;
        at = default;
        if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        if (!on) return false;
        float m = markerMargin;
        at = new Vector2(Mathf.Clamp(view.x, m, Screen.width - m), Mathf.Clamp(view.y, m, Screen.height - m)) / Mathf.Max(0.01f, canvas.scaleFactor);
        root.anchoredPosition = at;
        return true;
    }

    /// <summary>The Sensor Array's mark and scan text. Returns whether its card shows; Marked says whether its mark does.</summary>
    bool UpdateScan(SensorArray sensor, Camera cam, out bool marked, out Vector2 at)
    {
        marked = false;
        at = default;
        if (scanRoot == null) return false;
        if (sensor == null || !PlaceMark(scanRoot, sensor.AimPoint, cam, out at)) { HideScan(); return false; }
        marked = true;

        AsteroidBody body = sensor.Reading;
        string why = body != null ? sensor.Why(body, sensor.ReadDistance) : null;
        Color c = body == null ? new Color(SensorBeam.Tint.r, SensorBeam.Tint.g, SensorBeam.Tint.b, 0.4f) : why == null ? SensorBeam.Tint : Ui.Amber;
        if (c != scanMarkColor)
        {
            scanMarkColor = c;
            foreach (Image i in scanMark) i.color = c;
        }

        bool show = body != null && !receiptVisible;
        bool fresh = show && !scanText.gameObject.activeSelf;
        if (scanText.gameObject.activeSelf != show) { scanText.gameObject.SetActive(show); scanCard.gameObject.SetActive(show); }
        if (!show) { scanSide = CardSide.None; return false; }
        // The text changes slowly: a few times a second is plenty.
        if (fresh || Time.unscaledTime - shownScanStamp >= 0.1f)
        {
            shownScanStamp = Time.unscaledTime;
            WriteScan(sensor, body, why);
            Put(scanText, sb);
            scanSize = new Vector2(TargetWidth + 2f * CardPadX, scanText.preferredHeight + 2f * CardPadY);
        }
        return true;
    }

    void HideScan()
    {
        if (scanRoot != null && scanRoot.gameObject.activeSelf) scanRoot.gameObject.SetActive(false);
        scanSide = CardSide.None;
    }

    void WriteScan(SensorArray sensor, AsteroidBody body, string why)
    {
        const string dim = "<color=#" + Ui.HexDim + ">";
        bool known = why == null;
        bool ready = known && BodyLedger.Read(body, targetContents);
        sb.Clear();
        sb.Append("<size=78%><cspace=0.12em><color=#" + SensorHex + ">SENSOR ARRAY</color></cspace></size>\n<size=122%><b>").Append(body.name).Append("</b></size>\n");
        if (!known) sb.Append("<color=#" + Ui.HexAmber + ">").Append(why).Append("</color>");
        else if (!body.HasComposition) sb.Append(dim).Append("Scanning...</color>");
        else sb.Append(targetContents.TotalMass.ToString("N0", Culture)).Append(" Mass   <color=#").Append(Hex(good)).Append(">~")
               .Append(System.Math.Round((double)targetContents.Value).ToString("N0", Culture)).Append(" cr</color>").Append(ready ? "" : "   " + dim + "counting again</color>");
        sb.Append('\n').Append(dim).Append("Distance</color> ").Append(sensor.ReadDistance.ToString("0", Culture)).Append(" m");
        if (!known) return;
        // What the aim is on: the element of the rock under it.
        if (sensor.TargetMatterKnown)
            sb.Append("   ").Append(dim).Append("Aim on</color> <color=#").Append(Hex(AsteroidOres.UiColor(sensor.TargetMatter))).Append("><b>").Append(MatterInfo.DisplayName(sensor.TargetMatter)).Append("</b></color>");
        if (!body.HasComposition) return;

        // What it's made of: one compact table, the biggest kinds first.
        if (targetContents.TotalMass > 0f)
        {
            targetContents.Lines(bodyLines);
            bodyLines.Sort((a, b) => b.Value.CompareTo(a.Value));
            float total = targetContents.TotalMass;
            sb.Append("\n<size=92%>").Append(dim).Append("Matter<pos=50%>Mass<pos=78%>Share</color>");
            int rows = Mathf.Min(5, bodyLines.Count);
            for (int i = 0; i < rows; i++)
            {
                KeyValuePair<Matter, float> line = bodyLines[i];
                sb.Append("\n<color=#").Append(Hex(AsteroidOres.UiColor(line.Key))).Append('>').Append(MatterInfo.DisplayName(line.Key)).Append("</color><pos=50%>")
                  .Append(line.Value.ToString(line.Value < 10f ? "0.00" : "0.0", Culture)).Append("<pos=78%>").Append((line.Value / total * 100f).ToString("0.0", Culture)).Append('%');
            }
            if (bodyLines.Count > rows) sb.Append("\n").Append(dim).Append("+ ").Append(bodyLines.Count - rows).Append(" more</color>");
            sb.Append("\n<b>Total</b><pos=50%><b>").Append(total.ToString("0.0", Culture)).Append("</b></size>");
        }

        // Does it meet the quest?
        QuestStation quest = QuestStation.Active;
        if (quest != null && quest.Request != null && quest.Request.WhyNot(targetContents) == null)
            sb.Append("\n<color=#").Append(Hex(questColor)).Append(">Meets the quest: ").Append(Economy.QuestPayout(targetContents).ToString("N0", Culture)).Append(" cr</color>");
    }

    /// <summary>Lays the two cards by their marks: the scan first, then the tool's where that leaves room. Every frame, as the marks move; the texts' sizes are kept.</summary>
    void LayCards(bool scanOn, bool scanMarked, Vector2 scanAt, bool toolOn, bool toolMarked, Vector2 toolAt)
    {
        float scale = Mathf.Max(0.01f, canvas.scaleFactor), strip = HudStrip.BarHeight + ToolsBarRules.Height + CardMargin; // clear of the strip and the tools bar
        var bounds = new HudRect(CardMargin, HudStrip.AtBottom ? strip : CardMargin, Screen.width / scale - CardMargin, Screen.height / scale - (HudStrip.AtBottom ? CardMargin : strip));
        HudRect scanSpot = scanMarked ? AimCards.Mark(scanAt.x, scanAt.y) : default, toolSpot = toolMarked ? AimCards.Mark(toolAt.x, toolAt.y) : default, scan = default;
        if (scanOn)
        {
            scan = AimCards.Place(AimCards.BigOrder, ref scanSide, scanAt.x, scanAt.y, scanSize.x, scanSize.y, bounds, scanSpot, toolSpot, default);
            LayCard(scanText, scanCard, scan, scanAt);
        }
        if (toolOn)
        {
            HudRect tool = AimCards.Place(scanOn ? AimCards.ToolOrder : AimCards.BigOrder, ref targetSide, toolAt.x, toolAt.y, targetSize.x, targetSize.y, bounds, toolSpot, scanSpot, scan);
            LayCard(targetText, targetCard, tool, toolAt);
        }
    }

    static void LayCard(TMP_Text text, RectTransform card, HudRect r, Vector2 mark)
    {
        Vector2 corner = new Vector2(r.XMin, r.YMax) - mark; // both hang from their top left corner, placed from the mark's middle
        text.rectTransform.anchoredPosition = corner + new Vector2(CardPadX, -CardPadY);
        if (card == null) return;
        card.anchoredPosition = corner;
        card.sizeDelta = new Vector2(r.Width, r.Height);
    }
}
