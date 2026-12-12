using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The mining tool selector (keys 1 to 6, left mouse fires). Each tool's own hook adds that tool's component.</summary>
    static partial void ShipToolSelector(GameObject ship, InputActionAsset controls)
    {
        ShipTools tools = ship.AddComponent<ShipTools>();
        Set(tools, "controls", p => p.objectReferenceValue = controls);
    }

    /// <summary>The tool panel: bottom centre, shown while a tool is in hand: its name and key, and the tool's own status lines.</summary>
    static partial void HudTools(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Tools", canvas, new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(560f, 86f));
        TMP_Text title = Text("Tools title", panel, "", 25, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -8f), new Vector2(530f, 32f));
        TMP_Text detail = Text("Tools detail", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -40f), new Vector2(530f, 44f));
        detail.lineSpacing = -5f;
        hud.FindProperty("toolsPanel").objectReferenceValue = panel;
        hud.FindProperty("toolsTitle").objectReferenceValue = title;
        hud.FindProperty("toolsDetail").objectReferenceValue = detail;
        avoidPanels.Add(panel);
    }
}
