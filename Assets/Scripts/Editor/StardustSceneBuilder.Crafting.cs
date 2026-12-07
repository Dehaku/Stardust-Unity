using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    // The crafting panel's layout, in canvas units. The recipe list is on the left, the machines and the shop on the right.
    const float CraftPanelWidth = 1100f, CraftPanelHeight = 760f;
    const float CraftRowHeight = 54f, CraftRowPitch = 58f, CraftHeaderHeight = 34f, CraftLineHeight = 28f;
    const float CraftShopRowHeight = 30f, CraftShopPitch = 34f;
    const float CraftListX = 20f, CraftListTop = -104f, CraftListWidth = 606f, CraftListHeight = 636f, CraftScrollWidth = 12f;
    const float CraftSideX = 664f, CraftSideWidth = 416f;
    static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    static readonly Color CraftButtonColor = new Color(0.16f, 0.25f, 0.32f, 0.95f);

    /// <summary>The ship's crafting machines run from one component; it also reads the Crafting key (J) that opens the panel.</summary>
    static partial void ShipCrafting(GameObject ship, InputActionAsset controls)
    {
        ShipCrafting crafting = ship.AddComponent<ShipCrafting>();
        Set(crafting, "controls", p => p.objectReferenceValue = controls);
    }

    /// <summary>
    /// The crafting panel (shown with J, in flight and in build mode). On the left a scrolling list of every recipe by machine (Fabricator,
    /// Assembler, then the Refinery's and Electrolysis's switches): name, stock, min and max with + and - buttons, on/off, the ingredients with
    /// what is in cargo, and what the recipe is doing. On the right what each machine is doing, and below it the Trade station's matter shop
    /// as a scrolling list (shown while docked). The rows and buttons are made here, once, and found by name by GameHud.Crafting.cs, which
    /// fills in the numbers, scrolls the lists and reads the clicks itself (the HUD has no event system, like the rest of it).
    /// </summary>
    static partial void HudCrafting(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Crafting", canvas, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CraftPanelWidth, CraftPanelHeight));
        Text("Crafting title", panel, "<b>CRAFTING</b>   <size=62%><color=#7B8794>[J] close   + / - click: 10   right-click: 1   Shift-click: 100   wheel scrolls   Tab arranges the HUD</color></size>",
             30, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(CraftListX, -12f), new Vector2(CraftPanelWidth - 40f, 40f));
        Text("Recipe labels", panel, "<size=75%><color=#7B8794>RECIPE<pos=190>STOCK<pos=288>MIN<pos=414>MAX<pos=516>MAKE</color></size>\n<size=60%><color=#7B8794>under each recipe: ingredients, in cargo / one Mass needs (green enough, red short), and what the recipe is doing</color></size>", 22, Color.white,
             TextAlignmentOptions.TopLeft, TopLeft, new Vector2(CraftListX, -56f), new Vector2(CraftListWidth, 44f));

        // The recipe list: a clipped viewport and a content rect the HUD moves, one row per recipe built here once.
        RectTransform content = CraftList(panel, "Recipe list", "Recipe scrollbar", CraftListX, CraftListTop, CraftListWidth, CraftListHeight);
        float y = CraftGroup(content, "Header Fabricator", CraftMachine.Fabricator, 0f);
        y = CraftGroup(content, "Header Assembler", CraftMachine.Assembler, y);
        Text("Header Refining", content, "<b>REFINING</b>  <size=70%><color=#7B8794>switch on to break natural matter into elements</color></size>", 22, Color.white,
             TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, -y), new Vector2(CraftListWidth - 8f, CraftHeaderHeight));
        y += CraftHeaderHeight;
        y = CraftSwitch(content, CraftMachine.Refinery, "breaks Regolith and Basalt into elements", y, 0);
        y = CraftSwitch(content, CraftMachine.Electrolysis, "splits Water ice and Ammonia", y, 1);
        content.sizeDelta = new Vector2(CraftListWidth - CraftScrollWidth - 6f, y);

        // The right side: the machines, then the matter shop (its section is shown while docked at a Trade station).
        Text("Machines", panel, "", 18, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(CraftSideX, -58f), new Vector2(CraftSideWidth, 230f)).lineSpacing = -5f;
        Text("Trade title", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, TopLeft, new Vector2(CraftSideX, -296f), new Vector2(CraftSideWidth, 28f));
        CraftShop(panel);

        hud.FindProperty("craftingPanel").objectReferenceValue = panel;
        avoidPanels.Add(panel);
        panel.gameObject.SetActive(false); // the HUD shows it while the crafting key has it open
    }

    /// <summary>
    /// A scrolling list: a viewport that clips (RectMask2D), a Content rect inside it that the HUD moves, and a scrollbar (track and handle)
    /// beside it. Returns the content rect, which the caller fills with rows and sizes to fit them.
    /// </summary>
    static RectTransform CraftList(Transform parent, string name, string scrollbarName, float x, float y, float width, float height)
    {
        RectTransform viewport = Rect(name, parent, TopLeft, TopLeft, new Vector2(x, y), TopLeft);
        viewport.sizeDelta = new Vector2(width - CraftScrollWidth - 6f, height);
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Rect("Content", viewport, TopLeft, TopLeft, Vector2.zero, TopLeft);
        content.sizeDelta = new Vector2(viewport.sizeDelta.x, height);

        RectTransform track = Rect(scrollbarName, parent, TopLeft, TopLeft, new Vector2(x + width - CraftScrollWidth, y), TopLeft);
        track.sizeDelta = new Vector2(CraftScrollWidth, height);
        var trackImage = track.gameObject.AddComponent<Image>();
        trackImage.color = new Color(1f, 1f, 1f, 0.10f);
        trackImage.raycastTarget = false;
        RectTransform handle = Rect("Handle", track, TopLeft, TopLeft, Vector2.zero, TopLeft);
        handle.sizeDelta = new Vector2(CraftScrollWidth, height);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = new Color(Accent.r, Accent.g, Accent.b, 0.55f);
        handleImage.raycastTarget = false;
        return content;
    }

    /// <summary>A machine's header and one row per recipe it makes. Returns the y below the last row.</summary>
    static float CraftGroup(RectTransform content, string header, CraftMachine machine, float y)
    {
        Text(header, content, "", 22, Color.white, TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, -y), new Vector2(CraftListWidth - 8f, CraftHeaderHeight));
        y += CraftHeaderHeight;
        int stripe = 0;
        foreach (Recipe recipe in Recipes.Making)
        {
            if (recipe.Machine != machine) continue;
            RectTransform row = CraftRow(content, "Row " + recipe.Subject, y, stripe++);
            Text("Name", row, MatterInfo.DisplayName(recipe.Subject), 21, AsteroidOres.UiColor(recipe.Subject), TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, 0f), new Vector2(168f, CraftLineHeight));
            Text("Stock", row, "", 21, Color.white, TextAlignmentOptions.MidlineRight, TopLeft, new Vector2(172f, 0f), new Vector2(62f, CraftLineHeight));
            CraftButton(row, "Min down", "-", new Vector2(246f, 0f), new Vector2(28f, CraftLineHeight));
            Text("Min value", row, "", 21, Color.white, TextAlignmentOptions.Midline, TopLeft, new Vector2(276f, 0f), new Vector2(52f, CraftLineHeight));
            CraftButton(row, "Min up", "+", new Vector2(330f, 0f), new Vector2(28f, CraftLineHeight));
            CraftButton(row, "Max down", "-", new Vector2(372f, 0f), new Vector2(28f, CraftLineHeight));
            Text("Max value", row, "", 21, Color.white, TextAlignmentOptions.Midline, TopLeft, new Vector2(402f, 0f), new Vector2(52f, CraftLineHeight));
            CraftButton(row, "Max up", "+", new Vector2(456f, 0f), new Vector2(28f, CraftLineHeight));
            CraftButton(row, "Toggle", "OFF", new Vector2(510f, 0f), new Vector2(66f, CraftLineHeight));
            CraftLine2(row);
            y += CraftRowPitch;
        }
        return y;
    }

    /// <summary>The Refinery's or Electrolysis's row: its name, what it does, the switch, and what it can break down in cargo.</summary>
    static float CraftSwitch(RectTransform content, CraftMachine machine, string what, float y, int stripe)
    {
        RectTransform row = CraftRow(content, "Switch " + machine, y, stripe);
        Text("Name", row, $"<b>{machine}</b>  <size=80%><color=#9AA7B3>{what}</color></size>", 21, Color.white, TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, 0f), new Vector2(500f, CraftLineHeight));
        CraftButton(row, "Toggle", "OFF", new Vector2(510f, 0f), new Vector2(66f, CraftLineHeight));
        CraftLine2(row);
        return y + CraftRowPitch;
    }

    /// <summary>A row of a list: an empty rect with a faint stripe behind it on every other row.</summary>
    static RectTransform CraftRow(Transform content, string name, float y, int stripe)
    {
        RectTransform row = Rect(name, content, TopLeft, TopLeft, new Vector2(0f, -y), TopLeft);
        row.sizeDelta = new Vector2(CraftListWidth - CraftScrollWidth - 6f, CraftRowHeight);
        CraftStripe(row, stripe);
        return row;
    }

    static void CraftStripe(RectTransform row, int stripe)
    {
        RectTransform back = Rect("Back", row, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f));
        back.offsetMin = Vector2.zero;
        back.offsetMax = Vector2.zero;
        var image = back.gameObject.AddComponent<Image>();
        image.color = new Color(1f, 1f, 1f, stripe % 2 == 0 ? 0.05f : 0f);
        image.raycastTarget = false;
    }

    /// <summary>A recipe row's second line: the ingredients with what the cargo holds, and what the recipe is doing.</summary>
    static void CraftLine2(RectTransform row)
    {
        Text("Ingredients", row, "", 16, Color.white, TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, -CraftLineHeight), new Vector2(410f, 24f));
        Text("Status", row, "", 16, Color.white, TextAlignmentOptions.MidlineRight, TopLeft, new Vector2(414f, -CraftLineHeight), new Vector2(170f, 24f));
    }

    /// <summary>The matter shop: a section (shown while docked) with column labels and a scrolling list of everything the station sells.</summary>
    static void CraftShop(RectTransform panel)
    {
        const float shopHeight = 416f, labelHeight = 26f, listWidth = CraftSideWidth, rowWidth = CraftSideWidth - CraftScrollWidth - 6f;
        RectTransform section = Rect("Shop section", panel, TopLeft, TopLeft, new Vector2(CraftSideX, -324f), TopLeft);
        section.sizeDelta = new Vector2(CraftSideWidth, shopHeight);
        Text("Shop labels", section, "<size=75%><color=#7B8794>ELEMENT<pos=108>CR/MASS<pos=166>IN CARGO<pos=262>BUY</color></size>", 22, Color.white,
             TextAlignmentOptions.TopLeft, TopLeft, Vector2.zero, new Vector2(listWidth, 24f));
        RectTransform content = CraftList(section, "Shop list", "Shop scrollbar", 0f, -labelHeight, listWidth, shopHeight - labelHeight);
        float y = 0f;
        int stripe = 0;
        foreach (Matter matter in MatterShop.ForSale)
        {
            RectTransform row = Rect("Shop " + matter, content, TopLeft, TopLeft, new Vector2(0f, -y), TopLeft);
            row.sizeDelta = new Vector2(rowWidth, CraftShopRowHeight);
            CraftStripe(row, stripe++);
            Text("Name", row, MatterInfo.DisplayName(matter), 19, AsteroidOres.UiColor(matter), TextAlignmentOptions.MidlineLeft, TopLeft, new Vector2(4f, 0f), new Vector2(102f, CraftShopRowHeight));
            Text("Price", row, "", 18, Color.white, TextAlignmentOptions.MidlineRight, TopLeft, new Vector2(104f, 0f), new Vector2(52f, CraftShopRowHeight));
            Text("Held", row, "", 18, Color.white, TextAlignmentOptions.MidlineRight, TopLeft, new Vector2(158f, 0f), new Vector2(56f, CraftShopRowHeight));
            CraftButton(row, "Buy 1", "Buy 1", new Vector2(218f, 1f), new Vector2(56f, CraftShopRowHeight - 2f), 15f);
            CraftButton(row, "Buy 10", "Buy 10", new Vector2(278f, 1f), new Vector2(56f, CraftShopRowHeight - 2f), 15f);
            CraftButton(row, "Buy 100", "Buy 100", new Vector2(338f, 1f), new Vector2(56f, CraftShopRowHeight - 2f), 15f);
            y += CraftShopPitch;
        }
        content.sizeDelta = new Vector2(rowWidth, y);
    }

    /// <summary>A button: a plain tinted rect with a centred label. The HUD tints it and tests clicks against its rect.</summary>
    static RectTransform CraftButton(Transform parent, string name, string label, Vector2 position, Vector2 size, float fontSize = 22f)
    {
        RectTransform rect = Rect(name, parent, TopLeft, TopLeft, position, TopLeft);
        rect.sizeDelta = size;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = CraftButtonColor;
        image.raycastTarget = false;
        Text("Label", rect, label, fontSize, Color.white, TextAlignmentOptions.Midline, new Vector2(0.5f, 0.5f), Vector2.zero, size, FontStyles.Bold);
        return rect;
    }
}
