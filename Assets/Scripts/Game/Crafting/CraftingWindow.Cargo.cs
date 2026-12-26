using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Cargo tab: the whole storage network (the flown ship and the ships docked to it with crossfeed on), what each matter is, where it is,
/// how fast it comes in or is used (over the last minute), what it is worth and what it is set aside for, then the parts in it; the chosen
/// one's details, selling and buying at a Trade station (where everything the station sells is listed, held or not), and ejecting matter as chips.
/// </summary>
public partial class CraftingWindow
{
    enum CargoGroup { All, Natural, Element, Material, Parts }
    enum CargoSort { Mass, Name, Value }

    readonly MinuteHistory minuteHeld = new MinuteHistory(MatterInfo.Count);
    float nextSample;
    ShipCrafting sampled;

    CargoGroup cargoGroup;
    CargoSort cargoSort;
    string cargoFilter = "";
    int cargoPick = -1;
    int cargoPartPick = -1;    // a part picked instead of a matter: its PartType.Slot
    TMP_InputField cargoSearch;
    RectTransform cargoPickedRow;  // the picked matter's row, when it is listed
    bool cargoReveal;              // scroll the list to the picked row once it is built
    static readonly List<KeyValuePair<PartType, int>> cargoParts = new List<KeyValuePair<PartType, int>>();
    static readonly Color[] ShipColors = { new Color(0.42f, 0.78f, 0.88f), new Color(0.72f, 0.5f, 0.86f), new Color(0.95f, 0.7f, 0.35f), new Color(0.5f, 0.86f, 0.5f) };

    // ------------------------------------------------------------------ the last minute

    /// <summary>Notes what the cargo holds once a second (while a ship is flown), for the rates over the last minute.</summary>
    void TrackCargo()
    {
        if (crafting != sampled) { sampled = crafting; minuteHeld.Clear(); }
        if (crafting == null || crafting.Storage == null || Time.unscaledTime < nextSample) return;
        nextSample = Time.unscaledTime + 1f;
        double[] row = minuteHeld.Next();
        for (int i = 0; i < row.Length; i++) row[i] = crafting.Storage.Amount((Matter)i);
    }

    /// <summary>What came in and what was used of a matter (or all, with -1) over the last minute: the rises and the falls between samples.</summary>
    void LastMinute(int matter, out float gained, out float used)
    {
        minuteHeld.LastMinute(matter, out double g, out double u);
        gained = (float)g; used = (float)u;
    }

    // ------------------------------------------------------------------ the page

