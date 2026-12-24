using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Power's HUD data: the flown ship's ShipPower and the names of the power users. The panel that showed them is retired (the HUD strip does).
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
    static readonly string[] PowerUserNames = { "gyroscopes", "coolant pumps", "shield generators", "tether and tractor beam", "clamps", "cargo bays", "photon thrusters", "grinder", "drills", "sensors", "builder bays", "machines", "ooze beam", "laser cutter", "hyperdrive" };

    ShipPower power;

    /// <summary>The power panel is retired: the HUD strip shows the charge and what is made and used (GameHud.Strip.cs). This keeps the flown ship's ShipPower.</summary>
    partial void UpdatePower(PlayerState state)
    {
        if (powerPanel != null && powerPanel.gameObject.activeSelf) powerPanel.gameObject.SetActive(false);
        if (ship != null && (power == null || power.gameObject != ship.gameObject)) power = ship.GetComponent<ShipPower>(); // the ship the player flies now
    }
}
