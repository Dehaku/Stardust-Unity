using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fuel's HUD data: the smoothed burn rate, the time a tank lasts, and the m:ss clock. The panel that showed them is retired (the HUD strip does).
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

    float fuelBurn;

    /// <summary>The fuel panel is retired (the HUD strip shows it, GameHud.Strip.cs); this keeps the smoothed burn rate the strip's time left follows.</summary>
    partial void UpdateFuel(PlayerState state)
    {
        if (fuelPanel != null && fuelPanel.gameObject.activeSelf) fuelPanel.gameObject.SetActive(false);
        ShipFlight pilot = ship != null ? ship.Flight : null;
        if (pilot == null) return;
        fuelBurn = Mathf.Lerp(fuelBurn, pilot.PropellantBurn, 1f - Mathf.Exp(-Time.unscaledDeltaTime / BurnSmoothing));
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
