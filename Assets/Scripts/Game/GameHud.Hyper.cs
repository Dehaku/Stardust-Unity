using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The hyperdrive's HUD (see Hyperdrive): the speed readout in km/s while the drive carries the ship, and a status line under the middle
/// of the screen: spooling, engaged with its speed, dropping out, and why it won't start or has dropped out (mass lock with what and how far,
/// no power, too hot). Nothing shows while the drive is off, clear and quiet.
/// </summary>
public partial class GameHud
{
    [Header("Hyperdrive")]
    [Tooltip("The hyperdrive's status, under the middle of the screen.")]
    [SerializeField] TMP_Text hyperText;

    Hyperdrive hyper;
    readonly StringBuilder hyperSb = new StringBuilder(160);

    /// <summary>The flight panel's speed: the real speed (sub-light and hyper together) in m/s, or in km/s from a kilometre a second.</summary>
    float DisplaySpeed()
    {
        if (hyper == null && ship != null) hyper = ship.GetComponent<Hyperdrive>();
        return hyper != null && hyper.Speed > 0f ? hyper.TotalSpeed : ship.Speed;
    }

    partial void UpdateHyper(PlayerState state)
    {
        if (hyperText == null) return;
        if (hyper == null && ship != null) hyper = ship.GetComponent<Hyperdrive>();
        bool building = build != null && build.Active;
        bool show = hyper != null && hyper.Installed && !building;
        string text = show ? HyperLines() : null;
        string warp = WarpLines();
        if (!string.IsNullOrEmpty(warp)) text = string.IsNullOrEmpty(text) ? warp : warp + "\n" + text;
        hyperText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        if (!string.IsNullOrEmpty(text) && hyperText.text != text) hyperText.text = text;
    }

    string HyperLines()
    {
        hyperSb.Clear();
        const string dim = Ui.HexDim;
        switch (hyper.State)
        {
            case HyperState.Spooling:
                hyperSb.Append("<color=#").Append(Hex(accent)).Append(">HYPERDRIVE  SPOOLING  ").Append(Mathf.RoundToInt(hyper.Spool * 100f)).Append("%</color>");
                break;
            case HyperState.Engaged:
                hyperSb.Append("<color=#").Append(Hex(accent)).Append(">HYPERDRIVE  ENGAGED  ").Append((hyper.Speed / 1000f).ToString("0.00", Culture)).Append(" km/s</color>");
                hyperSb.Append("\n<size=70%><color=#").Append(dim).Append(">top ").Append((hyper.TopSpeed / 1000f).ToString("0.0", Culture)).Append(" km/s   ")
                       .Append(hyper.PowerKW.ToString("N0", Culture)).Append(" kW   <color=#" + Ui.HexAccent + ">[H]</color> drop out</color></size>");
                break;
            case HyperState.Dropping:
                hyperSb.Append("<color=#").Append(Hex(new Color(1f, 0.82f, 0.35f))).Append(">HYPERDRIVE  DROPPING  ").Append((hyper.Speed / 1000f).ToString("0.00", Culture)).Append(" km/s</color>");
                break;
        }
        if (hyper.State == HyperState.Off && !hyper.MessageShown && hyper.Lock.Locked && hyper.Lock.Inside && !(prompt != null && prompt.isActiveAndEnabled && prompt.text.Length > 0)) // a station's prompt sits in the same place
            hyperSb.Append("<size=70%><color=#").Append(dim).Append(">Hyperdrive <color=#" + Ui.HexAccent + ">[H]</color>  mass lock: ").Append(LockText(hyper.Lock)).Append("</color></size>");
        if (hyper.MessageShown)
        {
            if (hyperSb.Length > 0) hyperSb.Append('\n');
            hyperSb.Append("<size=70%><color=#").Append(Hex(alert)).Append(">").Append(hyper.Message).Append("</color></size>");
        }
        else if (hyper.State != HyperState.Off && hyper.PowerRefused)
            hyperSb.Append("\n<size=70%><color=#").Append(Hex(alert)).Append(">No power for the hyperdrive</color></size>");
        else if (hyper.State != HyperState.Off && hyper.HeatFraction > 0.75f)
            hyperSb.Append("\n<size=70%><color=#").Append(Hex(alert)).Append(">Hyperdrive hot: ").Append(Mathf.RoundToInt(hyper.HeatFraction * 100f)).Append("% of its limit</color></size>");
        return hyperSb.ToString();
    }

    static string LockText(LockVerdict v)
    {
        if (v.Kind == LockKind.Scanning) return "scanning ahead";
        string name = v.Kind == LockKind.GasGiant ? "gas giant" : v.Kind.ToString().ToLowerInvariant();
        double m = System.Math.Max(0.0, v.Surface);
        return name + " " + (m < 1000.0 ? System.Math.Round(m).ToString("0") + " m" : (m / 1000.0).ToString("0.0") + " km");
    }
}
