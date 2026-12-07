using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The HUD arranger (hold Tab): every panel in the list may be moved and scaled. Its hint sits top centre, switched off until arranging.</summary>
    static partial void HudLayout(Transform canvas, SerializedObject hud, List<Object> panels)
    {
        RectTransform hintPanel = Panel("Arrange hint", canvas, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(1240f, 44f));
        Text("Arrange hint text", hintPanel, "Drag panels to move   Scroll to scale   Right-click to reset   Release Tab when done", 24, Accent, TextAlignmentOptions.Center,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 36f), FontStyles.Bold);
        hintPanel.gameObject.SetActive(false);

        var arranger = canvas.gameObject.AddComponent<HudArranger>();
        var so = new SerializedObject(arranger);
        so.FindProperty("controls").objectReferenceValue = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
        so.FindProperty("canvas").objectReferenceValue = canvas.GetComponent<Canvas>();
        so.FindProperty("hint").objectReferenceValue = hintPanel.gameObject;
        SerializedProperty list = so.FindProperty("panels");
        list.arraySize = panels.Count;
        for (int i = 0; i < panels.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = panels[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
