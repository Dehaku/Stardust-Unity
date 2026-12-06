using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    /// <summary>The ship's electricity: batteries, solar generators and the users' draw, run by one component (the sun is the scene's directional light).</summary>
    static partial void ShipPower(GameObject ship, InputActionAsset controls)
    {
        ship.AddComponent<ShipPower>();
    }

    /// <summary>The power panel: top centre, under the toast; the battery bar, the kW made and used, the solar exposure and what is off.</summary>
    static partial void HudPower(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Power", canvas, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(520f, 142f));
        TMP_Text title = Text("Power title", panel, "", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(472f, 34f));
        RectTransform fill = Bar("Power bar", panel, new Vector2(24f, -50f), new Vector2(472f, 12f), out Image fillImage);
        TMP_Text detail = Text("Power detail", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -70f), new Vector2(472f, 66f));
        detail.lineSpacing = -5f;
        hud.FindProperty("powerPanel").objectReferenceValue = panel;
        hud.FindProperty("powerTitle").objectReferenceValue = title;
        hud.FindProperty("powerFill").objectReferenceValue = fill;
        hud.FindProperty("powerFillImage").objectReferenceValue = fillImage;
        hud.FindProperty("powerDetail").objectReferenceValue = detail;
        avoidPanels.Add(panel);
    }
}
