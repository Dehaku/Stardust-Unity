using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    // The part economy needs nothing added to the ship: PlayerShip reads the Build map's Buy and Sell from the controls it already has.
    static partial void ShipEconomy(GameObject ship, InputActionAsset controls) { }

    /// <summary>The part shop panel: under the credits panel (top left), above the build palette; shown in build mode at a Trade station.</summary>
    static partial void HudEconomy(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform shop = Panel("Part shop", canvas, new Vector2(0f, 1f), new Vector2(32f, -232f), new Vector2(560f, 84f));
        TMP_Text shopText = Text("Shop text", shop, "", 24, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(512f, 64f));
        shopText.lineSpacing = -5f;
        hud.FindProperty("shopPanel").objectReferenceValue = shop;
        hud.FindProperty("shopText").objectReferenceValue = shopText;
        avoidPanels.Add(shop);
        shop.gameObject.SetActive(false); // the HUD shows it in build mode at a Trade station
    }
}
