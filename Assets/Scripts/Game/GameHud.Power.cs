using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The power panel (top centre, in flight and in build mode): the batteries' charge as a bar, what the ship makes and uses in kW, how
/// well the solar generators see the star, and in red whatever is off for lack of power. In build mode it also says what everything
/// running at once would draw.
/// </summary>
public partial class GameHud
{
    [Header("Power")]
    [Tooltip("The power panel: top centre.")]
    [SerializeField] RectTransform powerPanel;
    [SerializeField] TMP_Text powerTitle;
    [Tooltip("The battery bar's fill: its right anchor is the charge.")]
    [SerializeField] RectTransform powerFill;
    [SerializeField] Image powerFillImage;
    [SerializeField] TMP_Text powerDetail;

    static readonly PowerUser[] PowerUsers = (PowerUser[])System.Enum.GetValues(typeof(PowerUser));
    static readonly string[] PowerUserNames = { "gyroscopes", "coolant pumps", "towing tether", "clamps", "cargo bays", "photon thrusters", "grinder", "drills", "sensors", "builder bays", "machines", "ooze beam", "laser cutter", "hyperdrive" };

    readonly StringBuilder powerSb = new StringBuilder(160);
    readonly StringBuilder powerSb2 = new StringBuilder(256);
    ShipPower power;
    float powerStamp = -1f;

    partial void UpdatePower(PlayerState state)
    {
        if (powerPanel == null) return;
        if (ship != null && (power == null || power.gameObject != ship.gameObject)) power = ship.GetComponent<ShipPower>(); // the ship the player flies now
        ShipAssembly assembly = ship != null ? ship.Assembly : null;
        bool show = power != null && assembly != null && assembly.Stats != null;
        powerPanel.gameObject.SetActive(show);
        if (!show || Time.unscaledTime - powerStamp < 0.1f) return;
        powerStamp = Time.unscaledTime;
        ShipStats stats = assembly.Stats;
        bool building = build != null && build.Active;

        powerSb.Clear();
        powerSb.Append("<size=70%><color=#7B8794>").Append(power.NetworkShips > 1 ? "POWER NETWORK, " + power.NetworkShips + " SHIPS" : "POWER").Append("</color></size>  <b>").Append(power.Stored.ToString("N0", Culture)).Append("</b> / ")
               .Append(power.Capacity.ToString("N0", Culture)).Append(" <size=70%>kJ</size>");
        Put(powerTitle, powerSb);
        if (powerFill != null) powerFill.anchorMax = new Vector2(power.Fraction, 1f);
        if (powerFillImage != null) powerFillImage.color = power.Fraction < 0.1f ? alert : power.Fraction < 0.25f ? Color.Lerp(alert, accent, 0.5f) : accent;

        float net = power.Generation - power.Consumption;
        powerSb2.Clear();
        powerSb2.Append("<color=#").Append(Hex(good)).Append(">+").Append(power.Generation.ToString("0", Culture)).Append(" kW</color> made   <color=#")
                .Append(Hex(power.Consumption > power.Generation ? alert : accent)).Append(power.Consumption >= 0.5f ? ">-" : ">").Append(power.Consumption.ToString("0", Culture))
                .Append(" kW</color> used   <size=80%>net ").Append(net >= 0f ? "+" : "").Append(net.ToString("0", Culture)).Append("</size>\n");
        if (power.SolarPanels == 0 && power.ThermalGenerators == 0) powerSb2.Append("<color=#").Append(Hex(alert)).Append(">No solar or thermal generator</color>");
        else if (power.SolarPanels == 0) { }
        else powerSb2.Append("Solar  <b>").Append(Mathf.RoundToInt(power.SolarExposure * 100f)).Append("%</b> clear of the ship, <b>")
                     .Append(Mathf.RoundToInt(power.SolarFraction * 100f)).Append("%</b> of ").Append(power.SolarMax.ToString("0", Culture)).Append(" kW");
        if (power.ThermalGenerators > 0)
            powerSb2.Append(power.SolarPanels > 0 ? "\n" : "").Append("Thermal  <b>").Append(power.ThermalKW.ToString("0", Culture)).Append("</b> kW <size=80%>of up to ")
                    .Append(power.ThermalMax.ToString("0", Culture)).Append(" (needs heat)</size>");

        bool anyShort = false;
        foreach (PowerUser user in PowerUsers)
        {
            if (power.StateOf(user) != PowerState.Short) continue;
            powerSb2.Append(anyShort ? ", " : "\n<color=#" + Hex(alert) + "><b>NO POWER:</b> ").Append(PowerUserNames[(int)user]);
            anyShort = true;
        }
        if (anyShort) powerSb2.Append(" off</color>");
        else if (building)
            powerSb2.Append("\n<size=80%><color=#7B8794>Everything on: ").Append(stats.PeakPowerUse.ToString("0", Culture)).Append(" kW</color></size>");
        Put(powerDetail, powerSb2);
    }
}
