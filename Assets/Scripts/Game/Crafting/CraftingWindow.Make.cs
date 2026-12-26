using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>The Make tab: the orders (top first, drag to reorder), the stock rules, and the recipes with what the cargo can make of each.</summary>
public partial class CraftingWindow
{
    bool showAll;
    int pick = -1;          // the chosen making recipe, as its Matter index
    float pickAmount = 10f;
    string makeFilter = "";
    TMP_InputField makeSearch;

    void BuildMake(RectTransform page)
    {
        // Left: orders above, stock rules below.
        RectTransform left = Ui.Node("Left", page).Anchors(new Vector2(0f, 0f), new Vector2(0.45f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform ordersBox = Ui.Node("Orders", left).Anchors(new Vector2(0f, 0.55f), new Vector2(1f, 1f), new Vector2(0f, 8f), Vector2.zero);
        RectTransform ordersBody = Ui.Section(ordersBox, "ORDERS", "made once, by the Auto machines, top first (drag to reorder)");
        RectTransform ordersView = Ui.Node("List", ordersBody).Stretch(12f, 0f, 6f, 12f);
        RectTransform orders = Ui.Scroll(ordersView, 8f);
        AddRegion(Tab.Make, orders, OrdersSig, r => BuildOrders(r));

        RectTransform keepBox = Ui.Node("Keep", left).Anchors(new Vector2(0f, 0f), new Vector2(1f, 0.55f), Vector2.zero, new Vector2(0f, -8f));
        RectTransform keepBody = Ui.Section(keepBox, "KEEP IN STOCK", "who keeps each one topped up");
        RectTransform keepView = Ui.Node("List", keepBody).Stretch(12f, 0f, 6f, 12f);
        RectTransform keep = Ui.Scroll(keepView, 2f);
        AddRegion(Tab.Make, keep, KeepSig, r => BuildKeep(r));

        // Right: search, the recipe cards, the chosen recipe.
        RectTransform rightBox = Ui.Node("Recipes", page).Anchors(new Vector2(0.45f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        RectTransform right = Ui.Section(rightBox, "", "");
        makeSearch = Ui.Search(right, "search what to make...");
        fields.Add(makeSearch);
        makeSearch.GetComponent<RectTransform>().TopBand(16f, 300f, 6f, 42f);
        makeSearch.onValueChanged.AddListener(s => makeFilter = s ?? "");
        Button now = Ui.Button(right, "Can make now", UiButton.ChipOn, () => showAll = false, 17f);
        ((RectTransform)now.transform).TopRight(104f, 12f, 170f, 30f);
        Button all = Ui.Button(right, "All", UiButton.Chip, () => showAll = true, 17f);
        ((RectTransform)all.transform).TopRight(16f, 12f, 80f, 30f);
        tabRefresh[(int)Tab.Make].Add(() => { if (FirstHourRunner.ShowsAllRecipes) showAll = true; Ui.Style(now, showAll ? UiButton.Chip : UiButton.ChipOn); Ui.Style(all, showAll ? UiButton.ChipOn : UiButton.Chip); });

        RectTransform gridView = Ui.Node("Grid", right).Stretch(16f, 60f, 10f, 232f);
        RectTransform grid = Ui.ScrollGrid(gridView, 250f, 92f, 8f);
        AddRegion(Tab.Make, grid, GridSig, r => BuildGrid(r));
        RectTransform detail = Ui.Node("Detail", right).BottomBand(16f, 16f, 14f, 206f);
        Ui.Divider(detail, 0f, 0f);
        AddRegion(Tab.Make, Ui.Node("Body", detail).Stretch(0f, 12f, 0f, 0f), () => pick * 7 + (HasPick() ? 1 : 0), r => BuildDetail(r));

        TopChip(Tab.Make, () => crafting.Settings.Orders.Count == 1 ? "1 order" : crafting.Settings.Orders.Count + " orders");
        TopChip(Tab.Make, () => RuleCount() + " stock rules");
        TopChip(Tab.Make, () => { int s = ShortCount(); return s > 0 ? s + " short" : ""; }, () => Ui.Amber);
    }

    bool HasPick() => pick >= 0 && Recipes.For((Matter)pick) != null;

    int RuleCount()
    {
        int n = 0;
        foreach (Recipe r in Recipes.Making) if (crafting.Settings.IsOn(r.Subject)) n++;
        foreach (CraftingMachine m in crafting.Machines) if (ManualMakes(m, out _)) n++;
        return n + PartRuleCount();
    }

    /// <summary>Stock rules (Auto or Manual) whose matter is below its minimum.</summary>
    int ShortCount()
    {
        int n = 0;
        foreach (Recipe r in Recipes.Making) if (crafting.Settings.IsOn(r.Subject) && Have(r.Subject) < crafting.Settings.Min(r.Subject)) n++;
        foreach (CraftingMachine m in crafting.Machines) if (ManualMakes(m, out MachineSetup s) && Have(s.Subject) < s.Min) n++;
        foreach (PartType p in crafting.Settings.PartRuleParts) if (crafting.Settings.RuleOf(p) is PartRule r && r.On && HaveParts(p) < r.Min) n++;
        return n;
    }

    /// <summary>A Manual machine that keeps a made matter in stock (not one that breaks matter down).</summary>
    bool ManualMakes(CraftingMachine m, out MachineSetup setup)
    {
        setup = crafting.SetupOf(m.Part);
        return m.Kind != CraftMachine.Factory && setup != null && setup.Manual && setup.HasRecipe && Recipes.For(setup.Subject) is Recipe r && r.Machine == m.Kind;
    }

    // ------------------------------------------------------------------ orders

    int OrdersSig()
    {
        unchecked
        {
            int h = crafting.Settings.Orders.Count;
            foreach (CraftOrder o in crafting.Settings.Orders) h = h * 31 + o.GetHashCode();
            return h;
        }
    }

    void BuildOrders(Region region)
    {
        ICraftingPlan settings = crafting.Settings;
        for (int i = 0; i < settings.Orders.Count; i++) OrderCard(region, settings.Orders[i]);
        if (settings.Orders.Count == 0) Ui.Note(region.Root, "No orders. Pick something on the right and Order it: the Auto machines make it, and what it takes, once.", 60f);
    }

    void OrderCard(Region region, CraftOrder order)
    {
        ICraftingPlan settings = crafting.Settings;
        RectTransform card = Ui.Row(region.Root, 86f, Ui.Card, Ui.CardEdge);
        Image stripe = Ui.Flat(Ui.Node("Stripe", card), Ui.Accent);
        stripe.rectTransform.anchorMin = new Vector2(0f, 0f); stripe.rectTransform.anchorMax = new Vector2(0f, 1f);
        stripe.rectTransform.offsetMin = new Vector2(0f, 4f); stripe.rectTransform.offsetMax = new Vector2(3f, -4f);

        RectTransform grip = Ui.Node("Drag", card).TopLeft(8f, 0f, 22f, 86f);
        Ui.Flat(grip, new Color(0f, 0f, 0f, 0f), true);
        for (int i = 0; i < 6; i++) Ui.Flat(Ui.Node("Dot", grip).TopLeft(6f + (i % 2) * 7f, 31f + (i / 2) * 8f, 3f, 3f), Ui.Faint);
        grip.gameObject.AddComponent<OrderDrag>().Init(this, card, order);

        if (order.IsPart) Ui.Cube(card, PartColor(order.Part.Kind)).rectTransform.TopLeft(32f, 12f, 18f, 22f);
        else Swatch(card, order.Subject, 34f, 17f, 14f);
        Ui.Label(card, order.Name + "  x" + Num(order.Amount), 23f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(56f, 236f, 6f, 30f);
        TMP_Text state = Ui.Label(card, "", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        state.rectTransform.TopRight(48f, 6f, 186f, 30f);
        var bar = new Ui.Bar(card, false, false);
        bar.Track.TopBand(56f, 48f, 42f, 7f);
        TMP_Text why = Ui.Label(card, "", 17f, Ui.Dim);
        why.rectTransform.TopBand(56f, 48f, 54f, 26f);
        Button x = IconButton(card, UiSkin.Active != null ? UiSkin.Active.iconClose : null, "X", () => settings.CancelOrder(order));
        ((RectTransform)x.transform).TopRight(10f, 26f, 32f, 32f);
        region.Refresh.Add(() =>
        {
            OrderState(order, out string stateText, out string whyText, out Color color);
            state.text = stateText;
            why.text = whyText;
            stripe.color = color;
            bar.Show(order.Done, 0f, order.Amount, order.Amount, color == Ui.Bad ? Ui.Bad : Ui.Accent);
        });
    }

    /// <summary>How an order stands: the progress, who is on it (or why nothing is), and its colour (cyan worked on, red stuck, grey queued).</summary>
    void OrderState(CraftOrder order, out string state, out string why, out Color color)
    {
        ICraftingPlan settings = crafting.Settings;
        int index = -1;
        for (int i = 0; i < settings.Orders.Count; i++) if (settings.Orders[i] == order) index = i;
        if (order.IsPart) { PartOrderState(order, index, out state, out why, out color); return; }
        Dictionary<CraftingMachine, string> names = MachineNames();
        var on = new List<string>();
        string lacking = null, blocked = null;
        foreach (CraftingMachine m in crafting.Machines)
        {
            if (m.ForOrder != index || m.Job == null) continue;
            if (m.Status == MachineStatus.Working) on.Add(names[m] + (m.Job.Subject != order.Subject ? " (" + MatterInfo.DisplayName(m.Job.Subject) + ")" : ""));
            else if (m.Status == MachineStatus.NoInputs) lacking = MissingFor(m.Job);
            else if (m.Status == MachineStatus.NoPower) blocked = names[m] + " has no power";
            else if (m.Status == MachineStatus.TooHot) blocked = names[m] + " is too hot";
            else if (m.Status == MachineStatus.StorageFull) blocked = "the cargo is full";
        }
        string done = Num(order.Done) + " of " + Num(order.Amount);
        Recipe r = Recipes.For(order.Subject);
        if (on.Count > 0)
        {
            state = done + "  ·  making"; why = string.Join(", ", on); color = Ui.Accent; return;
        }
        if (r != null && !HasMachine(r.Machine))
        {
            state = done + "  ·  stuck"; why = Ui.Colored("waits: no " + r.Machine + " on this ship or one docked to it", Ui.HexBad); color = Ui.Bad; return;
        }
        if (blocked != null)
        {
            state = done + "  ·  stuck"; why = Ui.Colored("waits: " + blocked, Ui.HexAmber); color = Ui.Amber; return;
        }
        if (lacking != null)
        {
            Matter missing = MatterOf(lacking);
            Recipe sub = Recipes.For(missing);
            state = done + "  ·  waiting";
            if (sub != null && HasMachine(sub.Machine))
            {
                why = Ui.Colored("waits for " + lacking + ": an Auto " + sub.Machine + " makes it", Ui.HexAmber); color = Ui.Amber; return;
            }
            state = done + "  ·  stuck";
            why = Ui.Colored("waits: no " + lacking + (sub != null ? " (needs a " + sub.Machine + ")" : MatterShop.IsForSale(missing) ? " (mine or buy it)" : " (mine it)"), Ui.HexBad);
            color = Ui.Bad; return;
        }
        state = done + "  ·  queued"; why = Ui.Colored("waits for a free Auto machine", Ui.HexDim); color = Ui.Faint;
    }

    /// <summary>The first ingredient of a recipe the cargo has none of, by name.</summary>
    string MissingFor(Recipe r)
    {
        foreach (RecipePart p in r.Parts) if (Have(p.Matter) <= 0.0001f) return MatterInfo.DisplayName(p.Matter);
        return r.Parts.Count > 0 ? MatterInfo.DisplayName(r.Parts[0].Matter) : "inputs";
    }

    static Matter MatterOf(string name)
    {
        for (int i = 0; i < MatterInfo.Count; i++) if (MatterInfo.DisplayName((Matter)i) == name) return (Matter)i;
        return Matter.Regolith;
    }

    /// <summary>Drag an order card by its grip to move it up or down the list.</summary>
    sealed class OrderDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        CraftingWindow window;
        RectTransform card;
        CraftOrder order;
        int startIndex;
        CanvasGroup group;

        public void Init(CraftingWindow w, RectTransform c, CraftOrder o) { window = w; card = c; order = o; }

        public void OnBeginDrag(PointerEventData e)
        {
            startIndex = card.GetSiblingIndex();
            group = card.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0.7f;
        }

        public void OnDrag(PointerEventData e)
        {
            Transform list = card.parent;
            int to = 0;
            for (int i = 0; i < list.childCount; i++)
            {
                var other = (RectTransform)list.GetChild(i);
                if (other == card) continue;
                Vector3 centre = other.TransformPoint(other.rect.center);
                if (e.position.y < centre.y) to++;
            }
            if (to != card.GetSiblingIndex()) card.SetSiblingIndex(to);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (group != null) Destroy(group);
            int steps = card.GetSiblingIndex() - startIndex;
            if (steps != 0 && window.crafting != null) window.crafting.Settings.MoveOrder(order, steps);
        }
    }

    // ------------------------------------------------------------------ stock rules

    int KeepSig()
    {
        unchecked
        {
            int h = 17;
            foreach (Recipe r in Recipes.Making) h = h * 3 + (crafting.Settings.IsOn(r.Subject) ? 1 : 0);
            foreach (CraftingMachine m in crafting.Machines) h = h * 31 + (crafting.SetupOf(m.Part) is MachineSetup s && s.Manual ? 1 + s.Recipe : 0);
            return h * 31 + PartRulesSig();
        }
    }

    void BuildKeep(Region region)
    {
        ICraftingPlan settings = crafting.Settings;
        Dictionary<CraftingMachine, string> names = MachineNames();
        // Manual machines first, one row per matter they keep (machines sharing a matter share the row).
        var manual = new Dictionary<Matter, List<CraftingMachine>>();
        foreach (CraftingMachine m in crafting.Machines)
            if (ManualMakes(m, out MachineSetup s))
            {
                if (!manual.TryGetValue(s.Subject, out List<CraftingMachine> list)) manual[s.Subject] = list = new List<CraftingMachine>();
                list.Add(m);
            }
        foreach (KeyValuePair<Matter, List<CraftingMachine>> kv in manual) ManualRule(region, kv.Key, kv.Value, names);
        foreach (Recipe r in Recipes.Making) if (settings.IsOn(r.Subject)) AutoRule(region, r);
        PartKeepRows(region, names);
        if (manual.Count == 0 && RuleCount() == 0) Ui.Note(region.Root, "Nothing is kept in stock. Add a rule, or set a machine to Manual on the Machines tab.");

        RectTransform add = Ui.Row(region.Root, 44f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        var off = new List<Recipe>();
        foreach (Recipe r in Recipes.Making) if (!settings.IsOn(r.Subject)) off.Add(r);
        var labels = new List<string>();
        foreach (Recipe r in off) labels.Add(MatterInfo.DisplayName(r.Subject) + "   (" + r.Machine + ")");
        if (off.Count > 0) Dropdown(add, 4f, 6f, 300f, 32f, labels, -1, i => settings.SetOn(off[i].Subject, true), "+ add a stock rule");

        SwitchRow(region, CraftMachine.Refinery, "Auto Refineries break down Regolith and Basalt");
        SwitchRow(region, CraftMachine.Electrolysis, "Auto Electrolysis splits Water ice and Ammonia");
    }

    /// <summary>A stock rule row. Wide: name, have, bar, then the limits, who keeps it and an X on one line. Narrow: the limits and
    /// who move to a second line (<see cref="RuleLine2"/> is that line's top), so nothing overlaps.</summary>
    void RuleRow(Region region, Matter m, bool manualRule, string who, out RectTransform row, out Ui.Bar bar, out TMP_Text have)
    {
        bool narrow = Narrow;
        row = Ui.Row(region.Root, narrow ? 82f : 44f, new Color(1f, 1f, 1f, 0.02f), new Color(0f, 0f, 0f, 0f));
        Swatch(row, m, 10f, 16f);
        Ui.Label(row, MatterInfo.DisplayName(m), 20f, Ui.Text, UiWeight.SemiBold).rectTransform.TopLeft(30f, 0f, 150f, 44f);
        have = Ui.Label(row, "", 20f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        have.rectTransform.TopLeft(176f, 0f, 62f, 44f);
        bar = new Ui.Bar(row, true, false);
        bar.Track.TopBand(252f, narrow ? 40f : 356f, 18f, 8f);
        float y = narrow ? RuleLine2 : 0f;
        Button chip = Ui.Button(row, manualRule ? "Manual" : "Auto", manualRule ? UiButton.ChipOn : UiButton.Chip, () => ShowTab(Tab.Machines), 15f);
        ((RectTransform)chip.transform).TopRight(146f, y + 11f, 66f, 22f);
        TMP_Text whoText = Ui.Para(row, who, 14f, Ui.Dim);
        whoText.rectTransform.TopRight(34f, y + 4f, 108f, 38f);
        whoText.alignment = TextAlignmentOptions.MidlineLeft;
    }

    const float RuleLine2 = 36f;
    float RuleY => Narrow ? RuleLine2 : 0f;

    void ManualRule(Region region, Matter m, List<CraftingMachine> machines, Dictionary<CraftingMachine, string> names)
    {
        var parts = new List<string>();
        foreach (CraftingMachine c in machines) parts.Add(names[c]);
        RuleRow(region, m, true, string.Join(", ", parts), out RectTransform row, out Ui.Bar bar, out TMP_Text have);
        TMP_Text limits = Ui.Label(row, "", 18f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline);
        limits.rectTransform.TopRight(220f, RuleY, 126f, 44f);
        region.Refresh.Add(() =>
        {
            // Machines sharing a matter may differ: the widest span.
            float lo = float.MaxValue, hi = 0f;
            foreach (CraftingMachine c in machines)
                if (crafting.SetupOf(c.Part) is MachineSetup s) { lo = Mathf.Min(lo, s.Min); hi = Mathf.Max(hi, s.Max); }
            if (lo == float.MaxValue) return;
            float stock = Have(m);
            have.text = Num(stock);
            have.color = stock < lo ? Ui.Amber : Ui.Text;
            bar.Show(stock, lo, hi);
            limits.text = Num(lo) + " – " + Num(hi);
        });
    }

    void AutoRule(Region region, Recipe r)
    {
        ICraftingPlan settings = crafting.Settings;
        Matter m = r.Subject;
        RuleRow(region, m, false, "Auto " + r.Machine + "s", out RectTransform row, out Ui.Bar bar, out TMP_Text have);
        TMP_InputField min = Ui.Number(row, v => { settings.SetMax(m, Mathf.Max(settings.Max(m), v)); settings.SetMin(m, v); }, CraftingSettings.MaxTarget, 17f);
        float y = RuleY;
        min.GetComponent<RectTransform>().TopRight(292f, y + 8f, 54f, 28f);
        Ui.Label(row, "–", 18f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline).rectTransform.TopRight(274f, y, 18f, 44f);
        TMP_InputField max = Ui.Number(row, v => { settings.SetMin(m, Mathf.Min(settings.Min(m), v)); settings.SetMax(m, v); }, CraftingSettings.MaxTarget, 17f);
        max.GetComponent<RectTransform>().TopRight(220f, y + 8f, 54f, 28f);
        Button x = IconButton(row, UiSkin.Active != null ? UiSkin.Active.iconClose : null, "X", () => settings.SetOn(m, false));
        ((RectTransform)x.transform).TopRight(4f, 10f, 26f, 24f);
        region.Refresh.Add(() =>
        {
            float stock = Have(m);
            have.text = Num(stock);
            have.color = stock < settings.Min(m) ? Ui.Amber : Ui.Text;
            bar.Show(stock, settings.Min(m), settings.Max(m));
            Ui.SetNumber(min, settings.Min(m));
            Ui.SetNumber(max, settings.Max(m));
        });
    }

    void SwitchRow(Region region, CraftMachine kind, string label)
    {
        ICraftingPlan settings = crafting.Settings;
        RectTransform row = Ui.Row(region.Root, 38f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        Toggle t = Ui.Switch(row, settings.MachineOn(kind), on => settings.SetMachineOn(kind, on));
        ((RectTransform)t.transform).TopLeft(8f, 9f, 44f, 22f);
        Ui.Label(row, label, 18f, Ui.Dim).rectTransform.TopBand(64f, 8f, 0f, 38f);
        region.Refresh.Add(() => Ui.SetSwitch(t, settings.MachineOn(kind)));
    }

    // ------------------------------------------------------------------ what can be made

    bool CanMakeNow(Recipe r) =>
        crafting != null && crafting.Storage != null && CraftingBay.MaxFrom(r, crafting.Storage) > 0.05f && HasMachine(r.Machine);

    int GridSig()
    {
        unchecked
        {
            int h = (showAll ? 1 : 2) * 31 + pick;
            h = h * 31 + makeFilter.GetHashCode();
            if (!showAll) foreach (Recipe r in Recipes.Making) h = h * 3 + (CanMakeNow(r) ? 1 : 0);
            return h;
        }
    }

    void BuildGrid(Region region)
    {
        int shown = 0;
        string filter = makeFilter.Trim();
        foreach (Recipe r in Recipes.Making)
        {
            if (!showAll && !CanMakeNow(r)) continue;
            if (filter.Length > 0 && MatterInfo.DisplayName(r.Subject).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
            MakeCard(region, r);
            shown++;
        }
        if (shown == 0)
        {
            RectTransform note = Ui.Node("Note", region.Root);
            Ui.Para(note, showAll ? "No recipe has that name." : "Nothing can be made from the cargo now. Show All to see what each recipe needs.", 17f, Ui.Dim).rectTransform.Stretch(8f, 8f, 8f, 0f);
        }
    }

    void MakeCard(Region region, Recipe r)
    {
        Matter m = r.Subject;
        RectTransform card = Ui.Node("Card " + m, region.Root);
        bool picked = (int)m == pick;
        Image back = Ui.Frame(card, picked ? Ui.Selected : Ui.Card, picked ? Ui.Accent : Ui.CardEdge, true, 0.6f);
        var button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); pick = (int)m; float advised = FirstHourRunner.AmountFor(m); if (advised > 0f) pickAmount = advised; });
        GuideTag.Set(button, FirstHourGuide.MatterCardKey(m));
        Swatch(card, m, 14f, 17f, 13f);
        Ui.Label(card, MatterInfo.DisplayName(m), 21f, Ui.Text, UiWeight.SemiBold).rectTransform.TopBand(34f, 8f, 6f, 30f);
        Ui.Label(card, r.Machine.ToString(), 16f, Ui.Dim).rectTransform.TopBand(14f, 8f, 34f, 22f);
        Image dot = Ui.Swatch(card, Ui.Good, 8f);
        dot.rectTransform.TopLeft(15f, 66f, 8f, 8f);
        TMP_Text can = Ui.Label(card, "", 16f, Ui.Good, UiWeight.SemiBold);
        can.rectTransform.TopBand(30f, 8f, 58f, 24f);
        region.Refresh.Add(() =>
        {
            CanText(r, out string text, out Color color);
            can.text = text; can.color = color; dot.color = color;
        });
    }

    void CanText(Recipe r, out string text, out Color color)
    {
        if (!HasMachine(r.Machine)) { text = "needs a " + r.Machine; color = Ui.Bad; return; }
        float most = CraftingBay.MaxFrom(r, crafting.Storage);
        if (most > 0.05f) { text = "up to " + Num(most); color = Ui.Good; return; }
        foreach (RecipePart p in r.Parts)
            if (Have(p.Matter) <= 0.0001f)
            {
                bool makeable = Recipes.For(p.Matter) != null;
                text = "needs " + MatterInfo.DisplayName(p.Matter) + (makeable ? ": make it" : "");
                color = makeable ? Ui.Amber : Ui.Bad;
                return;
            }
        text = ""; color = Ui.Dim;
    }

    /// <summary>The chosen recipe: what it is made of, how much to make, and Order / Keep in stock.</summary>
    void BuildDetail(Region region)
    {
        RectTransform box = region.Root;
        if (!HasPick())
        {
            Ui.Para(box, "Pick a recipe to order it or keep it in stock.", 19f, Ui.Dim).rectTransform.Stretch(0f, 8f, 0f, 0f);
            return;
        }
        ICraftingPlan settings = crafting.Settings;
        Recipe r = Recipes.For((Matter)pick);
        Swatch(box, r.Subject, 0f, 14f, 16f);
        Ui.Label(box, MatterInfo.DisplayName(r.Subject), 27f, Ui.Text, UiWeight.Bold).rectTransform.TopLeft(24f, 0f, 260f, 42f);
        TMP_Text have = Ui.Label(box, "", 18f, Ui.Dim);
        have.rectTransform.TopBand(290f, 0f, 0f, 42f);

        Button minus = Ui.Button(box, "-", UiButton.Normal, () => pickAmount = Mathf.Max(1f, pickAmount - Step(pickAmount, false)), 24f);
        ((RectTransform)minus.transform).TopLeft(0f, 52f, 42f, 42f);
        TMP_InputField amount = Ui.Number(box, v => pickAmount = Mathf.Max(1f, v), 10000f, 24f);
        amount.GetComponent<RectTransform>().TopLeft(48f, 52f, 86f, 42f);
        Button plus = Ui.Button(box, "+", UiButton.Normal, () => pickAmount += Step(pickAmount, true), 24f);
        ((RectTransform)plus.transform).TopLeft(140f, 52f, 42f, 42f);
        Button order = Ui.Button(box, "Order", UiButton.Primary, () =>
        {
            if (settings.AddOrder(r.Subject, pickAmount) == null && crafting.TryGetComponent(out ShipAssembly a))
                a.Announce(settings.Orders.Count >= CraftingSettings.MaxOrders ? "Too many orders" : "Can't order that");
        }, 20f);
        ((RectTransform)order.transform).TopLeft(196f, 52f, 150f, 42f);
        GuideTag.Set(order, FirstHourGuide.MatterOrderKey(r.Subject));
        Button keep = Ui.Button(box, "", UiButton.Normal, () => settings.SetOn(r.Subject, !settings.IsOn(r.Subject)), 19f);
        ((RectTransform)keep.transform).TopLeft(354f, 52f, 290f, 42f);
        TMP_Text needs = Ui.Para(box, "", 17f, Ui.Text);
        needs.rectTransform.Stretch(0f, 106f, 0f, 0f);
        region.Refresh.Add(() =>
        {
            Ui.SetNumber(amount, pickAmount);
            var shares = new List<string>();
            float total = r.TotalShare;
            foreach (RecipePart p in r.Parts) shares.Add(MatterInfo.DisplayName(p.Matter) + " " + Mathf.RoundToInt(100f * p.Share / total) + "%");
            have.text = "have " + Num(Have(r.Subject)) + "   ·   " + string.Join(", ", shares) + "   ·   " + r.Machine;
            Ui.LabelOf(order).text = "Order " + Num(pickAmount);
            Ui.LabelOf(keep).text = settings.IsOn(r.Subject) ? "Stop keeping it in stock" : "Keep " + Num(settings.Min(r.Subject)) + " – " + Num(settings.Max(r.Subject)) + " in stock";
            needs.text = NeedsText(r, pickAmount);
        });
    }

    /// <summary>The − and + step: 1 below 10, 5 below 50, 10 below 200, then 50.</summary>
    static float Step(float v, bool up)
    {
        float at = up ? v : v - 0.001f;
        return at < 10f ? 1f : at < 50f ? 5f : at < 200f ? 10f : 50f;
    }

    /// <summary>Each ingredient of an amount: what it takes against what the cargo has, and how to get what is missing.</summary>
    string NeedsText(Recipe r, float amount)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(Ui.Colored(Num(amount) + " takes:  ", Ui.HexDim));
        foreach (RecipePart p in r.Parts)
        {
            float need = amount * p.Share, have = Have(p.Matter);
            bool enough = have >= need - 0.001f;
            sb.Append(MatterInfo.DisplayName(p.Matter)).Append(' ')
              .Append(Ui.Colored(Num(need) + " / have " + Num(have), enough ? Ui.HexGood : Ui.HexBad));
            if (!enough)
            {
                Recipe sub = Recipes.For(p.Matter);
                sb.Append(Ui.Colored(sub != null ? "  (an order makes it on a " + sub.Machine + ")" : MatterShop.IsForSale(p.Matter) ? "  (mine or buy it)" : "  (mine it)", Ui.HexDim));
            }
            sb.Append("      ");
        }
        return sb.ToString();
    }
}
