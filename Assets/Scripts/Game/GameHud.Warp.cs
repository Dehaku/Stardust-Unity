using System.Text;
using UnityEngine;

/// <summary>
/// The warp drive's HUD lines (see WarpDrive): shown in the hyperdrive's status text under the middle of the screen, so no scene change is needed.
/// Aligning, charging with its percent, the bubble with its seconds left, and why a warp was refused or cancelled for a few seconds.
/// </summary>
public partial class GameHud
{
    readonly StringBuilder warpSb = new StringBuilder(120);

    string WarpLines()
    {
        WarpDrive warp = ship != null ? ship.Warp : null;
        if (warp == null || !warp.Installed && !warp.MessageShown) return null;
        warpSb.Clear();
        string dim = Hex(new Color(0.48f, 0.53f, 0.58f));
        switch (warp.State)
        {
            case WarpState.Aligning:
                warpSb.Append("<color=#").Append(Hex(accent)).Append(">WARP  ALIGNING  ").Append(warp.TargetLabel).Append("</color>");
                break;
            case WarpState.Charging:
                warpSb.Append("<color=#").Append(Hex(accent)).Append(">WARP  CHARGING  ").Append(Mathf.RoundToInt(warp.Charge * 100f)).Append("%</color>")
                      .Append("\n<size=55%><color=#").Append(dim).Append(">").Append(warp.TargetLabel).Append("</color></size>");
                break;
            case WarpState.Bubble:
                warpSb.Append("<color=#").Append(Hex(accent)).Append(">WARPING  ").Append(Mathf.CeilToInt(warp.BubbleLeft)).Append(" s</color>");
                break;
        }
        if (warp.MessageShown)
        {
            if (warpSb.Length > 0) warpSb.Append('\n');
            warpSb.Append("<size=70%><color=#").Append(Hex(alert)).Append(">").Append(warp.Message).Append("</color></size>");
        }
        return warpSb.ToString();
    }
}
