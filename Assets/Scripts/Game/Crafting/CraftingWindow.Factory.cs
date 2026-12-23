using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The crafting window's Factory pieces: Manual and Auto Factory cards (Machines tab), part order cards and their state (Make and Machines
/// tabs), part stock rules (Make tab), and the part text the other tabs share. A Factory makes parts from materials (PartRecipes), needing
/// the part's blueprint; finished parts are cargo, held by Mass in the storage bays.
/// </summary>
public partial class CraftingWindow
{
    static readonly Color FactoryColor = new Color(0.95f, 0.62f, 0.3f);

    /// <summary>How many of a part the flown ship's cargo holds.</summary>
    static int HaveParts(PartType p) => Player.Active != null ? Player.Active.OwnedParts(p.Kind, p.Tier) : 0;

    static bool HasBlueprint(PartType p) => ShipCrafting.CanBuild(p);

    /// <summary>The first material of a part the cargo lacks for one more, by name (null when it has them all).</summary>
    string MissingForPart(PartType p)
    {
        IReadOnlyList<RecipePart> r = PartRecipes.For(p.Kind);
        if (r == null) return null;
        foreach (RecipePart rp in r) if (Have(rp.Matter) + 0.0001f < rp.Share * p.Mass) return MatterInfo.DisplayName(rp.Matter);
        return null;
    }

