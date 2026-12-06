using TMPro;
using UnityEngine;

/// <summary>
/// The HUD's Builders panel (above the flight readout, bottom right): how many drones are out of how many, the jobs waiting, and what
/// is wrong when something is ("No Builder bay", "No power"). Shown in build mode and whenever there is work queued.
/// </summary>
public partial class GameHud
{
    [Header("Builders (made by Stardust/Build Game Scene)")]
    [SerializeField] RectTransform buildersPanel;
    [SerializeField] TMP_Text buildersText;

    partial void UpdateBuilders(PlayerState state)
    {
        if (buildersPanel == null || buildersText == null || ship == null || ship.Assembly == null || ship.Assembly.Queue == null) return;
        BuilderQueue queue = ship.Assembly.Queue;
        bool show = (build != null && build.Active) || queue.Jobs.Count > 0;
        buildersPanel.gameObject.SetActive(show);
        if (!show) return;

        int jobs = queue.Jobs.Count;
        int waiting = queue.Waiting;
        sb.Clear();
        sb.Append("<size=70%><color=#7B8794>BUILDERS</color></size>  drones <b>").Append(queue.DronesBusy).Append('/').Append(queue.DroneCount)
          .Append("</b> out   queued <b>").Append(waiting).Append("</b>\n");
        if (!queue.HasBay)
            sb.Append("<color=#").Append(Hex(alert)).Append(">No Builder bay").Append(jobs > 0 ? ": jobs wait" : "").Append("</color>");
        else if (!ship.Assembly.BuildersPowered)
            sb.Append("<color=#").Append(Hex(alert)).Append(">No power: drones hold still</color>");
        else if (jobs > 0)
            sb.Append("<color=#").Append(Hex(accent)).Append(">Building</color> <size=80%>").Append(jobs).Append(jobs == 1 ? " job" : " jobs").Append("</size>");
        else
            sb.Append("<color=#7B8794>Idle</color>");
        Put(buildersText, sb);
    }
}
