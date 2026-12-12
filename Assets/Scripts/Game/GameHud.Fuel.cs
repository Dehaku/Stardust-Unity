using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The fuel readout (bottom right, above the Builders panel, in flight): how much Propellant is in the cargo as a bar and a number,
/// how long it lasts at the current burn (or flat out, when the thrusters are idle), and what is wrong: NO PROPELLANT with the photon
/// thrusters still pushing (or not, when they have no power or the ship has none), and thrusters shut down by heat. Hidden in build mode
/// and on a ship with no thrusters.
/// </summary>
public partial class GameHud
{
    [Header("Fuel")]
    [Tooltip("The fuel panel: bottom right, above the Builders panel.")]
    [SerializeField] RectTransform fuelPanel;
    [SerializeField] TMP_Text fuelTitle;
    [Tooltip("The propellant bar's fill: its right anchor is how full the tank is (against the most seen this session, at least 100).")]
    [SerializeField] RectTransform fuelFill;
    [SerializeField] Image fuelFillImage;
    [SerializeField] TMP_Text fuelDetail;

    /// <summary>Propellant under this is shown as low.</summary>
    const float LowPropellant = 15f;
    /// <summary>The burn rate the time left follows is smoothed over about this many seconds, so the number doesn't jump with every tap of a key.</summary>
    const float BurnSmoothing = 1.5f;

    readonly StringBuilder fuelSb = new StringBuilder(160);
    readonly StringBuilder fuelSb2 = new StringBuilder(256);
    float fuelStamp = -1f, fuelBurn, fuelPeak = PlayerState.StarterPropellant;

    partial void UpdateFuel(PlayerState state)
    {
        if (fuelPanel == null) return;
        ShipAssembly assembly = ship != null ? ship.Assembly : null;
        ShipStats stats = assembly != null ? assembly.Stats : null;
        ShipFlight pilot = ship != null ? ship.Flight : null;
        bool show = stats != null && pilot != null && stats.Thrusters.Count > 0 && !(build != null && build.Active);
        fuelPanel.gameObject.SetActive(show);
        if (!show) return;
        float dt = Time.unscaledDeltaTime;
        fuelBurn = Mathf.Lerp(fuelBurn, pilot.PropellantBurn, 1f - Mathf.Exp(-dt / BurnSmoothing));
        if (Time.unscaledTime - fuelStamp < 0.1f) return;
        fuelStamp = Time.unscaledTime;

        float amount = ship.Storage.Amount(Matter.Propellant);
        fuelPeak = Mathf.Max(fuelPeak, amount);
        bool creative = player.Creative;
        bool noFuel = pilot.PropellantOut;
        bool low = amount < LowPropellant;

        fuelSb.Clear();
        fuelSb.Append("<size=70%><color=#7B8794>PROPELLANT</color></size>  ");
        if (creative) fuelSb.Append("<color=#").Append(Hex(accent)).Append("><b>CREATIVE</b></color>  <size=70%>none burned</size>");
        else
        {
            fuelSb.Append("<color=#").Append(Hex(noFuel ? alert : Color.white)).Append("><b>").Append(amount.ToString(amount < 10f ? "0.0" : "N0", Culture)).Append("</b></color>");
            if (stats.ChemicalCount > 0 && fuelBurn > 0.01f) fuelSb.Append("   <size=75%>").Append(Clock(ShipFuel.SecondsLeft(amount, fuelBurn))).Append(" left</size>");
            else if (stats.ChemicalCount > 0 && amount > 0f) fuelSb.Append("   <size=75%><color=#7B8794>idle</color></size>");
        }
        Put(fuelTitle, fuelSb);
        if (fuelFill != null) fuelFill.anchorMax = new Vector2(creative ? 1f : Mathf.Clamp01(amount / fuelPeak), 1f);
        if (fuelFillImage != null) fuelFillImage.color = creative ? accent : noFuel ? alert : low ? Color.Lerp(alert, accent, 0.5f) : accent;

        fuelSb2.Clear();
        if (noFuel)
        {
            fuelSb2.Append("<color=#").Append(Hex(alert)).Append("><b>NO PROPELLANT</b>, ");
            if (stats.PhotonCount == 0) fuelSb2.Append("no photon thrusters: the ship can't push</color>");
            else if (pilot.PhotonsUnpowered) fuelSb2.Append("and no power for the photon thrusters</color>");
            else fuelSb2.Append("photon thrusters only</color>");
        }
        else if (stats.ChemicalCount == 0)
            fuelSb2.Append("<size=80%><color=#7B8794>Photon thrusters only: no propellant used</color></size>");
        else if (!creative && fuelBurn <= 0.01f && amount > 0f)
            fuelSb2.Append("<size=80%><color=#7B8794>Flat out: ").Append(Clock(ShipFuel.SecondsLeft(amount, FullBurn(stats)))).Append("</color></size>");
        else if (!creative && amount > 0f)
            fuelSb2.Append("<size=80%><color=#7B8794>Burning ").Append(fuelBurn.ToString("0.00", Culture)).Append(" a second</color></size>");
        if (!noFuel && pilot.PhotonsUnpowered)
            fuelSb2.Append(fuelSb2.Length > 0 ? "\n" : "").Append("<color=#").Append(Hex(alert)).Append(">No power: photon thrusters off</color>");
        if (pilot.ThrustersShutDown > 0)
            fuelSb2.Append(fuelSb2.Length > 0 ? "\n" : "").Append("<color=#").Append(Hex(alert)).Append('>').Append(pilot.ThrustersShutDown)
                   .Append(pilot.ThrustersShutDown == 1 ? " thruster" : " thrusters").Append(" too hot</color>");
        Put(fuelDetail, fuelSb2);
    }

    /// <summary>What every chemical thruster that can fire burns per second flat out.</summary>
    static float FullBurn(ShipStats stats)
    {
        float sum = 0f;
        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (stats.Thrusters[i].Active) sum += ShipFuel.BurnPerSecond(stats.Thrusters[i], 1f);
        return sum;
    }

    /// <summary>Seconds as m:ss ("--" when the time is endless).</summary>
    static string Clock(float seconds)
    {
        if (float.IsInfinity(seconds)) return "--";
        int total = Mathf.RoundToInt(seconds);
        return (total / 60).ToString(Culture) + ":" + (total % 60).ToString("00", Culture);
    }
}