    /// <summary>What Count of a part takes, with how much of each the cargo has: "Steel 6.7 / 10".</summary>
    string PartNeedsText(PartType p, int count, string gap = "     ")
    {
        IReadOnlyList<RecipePart> r = PartRecipes.For(p.Kind);
        if (r == null) return Ui.Colored("Can't be made: buy it finished", Ui.HexDim);
        var sb = new System.Text.StringBuilder();
        foreach (RecipePart rp in r)
        {
            float need = rp.Share * p.Mass * count, have = Have(rp.Matter);
            if (sb.Length > 0) sb.Append(gap);
            sb.Append(MatterInfo.DisplayName(rp.Matter)).Append(' ').Append(Ui.Colored(Num(Mathf.Min(have, need)) + " / " + Num(need), have >= need - 0.001f ? Ui.HexGood : Ui.HexAmber));
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ Machines tab

    void FactoryManualCard(Region region, CraftingMachine m, string name)
    {
        ShipPart part = m.Part;
        bool narrow = Narrow;
        float kx = narrow ? 74f : 492f, ky = narrow ? 88f : 10f;
        RectTransform card = Ui.Row(region.Root, narrow ? 176f : 96f, Ui.Card, Ui.CardEdge);
        MachineHead(card, m, name, true);

        Caption(card, "MAKES").rectTransform.TopLeft(262f, 10f, 200f, 20f);
        MachineSetup setup = crafting.SetupOf(part);
        PartType current = setup != null && setup.TryPart(out PartType cp) ? cp : new PartType(PartKind.Hull, 1);
        PartKind[] kinds = ShipCrafting.FactoryKinds;
        var names = new List<string>();
        foreach (PartKind k in kinds) names.Add(PartDef.Of(k).Name);
        Dropdown(card, 262f, 34f, 150f, 36f, names, System.Array.IndexOf(kinds, current.Kind),
                 i => crafting.ChangeSetup(part, s => { s.Recipe = new PartType(kinds[i], current.Tier).Slot; s.Making = false; }), "Pick a part...");
        var tiers = new List<string>();
        for (int t = 1; t <= current.Def.MaxTier; t++) tiers.Add("T" + t);
        Dropdown(card, 416f, 34f, 66f, 36f, tiers, current.Tier - 1,
                 i => crafting.ChangeSetup(part, s => { s.Recipe = new PartType(current.Kind, i + 1).Slot; s.Making = false; }), "T");

        Caption(card, "KEEP").rectTransform.TopLeft(kx, ky, 50f, 20f);
        TMP_InputField min = Ui.Number(card, v => crafting.ChangeSetup(part, s => { s.SetMax(Mathf.Max(s.Max, Mathf.Round(v))); s.SetMin(Mathf.Round(v)); }), CraftingSettings.MaxParts, 16f);
        min.GetComponent<RectTransform>().TopLeft(kx + 48f, ky - 4f, 54f, 26f);
        Ui.Label(card, "–", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline).rectTransform.TopLeft(kx + 102f, ky - 4f, 16f, 26f);
        TMP_InputField max = Ui.Number(card, v => crafting.ChangeSetup(part, s => { s.SetMin(Mathf.Min(s.Min, Mathf.Round(v))); s.SetMax(Mathf.Round(v)); }), CraftingSettings.MaxParts, 16f);
        max.GetComponent<RectTransform>().TopLeft(kx + 118f, ky - 4f, 54f, 26f);
        TMP_Text have = Ui.Label(card, "", 18f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        have.rectTransform.TopRight(14f, ky - 4f, 110f, 26f);
        var bar = new Ui.Bar(card, true, true);
        bar.Track.TopBand(kx, 14f, ky + 30f, 8f);
        TMP_Text status = Ui.Label(card, "", 17f, Ui.Good, UiWeight.SemiBold);
        status.rectTransform.TopBand(kx, 14f, ky + 54f, 26f);
        region.Refresh.Add(() =>
        {
            MachineSetup s = crafting.SetupOf(part);
            FactoryLine(m, out string t, out Color c);
            status.text = t; status.color = c;
            if (s == null || !s.TryPart(out PartType p)) { have.text = ""; return; }
            int stock = HaveParts(p);
            Ui.SetNumber(min, s.Min);
            Ui.SetNumber(max, s.Max);
            bar.Show(stock, s.Min, s.Max);
            have.text = Ui.Colored("have ", Ui.HexDim) + stock;
        });
    }

    /// <summary>An Auto Factory's job: the part it makes and what for.</summary>
    string FactoryJob(CraftingMachine m)
    {
        if (!m.HasPartJob) return Ui.Colored("—", Ui.HexDim);
        string job = m.PartJob.Name + "  " + Mathf.RoundToInt(m.PartProgress * 100f) + "%";
        CraftingSettings settings = crafting.Settings;
        if (m.ForOrder >= 0 && m.ForOrder < settings.Orders.Count) return job + "  " + Ui.Colored("order", Ui.HexDim);
        return job + "  " + Ui.Colored("stock rule", Ui.HexDim);
    }

    /// <summary>A Factory's state in a line: making and how far along, or why it is idle.</summary>
    void FactoryLine(CraftingMachine m, out string text, out Color color)
    {
        ShipPart part = m.Part;
        Ship ship = crafting.GetComponent<Ship>();
        color = Ui.Dim;
        if (!part.Built) { text = "Not built yet"; return; }
        MachineSetup s = crafting.SetupOf(part);
        bool manual = s != null && s.Manual;
        string what = m.HasPartJob ? m.PartJob.Name : "";
        switch (m.Status)
        {
            case MachineStatus.Working:
                color = Ui.Good;
                text = "Making " + what + "  ·  " + Mathf.RoundToInt(m.PartProgress * 100f) + "%  ·  " + m.Rate.ToString("0.0#", Ui.Culture) + " Mass/s";
                return;
            case MachineStatus.NoPower: text = "No power"; color = Ui.Amber; return;
            case MachineStatus.TooHot: text = "Shut down: too hot"; color = Ui.Bad; return;
            case MachineStatus.StorageFull: text = "No room in the cargo for " + what; color = Ui.Amber; return;
            case MachineStatus.NoRecipe: text = "Pick a part"; color = Ui.Amber; return;
            case MachineStatus.NoBlueprint: text = "Needs the " + what + " blueprint"; color = Ui.Amber; return;
            case MachineStatus.NoInputs:
                text = m.HasPartJob ? "Waits: no " + (MissingForPart(m.PartJob) ?? "materials") + " for " + what : "Waits for materials";
                color = Ui.Amber;
                return;
        }
        if (ship != null && ship.IsOff(part)) { text = "Switched off"; return; }
        if (manual && s.TryPart(out PartType p))
        {
            int stock = HaveParts(p);
            text = stock >= s.Max ? "Idle: at max (" + stock + " of " + Num(s.Max) + ")" : "Idle: stocked, starts again at " + Num(s.Min);
            return;
        }
        text = "Idle: no part ordered or wanted";
    }

    void AutoPartOrderCard(Region region, CraftOrder order)
    {
        RectTransform card = Ui.Row(region.Root, 92f, new Color(0.07f, 0.16f, 0.2f, 1f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.45f));
        Ui.Cube(card, PartColor(order.Part.Kind)).rectTransform.TopLeft(12f, 10f, 30f, 32f);
        Ui.Label(card, "Order: " + order.Name + " x" + Num(order.Amount), 21f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(50f, 230f, 8f, 30f);
        TMP_Text done = Ui.Label(card, "", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        done.rectTransform.TopRight(14f, 8f, 220f, 30f);
        var bar = new Ui.Bar(card, false, false);
        bar.Track.TopBand(14f, 14f, 46f, 6f);
        TMP_Text parts = Ui.Label(card, "", 16f, Ui.Text, UiWeight.SemiBold);
        parts.rectTransform.TopBand(14f, 14f, 58f, 26f);
        region.Refresh.Add(() =>
        {
            done.text = Num(order.Done) + " of " + Num(order.Amount) + " done";
            bar.Show(order.Done, 0f, order.Amount, order.Amount, Ui.Accent);
            parts.text = PartNeedsText(order.Part, Mathf.CeilToInt(order.Left - 0.001f));
        });
    }

    // ------------------------------------------------------------------ Make tab

    /// <summary>How a part order stands, as OrderState does for matter.</summary>
    void PartOrderState(CraftOrder order, int index, out string state, out string why, out Color color)
    {
        Dictionary<CraftingMachine, string> names = MachineNames();
        var on = new List<string>();
        string blocked = null;
        bool noBlueprint = false, lacking = false, anyFactory = false, anyAuto = false;
        foreach (CraftingMachine m in crafting.Bay.Machines)
        {
            if (m.Kind != CraftMachine.Factory) continue;
            anyFactory = true;
            if (!crafting.IsManual(m.Part)) anyAuto = true;
            if (m.ForOrder != index || !m.HasPartJob) continue;
            if (m.Status == MachineStatus.Working) on.Add(names[m] + " " + Mathf.RoundToInt(m.PartProgress * 100f) + "%");
            else if (m.Status == MachineStatus.NoBlueprint) noBlueprint = true;
            else if (m.Status == MachineStatus.NoInputs) lacking = true;
            else if (m.Status == MachineStatus.NoPower) blocked = names[m] + " has no power";
            else if (m.Status == MachineStatus.TooHot) blocked = names[m] + " is too hot";
            else if (m.Status == MachineStatus.StorageFull) blocked = "the cargo has no room for it";
        }
        string done = Num(order.Done) + " of " + Num(order.Amount);
        if (on.Count > 0) { state = done + "  ·  making"; why = string.Join(", ", on); color = Ui.Accent; return; }
        if (!anyFactory) { state = done + "  ·  stuck"; why = Ui.Colored("waits: no Factory on this ship", Ui.HexBad); color = Ui.Bad; return; }
        if (noBlueprint || !HasBlueprint(order.Part)) { state = done + "  ·  stuck"; why = Ui.Colored("waits: needs the " + order.Part.Name + " blueprint (a Quest station sells them)", Ui.HexBad); color = Ui.Bad; return; }
        if (blocked != null) { state = done + "  ·  stuck"; why = Ui.Colored("waits: " + blocked, Ui.HexAmber); color = Ui.Amber; return; }
        string missing = MissingForPart(order.Part);
        if (lacking || missing != null)
        {
            Matter mm = MatterOf(missing ?? "");
            Recipe sub = missing != null ? Recipes.For(mm) : null;
            state = done + "  ·  waiting";
            if (sub != null && HasMachine(sub.Machine)) { why = Ui.Colored("waits for " + missing + ": an Auto " + sub.Machine + " makes it", Ui.HexAmber); color = Ui.Amber; return; }
            state = done + "  ·  stuck";
            why = Ui.Colored("waits: no " + (missing ?? "materials") + (sub != null ? " (needs a " + sub.Machine + ")" : missing != null && MatterShop.IsForSale(mm) ? " (mine or buy it)" : " (mine it)"), Ui.HexBad);
            color = Ui.Bad; return;
        }
        state = done + "  ·  queued";
        why = Ui.Colored(anyAuto ? "waits for a free Auto Factory" : "waits: every Factory is Manual", Ui.HexDim);
        color = Ui.Faint;
    }

    /// <summary>The Manual Factories' part rows and the part stock rules, on the Make tab's Keep list.</summary>
    void PartKeepRows(Region region, Dictionary<CraftingMachine, string> names)
    {
        CraftingSettings settings = crafting.Settings;
        var manual = new Dictionary<int, List<CraftingMachine>>();
        foreach (CraftingMachine m in crafting.Bay.Machines)
        {
            if (m.Kind != CraftMachine.Factory) continue;
            MachineSetup s = crafting.SetupOf(m.Part);
            if (s == null || !s.Manual || !s.TryPart(out PartType p)) continue;
            if (!manual.TryGetValue(p.Slot, out List<CraftingMachine> list)) manual[p.Slot] = list = new List<CraftingMachine>();
            list.Add(m);
        }
        foreach (KeyValuePair<int, List<CraftingMachine>> kv in manual)
            if (PartType.TryFromSlot(kv.Key, out PartType p)) ManualPartRule(region, p, kv.Value, names);
        foreach (PartType p in settings.PartRuleParts) if (settings.IsOn(p)) AutoPartRule(region, p);
    }

    int PartRuleCount()
    {
        int n = 0;
        foreach (PartType p in crafting.Settings.PartRuleParts) if (crafting.Settings.IsOn(p)) n++;
        foreach (CraftingMachine m in crafting.Bay.Machines)
            if (m.Kind == CraftMachine.Factory && crafting.SetupOf(m.Part) is MachineSetup s && s.Manual && s.HasRecipe) n++;
        return n;
    }

    void PartRuleRow(Region region, PartType p, bool manualRule, string who, out RectTransform row, out Ui.Bar bar, out TMP_Text have)
    {
        bool narrow = Narrow;
        row = Ui.Row(region.Root, narrow ? 82f : 44f, new Color(1f, 1f, 1f, 0.02f), new Color(0f, 0f, 0f, 0f));
        Ui.Cube(row, PartColor(p.Kind)).rectTransform.TopLeft(6f, 10f, 20f, 24f);
        Ui.Label(row, p.Name, 20f, Ui.Text, UiWeight.SemiBold).rectTransform.TopLeft(30f, 0f, 150f, 44f);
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

    void ManualPartRule(Region region, PartType p, List<CraftingMachine> machines, Dictionary<CraftingMachine, string> names)
    {
        var who = new List<string>();
        foreach (CraftingMachine c in machines) who.Add(names[c]);
        PartRuleRow(region, p, true, string.Join(", ", who), out RectTransform row, out Ui.Bar bar, out TMP_Text have);
        TMP_Text limits = Ui.Label(row, "", 18f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline);
        limits.rectTransform.TopRight(220f, RuleY, 126f, 44f);
        region.Refresh.Add(() =>
        {
            float lo = float.MaxValue, hi = 0f;
            foreach (CraftingMachine c in machines)
                if (crafting.SetupOf(c.Part) is MachineSetup s) { lo = Mathf.Min(lo, s.Min); hi = Mathf.Max(hi, s.Max); }
            if (lo == float.MaxValue) return;
            int stock = HaveParts(p);
            have.text = stock.ToString();
            have.color = stock < lo ? Ui.Amber : Ui.Text;
            bar.Show(stock, lo, hi);
            limits.text = Num(lo) + " – " + Num(hi);
        });
    }

    void AutoPartRule(Region region, PartType p)
    {
        CraftingSettings settings = crafting.Settings;
        PartRuleRow(region, p, false, "Auto Factories", out RectTransform row, out Ui.Bar bar, out TMP_Text have);
        PartRule rule = settings.RuleOf(p);
        TMP_InputField min = Ui.Number(row, v => { int n = Mathf.RoundToInt(v); settings.SetMax(p, Mathf.Max(rule.Max, n)); settings.SetMin(p, n); }, CraftingSettings.MaxParts, 17f);
        float y = RuleY;
        min.GetComponent<RectTransform>().TopRight(292f, y + 8f, 54f, 28f);
        Ui.Label(row, "–", 18f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline).rectTransform.TopRight(274f, y, 18f, 44f);
        TMP_InputField max = Ui.Number(row, v => { int n = Mathf.RoundToInt(v); settings.SetMin(p, Mathf.Min(rule.Min, n)); settings.SetMax(p, n); }, CraftingSettings.MaxParts, 17f);
        max.GetComponent<RectTransform>().TopRight(220f, y + 8f, 54f, 28f);
        Button x = IconButton(row, UiSkin.Active != null ? UiSkin.Active.iconClose : null, "X", () => settings.SetOn(p, false));
        ((RectTransform)x.transform).TopRight(4f, 10f, 26f, 24f);
        region.Refresh.Add(() =>
        {
            int stock = HaveParts(p);
            have.text = stock.ToString();
            have.color = stock < rule.Min ? Ui.Amber : Ui.Text;
            bar.Show(stock, rule.Min, rule.Max);
            Ui.SetNumber(min, rule.Min);
            Ui.SetNumber(max, rule.Max);
        });
    }

    /// <summary>A hash of the part rules and Factory setups, for the Keep list's signature.</summary>
    int PartRulesSig()
    {
        unchecked
        {
            int h = 5;
            foreach (PartType p in crafting.Settings.PartRuleParts) h = h * 31 + p.Slot * 2 + (crafting.Settings.IsOn(p) ? 1 : 0);
            return h;
        }
    }
}
