using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The Machines tab: Manual machines (each with its own recipe and limits) beside the Auto ones (the orders, then what each works on).</summary>
public partial class CraftingWindow
{
    void BuildMachines(RectTransform page)
    {
        RectTransform leftBox = Ui.Node("Manual", page).Anchors(new Vector2(0f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform left = Ui.Section(leftBox, "MANUAL", "each keeps its own recipe stocked between its min and max");
        RectTransform manual = Ui.Scroll(Ui.Node("List", left).Stretch(12f, 0f, 6f, 12f), 10f);
        AddRegion(Tab.Machines, manual, MachinesSig, r => BuildManual(r));

        RectTransform rightBox = Ui.Node("Auto", page).Anchors(new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        RectTransform right = Ui.Section(rightBox, "AUTO", "share the orders and the ship-wide stock rules");
        RectTransform auto = Ui.Scroll(Ui.Node("List", right).Stretch(12f, 0f, 6f, 12f), 10f);
        AddRegion(Tab.Machines, auto, () => unchecked(MachinesSig() * 31 + OrdersSig()), r => BuildAuto(r));

        TopChip(Tab.Machines, () => crafting.Machines.Count + (crafting.Machines.Count == 1 ? " machine" : " machines"));
        TopChip(Tab.Machines, () => { int n = CountStatus(true); return n > 0 ? n + " working" : ""; }, () => Ui.Good);
        TopChip(Tab.Machines, () => { int n = CountStatus(false); return n > 0 ? n + " idle" : ""; });
    }

    int CountStatus(bool working)
    {
        int n = 0;
        foreach (CraftingMachine m in crafting.Machines) if ((m.Status == MachineStatus.Working) == working) n++;
        return n;
    }

    int MachinesSig()
    {
        unchecked
        {
            int h = 7;
            foreach (CraftingMachine m in crafting.Machines)
            {
                MachineSetup s = crafting.SetupOf(m.Part);
                h = h * 31 + m.GetHashCode();
                h = h * 31 + (s != null && s.Manual ? 1 + s.Recipe : 0);
            }
            return h;
        }
    }

    static bool Breaks(CraftMachine kind) => kind == CraftMachine.Refinery || kind == CraftMachine.Electrolysis;

    void BuildManual(Region region)
    {
        Dictionary<CraftingMachine, string> names = MachineNames();
        int n = 0;
        foreach (CraftingMachine m in crafting.Machines)
            if (crafting.IsManual(m.Part)) { ManualCard(region, m, names[m]); n++; }
        Ui.Note(region.Root, n == 0
            ? "No Manual machines. Switch one to Manual to give it its own recipe and limits, like keeping 10 to 100 Propellant."
            : "Machines sharing a recipe share its stock: each runs below its min and stops at its max. Set the recipe here or in the machine's right-click panel.", 60f);
    }

    void BuildAuto(Region region)
    {
        Dictionary<CraftingMachine, string> names = MachineNames();
        foreach (CraftOrder o in crafting.Settings.Orders) { if (o.IsPart) AutoPartOrderCard(region, o); else AutoOrderCard(region, o); }
        int n = 0;
        foreach (CraftingMachine m in crafting.Machines)
            if (!crafting.IsManual(m.Part)) { AutoCard(region, m, names[m]); n++; }
        Ui.Note(region.Root, crafting.Machines.Count == 0
            ? "No crafting machines on this ship or one docked to it. Build a Fabricator, Assembler, Refinery, Electrolysis or Factory."
            : n == 0 ? "Every machine is Manual: orders wait until one is Auto."
            : "Auto machines work the orders top first, then the stock rules (the 'Make' tab). New machines start on Auto, and so does every machine in an older save.", 60f);
    }

    /// <summary>The first part of a machine card: its block, its name, and the Manual / Auto switch.</summary>
    void MachineHead(RectTransform card, CraftingMachine m, string name, bool manual)
    {
        Image cube = Ui.Cube(card, MachineColor(m.Kind));
        cube.rectTransform.TopLeft(14f, 20f, 48f, 52f);
        Ui.Label(card, name, 22f, Ui.Text, UiWeight.Bold).rectTransform.TopLeft(74f, 10f, 170f, 30f);
        ShipPart part = m.Part;
        RectTransform seg = Ui.Segment(card, new[] { "Manual", "Auto" }, manual ? 0 : 1, i => crafting.SetManual(part, i == 0), 15f);
        seg.TopLeft(74f, 46f, 132f, 28f);
    }

    void ManualCard(Region region, CraftingMachine m, string name)
    {
        if (m.Kind == CraftMachine.Factory) { FactoryManualCard(region, m, name); return; }
        ShipPart part = m.Part;
        bool breaks = Breaks(m.Kind);
        // Wide: the KEEP block sits right of the recipe. Narrow: it wraps under the name and recipe.
        bool narrow = Narrow;
        float kx = narrow ? 74f : 492f, ky = narrow ? 88f : 10f;
        RectTransform card = Ui.Row(region.Root, narrow ? 176f : 96f, Ui.Card, Ui.CardEdge);
        MachineHead(card, m, name, true);

        Caption(card, breaks ? "BREAKS DOWN" : "MAKES").rectTransform.TopLeft(262f, 10f, 200f, 20f);
        IReadOnlyList<Recipe> recipes = Recipes.ForMachine(m.Kind);
        MachineSetup setup = crafting.SetupOf(part);
        int chosen = -1;
        for (int i = 0; i < recipes.Count; i++) if (setup != null && (int)recipes[i].Subject == setup.Recipe) chosen = i;
        Dropdown(card, 262f, 34f, 210f, 36f, ShipCrafting.RecipeNames(m.Kind), chosen,
                 i => crafting.ChangeSetup(part, s => { s.Recipe = (int)recipes[i].Subject; s.Making = false; }), "Pick a recipe...");

        TMP_Text status = Ui.Label(card, "", 17f, Ui.Good, UiWeight.SemiBold);
        if (breaks)
        {
            Caption(card, "KEEP").rectTransform.TopBand(kx, 14f, ky, 20f);
            Ui.Label(card, "whenever there is some", 18f, Ui.Text, UiWeight.SemiBold).rectTransform.TopBand(kx, 14f, ky + 20f, 26f);
            status.rectTransform.TopBand(kx, 14f, ky + 50f, 26f);
            region.Refresh.Add(() => { MachineLine(m, out string t, out Color c); status.text = t + OnShip(m); status.color = c; });
            return;
        }
        Caption(card, "KEEP").rectTransform.TopLeft(kx, ky, 50f, 20f);
        TMP_InputField min = Ui.Number(card, v => crafting.ChangeSetup(part, s => { s.SetMax(Mathf.Max(s.Max, v)); s.SetMin(v); }), CraftingSettings.MaxTarget, 16f);
        min.GetComponent<RectTransform>().TopLeft(kx + 48f, ky - 4f, 54f, 26f);
        Ui.Label(card, "–", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.Midline).rectTransform.TopLeft(kx + 102f, ky - 4f, 16f, 26f);
        TMP_InputField max = Ui.Number(card, v => crafting.ChangeSetup(part, s => { s.SetMin(Mathf.Min(s.Min, v)); s.SetMax(v); }), CraftingSettings.MaxTarget, 16f);
        max.GetComponent<RectTransform>().TopLeft(kx + 118f, ky - 4f, 54f, 26f);
        TMP_Text have = Ui.Label(card, "", 18f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        have.rectTransform.TopRight(14f, ky - 4f, 110f, 26f);
        var bar = new Ui.Bar(card, true, true);
        bar.Track.TopBand(kx, 14f, ky + 30f, 8f);
        status.rectTransform.TopBand(kx, 14f, ky + 54f, 26f);
        region.Refresh.Add(() =>
        {
            MachineSetup s = crafting.SetupOf(part);
            MachineLine(m, out string t, out Color c);
            status.text = t + OnShip(m); status.color = c;
            if (s == null || !s.HasRecipe) { have.text = ""; return; }
            float stock = Have(s.Subject);
            Ui.SetNumber(min, s.Min);
            Ui.SetNumber(max, s.Max);
            bar.Show(stock, s.Min, s.Max);
            have.text = Ui.Colored("have ", Ui.HexDim) + Num(stock);
        });
    }

    void AutoCard(Region region, CraftingMachine m, string name)
    {
        RectTransform card = Ui.Row(region.Root, 88f, Ui.Card, Ui.CardEdge);
        MachineHead(card, m, name, false);
        Image swatch = Ui.Swatch(card, Ui.Dim, 13f);
        swatch.rectTransform.TopLeft(262f, 18f, 13f, 13f);
        TMP_Text job = Ui.Label(card, "", 20f, Ui.Text, UiWeight.SemiBold);
        job.rectTransform.TopBand(282f, 14f, 8f, 30f);
        TMP_Text status = Ui.Label(card, "", 17f, Ui.Good, UiWeight.SemiBold);
        status.rectTransform.TopBand(262f, 14f, 46f, 28f);
        region.Refresh.Add(() =>
        {
            bool factory = m.Kind == CraftMachine.Factory;
            job.text = factory ? FactoryJob(m) : AutoJob(m, out _);
            bool has = factory ? m.HasPartJob : m.Job != null;
            swatch.gameObject.SetActive(has);
            if (has) swatch.color = factory ? PartColor(m.PartJob.Kind) : MatterColor(m.Job.Subject);
            job.rectTransform.offsetMin = new Vector2(has ? 282f : 262f, job.rectTransform.offsetMin.y);
            string t; Color c;
            if (factory) FactoryLine(m, out t, out c); else MachineLine(m, out t, out c);
            status.text = t + OnShip(m); status.color = c;
        });
    }

    /// <summary>An Auto machine's job: what it makes and what for.</summary>
    string AutoJob(CraftingMachine m, out bool has)
    {
        has = m.Job != null;
        if (m.Job == null)
        {
            if (Breaks(m.Kind) && !crafting.Settings.MachineOn(m.Kind)) return Ui.Colored("Auto " + m.Kind + " is switched off (the 'Make' tab)", Ui.HexDim);
            return Ui.Colored("—", Ui.HexDim);
        }
        string job = (m.Job.Breaks ? "Breaking down " : "") + MatterInfo.DisplayName(m.Job.Subject);
        ICraftingPlan settings = crafting.Settings;
        if (m.ForOrder >= 0 && m.ForOrder < settings.Orders.Count)
        {
            CraftOrder o = settings.Orders[m.ForOrder];
            return job + "  " + Ui.Colored(!o.IsPart && o.Subject == m.Job.Subject ? "order" : "for " + o.Name + " x" + Num(o.Amount), Ui.HexDim);
        }
        return job + "  " + Ui.Colored(m.Job.Breaks ? "" : "stock rule", Ui.HexDim);
    }

    /// <summary>Which ship a machine is on, when that is not the flown one ("" when it is).</summary>
    string OnShip(CraftingMachine m)
    {
        string ship = crafting.OtherShipOf(m.Part);
        return ship == null ? "" : Ui.Colored("  ·  on " + ship, Ui.HexDim);
    }

    /// <summary>A machine's state in a line: making and how fast, or why it is idle.</summary>
    void MachineLine(CraftingMachine m, out string text, out Color color)
    {
        ShipPart part = m.Part;
        color = Ui.Dim;
        if (!part.Built) { text = "Not built yet"; return; }
        if (crafting.MachineOf(part) == null) { text = "-"; return; }
        MachineSetup s = crafting.SetupOf(part);
        bool manual = s != null && s.Manual;
        switch (m.Status)
        {
            case MachineStatus.Working:
                color = Ui.Good;
                if (m.Job != null && m.Job.Breaks)
                {
                    var outs = new List<string>();
                    foreach (RecipePart p in m.Job.Parts) outs.Add(MatterInfo.DisplayName(p.Matter));
                    text = "Splitting " + MatterInfo.DisplayName(m.Job.Subject) + " into " + string.Join(", ", outs);
                }
                else text = "Making  ·  " + m.Rate.ToString("0.0#", Ui.Culture) + " Mass/s";
                if (!manual && m.Job != null && !m.Job.Breaks && m.ForOrder >= 0 && m.ForOrder < crafting.Settings.Orders.Count)
                {
                    CraftOrder o = crafting.Settings.Orders[m.ForOrder];
                    if (!o.IsPart && o.Subject == m.Job.Subject) text += "  ·  " + Num(o.Left) + " more to go";
                }
                return;
            case MachineStatus.NoPower: text = "No power"; color = Ui.Amber; return;
            case MachineStatus.TooHot: text = "Shut down: too hot"; color = Ui.Bad; return;
            case MachineStatus.StorageFull: text = "Storage full"; color = Ui.Amber; return;
            case MachineStatus.NoRecipe: text = "Pick a recipe"; color = Ui.Amber; return;
            case MachineStatus.NoInputs:
                text = m.Job != null ? (m.Job.Breaks ? "Idle: no " + MatterInfo.DisplayName(m.Job.Subject) + " in the cargo" : "Waits: no " + MissingFor(m.Job) + " in the cargo") : "Waits for inputs";
                color = Ui.Amber;
                return;
        }
        if (crafting.IsOff(part)) { text = "Switched off"; return; }
        if (manual && s.HasRecipe)
        {
            Recipe r = Recipes.ForMachine(m.Kind).Count > 0 ? FindRecipe(m.Kind, s.Subject) : null;
            if (r != null && r.Breaks) { text = "Idle: no " + MatterInfo.DisplayName(s.Subject) + " in the cargo"; return; }
            float stock = Have(s.Subject);
            text = stock >= s.Max ? "Idle: at max (" + Num(stock) + " of " + Num(s.Max) + ")" : "Idle: stocked, starts again below " + Num(s.Min);
            return;
        }
        text = "Idle: nothing ordered or wanted";
    }

    static Recipe FindRecipe(CraftMachine kind, Matter subject)
    {
        foreach (Recipe r in Recipes.ForMachine(kind)) if (r.Subject == subject) return r;
        return null;
    }

    /// <summary>An order at the top of the Auto column: its progress and what its ingredients stand at.</summary>
    void AutoOrderCard(Region region, CraftOrder order)
    {
        RectTransform card = Ui.Row(region.Root, 92f, new Color(0.07f, 0.16f, 0.2f, 1f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.45f));
        Image cube = Ui.Cube(card, MatterColor(order.Subject));
        cube.rectTransform.TopLeft(12f, 10f, 30f, 32f);
        Ui.Label(card, "Order: " + MatterInfo.DisplayName(order.Subject) + " x" + Num(order.Amount), 21f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(50f, 230f, 8f, 30f);
        TMP_Text done = Ui.Label(card, "", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        done.rectTransform.TopRight(14f, 8f, 220f, 30f);
        var bar = new Ui.Bar(card, false, false);
        bar.Track.TopBand(14f, 14f, 46f, 6f);
        TMP_Text parts = Ui.Label(card, "", 16f, Ui.Text, UiWeight.SemiBold);
        parts.rectTransform.TopBand(14f, 14f, 58f, 26f);
        Recipe r = Recipes.For(order.Subject);
        region.Refresh.Add(() =>
        {
            done.text = Num(order.Done) + " of " + Num(order.Amount) + " done";
            bar.Show(order.Done, 0f, order.Amount, order.Amount, Ui.Accent);
            if (r == null) { parts.text = ""; return; }
            var sb = new System.Text.StringBuilder();
            foreach (RecipePart p in r.Parts)
            {
                float need = order.Left * p.Share, have = Have(p.Matter);
                sb.Append(MatterInfo.DisplayName(p.Matter)).Append(' ').Append(Ui.Colored(Num(Mathf.Min(have, need)) + " / " + Num(need), have >= need - 0.001f ? Ui.HexGood : Ui.HexAmber)).Append("     ");
            }
            sb.Append(MatterInfo.DisplayName(order.Subject)).Append(' ').Append(Num(order.Done)).Append(" / ").Append(Num(order.Amount));
            parts.text = sb.ToString();
        });
    }
}
