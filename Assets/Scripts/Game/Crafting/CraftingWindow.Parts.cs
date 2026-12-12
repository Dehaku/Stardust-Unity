using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Parts tab: the parts you own and build mode places from first (the part inventory), every part by group with how many you have, and the
/// chosen part by tier: its size, Mass, price and what it does, with buying and selling at a Trade station. Part makers (next) will make parts
/// from materials here too.
/// </summary>
public partial class CraftingWindow
{
    int partPage = -1;         // the group shown (PalettePages), -1 all
    int partPick = -1;         // the chosen part, as its PartKind index
    int partTier = 1;

    void BuildParts(RectTransform page)
    {
        RectTransform leftBox = Ui.Node("Owned", page).Anchors(new Vector2(0f, 0f), new Vector2(0.3f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform left = Ui.Section(leftBox, "READY TO PLACE", "parts you own");
        RectTransform owned = Ui.Scroll(Ui.Node("List", left).Stretch(12f, 0f, 6f, 12f), 6f);
        AddRegion(Tab.Parts, owned, () => unchecked(InventorySig() * 31 + partPick * 13 + partTier), r => BuildOwned(r));

        RectTransform midBox = Ui.Node("All parts", page).Anchors(new Vector2(0.3f, 0f), new Vector2(0.64f, 1f), new Vector2(8f, 0f), new Vector2(-8f, 0f));
        RectTransform mid = Ui.Section(midBox, "", "");
        var groupButtons = new List<Button>();
        var groupWidths = new List<float>();
        for (int i = -1; i < PalettePages.Count; i++)
        {
            int index = i;
            string name = i < 0 ? "All" : PalettePages.Get(i).Name.Replace(" and ", " & ");
            groupButtons.Add(Ui.Button(mid, name, UiButton.Chip, () => partPage = index, 16f));
            groupWidths.Add(24f + name.Length * 8.5f);
        }
        RectTransform gridBox = Ui.Node("Grid", mid).Stretch(12f, 48f, 6f, 12f);
        RectTransform grid = Ui.ScrollGrid(gridBox, 136f, 128f, 8f);
        tabRefresh[(int)Tab.Parts].Add(() =>
        {
            // The chips wrap to a second row when the column is too narrow for them, and the grid starts below them.
            float room = mid.rect.width - 18f, x = 12f, y = 6f;
            for (int i = 0; i < groupButtons.Count; i++)
            {
                float w = groupWidths[i];
                if (x > 12f && x + w > room) { x = 12f; y += 36f; }
                ((RectTransform)groupButtons[i].transform).TopLeft(x, y, w, 30f);
                x += w + 6f;
                Ui.Style(groupButtons[i], i - 1 == partPage ? UiButton.ChipOn : UiButton.Chip);
            }
            gridBox.offsetMax = new Vector2(-6f, -(y + 42f));
            if (partPick < 0) partPick = DefaultPart();
        });
        AddRegion(Tab.Parts, grid, () => unchecked(partPage * 131 + partPick * 7 + InventorySig()), r => BuildPartGrid(r));

        RectTransform rightBox = Ui.Node("Part", page).Anchors(new Vector2(0.64f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        RectTransform right = Ui.Section(rightBox, "", "");
        AddRegion(Tab.Parts, Ui.Node("Body", right).Stretch(20f, 8f, 20f, 14f),
                  () => unchecked(partPick * 31 + partTier * 7 + (Player.Active != null && Player.Active.CanBuyMatter ? 1 : 0)), r => BuildPartDetail(r));

        TopChip(Tab.Parts, () => "Part makers: coming next");
        TopChip(Tab.Parts, () => { int n = Inventory != null ? Inventory.Total : 0; return n + (n == 1 ? " part ready" : " parts ready"); }, () => Ui.Good);
    }

    // The part shown before any is picked: the first one owned, else the first one sold.
    static int DefaultPart()
    {
        PartInventory inv = Inventory;
        int kinds = System.Enum.GetValues(typeof(PartKind)).Length;
        if (inv != null)
            for (int k = 0; k < kinds; k++)
                if (inv.Count((PartKind)k, 1) > 0) return k;
        return PalettePages.Count > 0 ? (int)PalettePages.Get(0).Kinds[0] : 0;
    }

    static PartInventory Inventory => Player.Active != null && Player.Active.State != null ? Player.Active.State.Parts : null;

    int InventorySig()
    {
        PartInventory inv = Inventory;
        if (inv == null) return 0;
        unchecked
        {
            int h = 3;
            foreach (int c in inv.ToArray()) h = h * 31 + c;
            foreach (PartStockData d in inv.TierStock()) h = h * 31 + d.kind * 97 + d.tier * 13 + d.count;
            return h;
        }
    }

    static Color PartColor(PartKind kind)
    {
        Color[] byPage = { new Color(0.62f, 0.68f, 0.78f), new Color(0.92f, 0.72f, 0.38f), new Color(0.88f, 0.42f, 0.46f), new Color(0.48f, 0.62f, 0.95f), new Color(0.95f, 0.5f, 0.3f) };
        Color c = byPage[PalettePages.PageOf(kind) % byPage.Length];
        float shade = 0.85f + 0.3f * Mathf.Repeat((int)kind * 0.37f, 1f);
        return new Color(Mathf.Clamp01(c.r * shade), Mathf.Clamp01(c.g * shade), Mathf.Clamp01(c.b * shade));
    }

    void BuildOwned(Region region)
    {
        PartInventory inv = Inventory;
        int rows = 0;
        if (inv != null)
            for (int k = 0; k < System.Enum.GetValues(typeof(PartKind)).Length; k++)
            {
                var kind = (PartKind)k;
                PartDef def = PartDef.Of(kind);
                for (int tier = 1; tier <= def.MaxTier; tier++)
                {
                    int count = inv.Count(kind, tier);
                    if (count <= 0) continue;
                    OwnedRow(region, kind, tier, count);
                    rows++;
                }
            }
        Ui.Note(region.Root, rows == 0
            ? "You own no parts yet. Build mode buys a part when it places one; parts bought at a Trade station wait here, and build mode places from here first."
            : "Build mode places from here first; a part you don't have is still bought when it is placed. Parts take no cargo space.", 80f);
    }

    void OwnedRow(Region region, PartKind kind, int tier, int count)
    {
        PartDef def = PartDef.Of(kind);
        bool picked = (int)kind == partPick && tier == partTier;
        RectTransform row = Ui.Row(region.Root, 52f, picked ? Ui.Selected : Ui.Card, picked ? Ui.Accent : Ui.CardEdge);
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = row.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); partPick = (int)kind; partTier = tier; });
        Ui.Cube(row, PartColor(kind)).rectTransform.TopLeft(10f, 8f, 34f, 36f);
        TMP_Text name = Ui.Label(row, def.Name, 20f, Ui.Text, UiWeight.SemiBold);
        name.rectTransform.TopBand(54f, 170f, 0f, 52f);
        TierChip(row, tier, false).TopRight(124f, 15f, 36f, 22f);
        Ui.Label(row, "x" + count, 21f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(76f, 0f, 44f, 52f);
        Ui.Label(row, Num(def.MassAt(tier)) + " Mass", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(10f, 0f, 66f, 52f);
    }

    RectTransform TierChip(Transform parent, int tier, bool on)
    {
        RectTransform chip = Ui.Node("Tier", parent);
        Ui.Frame(chip, on ? new Color(0.12f, 0.36f, 0.46f, 1f) : Ui.ChipColor, new Color(0f, 0f, 0f, 0f), false, 0.5f);
        Ui.Label(chip, "T" + tier, 15f, on ? Color.white : Ui.Dim, UiWeight.Bold, TextAlignmentOptions.Midline).rectTransform.Stretch();
        return chip;
    }

    void BuildPartGrid(Region region)
    {
        PartInventory inv = Inventory;
        for (int p = 0; p < PalettePages.Count; p++)
        {
            if (partPage >= 0 && p != partPage) continue;
            foreach (PartKind kind in PalettePages.Get(p).Kinds) PartCard(region, kind, inv);
        }
    }

    void PartCard(Region region, PartKind kind, PartInventory inv)
    {
        PartDef def = PartDef.Of(kind);
        bool picked = (int)kind == partPick;
        RectTransform card = Ui.Node("Card " + kind, region.Root);
        Image back = Ui.Frame(card, picked ? Ui.Selected : Ui.Card, picked ? Ui.Accent : Ui.CardEdge, true, 0.6f);
        var button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); if (partPick != (int)kind) partTier = 1; partPick = (int)kind; });
        Image cube = Ui.Cube(card, PartColor(kind));
        cube.rectTransform.anchorMin = cube.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        cube.rectTransform.pivot = new Vector2(0.5f, 1f);
        cube.rectTransform.anchoredPosition = new Vector2(0f, -12f);
        cube.rectTransform.sizeDelta = new Vector2(44f, 46f);
        int owned = 0;
        if (inv != null) for (int t = 1; t <= def.MaxTier; t++) owned += inv.Count(kind, t);
        Ui.Label(card, "x" + owned, 15f, owned > 0 ? Ui.Good : Ui.Faint, UiWeight.Bold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(8f, 4f, 40f, 20f);
        Ui.Label(card, def.Name, 18f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline).rectTransform.TopBand(6f, 6f, 64f, 26f);
        Ui.Label(card, PartShop.BuyPrice(kind, 1).ToString("N0", Ui.Culture) + " cr", 15f, Ui.Gold, UiWeight.SemiBold, TextAlignmentOptions.Midline).rectTransform.TopBand(6f, 6f, 92f, 22f);
    }

    void BuildPartDetail(Region region)
    {
        RectTransform box = region.Root;
        if (partPick < 0)
        {
            Ui.Para(box, "Pick a part to see it by tier: its size, Mass, price and what it does.", 18f, Ui.Dim).rectTransform.Stretch(0f, 10f, 0f, 0f);
            return;
        }
        var kind = (PartKind)partPick;
        PartDef def = PartDef.Of(kind);
        partTier = def.ClampTier(partTier);
        Player player = Player.Active;
        Ui.Cube(box, PartColor(kind)).rectTransform.TopLeft(0f, 4f, 62f, 66f);
        Ui.Label(box, def.NameAt(partTier), 28f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(78f, 0f, 2f, 38f);
        // The tier chips run right of the block, wrapping to more rows when the pane is too narrow for them all.
        int perRow = box.rect.width > 0f ? Mathf.Max(1, Mathf.FloorToInt((box.rect.width - 78f) / 44f)) : def.MaxTier;
        for (int t = 1; t <= def.MaxTier; t++)
        {
            int tier = t;
            Button b = Ui.Button(box, "T" + t, t == partTier ? UiButton.ChipOn : UiButton.Chip, () => partTier = tier, 15f);
            ((RectTransform)b.transform).TopLeft(78f + (t - 1) % perRow * 44f, 44f + (t - 1) / perRow * 30f, 40f, 26f);
        }
        float y = 84f + (def.MaxTier - 1) / perRow * 30f;
        Int3 size = def.SizeAt(partTier);
        Ui.Label(box, size.X + "x" + size.Y + "x" + size.Z + "  ·  " + Num(def.MassAt(partTier)) + " Mass  ·  " + PartShop.BuyPrice(kind, partTier).ToString("N0", Ui.Culture) + " cr", 18f, Ui.Dim)
          .rectTransform.TopBand(0f, 0f, y, 26f);
        y += 34f;
        TMP_Text summary = Ui.Para(box, def.Summary, 18f, Ui.Text);
        summary.rectTransform.TopBand(0f, 0f, y, 76f);
        y += 84f;

        Caption(box, "WHAT IT DOES AT T" + partTier).rectTransform.TopBand(0f, 0f, y, 22f);
        y += 24f;
        Ui.Para(box, StatsText(def, partTier), 17f, Ui.Text).rectTransform.TopBand(0f, 0f, y, 80f);
        y += 88f;

        Caption(box, "OWNED").rectTransform.TopBand(0f, 0f, y, 22f);
        TMP_Text owned = Ui.Label(box, "", 18f, Ui.Text, UiWeight.SemiBold);
        owned.rectTransform.TopBand(80f, 0f, y - 2f, 26f);
        y += 30f;
        bool shop = player != null && player.CanBuyMatter;
        Button buy = Ui.Button(box, "Buy T" + partTier + "  ·  " + PartShop.BuyPrice(kind, partTier).ToString("N0", Ui.Culture) + " cr",
                               shop ? UiButton.Primary : UiButton.Normal, () => player.TryBuyPart(kind, partTier), 18f);
        ((RectTransform)buy.transform).TopLeft(0f, y, 220f, 38f);
        buy.interactable = shop;
        Button sell = Ui.Button(box, "Sell one", UiButton.Normal, () => player.TrySellPart(kind, partTier), 18f);
        ((RectTransform)sell.transform).TopLeft(228f, y, 130f, 38f);
        y += 46f;
        Ui.Label(box, shop ? "Bought parts wait in Ready to place." : "Dock at a Trade station to buy or sell parts.", 15f, Ui.Dim).rectTransform.TopBand(0f, 0f, y, 22f);
        y += 34f;
        Caption(box, "PART MAKERS").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 24f;
        Ui.Para(box, "Part makers come next: they will build parts from materials, by order or kept in stock, like the machines on the Make tab.", 16f, Ui.Dim)
          .rectTransform.Stretch(0f, y, 0f, 0f);
        region.Refresh.Add(() =>
        {
            PartInventory inv = Inventory;
            int n = inv != null ? inv.Count(kind, partTier) : 0;
            owned.text = n > 0 ? n + " at T" + partTier : Ui.Colored("none at T" + partTier, Ui.HexDim);
            sell.interactable = shop && n > 0;
        });
    }

    /// <summary>A part's numbers at a tier, the ones that apply to it.</summary>
    static string StatsText(PartDef def, int tier)
    {
        var lines = new List<string>();
        float o = def.OutputScaleAt(tier), u = def.UseScaleAt(tier);
        if (def.Thrust > 0f) lines.Add("Thrust " + Num(def.Thrust * o / 1000f) + " kN");
        if (def.Torque > 0f) lines.Add("Torque " + Num(def.Torque * o / 1000f) + " kNm");
        if (def.Storage > 0f) lines.Add("Holds " + Num(def.Storage * o) + " Mass");
        if (def.EnergyCapacity > 0f) lines.Add("Stores " + Num(def.EnergyCapacity * o) + " kJ");
        if (def.PowerOutput > 0f) lines.Add("Makes " + Num(def.PowerOutput * o) + " kW");
        if (def.PowerUse > 0f) lines.Add("Uses " + Num(def.PowerUse * u) + " kW");
        if (def.Drones > 0) lines.Add(def.Drones + (def.Drones == 1 ? " drone" : " drones"));
        lines.Add("Builds in " + Num(def.BuildSecondsAt(tier)) + " s");
        return string.Join("   ·   ", lines);
    }
}
