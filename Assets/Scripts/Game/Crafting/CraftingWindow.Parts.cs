using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Parts tab: the parts in the cargo that build mode places from, every part by group with how many you have, and the chosen part by
/// tier: its size, Mass, price and what it does, buying and selling it at a Trade station, its blueprint (bought at a Quest station), and making it: what each takes,
/// ordering some and keeping some in stock (the Factories make them).
/// </summary>
public partial class CraftingWindow
{
    int partPage = -1;         // the group shown (PalettePages), -1 all
    int partPick = -1;         // the chosen part, as its PartKind index
    int partTier = 1;
    int partAmount = 1;
    string partFilter = "";    // the search under the group chips
    bool partsBlueprinted;     // the grid shows only parts with a blueprint owned (any tier)
    static readonly List<KeyValuePair<PartType, int>> heldParts = new List<KeyValuePair<PartType, int>>();

    /// <summary>The docked Trade station's shop for this tab. None while the First Hour teaches ordering a part: the tab is then as it is away from a station.</summary>
    static StationTrade PartsLedger() => FirstHourRunner.HidesShop ? null : ShopLedger();
    static bool PartsShopOpen => !FirstHourRunner.HidesShop && Player.Active != null && Player.Active.CanBuyMatter;

    void BuildParts(RectTransform page)
    {
        RectTransform leftBox = Ui.Node("Owned", page).Anchors(new Vector2(0f, 0f), new Vector2(0.3f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform left = Ui.Section(leftBox, "READY TO PLACE", "parts in the cargo");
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
        TMP_InputField search = Ui.Search(mid, "search parts...");
        RectTransform searchRect = search.GetComponent<RectTransform>();
        search.onValueChanged.AddListener(s => partFilter = s ?? "");
        fields.Add(search);
        Button blueprinted = Ui.Button(mid, "Blueprints only", UiButton.Chip, () => partsBlueprinted = !partsBlueprinted, 16f);
        RectTransform blueprintedRect = (RectTransform)blueprinted.transform;
        RectTransform gridBox = Ui.Node("Grid", mid).Stretch(12f, 88f, 6f, 12f);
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
            searchRect.TopBand(12f, 18f + 150f, y + 38f, 34f);
            blueprintedRect.TopRight(18f, y + 38f, 144f, 34f);
            Ui.Style(blueprinted, partsBlueprinted ? UiButton.ChipOn : UiButton.Chip);
            gridBox.offsetMax = new Vector2(-6f, -(y + 80f));
            if (partPick < 0) partPick = DefaultPart();
        });
        AddRegion(Tab.Parts, grid, () => unchecked(partPage * 131 + partPick * 7 + InventorySig() + partFilter.ToLowerInvariant().GetHashCode() * 17 + SoldHereSig() * 29 + (FirstHourRunner.Wanted.Count > 0 ? 7919 * (1 + (int)FirstHourRunner.Wanted[0]) : 0) + (partsBlueprinted ? 1 + BlueprintSig() * 3 : 0)), r => BuildPartGrid(r));

        RectTransform rightBox = Ui.Node("Part", page).Anchors(new Vector2(0.64f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        RectTransform right = Ui.Section(rightBox, "", "");
        // The detail scrolls when the window is too short for all of it.
        RectTransform detail = Ui.Scroll(Ui.Node("Body", right).Stretch(20f, 8f, 8f, 14f));
        AddRegion(Tab.Parts, detail,
                  () => unchecked(partPick * 31 + partTier * 7 + (PartsShopOpen ? 2 : FirstHourRunner.HidesShop ? 4 : 0) + BlueprintSig() * 131 + BlueprintDockSig() * 8209), r => BuildPartDetail(r));

        TopChip(Tab.Parts, () => { int n = 0; foreach (CraftingMachine m in crafting.Machines) if (m.Kind == CraftMachine.Factory) n++; return n == 0 ? "no Factory" : n + (n == 1 ? " Factory" : " Factories"); });
        TopChip(Tab.Parts, () => { int n = PartsReady(); return n + (n == 1 ? " part ready" : " parts ready"); }, () => Ui.Good);
    }

    static Blueprints OwnedBlueprints => Player.Active != null && Player.Active.State != null ? Player.Active.State.Blueprints : null;

    static int BlueprintSig()
    {
        Blueprints b = OwnedBlueprints;
        if (b == null) return 0;
        unchecked
        {
            int h = Player.Active.Creative ? 1 : 2;
            foreach (PartKind k in ShipCrafting.FactoryKinds) h = h * 11 + b.Top(k);
            return h;
        }
    }

    /// <summary>The parts in the flown ship's cargo (with any still waiting to go in), filled into heldParts.</summary>
    List<KeyValuePair<PartType, int>> HeldParts()
    {
        heldParts.Clear();
        int kinds = System.Enum.GetValues(typeof(PartKind)).Length;
        Player player = Player.Active;
        if (player == null) return heldParts;
        for (int k = 0; k < kinds; k++)
            for (int tier = 1; tier <= PartDef.Of((PartKind)k).MaxTier; tier++)
            {
                int n = player.OwnedParts((PartKind)k, tier);
                if (n > 0) heldParts.Add(new KeyValuePair<PartType, int>(new PartType((PartKind)k, tier), n));
            }
        return heldParts;
    }

    int PartsReady() { int n = 0; foreach (var kv in HeldParts()) n += kv.Value; return n; }

    static int OwnedCount(PartKind kind, int tier) => Player.Active != null ? Player.Active.OwnedParts(kind, tier) : 0;

    // The part shown before any is picked: the first one owned, else the first one sold.
    int DefaultPart()
    {
        List<KeyValuePair<PartType, int>> held = HeldParts();
        if (held.Count > 0) return (int)held[0].Key.Kind;
        return PalettePages.Count > 0 ? (int)PalettePages.Get(0).Kinds[0] : 0;
    }

    int InventorySig()
    {
        unchecked
        {
            int h = 3;
            foreach (var kv in HeldParts()) h = h * 31 + kv.Key.Slot * 1009 + kv.Value;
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
        List<KeyValuePair<PartType, int>> held = new List<KeyValuePair<PartType, int>>(HeldParts());
        foreach (var kv in held) OwnedRow(region, kv.Key.Kind, kv.Key.Tier, kv.Value);
        Ui.Note(region.Root, held.Count == 0
            ? "No parts in the cargo. Buy them at a Trade station, or make them with a Factory; build mode places from here."
            : "Build mode places parts from the cargo, and a part taken off goes back into it. Parts take cargo space: their Mass.", 80f);
    }

    void OwnedRow(Region region, PartKind kind, int tier, int count)
    {
        PartDef def = PartDef.Of(kind);
        bool picked = (int)kind == partPick && tier == partTier;
        RectTransform row = Ui.Row(region.Root, 52f, picked ? Ui.Selected : Ui.Card, picked ? Ui.Accent : Ui.CardEdge);
        Clickable(row, () => { if (AltHeld) OpenArchive(ArchivePartBase + (int)kind); else { partPick = (int)kind; partTier = tier; } });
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
        var shown = new List<PartKind>();
        for (int p = 0; p < PalettePages.Count; p++)
        {
            if (partPage >= 0 && p != partPage) continue;
            foreach (PartKind kind in PalettePages.Get(p).Kinds)
                if (MatchesPartFilter(kind)) shown.Add(kind);
        }
        // What the First Hour's goal is about comes first.
        IReadOnlyList<PartKind> wanted = FirstHourRunner.Wanted;
        for (int i = wanted.Count - 1; i >= 0; i--) if (shown.Remove(wanted[i])) shown.Insert(0, wanted[i]);
        // At a Trade station, what it doesn't sell comes last (each group keeps its order).
        StationTrade ledger = PartsLedger();
        if (ledger != null)
        {
            foreach (PartKind kind in shown) if (SoldHere(ledger, kind)) PartCard(region, kind);
            foreach (PartKind kind in shown) if (!SoldHere(ledger, kind)) PartCard(region, kind);
        }
        else foreach (PartKind kind in shown) PartCard(region, kind);
    }

    static bool SoldHere(StationTrade ledger, PartKind kind)
    {
        for (int t = 1; t <= PartDef.Of(kind).MaxTier; t++) if (ledger.SellsPart(kind, t)) return true;
        return false;
    }

    /// <summary>Which parts the docked station sells, so the grid re-orders when the station (or its offers) changes.</summary>
    static int SoldHereSig()
    {
        StationTrade ledger = PartsLedger();
        if (ledger == null) return 0;
        unchecked
        {
            int h = ledger.GetHashCode();
            foreach (PartKind kind in System.Enum.GetValues(typeof(PartKind))) h = h * 3 + (SoldHere(ledger, kind) ? 1 : 0);
            return h;
        }
    }

    /// <summary>The part's name or its group has the search text in it, and (Blueprints only) a blueprint for it is owned, at any tier.</summary>
    bool MatchesPartFilter(PartKind kind)
    {
        if (partsBlueprinted && !AnyBlueprint(kind)) return false;
        string f = partFilter.Trim();
        if (f.Length == 0) return true;
        if (PartDef.Of(kind).Name.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (PalettePages.Get(PalettePages.PageOf(kind)).Name.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return kind.ToString().IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool AnyBlueprint(PartKind kind)
    {
        for (int tier = 1; tier <= PartDef.Of(kind).MaxTier; tier++) if (HasBlueprint(new PartType(kind, tier))) return true;
        return false;
    }

    void PartCard(Region region, PartKind kind)
    {
        PartDef def = PartDef.Of(kind);
        bool picked = (int)kind == partPick;
        RectTransform card = Ui.Node("Card " + kind, region.Root);
        Image back = Ui.Frame(card, picked ? Ui.Selected : Ui.Card, picked ? Ui.Accent : Ui.CardEdge, true, 0.6f);
        var button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); if (AltHeld) { OpenArchive(ArchivePartBase + (int)kind); return; } if (partPick != (int)kind) partTier = 1; partPick = (int)kind; });
        GuideTag.Set(button, FirstHourGuide.PartCardKey(kind));
        Image cube = Ui.Cube(card, PartColor(kind));
        cube.rectTransform.anchorMin = cube.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        cube.rectTransform.pivot = new Vector2(0.5f, 1f);
        cube.rectTransform.anchoredPosition = new Vector2(0f, -12f);
        cube.rectTransform.sizeDelta = new Vector2(44f, 46f);
        int owned = 0;
        for (int t = 1; t <= def.MaxTier; t++) owned += OwnedCount(kind, t);
        Ui.Label(card, "x" + owned, 15f, owned > 0 ? Ui.Good : Ui.Faint, UiWeight.Bold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(8f, 4f, 40f, 20f);
        Ui.Label(card, def.Name, 18f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline).rectTransform.TopBand(6f, 6f, 64f, 26f);
        TMP_Text price = Ui.Label(card, PartShop.BuyPrice(kind, 1).ToString("N0", Ui.Culture) + " cr", 15f, Ui.Gold, UiWeight.SemiBold, TextAlignmentOptions.Midline);
        price.rectTransform.TopBand(6f, 6f, 92f, 22f);
        // Docked at a Trade station: what it has of the part (the lowest tier it sells), greyed out when it has none.
        region.Refresh.Add(() =>
        {
            StationTrade ledger = PartsLedger();
            string cost = PartShop.BuyPrice(kind, 1).ToString("N0", Ui.Culture) + " cr";
            if (ledger == null) { price.text = cost; price.color = Ui.Gold; return; }
            int total = 0;
            bool sells = false;
            for (int t = 1; t <= def.MaxTier; t++) if (ledger.SellsPart(kind, t)) { sells = true; total += ledger.PartsInStock(kind, t); }
            price.text = !sells ? "not sold here" : total > 0 ? cost + "  ·  " + total + " left" : "out of stock";
            price.color = sells && total > 0 ? Ui.Gold : Ui.Faint;
        });
    }

    void BuildPartDetail(Region region)
    {
        // One block in the scroll list, as tall as what's laid out in it.
        RectTransform box = Ui.Node("Detail", region.Root);
        var height = box.gameObject.AddComponent<LayoutElement>();
        height.preferredHeight = 200f;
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
        float width = region.Root.rect.width;
        int perRow = width > 0f ? Mathf.Max(1, Mathf.FloorToInt((width - 78f) / 44f)) : def.MaxTier;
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
        ArchiveLink(box, y, ArchivePartBase + (int)kind);
        y += 24f;
        string facts = PartFacts.Lines(kind, partTier, "<color=#" + Ui.HexDim + ">", "</color>");
        TMP_Text factsText = Ui.Para(box, facts, 17f, Ui.Text);
        float factsHeight = factsText.GetPreferredValues(facts, Mathf.Max(200f, box.rect.width), 0f).y + 6f;
        factsText.rectTransform.TopBand(0f, 0f, y, factsHeight);
        y += factsHeight + 8f;

        Caption(box, "OWNED").rectTransform.TopBand(0f, 0f, y, 22f);
        TMP_Text owned = Ui.Label(box, "", 18f, Ui.Text, UiWeight.SemiBold);
        owned.rectTransform.TopBand(80f, 0f, y - 2f, 26f);
        y += 30f;
        float shopTop = y;
        bool shop = PartsShopOpen;
        Button buy = Ui.Button(box, "Buy T" + partTier + "  ·  " + PartShop.BuyPrice(kind, partTier).ToString("N0", Ui.Culture) + " cr",
                               shop ? UiButton.Primary : UiButton.Normal, () => player.TryBuyPart(kind, partTier), 18f);
        ((RectTransform)buy.transform).TopLeft(0f, y, 204f, 38f);
        buy.interactable = shop;
        GuideTag.Set(buy, FirstHourGuide.PartBuyKey(kind));
        Button sell = Ui.Button(box, "Sell one", UiButton.Normal, () => player.TrySellPart(kind, partTier), 18f);
        ((RectTransform)sell.transform).TopLeft(210f, y, 90f, 38f);
        // Scrap: anywhere, all of the part's matter back into the cargo.
        var part = new PartType(kind, partTier);
        ConfirmClick scrapSure = null;
        Button scrap = Ui.Button(box, "Scrap", UiButton.Normal, () => scrapSure.Click(), 18f);
        ((RectTransform)scrap.transform).TopLeft(306f, y, 90f, 38f);
        scrapSure = new ConfirmClick(scrap, "Scrap", () => player.TryScrapPart(part.Kind, part.Tier), null, 0f);
        y += 44f;
        TMP_Text stockNote = Ui.Label(box, "", 15f, Ui.Dim);
        stockNote.rectTransform.TopBand(0f, 0f, y, 22f);
        if (shop) y += 24f;
        TMP_Text scrapNote = Ui.Para(box, "", 15f, Ui.Dim);
        scrapNote.rectTransform.TopBand(0f, 0f, y, 40f);
        y += 42f;
        TMP_Text where = Ui.Label(box, shop ? "Bought parts go into the cargo, by Mass." : "Dock at a Trade station to buy or sell parts.", 15f, Ui.Dim);
        where.rectTransform.TopBand(0f, 0f, y, 22f);
        y += 32f;
        if (FirstHourRunner.HidesShop)
        {
            foreach (Component c in new Component[] { buy, sell, scrap, stockNote, scrapNote, where }) c.gameObject.SetActive(false);
            y = shopTop;
        }
        else y = StationPanel(region, box, y);
        y = PartMaking(region, box, kind, y);
        height.preferredHeight = y + 6f;
        region.Refresh.Add(() =>
        {
            int n = OwnedCount(kind, partTier);
            owned.text = n > 0 ? n + " at T" + partTier + " in the cargo" : Ui.Colored("none at T" + partTier, Ui.HexDim);
            StationTrade ledger = shop ? PartsLedger() : null;
            string note = PartStockNote(ledger, kind, partTier);
            bool broke = ledger != null && n > 0 && ledger.Credits < PartShop.SellValue(kind, ((TradeStation)player.Station).BuyRate, partTier);
            sell.interactable = shop && n > 0 && !broke;
            buy.interactable = shop && (ledger == null || note.Length == 0);
            if (ledger != null && note.Length == 0) note = Ui.Colored("in stock " + ledger.PartsInStock(kind, partTier), Ui.HexGood);
            stockNote.text = broke ? Ui.Colored("The station is out of credits to buy it back", Ui.HexAmber) : note;
            ScrapResult can = PartScrap.Check(part, crafting.Parts, crafting.Storage);
            scrap.interactable = player != null && can == ScrapResult.Ok;
            scrapSure.Tick();
            scrapNote.text = ScrapNote(part, can);
        });
    }

    /// <summary>The blueprint and making block of the part detail: blueprint owned or for sale, what one takes, Order and Keep in stock.</summary>
    float PartMaking(Region region, RectTransform box, PartKind kind, float y)
    {
        Player player = Player.Active;
        var part = new PartType(kind, partTier);
        ICraftingPlan settings = crafting.Settings;
        Caption(box, "BLUEPRINT").rectTransform.TopBand(0f, 0f, y, 22f);
        if (!PartRecipes.CanMake(kind))
        {
            Ui.Label(box, Ui.Colored("Can't be made: buy it finished.", Ui.HexDim), 17f, Ui.Text).rectTransform.TopBand(110f, 0f, y - 2f, 26f);
            return y + 30f;
        }
        Blueprints bp = OwnedBlueprints;
        bool creative = player != null && player.Creative;
        bool has = creative || (bp != null && bp.Has(part));
        int top = bp != null ? bp.Top(kind) : 0;
        string owned = creative ? "every tier (Creative mode)" : top > 0 ? "owned up to T" + top + (top >= partTier ? "" : ": not T" + partTier) : "not owned";
        Ui.Label(box, has ? Ui.Colored(owned, Ui.HexGood) : Ui.Colored(owned, Ui.HexAmber), 17f, Ui.Text, UiWeight.SemiBold).rectTransform.TopBand(110f, 0f, y - 2f, 26f);
        y += 28f;
        if (!has)
        {
            StationTrade shop = BlueprintDock();
            bool sold = shop == null || shop.SellsBlueprint(kind, partTier);
            bool open = shop != null && sold;
            Button buyBp = Ui.Button(box, "Buy T" + partTier + " blueprint  ·  " + (open ? shop.BlueprintPrice(kind, partTier) : Blueprints.Price(kind, partTier)).ToString("N0", Ui.Culture) + " cr",
                                     open ? UiButton.Primary : UiButton.Normal, () => player.TryBuyBlueprint(kind, partTier), 17f);
            ((RectTransform)buyBp.transform).TopLeft(0f, y, 320f, 36f);
            buyBp.interactable = open;
            Ui.Label(box, open ? "unlocks T1–T" + partTier : !sold ? "this station doesn't sell it" : "at a Quest station", 15f, Ui.Dim).rectTransform.TopBand(328f, 0f, y, 36f);
            y += 44f;
        }

        Caption(box, "EACH TAKES").rectTransform.TopBand(0f, 0f, y, 22f);
        TMP_Text takes = Ui.Para(box, "", 16f, Ui.Text);
        takes.rectTransform.TopBand(110f, 0f, y - 1f, 46f);
        y += 50f;
        // How far one is being made, once its materials are there: shown only then (or while it waits for something).
        TMP_Text making = Ui.Label(box, "", 17f, Ui.Text, UiWeight.SemiBold);
        making.rectTransform.TopBand(0f, 0f, y - 2f, 24f);
        var makingBar = new Ui.Bar(box, false, false, 6f);
        makingBar.Track.TopBand(0f, 0f, y + 23f, 6f);
        y += 38f;
        Button minus = Ui.Button(box, "-", UiButton.Normal, () => partAmount = Mathf.Max(1, partAmount - 1), 20f);
        ((RectTransform)minus.transform).TopLeft(0f, y, 36f, 36f);
        TMP_InputField amount = Ui.Number(box, v => partAmount = Mathf.Clamp(Mathf.RoundToInt(v), 1, CraftingSettings.MaxParts), CraftingSettings.MaxParts, 19f);
        amount.GetComponent<RectTransform>().TopLeft(40f, y, 56f, 36f);
        Button plus = Ui.Button(box, "+", UiButton.Normal, () => partAmount = Mathf.Min(CraftingSettings.MaxParts, partAmount + 1), 20f);
        ((RectTransform)plus.transform).TopLeft(100f, y, 36f, 36f);
        Button order = null;
        order = Ui.Button(box, "Order", UiButton.Primary, () =>
        {
            if (settings.AddOrder(part, partAmount) != null) ShowOrderNote((RectTransform)order.transform);
            else if (crafting.TryGetComponent(out ShipAssembly a))
                a.Announce(settings.Orders.Count >= CraftingSettings.MaxOrders ? "Too many orders" : "Can't order that");
        }, 18f);
        ((RectTransform)order.transform).TopLeft(144f, y, 120f, 36f);
        GuideTag.Set(order, FirstHourGuide.PartOrderKey(part.Kind));
        Button keep = Ui.Button(box, "", UiButton.Normal, () => settings.SetOn(part, !settings.IsOn(part)), 17f);
        ((RectTransform)keep.transform).TopLeft(272f, y, 230f, 36f);
        y += 42f;
        TMP_Text who = Ui.Para(box, "", 15f, Ui.Dim);
        who.rectTransform.TopBand(0f, 0f, y, 44f);
        y += 48f;
        region.Refresh.Add(() =>
        {
            Ui.SetNumber(amount, partAmount);
            takes.text = PartNeedsText(part, 1, "    ");
            float done = MakingNow(part, out string progress);
            making.text = progress;
            if (makingBar.Track.gameObject.activeSelf != done >= 0f) makingBar.Track.gameObject.SetActive(done >= 0f);
            if (done >= 0f) makingBar.Show(done, 0f, 1f, 1f, Ui.Good);
            Ui.LabelOf(order).text = "Order " + partAmount;
            PartRule rule = settings.RuleOf(part);
            Ui.LabelOf(keep).text = settings.IsOn(part) ? "Stop keeping it in stock" : "Keep " + (rule != null ? rule.Min : 1) + " – " + (rule != null ? rule.Max : 2) + " in stock";
            who.text = FactoryNote(part);
        });
        return y;
    }

    // ------------------------------------------------------------------ "it went to the Make tab"

    const float OrderNoteSeconds = 2f, OrderGlowSeconds = 2.5f;
    RectTransform orderNote;
    CanvasGroup orderNoteGroup;
    float orderNoteUntil;

    /// <summary>A short popup over the Order button, and a glow on the Make tab, so the player goes to look at the order.</summary>
    void ShowOrderNote(RectTransform button)
    {
        UiPulse.Glow((RectTransform)tabButtons[(int)Tab.Make].transform, Ui.Accent, OrderGlowSeconds);
        if (orderNote == null)
        {
            // A child of the window, not of the part's details: those are made again when the order changes them.
            orderNote = Ui.Node("Order note", panel);
            orderNote.anchorMin = orderNote.anchorMax = new Vector2(0.5f, 0.5f);
            orderNote.pivot = new Vector2(0.5f, 0f);
            Ui.Frame(orderNote, new Color(0.02f, 0.035f, 0.055f, 1f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f), false, 0.5f);
            TMP_Text label = Ui.Label(orderNote, "Order added: see the 'Make' tab", 17f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline);
            label.rectTransform.Stretch();
            orderNote.sizeDelta = new Vector2(label.GetPreferredValues(label.text).x + 30f, 34f);
            orderNoteGroup = orderNote.gameObject.AddComponent<CanvasGroup>();
            orderNoteGroup.blocksRaycasts = false;
        }
        orderNote.gameObject.SetActive(true);
        orderNote.SetAsLastSibling();
        orderNote.position = button.TransformPoint(new Vector3(button.rect.center.x, button.rect.yMax, 0f));
        orderNote.anchoredPosition += new Vector2(0f, 6f);
        orderNoteGroup.alpha = 1f;
        orderNoteUntil = Time.unscaledTime + OrderNoteSeconds;
    }

    void TickOrderNote()
    {
        if (orderNote == null || !orderNote.gameObject.activeSelf) return;
        float left = orderNoteUntil - Time.unscaledTime;
        if (left <= 0f) HideOrderNote();
        else orderNoteGroup.alpha = Mathf.Clamp01(left / 0.4f);
    }

    void HideOrderNote()
    {
        if (orderNote != null && orderNote.gameObject.activeSelf) orderNote.gameObject.SetActive(false);
    }

    /// <summary>
    /// How far a part being made is (0 to 1), and the line that says so: what holds it up, or that an order of it waits for its materials.
    /// -1 when no Factory works on one (the line is then empty unless one is ordered).
    /// </summary>
    float MakingNow(PartType part, out string line)
    {
        CraftingMachine at = null;
        int factories = 0;
        foreach (CraftingMachine m in crafting.Machines)
        {
            if (!m.HasPartJob || !m.PartJob.Equals(part)) continue;
            if (m.Status == MachineStatus.Working) factories++;
            if (at == null || (m.Status == MachineStatus.Working ? 1f + m.PartProgress : m.PartProgress) > (at.Status == MachineStatus.Working ? 1f + at.PartProgress : at.PartProgress)) at = m;
        }
        line = "";
        if (at == null || at.Status == MachineStatus.NoInputs)
        {
            bool ordered = at != null;
            foreach (CraftOrder o in crafting.Settings.Orders) if (o.IsPart && o.Part.Equals(part)) ordered = true;
            if (ordered) line = Ui.Colored("Ordered  ·  ", Ui.HexAmber) + Ui.Colored("waits for its materials, or its turn", Ui.HexDim);
            return -1f;
        }
        string why = at.Status == MachineStatus.NoPower ? "no power" : at.Status == MachineStatus.TooHot ? "too hot" : at.Status == MachineStatus.StorageFull ? "the cargo is full"
                   : at.Status == MachineStatus.NoBlueprint ? "no blueprint" : null;
        line = Ui.Colored("Currently crafting  ", why == null ? Ui.HexGood : Ui.HexAmber) + Mathf.FloorToInt(at.PartProgress * 100f) + "%"
             + (why != null ? Ui.Colored("  ·  waits: " + why, Ui.HexAmber) : factories > 1 ? Ui.Colored("  ·  " + factories + " Factories", Ui.HexDim) : "");
        return at.PartProgress;
    }

    /// <summary>Who would make a part: the Factories, or why none can.</summary>
    string FactoryNote(PartType part)
    {
        int factories = 0, auto = 0;
        foreach (CraftingMachine m in crafting.Machines)
            if (m.Kind == CraftMachine.Factory) { factories++; if (!crafting.IsManual(m.Part)) auto++; }
        if (factories == 0) return Ui.Colored("No Factory on this ship or one docked to it: build one (Industry) to make parts.", Ui.HexAmber);
        if (!HasBlueprint(part)) return Ui.Colored("Factories need the " + part.Name + " blueprint to make it.", Ui.HexAmber);
        string lack = MissingForPart(part);
        string made = auto == 0 ? "Every Factory is Manual: orders wait for an Auto one." : auto + " Auto " + (auto == 1 ? "Factory makes" : "Factories make") + " orders top first, then stock rules";
        return lack != null ? made + Ui.Colored("  ·  no " + lack + " in the cargo yet", Ui.HexAmber) : made + ".";
    }
}
