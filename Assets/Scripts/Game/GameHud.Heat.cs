using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The heat panel (bottom right, above the fuel panel; flight and build mode): whether the radiators are on (N), the part closest to its
/// shutdown temperature with that temperature against its limit as a bar, what the radiators are shedding, and the parts that have shut
/// down for being too hot. The ship's heat notices (radiators switched, parts shutting down) show as the HUD's notice line.
/// </summary>
public partial class GameHud
{
    [Header("Heat")]
    [Tooltip("The heat panel: bottom right, above the fuel panel.")]
    [SerializeField] RectTransform heatPanel;
    [SerializeField] TMP_Text heatTitle;
    [Tooltip("The hottest part's bar: its right anchor is how far it is from ambient toward its shutdown temperature.")]
    [SerializeField] RectTransform heatFill;
    [SerializeField] Image heatFillImage;
    [SerializeField] TMP_Text heatDetail;

    readonly StringBuilder heatSb = new StringBuilder(160);
    readonly StringBuilder heatSb2 = new StringBuilder(256);
    readonly int[] shutdownByKind = new int[PartDef.All.Count];
    ShipHeat heat;
    float heatStamp = -1f;

    partial void UpdateHeat(PlayerState state)
    {
        if (heatPanel == null) return;
        if (heat == null && ship != null)
        {
            heat = ship.GetComponent<ShipHeat>();
            if (heat != null) heat.Notice += OnNotice;
        }
        ShipThermal thermal = heat != null ? heat.Thermal : null;
        bool show = thermal != null && thermal.Hottest != null && !(build != null && build.Active); // the build stats panel stands here
        heatPanel.gameObject.SetActive(show);
        if (!show || Time.unscaledTime - heatStamp < 0.1f) return;
        heatStamp = Time.unscaledTime;

        ShipPart hottest = thermal.Hottest;
        float limit = PartHeat.ShutdownC(hottest.Kind);
        float fraction = thermal.Fraction(hottest);
        Color tint = fraction >= 0.85f ? alert : fraction >= 0.6f ? Color.Lerp(alert, accent, 0.4f) : accent;

        heatSb.Clear();
        heatSb.Append("<size=70%><color=#7B8794>HEAT</color></size>  <b><color=#").Append(Hex(heat.RadiatorsOn ? good : alert)).Append(">Radiators ")
              .Append(heat.RadiatorsOn ? "ON" : "OFF").Append("</color></b>  <size=70%><color=#7B8794>N</color></size>");
        Put(heatTitle, heatSb);
        if (heatFill != null) heatFill.anchorMax = new Vector2(fraction, 1f);
        if (heatFillImage != null) heatFillImage.color = tint;

        heatSb2.Clear();
        heatSb2.Append(hottest.Def.Name).Append("  <color=#").Append(Hex(tint)).Append("><b>").Append(Mathf.RoundToInt(thermal.HottestC)).Append("</b></color> / ")
               .Append(Mathf.RoundToInt(limit)).Append(" <size=80%>°C</size>");
        if (thermal.RadiatorCount == 0) heatSb2.Append("\n<color=#").Append(Hex(alert)).Append(">No radiator sees space</color>");
        else if (heat.RadiatorsOn) heatSb2.Append("\n<size=80%>Shedding ").Append(thermal.RadiatedKW.ToString("0", Culture)).Append(" kW</size>");
        else heatSb2.Append("\n<size=80%><color=#").Append(Hex(alert)).Append(">Nothing is shedding heat</color></size>");
        if (thermal.ShutdownCount > 0)
        {
            System.Array.Clear(shutdownByKind, 0, shutdownByKind.Length);
            foreach (ShipPart p in thermal.Parts) if (thermal.IsShutdown(p)) shutdownByKind[(int)p.Kind]++;
            heatSb2.Append("\n<color=#").Append(Hex(alert)).Append("><b>").Append(thermal.ShutdownCount).Append(" SHUT DOWN:</b> ");
            bool first = true;
            for (int k = 0; k < shutdownByKind.Length; k++)
            {
                if (shutdownByKind[k] == 0) continue;
                heatSb2.Append(first ? "" : ", ").Append(PartDef.Of((PartKind)k).Name.ToLowerInvariant());
                if (shutdownByKind[k] > 1) heatSb2.Append(" x").Append(shutdownByKind[k]);
                first = false;
            }
            heatSb2.Append("</color>");
        }
        Put(heatDetail, heatSb2);
    }
}