    void BuildCargo(RectTransform page)
    {
        // The strip across the top: the network's fill, worth and last minute.
        RectTransform stripBox = Ui.Node("Network", page).TopBand(0f, 0f, 0f, 104f);
        RectTransform strip = Ui.Section(stripBox, "", "");
        Caption(strip, "THIS NETWORK").rectTransform.TopLeft(18f, 4f, 220f, 22f);
        TMP_Text used = Ui.Label(strip, "", 30f, Ui.Text, UiWeight.Bold);
        used.rectTransform.TopLeft(18f, 28f, 260f, 42f);
        RectTransform fill = Ui.Node("Fill", strip).TopBand(290f, 520f, 16f, 18f);
        Ui.Frame(fill, Ui.Track, new Color(0f, 0f, 0f, 0f), false, 0.3f);
        var segments = new RectTransform[4];
        Color[] groupColors = { new Color(0.62f, 0.62f, 0.66f), new Color(0.95f, 0.58f, 0.42f), new Color(0.98f, 0.78f, 0.45f), new Color(0.55f, 0.75f, 1f) };
        for (int i = 0; i < 4; i++)
        {
            segments[i] = Ui.Node("Segment", fill);
            Ui.Flat(segments[i], groupColors[i]);
        }
        TMP_Text legend = Ui.Label(strip, "", 15f, Ui.Dim);
        legend.rectTransform.TopBand(290f, 520f, 40f, 22f);
        Caption(strip, "WORTH AT A TRADE STATION").rectTransform.TopRight(250f, 10f, 250f, 20f);
        TMP_Text worth = Ui.Label(strip, "", 28f, Ui.Gold, UiWeight.Bold);
        worth.rectTransform.TopRight(250f, 30f, 250f, 40f);
        Caption(strip, "LAST MINUTE").rectTransform.TopRight(18f, 10f, 210f, 20f);
        TMP_Text minute = Ui.Label(strip, "", 22f, Ui.Text, UiWeight.SemiBold);
        minute.rectTransform.TopRight(18f, 32f, 210f, 36f);
        worth.alignment = minute.alignment = TextAlignmentOptions.MidlineRight;
        tabRefresh[(int)Tab.Cargo].Add(() =>
        {
            if (crafting == null || crafting.Storage == null) return;
            IMatterStore store = crafting.Storage;
            used.text = Num(store.Used) + Ui.Colored("<size=60%>  / " + Num(store.Capacity) + " Mass</size>", Ui.HexDim);
            float[] byGroup = new float[4];
            float total = 0f, matter = 0f;
            for (int i = 0; i < MatterInfo.Count; i++)
            {
                float a = store.Amount((Matter)i);
                byGroup[(int)MatterInfo.Group((Matter)i)] += a;
                matter += a;
                total += Economy.SaleValue((Matter)i, a);
            }
            byGroup[3] = Mathf.Max(0f, store.Used - matter); // parts (their Mass), listed on the Parts tab
            float cap = Mathf.Max(1f, store.Capacity), x = 0f;
            var parts = new List<string>();
            string[] groupNames = { "natural", "elements", "materials", "parts" };
            for (int g = 0; g < 4; g++)
            {
                float w = Mathf.Clamp01(byGroup[g] / cap);
                segments[g].anchorMin = new Vector2(x, 0f); segments[g].anchorMax = new Vector2(Mathf.Min(1f, x + w), 1f);
                segments[g].offsetMin = segments[g].offsetMax = Vector2.zero;
                x += w;
                if (byGroup[g] > 0.05f) parts.Add(Ui.Colored(groupNames[g], ColorUtility.ToHtmlStringRGB(groupColors[g])) + " " + Mathf.RoundToInt(100f * byGroup[g] / cap) + "%");
            }
            parts.Add("free " + Mathf.RoundToInt(100f * Mathf.Clamp01(store.Free / cap)) + "%");
            legend.text = string.Join("   ·   ", parts);
            worth.text = total.ToString("N0", Ui.Culture) + " cr";
            LastMinute(-1, out float gained, out float spent);
            minute.text = Ui.Colored("+" + Num(gained) + " in", Ui.HexGood) + Ui.Colored("  ·  ", Ui.HexDim) + Ui.Colored("-" + Num(spent) + " used", Ui.HexAmber);
        });

        // The list.
        RectTransform listBox = Ui.Node("Matter", page).Anchors(new Vector2(0f, 0f), new Vector2(0.68f, 1f), Vector2.zero, new Vector2(-8f, -120f));
        RectTransform list = Ui.Section(listBox, "", "");
        TMP_InputField search = cargoSearch = Ui.Search(list, "search...");
        search.GetComponent<RectTransform>().TopLeft(14f, 6f, 260f, 38f);
        search.onValueChanged.AddListener(s => cargoFilter = s ?? "");
        fields.Add(search);
        string[] groups = { "All", "Natural", "Elements", "Materials", "Parts" };
        var groupButtons = new Button[groups.Length];
        float gx = 288f;
        for (int i = 0; i < groups.Length; i++)
        {
            int index = i;
            groupButtons[i] = Ui.Button(list, groups[i], UiButton.Chip, () => cargoGroup = (CargoGroup)index, 16f);
            float w = 30f + groups[i].Length * 9f;
            ((RectTransform)groupButtons[i].transform).TopLeft(gx, 10f, w, 30f);
            gx += w + 6f;
        }
        cargoSort = CraftingPrefs.LoadSort(CargoSort.Mass);
        Button sort = Ui.Button(list, "", UiButton.Ghost, () => { cargoSort = (CargoSort)(((int)cargoSort + 1) % 3); CraftingPrefs.SaveSort(cargoSort); }, 16f);
        ((RectTransform)sort.transform).TopRight(12f, 10f, 140f, 30f);
        tabRefresh[(int)Tab.Cargo].Add(() =>
        {
            for (int i = 0; i < groupButtons.Length; i++) Ui.Style(groupButtons[i], (int)cargoGroup == i ? UiButton.ChipOn : UiButton.Chip);
            Ui.LabelOf(sort).text = "sort: " + cargoSort;
        });

        RectTransform head = Ui.Node("Columns", list).TopBand(14f, 22f, 52f, 22f);
        CargoColumns(head, true);
        RectTransform rowsView = Ui.Node("Rows", list).Stretch(10f, 76f, 6f, 40f);
        RectTransform rows = Ui.Scroll(rowsView, 3f);
        AddRegion(Tab.Cargo, rows, CargoSig, r => BuildCargoRows(r));
        TMP_Text where = Ui.Label(list, "", 15f, Ui.Dim);
        where.rectTransform.BottomBand(16f, 16f, 8f, 24f);
        tabRefresh[(int)Tab.Cargo].Add(() => where.text = WhereLegend());

        // At a Trade station: sells every matter down to its reserve, and keeps what the jobs still need.
        ConfirmClick spareSure = null;
        Button spare = Ui.Button(list, "Sell all but reserves", UiButton.Primary, () => spareSure.Click(), 16f);
        var spareRect = (RectTransform)spare.transform;
        spareRect.anchorMin = spareRect.anchorMax = spareRect.pivot = new Vector2(1f, 0f);
        spareRect.anchoredPosition = new Vector2(-14f, 5f);
        spareRect.sizeDelta = new Vector2(190f, 30f);
        spareSure = new ConfirmClick(spare, "Sell all but reserves", () => { if (Player.Active != null) Player.Active.TrySellSpare(); nextRefresh = 0f; }, () => where, 360f);
        spare.gameObject.SetActive(false);
        bool spareShown = false;
        int sparePays = -1;
        tabRefresh[(int)Tab.Cargo].Add(() =>
        {
            Player player = Player.Active;
            bool docked = player != null && player.CanBuyMatter;
            int pays = docked ? player.QuoteSpare() : 0;
            if (pays != sparePays)
            {
                sparePays = pays;
                spareSure.SureText = "Sure? (sells all but reserves for " + pays.ToString("N0", Ui.Culture) + " cr)";
            }
            spare.interactable = pays > 0;
            spareSure.Tick();
            if (docked == spareShown) return;
            spareShown = docked;
            spare.gameObject.SetActive(docked);
            where.rectTransform.BottomBand(16f, docked ? 214f : 16f, 8f, 24f);
        });

        // The chosen matter.
        RectTransform detailBox = Ui.Node("Detail", page).Anchors(new Vector2(0.68f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), new Vector2(0f, -120f));
        RectTransform detail = Ui.Section(detailBox, "", "");
        // The detail scrolls when the window is too short for all of it.
        RectTransform detailList = Ui.Scroll(Ui.Node("Body", detail).Stretch(18f, 6f, 8f, 12f));
        AddRegion(Tab.Cargo, detailList, () => unchecked(cargoPick * 31 + cargoPartPick * 7919 + (Player.Active != null && Player.Active.CanBuyMatter ? 1 : 0) + (Player.Active != null && Player.Active.CanGetMatterFree ? 2 : 0) + TransportSig(detailList) * 4099 + NetworkShipsSig() * 65537),
                  r => BuildCargoDetail(r));
        tabRefresh[(int)Tab.Cargo].Add(RefreshTargetList);

        TopChip(Tab.Cargo, () => crafting.GetComponent<Ship>() is Ship s && s.Record != null ? s.Record.Name : "");
        TopChip(Tab.Cargo, () =>
        {
            List<int> ships = NetworkShips();
            return ships.Count > 1 ? "+ " + (ships.Count - 1) + " docked (crossfeed on)" : "";
        }, () => Ui.Accent);
    }

    /// <summary>Picks a matter from outside the tab: a group or a search that would hide its row is cleared, and the list scrolls to it.</summary>
    void PickCargo(Matter m)
    {
        cargoPick = (int)m;
        cargoPartPick = -1;
        if (cargoGroup != CargoGroup.All && (int)MatterInfo.Group(m) != (int)cargoGroup - 1) cargoGroup = CargoGroup.All;
        string filter = cargoFilter.Trim();
        if (filter.Length > 0 && MatterInfo.DisplayName(m).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
        {
            cargoFilter = "";
            if (cargoSearch != null) cargoSearch.text = "";
        }
        cargoReveal = true;
    }

    /// <summary>Scrolls the list so the picked row is in the middle of it (as far as the list goes).</summary>
    void RevealCargoPick()
    {
        cargoReveal = false;
        if (cargoPickedRow == null) return;
        ScrollRect scroll = cargoPickedRow.GetComponentInParent<ScrollRect>();
        if (scroll == null) return;
        Canvas.ForceUpdateCanvases();
        RectTransform content = scroll.content;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float max = content.rect.height - scroll.viewport.rect.height;
        if (max <= 0f) return;
        float top = content.rect.yMax - content.InverseTransformPoint(cargoPickedRow.TransformPoint(new Vector3(0f, cargoPickedRow.rect.yMax, 0f))).y;
        float want = Mathf.Clamp(top - (scroll.viewport.rect.height - cargoPickedRow.rect.height) * 0.5f, 0f, max);
        scroll.verticalNormalizedPosition = 1f - want / max;
    }

    /// <summary>The list's column headers: matter, mass, where, per minute, value, set aside (the rows use the same fractions).</summary>
    void CargoColumns(RectTransform row, bool header)
    {
        if (!header) return;
        TMP_Text Head(string text, float x, float w, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            TMP_Text t = Caption(row, text);
            t.alignment = align;
            t.rectTransform.Anchors(new Vector2(x, 0f), new Vector2(x + w, 1f));
            return t;
        }
        Head("MATTER", 0f, 0.2f);
        Head("MASS", 0.2f, 0.09f, TextAlignmentOptions.MidlineRight);
        Head("WHERE (BAYS)", 0.31f, 0.22f);
        Head("PER MIN", 0.53f, 0.09f, TextAlignmentOptions.MidlineRight);
        Head("VALUE", 0.62f, 0.12f, TextAlignmentOptions.MidlineRight);
        Head("SET ASIDE", 0.76f, 0.24f);
    }

    int CargoSig()
    {
        unchecked
        {
            int h = (int)cargoGroup * 7 + (int)cargoSort;
            h = h * 31 + cargoFilter.GetHashCode();
            h = h * 31 + cargoPick;
            IMatterStore store = crafting.Storage;
            h = h * 31 + cargoPartPick;
            h = h * 31 + (ShopListed() ? 1 : 0);
            if (store != null) for (int i = 0; i < MatterInfo.Count; i++) h = h * 3 + (store.Amount((Matter)i) > 0.005f ? 1 : 0);
            foreach (var kv in CargoParts()) h = h * 31 + kv.Key.Slot * 1009 + kv.Value;
            // The order by value or mass changes as amounts change: looked at now and then.
            if (cargoSort != CargoSort.Name) h = h * 31 + CargoOrder(store);
            return h;
        }
    }

    readonly List<(float key, int matter)> cargoOrder = new List<(float, int)>();
    float nextOrder;
    int orderSig;
    CargoSort orderSort;

    /// <summary>
    /// Changes when the matters held change places in the list (by mass or value), looked at every 3 s so rows don't jump about. The rows are
    /// rebuilt only then: rebuilding them on a timer was a hitch and a pile of garbage every 3 s with nothing moved.
    /// </summary>
    int CargoOrder(IMatterStore store)
    {
        if (store == null) return 0;
        if (Time.unscaledTime < nextOrder && orderSort == cargoSort) return orderSig;
        nextOrder = Time.unscaledTime + 3f;
        orderSort = cargoSort;
        cargoOrder.Clear();
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            float a = store.Amount((Matter)i);
            if (a > 0.005f) cargoOrder.Add((cargoSort == CargoSort.Value ? Economy.SaleValue((Matter)i, a) : a, i));
        }
        cargoOrder.Sort((a, b) => a.key != b.key ? b.key.CompareTo(a.key) : a.matter.CompareTo(b.matter));
        orderSig = 17;
        foreach ((float _, int matter) in cargoOrder) orderSig = unchecked(orderSig * 31 + matter);
        return orderSig;
    }

