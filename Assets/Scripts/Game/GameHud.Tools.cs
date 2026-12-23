using TMPro;
using UnityEngine;

/// <summary>
/// The tool panel (bottom centre, in flight, while a mining tool is in hand): the tool's name, how many the ship has, its key, and the status
/// lines the tool's own component writes to ShipTools.Status. Hidden in build mode and with no tool in hand.
/// </summary>
public partial class GameHud
{
    [Header("Tools")]
    [Tooltip("The tool panel: bottom centre, shown while a mining tool is in hand.")]
    [SerializeField] RectTransform toolsPanel;
    [SerializeField] TMP_Text toolsTitle;
    [SerializeField] TMP_Text toolsDetail;

    ShipTools tools;
    int shownToolKey = -1, shownToolCount = -1;
    string shownToolNext;
    string shownToolDetail;

    partial void UpdateTools(PlayerState state)
    {
        if (toolsPanel == null) return;
        if (tools == null && ship != null) tools = ship.GetComponent<ShipTools>();
        bool show = tools != null && tools.Selected != ToolKind.None && !(build != null && build.Active);
        toolsPanel.gameObject.SetActive(show);
        if (!show) return;

        ToolKind tool = tools.Selected;
        int count = tools.Count(tool);
        int key = (int)tool; // 1, 2, 3 in ToolKind order
        string name = ShipTools.NameOf(tool);
        // Set the text only when it changed: TMP rebuilds its mesh on every assignment, even of the same string.
        string next = tool == ToolKind.LaserCutter ? LaserCutter.KeyHintOf(tools) : "put away";
        if (toolsTitle != null && (key != shownToolKey || count != shownToolCount || next != shownToolNext))
        {
            shownToolKey = key; shownToolCount = count; shownToolNext = next;
            toolsTitle.text = $"<size=70%><color=#7B8794>TOOL {key}</color></size>  <b>{name}</b>" +
                              (count > 1 ? $"  <size=75%>x{count}</size>" : "") + "   <size=65%><color=#7B8794>Left mouse use   " + key + " " + next + "</color></size>";
        }
        if (toolsDetail != null)
        {
            string detail = count == 0
                ? $"<color=#{Hex(alert)}>No {name} on the ship.</color> <size=80%><color=#7B8794>Build one facing where you want to work.</color></size>"
                : tools.Status;
            if (detail != shownToolDetail) { shownToolDetail = detail; toolsDetail.text = detail; }
        }
    }
}
