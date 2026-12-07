using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    const float CraftRowPitch = 32f, CraftRowHeight = 28f;
    static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    static readonly Color CraftButtonColor = new Color(0.16f, 0.25f, 0.32f, 0.95f);

    /// <summary>The ship's crafting machines run from one component; it also reads the Crafting key (J) that opens the panel.</summary>
    static partial void ShipCrafting(GameObject ship, InputActionAsset controls)
    {
        ShipCrafting crafting = ship.AddComponent<ShipCrafting>();
        Set(crafting, "controls", p => p.objectReferenceValue = controls);
    }

    /// <summary>
    /// The crafting panel (shown with J, in flight and in build mode): a row for every recipe by machine (name, stock, min and max with + and -
    /// buttons, on/off), the Refinery's and Electrolysis's switches, what each machine is doing, and the Trade station's matter shop. The rows
    /// and buttons are made here and found by name by GameHud.Crafting.cs, which fills in the numbers and reads the clicks itself (the HUD has no
    /// event system, like the rest of it).
    /// </summary>
    static partial void HudCrafting(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Crafting", canvas, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 770f));
        Text("Crafting title", panel, "<b>CRAFTING</b>   <size=65%><color=#7B8794>[J] close   click + / - to move a target by 10, Shift for 100   Tab arranges the HUD</color></size>",
             30, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(24f, -12f), new Vector2(1440f, 40f));

        const float left = 24f, right = 770f, top = -62f;
        CraftColumn(panel, "Fabricator", left, top, CraftMachine.Fabricator);
        CraftColumn(panel, "Assembler", right, top, CraftMachine.Assembler);

        // The Refinery and Electrolysis have a switch only, under the Assembler's rows.
        CraftSwitch(panel, CraftMachine.Refinery, "breaks regolith and basalt into elements", right, -462f);
        CraftSwitch(panel, CraftMachine.Electrolysis, "splits water ice and ammonia", right, -494f);

        Text("Machines", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(left, -540f), new Vector2(720f, 210f)).lineSpacing = -5f;

        // The matter shop, shown while docked at a Trade station.
        Text("Trade title", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(right, -540f), new Vector2(720f, 30f));
        CraftButton(panel, "Trade previous", "<", new Vector2(right, -576f), new Vector2(40f, 36f));
        Text("Trade name", panel, "", 24, Color.white, TextAlignmentOptions.Midline, TopLeft, new Vector2(right + 48f, -576f), new Vector2(320f, 36f));
        CraftButton(panel, "Trade next", ">", new Vector2(right + 376f, -576f), new Vector2(40f, 36f));
        Text("Trade info", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(right, -622f), new Vector2(720f, 60f)).lineSpacing = -5f;
        CraftButton(panel, "Trade buy 10", "", new Vector2(right, -690f), new Vector2(240f, 40f));
        CraftButton(panel, "Trade buy 100", "", new Vector2(right + 256f, -690f), new Vector2(240f, 40f));

        hud.FindProperty("craftingPanel").objectReferenceValue = panel;
        avoidPanels.Add(panel);
        panel.gameObject.SetActive(false); // the HUD shows it while the crafting key has it open
    }

    /// <summary>A machine's header, column labels and one row per recipe it makes.</summary>
    static void CraftColumn(RectTransform panel, string title, float x, float y, CraftMachine machine)
    {
        Text("Header " + title, panel, "", 24, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(x, y), new Vector2(720f, 30f));
        Text("Labels " + title, panel, "<size=75%><color=#7B8794>RECIPE<pos=262px>STOCK<pos=390px>MIN<pos=548px>MAX<pos=662px>MAKE</color></size>", 22, Color.white,
             TextAlignmentOptions.TopLeft, TopLeft, new Vector2(x, y - 32f), new Vector2(720f, 24f));
        float rowY = y - 62f;
        foreach (Recipe recipe in Recipes.Making)
        {
            if (recipe.Machine != machine) continue;
            RectTransform row = Rect("Row " + recipe.Subject, panel, TopLeft, TopLeft, new Vector2(x, rowY), TopLeft);
            row.sizeDelta = new Vector2(720f, CraftRowHeight);
            Text("Name", row, MatterInfo.DisplayName(recipe.Subject), 22, AsteroidOres.UiColor(recipe.Subject), TextAlignmentOptions.MidlineLeft, TopLeft, Vector2.zero, new Vector2(215f, CraftRowHeight));
            Text("Stock", row, "", 22, Color.white, TextAlignmentOptions.MidlineRight, TopLeft, new Vector2(215f, 0f), new Vector2(95f, CraftRowHeight));
            CraftButton(row, "Min down", "-", new Vector2(330f, 0f), new Vector2(30f, CraftRowHeight));
            Text("Min value", row, "", 22, Color.white, TextAlignmentOptions.Midline, TopLeft, new Vector2(362f, 0f), new Vector2(70f, CraftRowHeight));
            CraftButton(row, "Min up", "+", new Vector2(434f, 0f), new Vector2(30f, CraftRowHeight));
            CraftButton(row, "Max down", "-", new Vector2(486f, 0f), new Vector2(30f, CraftRowHeight));
            Text("Max value", row, "", 22, Color.white, TextAlignmentOptions.Midline, TopLeft, new Vector2(518f, 0f), new Vector2(70f, CraftRowHeight));
            CraftButton(row, "Max up", "+", new Vector2(590f, 0f), new Vector2(30f, CraftRowHeight));
            CraftButton(row, "Toggle", "OFF", new Vector2(640f, 0f), new Vector2(70f, CraftRowHeight));
            rowY -= CraftRowPitch;
        }
    }

    /// <summary>A machine's on/off row: its name, what it does, and the switch.</summary>
    static void CraftSwitch(RectTransform panel, CraftMachine machine, string what, float x, float y)
    {
        RectTransform row = Rect("Switch " + machine, panel, TopLeft, TopLeft, new Vector2(x, y), TopLeft);
        row.sizeDelta = new Vector2(720f, CraftRowHeight);
        Text("Name", row, $"<b>{machine}</b>  <size=80%><color=#9AA7B3>{what}</color></size>", 22, Color.white, TextAlignmentOptions.MidlineLeft, TopLeft, Vector2.zero, new Vector2(620f, CraftRowHeight));
        CraftButton(row, "Toggle", "OFF", new Vector2(640f, 0f), new Vector2(70f, CraftRowHeight));
    }

    /// <summary>A button: a plain tinted rect with a centred label. The HUD tints it and tests clicks against its rect.</summary>
    static RectTransform CraftButton(Transform parent, string name, string label, Vector2 position, Vector2 size)
    {
        RectTransform rect = Rect(name, parent, TopLeft, TopLeft, position, TopLeft);
        rect.sizeDelta = size;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = CraftButtonColor;
        image.raycastTarget = false;
        Text("Label", rect, label, 22, Color.white, TextAlignmentOptions.Midline, new Vector2(0.5f, 0.5f), Vector2.zero, size, FontStyles.Bold);
        return rect;
    }
}
