using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Cargo tab: the whole storage network (the flown ship and the ships docked to it with crossfeed on), what each matter is, where it is,
/// how fast it comes in or is used (over the last minute), what it is worth and what it is set aside for; the chosen one's details, and
/// selling and buying at a Trade station.
/// </summary>
public partial class CraftingWindow
{
    enum CargoGroup { All, Natural, Element, Material }
    enum CargoSort { Mass, Name, Value }

    const int HistorySeconds = 60;
    readonly float[][] history = new float[HistorySeconds + 1][];
    int historyCount, historyHead;
    float nextSample;
    ShipCrafting sampled;

    CargoGroup cargoGroup;
    CargoSort cargoSort;
    string cargoFilter = "";
    int cargoPick = -1;
    static readonly Color[] ShipColors = { new Color(0.42f, 0.78f, 0.88f), new Color(0.72f, 0.5f, 0.86f), new Color(0.95f, 0.7f, 0.35f), new Color(0.5f, 0.86f, 0.5f) };

    // ------------------------------------------------------------------ the last minute

    /// <summary>Notes what the cargo holds once a second (while a ship is flown), for the rates over the last minute.</summary>
    void TrackCargo()
    {
        if (crafting != sampled) { sampled = crafting; historyCount = 0; }
        if (crafting == null || crafting.Storage == null || Time.unscaledTime < nextSample) return;
        nextSample = Time.unscaledTime + 1f;
        float[] row = history[historyHead] ??= new float[MatterInfo.Count];
        for (int i = 0; i < row.Length; i++) row[i] = crafting.Storage.Amount((Matter)i);
        historyHead = (historyHead + 1) % history.Length;
        historyCount = Mathf.Min(historyCount + 1, history.Length);
    }

    /// <summary>What came in and what was used of a matter (or all, with -1) over the last minute: the rises and the falls between samples.</summary>
    void LastMinute(int matter, out float gained, out float used)
    {
        gained = used = 0f;
        for (int k = 1; k < historyCount; k++)
        {
            float[] a = history[(historyHead - historyCount + k - 1 + history.Length * 2) % history.Length];
            float[] b = history[(historyHead - historyCount + k + history.Length * 2) % history.Length];
            for (int i = matter < 0 ? 0 : matter; i < (matter < 0 ? MatterInfo.Count : matter + 1); i++)
            {
                float d = b[i] - a[i];
                if (d > 0f) gained += d; else used -= d;
            }
        }
        // Less than a minute of samples: scale up to a minute.
        if (historyCount > 2 && historyCount - 1 < HistorySeconds) { float f = HistorySeconds / (float)(historyCount - 1); gained *= f; used *= f; }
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
        TMP_InputField search = Ui.Field(list, "search...");
        search.GetComponent<RectTransform>().TopLeft(14f, 6f, 260f, 38f);
        search.onValueChanged.AddListener(s => cargoFilter = s ?? "");
        fields.Add(search);
        string[] groups = { "All", "Natural", "Elements", "Materials" };
        var groupButtons = new Button[4];
        float gx = 288f;
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            groupButtons[i] = Ui.Button(list, groups[i], UiButton.Chip, () => cargoGroup = (CargoGroup)index, 16f);
            float w = 30f + groups[i].Length * 9f;
            ((RectTransform)groupButtons[i].transform).TopLeft(gx, 10f, w, 30f);
            gx += w + 6f;
        }
        Button sort = Ui.Button(list, "", UiButton.Ghost, () => cargoSort = (CargoSort)(((int)cargoSort + 1) % 3), 16f);
        ((RectTransform)sort.transform).TopRight(12f, 10f, 140f, 30f);
        tabRefresh[(int)Tab.Cargo].Add(() =>
        {
            for (int i = 0; i < 4; i++) Ui.Style(groupButtons[i], (int)cargoGroup == i ? UiButton.ChipOn : UiButton.Chip);
            Ui.LabelOf(sort).text = "sort: " + cargoSort;
        });

        RectTransform head = Ui.Node("Columns", list).TopBand(14f, 22f, 52f, 22f);
        CargoColumns(head, true);
        RectTransform rowsView = Ui.Node("Rows", list).Stretch(10f, 76f, 6f, 34f);
        RectTransform rows = Ui.Scroll(rowsView, 3f);
        AddRegion(Tab.Cargo, rows, CargoSig, r => BuildCargoRows(r));
        TMP_Text where = Ui.Label(list, "", 15f, Ui.Dim);
        where.rectTransform.BottomBand(16f, 16f, 6f, 24f);
        tabRefresh[(int)Tab.Cargo].Add(() => where.text = WhereLegend());

        // The chosen matter.
        RectTransform detailBox = Ui.Node("Detail", page).Anchors(new Vector2(0.68f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), new Vector2(0f, -120f));
        RectTransform detail = Ui.Section(detailBox, "", "");
        AddRegion(Tab.Cargo, Ui.Node("Body", detail).Stretch(18f, 6f, 18f, 12f), () => unchecked(cargoPick * 31 + (Player.Active != null && Player.Active.CanBuyMatter ? 1 : 0)),
                  r => BuildCargoDetail(r));