    /// <summary>Matter not held is listed too: everything the station sells while docked at a Trade station, and anything while searching.</summary>
    bool ShopListed() => Player.Active != null && ((Player.Active.CanBuyMatter && Player.Active.Station is TradeStation) || Player.Active.CanGetMatterFree);

    /// <summary>The parts in the flown ship's cargo, filled into cargoParts.</summary>
    List<KeyValuePair<PartType, int>> CargoParts()
    {
        cargoParts.Clear();
        Ship own = crafting != null ? crafting.GetComponent<Ship>() : null;
        if (own != null && own.Hold != null) own.Hold.PartsHeld(cargoParts);
        cargoParts.Sort((a, b) => a.Key.Slot.CompareTo(b.Key.Slot));
        return cargoParts;
    }

    void BuildCargoRows(Region region)
    {
        IMatterStore store = crafting.Storage;
        cargoPickedRow = null;
        if (store == null) return;
        var shown = new List<Matter>();
        string filter = cargoFilter.Trim();
        bool shop = ShopListed();
        if (cargoGroup != CargoGroup.Parts)
            for (int i = 0; i < MatterInfo.Count; i++)
            {
                Matter m = (Matter)i;
                bool has = store.Amount(m) > 0.005f;
                if (!has && !(filter.Length > 0 || (shop && ShopSells(m)))) continue;
                if (cargoGroup != CargoGroup.All && (int)MatterInfo.Group(m) != (int)cargoGroup - 1) continue;
                if (filter.Length > 0 && MatterInfo.DisplayName(m).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                shown.Add(m);
            }
        switch (cargoSort)
        {
            case CargoSort.Mass: shown.Sort((a, b) => store.Amount(b).CompareTo(store.Amount(a))); break;
            case CargoSort.Value: shown.Sort((a, b) => Economy.SaleValue(b, store.Amount(b)).CompareTo(Economy.SaleValue(a, store.Amount(a)))); break;
            default: shown.Sort((a, b) => string.CompareOrdinal(MatterInfo.DisplayName(a), MatterInfo.DisplayName(b))); break;
        }
        // Held matter first; then what isn't held (the station's goods, or search hits), by name.
        var held = shown.FindAll(m => store.Amount(m) > 0.005f);
        var notHeld = shown.FindAll(m => store.Amount(m) <= 0.005f);
        notHeld.Sort((a, b) => string.CompareOrdinal(MatterInfo.DisplayName(a), MatterInfo.DisplayName(b)));
        var parts = new List<KeyValuePair<PartType, int>>();
        if (cargoGroup == CargoGroup.All || cargoGroup == CargoGroup.Parts)
            foreach (var kv in CargoParts())
                if (filter.Length == 0 || kv.Key.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) parts.Add(kv);
        // Show the top row before anything is picked, like the mockup: the detail pane is never blank while there is cargo.
        if (cargoPick < 0 && cargoPartPick < 0)
        {
            if (held.Count > 0) cargoPick = (int)held[0];
            else if (parts.Count > 0) cargoPartPick = parts[0].Key.Slot;
        }
        foreach (Matter m in held) CargoRow(region, m);
        if (parts.Count > 0)
        {
            Caption(Ui.Row(region.Root, 26f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f)), "PARTS").rectTransform.Stretch(6f, 6f, 0f, 0f);
            foreach (var kv in parts) CargoPartRow(region, kv.Key, kv.Value);
        }
        if (notHeld.Count > 0)
        {
            Caption(Ui.Row(region.Root, 26f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f)), shop ? "NOT HELD: FOR SALE HERE" : "NOT HELD").rectTransform.Stretch(6f, 6f, 0f, 0f);
            foreach (Matter m in notHeld) CargoRow(region, m);
        }
        if (held.Count + notHeld.Count + parts.Count == 0) Ui.Note(region.Root, store.IsEmpty && parts.Count == 0 && filter.Length == 0 ? "The cargo is empty." : "Nothing matches.");
    }

    /// <summary>A part in the cargo: how many, their Mass and worth, and what they're kept for.</summary>
    void CargoPartRow(Region region, PartType part, int count)
    {
        bool picked = part.Slot == cargoPartPick;
        RectTransform row = Ui.Row(region.Root, 34f, picked ? Ui.Selected : new Color(1f, 1f, 1f, 0.025f), picked ? new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f) : new Color(0f, 0f, 0f, 0f));
        Clickable(row, () => { if (AltHeld) OpenArchive(ArchivePartBase + (int)part.Kind); else { cargoPartPick = part.Slot; cargoPick = -1; } });
        RectTransform cells = Ui.Node("Cells", row).Stretch(4f, 0f, 12f, 0f);
        RectTransform Cell(float x, float w) => Ui.Node("Cell", cells).Anchors(new Vector2(x, 0f), new Vector2(x + w, 1f));
        RectTransform name = Cell(0f, 0.2f);
        Ui.Cube(name, PartColor(part.Kind)).rectTransform.TopLeft(2f, 5f, 22f, 24f);
        Ui.Label(name, part.Name, 19f, Ui.Text, UiWeight.SemiBold).rectTransform.Stretch(28f, 0f, 0f, 0f);
        Ui.Label(Cell(0.2f, 0.09f), Num(part.Mass * count), 19f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        Ui.Label(Cell(0.31f, 0.22f), "x" + count + Ui.Colored("  ·  " + Num(part.Mass) + " each", Ui.HexDim), 16f, Ui.Text, UiWeight.SemiBold);
        Ui.Label(Cell(0.62f, 0.12f), (PartShop.SellValue(part.Kind, Economy.StationBuyRate, part.Tier) * count).ToString("N0", Ui.Culture) + " cr", 18f, Ui.Gold, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        TMP_Text aside = Ui.Label(Cell(0.76f, 0.24f), "", 15f, Ui.Dim, UiWeight.SemiBold);
        region.Refresh.Add(() => aside.text = PartAsideText(part));
    }

    /// <summary>What a part is kept for: its stock rule and its orders.</summary>
    string PartAsideText(PartType part)
    {
        ICraftingPlan settings = crafting.Settings;
        var parts = new List<string>();
        PartRule rule = settings.RuleOf(part);
        if (rule != null && settings.IsOn(part)) parts.Add(Ui.Colored("keep " + rule.Min + "–" + rule.Max, Ui.HexAccent));
        foreach (CraftOrder o in settings.Orders)
            if (o.IsPart && o.Part.Slot == part.Slot) parts.Add(Ui.Colored("ordered " + Mathf.CeilToInt(o.Left - 0.001f) + " more", Ui.HexAccent));
        return string.Join(", ", parts);
    }

    /// <summary>Makes a list row clickable: its fill takes the pointer (Ui.Row's doesn't) and a click runs Pick.</summary>
    /// <summary>Alt is held: Alt+click on a cargo row opens its Archives entry.</summary>
    static bool AltHeld => UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.altKey.isPressed;

    static void Clickable(RectTransform row, Action pick)
    {
        if (!row.TryGetComponent(out Image image)) image = Ui.Flat(row, new Color(0f, 0f, 0f, 0f));
        image.raycastTarget = true;
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); pick(); });
    }

    void CargoRow(Region region, Matter m)
    {
        bool picked = (int)m == cargoPick && cargoPartPick < 0;
        RectTransform row = Ui.Row(region.Root, 34f, picked ? Ui.Selected : new Color(1f, 1f, 1f, 0.025f), picked ? new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f) : new Color(0f, 0f, 0f, 0f));
        if (picked) cargoPickedRow = row;
        Clickable(row, () => { if (AltHeld) OpenArchive((int)m); else { cargoPick = (int)m; cargoPartPick = -1; } });
        row.gameObject.AddComponent<ClickCatcher>().On = e => { if (e.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right) OpenMatterMenu(m, e.position); };
        RectTransform cells = Ui.Node("Cells", row).Stretch(4f, 0f, 12f, 0f);
        RectTransform Cell(float x, float w) => Ui.Node("Cell", cells).Anchors(new Vector2(x, 0f), new Vector2(x + w, 1f));

        RectTransform name = Cell(0f, 0.2f);
        Swatch(name, m, 6f, 11f);
        Ui.Label(name, MatterInfo.DisplayName(m), 19f, Ui.Text, UiWeight.SemiBold).rectTransform.Stretch(24f, 0f, 0f, 0f);
        TMP_Text mass = Ui.Label(Cell(0.2f, 0.09f), "", 19f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        RectTransform whereCell = Cell(0.31f, 0.22f);
        RectTransform whereBar = Ui.Node("Where", whereCell);
        whereBar.anchorMin = new Vector2(0f, 0.5f); whereBar.anchorMax = new Vector2(0.45f, 0.5f);
        whereBar.offsetMin = new Vector2(0f, -4f); whereBar.offsetMax = new Vector2(0f, 4f);
        Ui.Flat(whereBar, Ui.Track);
        TMP_Text whereText = Ui.Label(whereCell, "", 15f, Ui.Dim);
        whereText.rectTransform.Anchors(new Vector2(0.48f, 0f), new Vector2(1f, 1f));
        TMP_Text rate = Ui.Label(Cell(0.53f, 0.09f), "", 18f, Ui.Good, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        TMP_Text value = Ui.Label(Cell(0.62f, 0.12f), "", 18f, Ui.Gold, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        TMP_Text aside = Ui.Label(Cell(0.76f, 0.24f), "", 15f, Ui.Dim, UiWeight.SemiBold);
        var segments = new List<Image>();
        region.Refresh.Add(() =>
        {
            float held = Have(m);
            mass.text = Num(held);
            value.text = Economy.SaleValue(m, held).ToString("N0", Ui.Culture) + " cr";
            value.color = MatterInfo.Tradeable(m) ? Ui.Gold : Ui.Bad; // no one will buy it
            LastMinute((int)m, out float gained, out float spent);
            float net = gained - spent;
            rate.text = Mathf.Abs(net) < 0.05f ? "" : (net > 0f ? "+" : "-") + Num(Mathf.Abs(net));
            rate.color = net > 0f ? Ui.Good : Ui.Amber;
            // What a job needs comes first: the column is narrow, and it is the one not to sell by mistake.
            string asideText = AsideText(m), stockText = ShopStockText(m), jobText = JobNeedText(m);
            if (stockText.Length > 0) asideText = asideText.Length > 0 ? stockText + "  ·  " + asideText : stockText;
            if (jobText.Length > 0) asideText = Ui.Colored(jobText, Ui.HexAmber) + (asideText.Length > 0 ? "  ·  " + asideText : "");
            aside.text = asideText;
            // Where: a bar split by ship, and the ships' names.
            List<(int ship, float amount)> by = HeldBy(m);
            while (segments.Count < by.Count) segments.Add(Ui.Flat(Ui.Node("Ship", whereBar), Color.white));
            float x = 0f;
            var names = new List<string>();
            List<int> ships = NetworkShips();
            for (int i = 0; i < segments.Count; i++)
            {
                bool on = i < by.Count;
                segments[i].gameObject.SetActive(on);
                if (!on) continue;
                float w = held > 0f ? by[i].amount / held : 0f;
                RectTransform rt = segments[i].rectTransform;
                rt.anchorMin = new Vector2(x, 0f); rt.anchorMax = new Vector2(Mathf.Min(1f, x + w), 1f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                segments[i].color = ShipColors[Mathf.Max(0, ships.IndexOf(by[i].ship)) % ShipColors.Length];
                x += w;
                names.Add(ShipName(by[i].ship));
            }
            whereText.text = string.Join(" · ", names);
        });
    }

    /// <summary>The ships of the storage network, the flown one first.</summary>
    List<int> NetworkShips()
    {
        var ships = new List<int>();
        Ship own = crafting != null ? crafting.GetComponent<Ship>() : null;
        if (own != null) ships.Add(own.Id);
        BayNetwork bays = own != null && own.Hold != null ? own.Hold.Bays : null;
        if (bays != null) for (int i = 0; i < bays.Count; i++) if (!ships.Contains(bays[i].ShipId)) ships.Add(bays[i].ShipId);
        return ships;
    }

    /// <summary>How much of a matter each ship of the network holds, the most first.</summary>
    List<(int ship, float amount)> HeldBy(Matter m)
    {
        var by = new List<(int, float)>();
        Ship own = crafting.GetComponent<Ship>();
        BayNetwork bays = own != null && own.Hold != null ? own.Hold.Bays : null;
        if (bays == null) return by;
        for (int i = 0; i < bays.Count; i++)
        {
            float a = bays[i].State.Amount(m);
            if (a <= 0.0001f) continue;
            int k = by.FindIndex(e => e.Item1 == bays[i].ShipId);
            if (k < 0) by.Add((bays[i].ShipId, a)); else by[k] = (by[k].Item1, by[k].Item2 + a);
        }
        by.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return by;
    }

    static string ShipName(int id)
    {
        Ship s = Ship.Find(id);
        return s != null && s.Record != null && !string.IsNullOrEmpty(s.Record.Name) ? s.Record.Name : "Ship " + id;
    }

    string WhereLegend()
    {
        if (crafting == null) return "";
        List<int> ships = NetworkShips();
        var parts = new List<string>();
        for (int i = 0; i < ships.Count; i++)
            parts.Add(Ui.Colored(ShipName(ships[i]), ColorUtility.ToHtmlStringRGB(ShipColors[i % ShipColors.Length])) + (i == 0 ? " (flown)" : " (docked)"));
        return "WHERE:  " + string.Join("    ", parts);
    }

    /// <summary>"a job needs 200": what the accepted Delivery jobs still want of a matter. Empty for none.</summary>
    static string JobNeedText(Matter m)
    {
        PlayerState state = JobState;
        if (state == null) return "";
        float need = state.Jobs.StillWanted(m, out int jobs);
        return jobs == 0 ? "" : (jobs == 1 ? "a job needs " : jobs + " jobs need ") + Num(need);
    }

    /// <summary>What a matter is kept for: its reserve, its stock rules and the orders it is an ingredient of.</summary>
    string AsideText(Matter m)
    {
        ICraftingPlan settings = crafting.Settings;
        var parts = new List<string>();
        float reserve = Player.Active != null ? Player.Active.Reserved(m) : 0f;
        if (reserve > 0f) parts.Add(Ui.Colored("reserve " + Num(reserve), Ui.HexAccent));
        if (Recipes.For(m) != null && settings.IsOn(m)) parts.Add(Ui.Colored("keep " + Num(settings.Min(m)) + "–" + Num(settings.Max(m)), Ui.HexAccent));
        foreach (CraftingMachine machine in crafting.Machines)
            if (ManualMakes(machine, out MachineSetup s) && s.Subject == m) { parts.Add(Ui.Colored("Manual " + Num(s.Min) + "–" + Num(s.Max), Ui.HexAccent)); break; }
        foreach (CraftOrder o in settings.Orders)
        {
            if (o.IsPart)
            {
                float need = PartRecipes.Needs(o.Part, m) * Mathf.Ceil(o.Left - 0.001f);
                if (need > 0f) parts.Add(Ui.Colored(Num(need) + " for " + o.Name, Ui.HexAmber));
                continue;
            }
            if (o.Subject == m) { parts.Add(Ui.Colored("ordered " + Num(o.Left) + " more", Ui.HexAccent)); continue; }
            Recipe r = Recipes.For(o.Subject);
            if (r == null) continue;
            foreach (RecipePart p in r.Parts) if (p.Matter == m) parts.Add(Ui.Colored(Num(o.Left * p.Share) + " for " + MatterInfo.DisplayName(o.Subject), Ui.HexAmber));
        }
        return string.Join(", ", parts);
    }

    // ------------------------------------------------------------------ the docked station's limits

    /// <summary>The docked Trade station's credit pool and stock (null when not docked at one, and in Creative mode, where the shop is free).</summary>
    static StationTrade ShopLedger()
    {
        Player p = Player.Active;
        return p != null && !p.Creative && p.CanBuyMatter ? p.Ledger : null;
    }

    /// <summary>The docked station sells this matter (in stock or not); without a station's limits, what Trade stations sell at all.</summary>
    static bool ShopSells(Matter m)
    {
        Player p = Player.Active;
        if (p != null && p.CanGetMatterFree) return MatterShop.IsForSale(m);
        StationTrade ledger = ShopLedger();
        return ledger != null ? ledger.SellsMatter(m) : MatterShop.IsForSale(m);
    }

    /// <summary>"in stock 120", or the restock time dim when it is out, for a matter the docked station sells. Empty otherwise.</summary>
    static string ShopStockText(Matter m)
    {
        StationTrade ledger = ShopLedger();
        if (ledger == null || !ledger.SellsMatter(m)) return "";
        int stock = ledger.MatterInStock(m);
        if (stock > 0) return Ui.Colored("stock " + stock.ToString("N0", Ui.Culture), Ui.HexGood);
        double wait = ledger.SecondsToStock(TradeRules.MatterKey(m), 1);
        return Ui.Colored(wait >= 0.0 ? "out of stock · back in " + TradeRules.Duration(wait) : "out of stock", Ui.HexDim);
    }

    /// <summary>What a stock line is called: a part with its tier, a blueprint, or a matter.</summary>
    static string OfferName(StockOffer o)
    {
        switch (o.Kind)
        {
            case StockKind.Part: return PartDef.Of(o.Part).NameAt(o.Tier);
            case StockKind.Blueprint: return PartDef.Of(o.Part).NameAt(o.Tier) + " blueprint";
            default: return MatterInfo.DisplayName(o.Matter);
        }
    }

    /// <summary>
    /// The docked Trade station's block: its credit pool and when it refills, and its 3 locked slots of better stock with the Mass still to trade
    /// to reveal each. Returns the y below it. Nothing is added when no station is docked at (the block's height is 0).
    /// </summary>
    float StationPanel(Region region, RectTransform box, float y)
    {
        StationTrade ledger = ShopLedger();
        if (ledger == null) return y;
        Caption(box, "THIS STATION").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 24f;
        TMP_Text pool = Ui.Label(box, "", 17f, Ui.Text, UiWeight.SemiBold);
        pool.rectTransform.TopBand(0f, 0f, y, 26f);
        y += 28f;
        TMP_Text slots = Ui.Para(box, "", 16f, Ui.Text);
        slots.rectTransform.TopBand(0f, 0f, y, 76f);
        y += 84f;
        region.Refresh.Add(() =>
        {
            StationTrade l = ShopLedger();
            if (l == null) return;
            int credits = l.Credits;
            string refill = credits >= l.CreditMax ? "" : "  ·  full in " + TradeRules.Duration(l.SecondsUntilFull);
            pool.text = Ui.Colored(credits.ToString("N0", Ui.Culture), credits > l.CreditMax * 0.2f ? Ui.HexGood : Ui.HexAmber) + Ui.Colored(" / " + l.CreditMax.ToString("N0", Ui.Culture) + " cr to pay out" + refill, Ui.HexDim);
            var lines = new List<string>();
            for (int i = 0; i < TradeRules.LockedSlots; i++)
            {
                StockOffer o = l.LockedOffer(i);
                float left = l.MassToUnlock(i);
                lines.Add(left <= 0f && o != null
                    ? Ui.Colored("Unlocked: ", Ui.HexGood) + OfferName(o)
                    : Ui.Colored("Locked: ", Ui.HexDim) + "Trade " + Mathf.CeilToInt(left).ToString("N0", Ui.Culture) + " more Mass to unlock");
            }
            slots.text = string.Join("\n", lines);
        });
        return y;
    }

    /// <summary>"Out of stock: restocks in 12 min" (or that the station doesn't sell it); empty when it is in stock.</summary>
    static string PartStockNote(StationTrade ledger, PartKind kind, int tier)
    {
        if (ledger == null) return "";
        if (!ledger.SellsPart(kind, tier)) return "This station doesn't sell it";
        if (ledger.PartsInStock(kind, tier) > 0) return "";
        double wait = ledger.SecondsToPart(kind, tier);
        return wait >= 0.0 ? "Out of stock: restocks in " + TradeRules.Duration(wait) : "Out of stock";
    }

    // ------------------------------------------------------------------ the chosen matter

    void BuildCargoDetail(Region region)
    {
        // One block in the scroll list, as tall as what's laid out in it.
        RectTransform box = Ui.Node("Detail", region.Root);
        var height = box.gameObject.AddComponent<LayoutElement>();
        height.preferredHeight = 200f;
        if (cargoPartPick >= 0 && PartType.TryFromSlot(cargoPartPick, out PartType part))
        {
            height.preferredHeight = CargoPartDetail(region, box, part);
            return;
        }
        if (cargoPick < 0 || cargoPick >= MatterInfo.Count)
        {
            Ui.Para(box, "Pick a matter on the left to see where it is held, what uses it, and to sell or buy it at a Trade station.", 18f, Ui.Dim).rectTransform.Stretch(0f, 10f, 0f, 0f);
            return;
        }
        var m = (Matter)cargoPick;
        Player player = Player.Active;
        float y = 6f;
        Swatch(box, m, 0f, y + 12f, 16f);
        Ui.Label(box, MatterInfo.DisplayName(m), 28f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(24f, 0f, y, 40f);
        y += 40f;
        TMP_Text sub = Ui.Label(box, "", 17f, Ui.Dim);
        sub.rectTransform.TopBand(0f, 0f, y, 24f);
        y += 36f;

        Caption(box, "HELD IN").rectTransform.TopBand(0f, 0f, y, 22f);
        ArchiveLink(box, y, (int)m);
        y += 24f;
        TMP_Text held = Ui.Para(box, "", 17f, Ui.Text);
        held.rectTransform.TopBand(0f, 0f, y, 72f);
        y += 80f;

        Caption(box, "SELL / BUY").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        bool tradeable = MatterInfo.Tradeable(m); // Organic Goo: no one will buy it
        bool trade = player != null && player.CanBuyMatter && player.Station is TradeStation && tradeable;
        var buys = new List<Button>();
        TMP_Text buyNote = null;
        string priceLine = null;
        // Sell 1, 10, 100 or all of it, like Eject; the line beside them says what all of it is worth.
        var sells = new List<(Button button, float amount)>();
        float sx = 0f;
        TMP_Text worth = null;
        ConfirmClick sellAll = null;
        foreach (float n in new[] { 1f, 10f, 100f, -1f })
        {
            float amount = n;
            Button b = Ui.Button(box, "Sell " + (n < 0f ? "All" : n.ToString("0", Ui.Culture)), n < 0f && trade ? UiButton.Primary : UiButton.Normal,
                                 () => { if (amount >= 0f) player.TrySellMatter(m, amount); else sellAll.Click(); }, 17f);
            ((RectTransform)b.transform).TopLeft(sx, y, 96f, 34f);
            sx += 102f;
            b.interactable = trade;
            if (!tradeable) b.gameObject.SetActive(false); // no one buys it: no Sell buttons
            sells.Add((b, n));
            if (n < 0f) sellAll = new ConfirmClick(b, "Sell All", () => player.TrySellMatter(m, Have(m)), () => worth);
        }
        worth = Ui.Label(box, "", 16f, Ui.Gold, UiWeight.SemiBold);
        if (tradeable) worth.rectTransform.TopLeft(sx + 6f, y, 200f, 34f);
        else { worth.rectTransform.TopBand(0f, 0f, y, 34f); worth.color = Ui.Bad; }
        y += 40f;
        if (player != null && player.CanGetMatterFree)
        {
            // Creative mode: any matter, free, wherever the ship is.
            float x = 0f;
            foreach (float n in new[] { 1f, 10f, 100f })
            {
                float amount = n;
                Button b = Ui.Button(box, "Add " + n, UiButton.Normal, () => player.TryBuyMatter(m, amount), 17f);
                ((RectTransform)b.transform).TopLeft(x, y, 96f, 34f);
                x += 102f;
            }
            Ui.Label(box, "free (creative)", 16f, Ui.Dim).rectTransform.TopLeft(x + 6f, y, 160f, 34f);
            y += 40f;
        }
        else if (trade && ShopSells(m))
        {
            var station = (TradeStation)player.Station;
            float x = 0f;
            foreach (float n in new[] { 1f, 10f, 100f })
            {
                float amount = n;
                Button b = Ui.Button(box, "Buy " + n, UiButton.Normal, () => player.TryBuyMatter(m, amount), 17f);
                ((RectTransform)b.transform).TopLeft(x, y, 96f, 34f);
                x += 102f;
                buys.Add(b);
            }
            TMP_Text priceText = Ui.Label(box, MatterShop.UnitPrice(m, station.MatterMarkup).ToString("0.0#", Ui.Culture) + " cr each", 16f, Ui.Dim);
            priceText.rectTransform.TopLeft(x + 6f, y, 260f, 34f);
            buyNote = priceText;
            y += 40f;
        }
        TMP_Text shopNote = Ui.Label(box, trade || (player != null && player.CanGetMatterFree) ? "" : (player != null ? player.MatterShopClosedReason : "") ?? "", 15f, Ui.Dim);
        shopNote.rectTransform.TopBand(0f, 0f, y, 22f);
        y += 34f;
        if (tradeable) y = ReserveBlock(region, box, y, m);

        y = StationPanel(region, box, y);

        // Eject: out of the cargo as chips, anywhere.
        Caption(box, "EJECT AS CHIPS").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        var ejects = new List<Button>();
        float ex = 0f;
        foreach (float n in new[] { 1f, 10f, 100f, -1f })
        {
            float amount = n;
            Button b = Ui.Button(box, n < 0f ? "All" : n.ToString("0", Ui.Culture), UiButton.Normal, () => player.TryEjectMatter(m, amount < 0f ? Have(m) : amount), 17f);
            ((RectTransform)b.transform).TopLeft(ex, y, 72f, 34f);
            ex += 78f;
            ejects.Add(b);
        }
        y += 44f;

        y = BuildTransportBlock(region, box, y, m);

        // Used By is always shown, under the Transport block; the detail scrolls when it is taller than the window.
        TMP_Text usedCap = Caption(box, "USED BY");
        usedCap.rectTransform.TopBand(0f, 0f, y, 22f);
        TMP_Text usedBy = Ui.Para(box, UsedByText(m), 17f, Ui.Text);
        usedBy.rectTransform.TopBand(0f, 0f, y + 24f, 10f);
        usedBy.ForceMeshUpdate();
        float usedHeight = Mathf.Max(24f, usedBy.GetPreferredValues(usedBy.text, Mathf.Max(200f, region.Root.rect.width), 0f).y);
        usedBy.rectTransform.Height(usedHeight + 4f);
        height.preferredHeight = y + 24f + usedHeight + 16f;

        region.Refresh.Add(() =>
        {
            float have = Have(m);
            sub.text = MatterInfo.Group(m) + "  ·  " + Num(have) + " Mass  ·  worth " + Economy.SaleValue(m, have).ToString("N0", Ui.Culture) + " cr";
            var lines = new List<string>();
            foreach ((int ship, float amount) in HeldBy(m)) lines.Add(ShipName(ship) + Ui.Colored("  ·  ", Ui.HexDim) + Num(amount));
            held.text = lines.Count > 0 ? string.Join("\n", lines) : Ui.Colored("none held", Ui.HexDim);
            var one = new float[ShipStorage.MatterCount];
            one[(int)m] = have;
            StationTrade pool = trade ? ShopLedger() : null;
            int allWorth = CargoSale.Quote(one, trade ? ((TradeStation)player.Station).BuyRate : Economy.StationBuyRate, pool);
            sellAll.SureText = "Sure? (sells " + Num(have) + " for " + allWorth.ToString("N0", Ui.Culture) + " cr)";
            sellAll.Tick();
            worth.text = !tradeable ? "No one will buy it" : "all: " + allWorth.ToString("N0", Ui.Culture) + " cr" + (pool != null && allWorth < Economy.SaleValue(m, have, ((TradeStation)player.Station).BuyRate) ? " (pool)" : "");
            foreach ((Button b, float amount) in sells) b.interactable = trade && have > 0.005f && (amount < 0f || have >= amount * 0.999f);
            if (buyNote != null)
            {
                // The station sells only what it has in stock: Buy greys out when it has none, and the line says when it restocks.
                StationTrade ledger = ShopLedger();
                int stock = ledger != null ? ledger.MatterInStock(m) : int.MaxValue;
                for (int i = 0; i < buys.Count; i++) buys[i].interactable = stock >= 1;
                string stockText = ledger != null ? ShopStockText(m) : "";
                priceLine = priceLine ?? buyNote.text;
                buyNote.text = stockText.Length > 0 ? priceLine + "  ·  " + stockText : priceLine;
            }
            foreach (Button b in ejects) b.interactable = player != null && have >= CannonChips.MinMass;
        });
    }

    /// <summary>
    /// The KEEP IN RESERVE block of a matter's detail, from y down: for each ship that shares the storage a slider in steps of 10 and a field for any
    /// amount, and what the reserves do. Returns the y below it.
    /// </summary>
    float ReserveBlock(Region region, RectTransform box, float y, Matter m)
    {
        PlayerState saved = JobState;
        if (saved == null) return y;
        Caption(box, "KEEP IN RESERVE").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        List<int> ships = NetworkShips();
        for (int i = 0; i < ships.Count; i++)
        {
            VesselRecord record = Ship.Find(ships[i])?.Record;
            if (record == null) continue;
            if (ships.Count > 1)
            {
                TMP_Text name = Ui.Label(box, "", 16f, ShipColors[i % ShipColors.Length]);
                name.rectTransform.TopBand(0f, 0f, y, 22f);
                int id = ships[i];
                region.Refresh.Add(() => name.text = ShipName(id) + Ui.Colored("  ·  holds " + Num(HeldOn(id, m)), Ui.HexDim));
                y += 22f;
            }
            ReserveRow(region, box, y, m, record);
            y += 38f;
        }
        TMP_Text note = Ui.Para(box, "", 15f, Ui.Dim);
        float noteHeight = ships.Count > 1 ? 60f : 22f;
        note.rectTransform.TopBand(0f, 0f, y, noteHeight);
        y += noteHeight + 12f;
        float shownReserve = -1f, shownNeed = -1f;
        region.Refresh.Add(() =>
        {
            float reserve = Player.Active != null ? Player.Active.Reserved(m) : 0f, need = saved.Jobs.StillWanted(m, out _);
            if (reserve == shownReserve && need == shownNeed) return;
            shownReserve = reserve; shownNeed = need;
            string kept = reserve + need > 0f ? "Sell all but reserves keeps " + Num(reserve + need) : "Sell all but reserves sells all of it";
            if (ships.Count > 1) kept += ". Docked ships fill their reserves from each other's surplus while crossfeed is on";
            note.text = need > 0f ? Ui.Colored(JobNeedText(m), Ui.HexAmber) + "  ·  " + kept : kept;
        });
        return y;
    }

    /// <summary>One ship's reserve of a matter: the slider and the number field.</summary>
    void ReserveRow(Region region, RectTransform box, float y, Matter m, VesselRecord record)
    {
        void Set(float v)
        {
            if (Player.Active == null) return;
            Player.Active.SetReserve(record, m, v);
            nextRefresh = 0f;
        }
        float capacity = record.Capacity;
        float Top() => CargoReserves.SliderTop(capacity, HeldOn(record.Id, m), record.ReserveOf(m));
        float top = Top();
        Ui.SliderControl slider = Ui.Slider(box, 0f, top, CargoReserves.Step, record.ReserveOf(m), Set);
        ((RectTransform)slider.transform).TopBand(0f, 106f, y + 3f, 28f);
        TMP_InputField field = Ui.Number(box, Set, CargoReserves.Max, 17f);
        field.GetComponent<RectTransform>().TopRight(0f, y, 96f, 34f);
        region.Refresh.Add(() =>
        {
            float reserve = record.ReserveOf(m);
            if (!slider.Dragging)
            {
                float t = Top();
                if (t != top) { top = t; slider.SetRange(0f, t); }
                slider.SetWithoutNotify(reserve);
            }
            Ui.SetNumber(field, reserve);
        });
    }

    /// <summary>How much of a matter one ship of the network holds.</summary>
    float HeldOn(int ship, Matter m)
    {
        Ship own = crafting != null ? crafting.GetComponent<Ship>() : null;
        BayNetwork bays = own != null && own.Hold != null ? own.Hold.Bays : null;
        return bays != null ? ReserveRefill.Held(bays, ship, m) : 0f;
    }

    /// <summary>Changes when the ships that share the storage do (the detail has a reserve row for each).</summary>
    int NetworkShipsSig()
    {
        int h = 17;
        foreach (int id in NetworkShips()) h = unchecked(h * 31 + id);
        return h;
    }

    /// <summary>A part picked in the cargo list: how many, their Mass, selling and buying at a Trade station, scrapping, and a way to the Parts tab. Returns its height.</summary>
    float CargoPartDetail(Region region, RectTransform box, PartType part)
    {
        Player player = Player.Active;
        float y = 6f;
        Ui.Cube(box, PartColor(part.Kind)).rectTransform.TopLeft(0f, y, 40f, 42f);
        Ui.Label(box, part.Name, 28f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(50f, 0f, y, 40f);
        y += 46f;
        TMP_Text sub = Ui.Label(box, "", 17f, Ui.Dim);
        sub.rectTransform.TopBand(0f, 0f, y, 24f);
        y += 36f;
        Caption(box, "SELL / BUY").rectTransform.TopBand(0f, 0f, y, 22f);
        ArchiveLink(box, y, ArchivePartBase + (int)part.Kind);
        y += 26f;
        bool trade = player != null && player.CanBuyMatter && player.Station is TradeStation;
        float rate = trade ? ((TradeStation)player.Station).BuyRate : Economy.StationBuyRate;
        var sells = new List<(Button button, int count)>();
        float sx = 0f;
        TMP_Text each = null;
        ConfirmClick sellAllParts = null;
        foreach (int n in new[] { 1, 10, 100, -1 })
        {
            int count = n;
            Button b = Ui.Button(box, "Sell " + (n < 0 ? "All" : n.ToString(Ui.Culture)), n == 1 && trade ? UiButton.Primary : UiButton.Normal,
                                 () => { if (count >= 0) player.TrySellParts(part.Kind, part.Tier, count); else sellAllParts.Click(); }, 17f);
            ((RectTransform)b.transform).TopLeft(sx, y, 96f, 34f);
            sx += 102f;
            sells.Add((b, n));
            if (n < 0) sellAllParts = new ConfirmClick(b, "Sell All", () => player.TrySellParts(part.Kind, part.Tier, int.MaxValue), () => each);
        }
        each = Ui.Label(box, PartShop.SellValue(part.Kind, rate, part.Tier).ToString("N0", Ui.Culture) + " cr each", 16f, Ui.Gold, UiWeight.SemiBold);
        each.rectTransform.TopLeft(sx + 6f, y, 160f, 34f);
        y += 40f;
        Button buy = Ui.Button(box, "Buy one  ·  " + PartShop.BuyPrice(part.Kind, part.Tier).ToString("N0", Ui.Culture) + " cr", UiButton.Normal, () => player.TryBuyPart(part.Kind, part.Tier), 18f);
        ((RectTransform)buy.transform).TopLeft(0f, y, 220f, 38f);
        buy.interactable = trade;
        TMP_Text stockNote = Ui.Label(box, "", 15f, Ui.Dim);
        stockNote.rectTransform.TopBand(230f, 0f, y, 38f);
        y += 46f;
        if (!trade)
        {
            Ui.Label(box, "Dock at a Trade station to buy or sell parts.", 15f, Ui.Dim).rectTransform.TopBand(0f, 0f, y, 22f);
            y += 30f;
        }
        // Scrap: anywhere, all of the parts' matter back into the cargo. Each button asks first, as on the Parts tab.
        Caption(box, "SCRAP").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        var scraps = new List<(Button button, ConfirmClick sure, int count)>();
        sx = 0f;
        foreach (int n in new[] { 1, 10, 100, -1 })
        {
            int count = n < 0 ? int.MaxValue : n;
            string text = "Scrap " + (n < 0 ? "All" : n.ToString(Ui.Culture));
            ConfirmClick sure = null;
            Button b = Ui.Button(box, text, UiButton.Normal, () => sure.Click(), 17f);
            ((RectTransform)b.transform).TopLeft(sx, y, 96f, 34f);
            sx += 102f;
            sure = new ConfirmClick(b, text, () => player.TryScrapParts(part.Kind, part.Tier, count), null, 0f);
            scraps.Add((b, sure, n));
        }
        y += 38f;
        TMP_Text scrapNote = Ui.Para(box, "", 15f, Ui.Dim);
        scrapNote.rectTransform.TopBand(0f, 0f, y, 40f);
        y += 46f;
        y = StationPanel(region, box, y);
        Button show = Ui.Button(box, "Show on the Parts tab", UiButton.Ghost, () => { partPick = (int)part.Kind; partTier = part.Tier; ShowTab(Tab.Parts); }, 17f);
        ((RectTransform)show.transform).TopLeft(0f, y, 240f, 34f);
        y += 44f;
        region.Refresh.Add(() =>
        {
            int n = player != null ? player.OwnedParts(part.Kind, part.Tier) : 0;
            sub.text = "Part  ·  x" + n + "  ·  " + Num(part.Mass * n) + " Mass  ·  " + PartAsideText(part);
            StationTrade ledger = trade ? ShopLedger() : null;
            int value = PartShop.SellValue(part.Kind, rate, part.Tier);
            sellAllParts.SureText = "Sure? (sells " + n + " for " + (value * n).ToString("N0", Ui.Culture) + " cr)";
            sellAllParts.Tick();
            bool broke = ledger != null && ledger.Credits < value;
            foreach ((Button b, int count) in sells) b.interactable = trade && n > 0 && !broke && (count < 0 || n >= count);
            string note = PartStockNote(ledger, part.Kind, part.Tier);
            buy.interactable = trade && (ledger == null || note.Length == 0);
            if (ledger != null && note.Length == 0) note = Ui.Colored("in stock " + ledger.PartsInStock(part.Kind, part.Tier), Ui.HexGood);
            stockNote.text = broke && n > 0 ? Ui.Colored("The station is out of credits: refills in " + TradeRules.Duration(ledger.SecondsUntilCredits(value)), Ui.HexAmber) : note;
            ScrapResult can = PartScrap.Check(part, crafting.Parts, crafting.Storage);
            foreach ((Button b, ConfirmClick sure, int count) in scraps)
            {
                b.interactable = player != null && can == ScrapResult.Ok && (count < 0 || n >= count);
                sure.Tick();
            }
            scrapNote.text = ScrapNote(part, can);
        });
        return y;
    }

    /// <summary>The line under the Scrap buttons: what scrapping one returns, or why it can't be.</summary>
    string ScrapNote(PartType part, ScrapResult can) =>
        can == ScrapResult.NoRecipe ? "Can't be scrapped: it can't be made, so it has no recipe to take apart."
        : can == ScrapResult.NoRoom ? Ui.Colored("No room to scrap it: the cargo is " + Num(PartScrap.Over(crafting.Storage)) + " Mass over its capacity", Ui.HexAmber)
        : "Scrapping one returns " + PartScrap.ReturnsText(part);

    /// <summary>The recipes that take a matter, and what makes it.</summary>
    static string UsedByText(Matter m)
    {
        var uses = new List<string>();
        foreach (Recipe r in Recipes.Making)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) { uses.Add(MatterInfo.DisplayName(r.Subject) + Ui.Colored(" (" + r.Machine + ")", Ui.HexDim)); break; }
        string text = uses.Count > 0 ? string.Join(", ", uses) : Ui.Colored(m == Matter.Propellant ? "No recipe uses it: thrusters burn it." : m == Matter.OrganicGoo ? "No one will buy it." : "No recipe uses it: it is for selling.", Ui.HexDim);
        if (m == Matter.OrganicGoo) text += "\n" + Ui.Colored("The Ooze beam burns it, and building one takes some.", Ui.HexDim);
        Recipe made = Recipes.For(m);
        if (made != null) text += "\n" + Ui.Colored("Made by a " + made.Machine + ".", Ui.HexDim);
        foreach (Recipe r in Recipes.Breaking)
            if (r.Subject == m)
            {
                var outs = new List<string>();
                foreach (RecipePart p in r.Parts) outs.Add(MatterInfo.DisplayName(p.Matter));
                text += "\n" + Ui.Colored("A " + r.Machine + " breaks it down into " + string.Join(", ", outs) + ".", Ui.HexDim);
            }
        return text;
    }
}
