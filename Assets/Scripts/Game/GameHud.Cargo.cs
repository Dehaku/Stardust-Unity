using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The cargo panel (bottom right, in flight): only what the tools bar's buttons for the bay doors and the clamps don't say, so it is up only while
/// a bay carries a body or the clamps hold one (their Mass), or something is wrong (a body in the way of the doors, too hot, no power).
/// </summary>
public partial class GameHud
{
    [Header("Cargo bays and clamps")]
    [Tooltip("The cargo bay and clamp panel.")]
    [SerializeField] RectTransform bayPanel;
    [SerializeField] TMP_Text bayText;

    readonly StringBuilder baySb = new StringBuilder(256);
    CargoBays cargoBays;
    MooringClamps clampSet;
    float bayStamp = -1f;

    partial void UpdateCargoBays(PlayerState state)
    {
        if (bayPanel == null) return;
        if (cargoBays == null && ship != null) cargoBays = ship.GetComponent<CargoBays>();
        if (clampSet == null && ship != null) clampSet = ship.GetComponent<MooringClamps>();
        bool hasBays = cargoBays != null && cargoBays.Count > 0;
        bool hasClamps = clampSet != null && clampSet.Count > 0;
        bool building = build != null && build.Active; // the build stats panel stands where this one does
        DoorState doors = hasBays ? cargoBays.State : DoorState.Closed;
        bool moving = doors == DoorState.Opening || doors == DoorState.Closing;
        hasBays = hasBays && (cargoBays.WeldedCount > 0 || cargoBays.RecentlyBlocked || cargoBays.AnyShutDown || (moving && !cargoBays.Powered));
        hasClamps = hasClamps && (clampSet.Holding > 0 || clampSet.LostPowerRecently);
        bool show = (hasBays || hasClamps) && !building;
        if (bayPanel.gameObject.activeSelf != show) bayPanel.gameObject.SetActive(show);
        if (!show || Time.unscaledTime - bayStamp < 0.1f) return;
        bayStamp = Time.unscaledTime;

        baySb.Clear();
        if (hasBays)
        {
            baySb.Append("<size=70%><color=#7B8794>BAY DOORS [K]</color></size>  <b>").Append(doors.ToString().ToUpperInvariant()).Append("</b>");
            if (cargoBays.RecentlyBlocked) baySb.Append("  <color=#").Append(Hex(alert)).Append(">body in the way</color>");
            else if (cargoBays.AnyShutDown) baySb.Append("  <color=#").Append(Hex(alert)).Append(">too hot</color>");
            else if (!cargoBays.Powered && (moving || cargoBays.WeldedCount > 0)) baySb.Append("  <color=#").Append(Hex(alert)).Append(">no power</color>");
            baySb.Append("\n");
            if (cargoBays.WeldedCount > 0)
                baySb.Append("<color=#").Append(Hex(good)).Append(">Carrying <b>").Append(cargoBays.WeldedMass.ToString("N0", Culture)).Append("</b> Mass</color>");
            else baySb.Append("<size=80%><color=#7B8794>Nothing in the bay</color></size>");
        }
        if (hasBays && hasClamps) baySb.Append("\n");
        if (hasClamps)
        {
            baySb.Append("<size=70%><color=#7B8794>CLAMPS [L]</color></size>  <b>").Append(clampSet.Engaged ? "ENGAGED" : "OFF").Append("</b>");
            if (clampSet.Holding > 0)
                baySb.Append("  <color=#").Append(Hex(good)).Append(">holding <b>").Append(clampSet.HeldMass.ToString("N0", Culture)).Append("</b> Mass</color>");
            else if (clampSet.LostPowerRecently) baySb.Append("  <color=#").Append(Hex(alert)).Append(">let go: no power</color>");
        }
        Put(bayText, baySb);
    }
}