        TopChip(Tab.Cargo, () => crafting.GetComponent<Ship>() is Ship s && s.Record != null ? s.Record.Name : "");
        TopChip(Tab.Cargo, () =>
        {
            List<int> ships = NetworkShips();
            return ships.Count > 1 ? "+ " + (ships.Count - 1) + " docked (crossfeed on)" : "";
        }, () => Ui.Accent);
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
            if (store != null) for (int i = 0; i < MatterInfo.Count; i++) h = h * 3 + (store.Amount((Matter)i) > 0.005f ? 1 : 0);
            // The order by value or mass changes as amounts change: re-sort now and then.
            if (cargoSort != CargoSort.Name) h = h * 31 + Mathf.FloorToInt(Time.unscaledTime / 3f);
            return h;
        }
    }

    void BuildCargoRows(Region region)
    {
        IMatterStore store = crafting.Storage;
        if (store == null) return;
        var shown = new List<Matter>();
        string filter = cargoFilter.Trim();
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            Matter m = (Matter)i;
            if (store.Amount(m) <= 0.005f) continue;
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
        // Show the top row before anything is picked, like the mockup: the detail pane is never blank while there is cargo.
        if (cargoPick < 0 && shown.Count > 0) cargoPick = (int)shown[0];
        foreach (Matter m in shown) CargoRow(region, m);
        if (shown.Count == 0) Ui.Note(region.Root, store.IsEmpty ? "The cargo is empty." : "Nothing matches.");
    }

    void CargoRow(Region region, Matter m)
    {
        bool picked = (int)m == cargoPick;
        RectTransform row = Ui.Row(region.Root, 34f, picked ? Ui.Selected : new Color(1f, 1f, 1f, 0.025f), picked ? new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f) : new Color(0f, 0f, 0f, 0f));
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = row.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); cargoPick = (int)m; });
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
            LastMinute((int)m, out float gained, out float spent);
            float net = gained - spent;
            rate.text = Mathf.Abs(net) < 0.05f ? "" : (net > 0f ? "+" : "-") + Num(Mathf.Abs(net));
            rate.color = net > 0f ? Ui.Good : Ui.Amber;
            aside.text = AsideText(m);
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

    /// <summary>What a matter is kept for: its stock rules and the orders it is an ingredient of.</summary>
    string AsideText(Matter m)
    {
        CraftingSettings settings = crafting.Settings;
        var parts = new List<string>();
        if (Recipes.For(m) != null && settings.IsOn(m)) parts.Add(Ui.Colored("keep " + Num(settings.Min(m)) + "–" + Num(settings.Max(m)), Ui.HexAccent));
        foreach (CraftingMachine machine in crafting.Bay.Machines)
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

    // ------------------------------------------------------------------ the chosen matter

    void BuildCargoDetail(Region region)
    {
        RectTransform box = region.Root;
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
        y += 24f;
        TMP_Text held = Ui.Para(box, "", 17f, Ui.Text);
        held.rectTransform.TopBand(0f, 0f, y, 72f);
        y += 80f;

        Caption(box, "SELL / BUY").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        bool trade = player != null && player.CanBuyMatter && player.Station is TradeStation;
        Button sell = Ui.Button(box, "", trade ? UiButton.Primary : UiButton.Normal, () => player.TrySellMatter(m, Have(m)), 18f);
        ((RectTransform)sell.transform).TopLeft(0f, y, 250f, 38f);
        sell.interactable = trade;
        y += 44f;
        if (trade && MatterShop.IsForSale(m))
        {
            var station = (TradeStation)player.Station;
            float x = 0f;
            foreach (float n in new[] { 1f, 10f, 100f })
            {
                float amount = n;
                Button b = Ui.Button(box, "Buy " + n, UiButton.Normal, () => player.TryBuyMatter(m, amount), 17f);
                ((RectTransform)b.transform).TopLeft(x, y, 96f, 34f);
                x += 102f;
            }
            Ui.Label(box, MatterShop.UnitPrice(m, station.MatterMarkup).ToString("0.0#", Ui.Culture) + " cr each", 16f, Ui.Dim).rectTransform.TopLeft(x + 6f, y, 160f, 34f);
            y += 40f;
        }
        TMP_Text shopNote = Ui.Label(box, trade ? "" : (player != null ? player.MatterShopClosedReason : "") ?? "", 15f, Ui.Dim);
        shopNote.rectTransform.TopBand(0f, 0f, y, 22f);
        y += 34f;

        Caption(box, "USED BY").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 24f;
        TMP_Text usedBy = Ui.Para(box, UsedByText(m), 17f, Ui.Text);
        usedBy.rectTransform.Stretch(0f, y, 0f, 0f);

        region.Refresh.Add(() =>
        {
            float have = Have(m);
            sub.text = MatterInfo.Group(m) + "  ·  " + Num(have) + " Mass  ·  worth " + Economy.SaleValue(m, have).ToString("N0", Ui.Culture) + " cr";
            var lines = new List<string>();
            foreach ((int ship, float amount) in HeldBy(m)) lines.Add(ShipName(ship) + Ui.Colored("  ·  ", Ui.HexDim) + Num(amount));
            held.text = lines.Count > 0 ? string.Join("\n", lines) : Ui.Colored("none held", Ui.HexDim);
            Ui.LabelOf(sell).text = "Sell " + Num(have) + "  ·  " + Economy.SaleValue(m, have, trade ? ((TradeStation)player.Station).BuyRate : Economy.StationBuyRate).ToString("N0", Ui.Culture) + " cr";
        });
    }

    /// <summary>The recipes that take a matter, and what makes it.</summary>
    static string UsedByText(Matter m)
    {
        var uses = new List<string>();
        foreach (Recipe r in Recipes.Making)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) { uses.Add(MatterInfo.DisplayName(r.Subject) + Ui.Colored(" (" + r.Machine + ")", Ui.HexDim)); break; }
        string text = uses.Count > 0 ? string.Join(", ", uses) : Ui.Colored(m == Matter.Propellant ? "No recipe uses it: thrusters burn it." : "No recipe uses it: it is for selling.", Ui.HexDim);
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
