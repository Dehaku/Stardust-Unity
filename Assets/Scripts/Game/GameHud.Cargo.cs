using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The cargo panel (bottom right, in flight and in build mode), shown only when the ship has a cargo bay or a mooring clamp: whether the
/// bay doors are open or closed (K) and the Mass of the body welded inside, and whether the clamps are engaged (L) and holding.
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
        bayPanel.gameObject.SetActive((hasBays || hasClamps) && !building);
        if ((!hasBays && !hasClamps) || building || Time.unscaledTime - bayStamp < 0.1f) return;
        bayStamp = Time.unscaledTime;

        baySb.Clear();
        if (hasBays)
        {
            DoorState doors = cargoBays.State;
            bool moving = doors == DoorState.Opening || doors == DoorState.Closing;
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
            else if (clampSet.Engaged) baySb.Append("  <size=80%><color=#7B8794>nothing touching</color></size>");
        }
        Put(bayText, baySb);
    }
}
