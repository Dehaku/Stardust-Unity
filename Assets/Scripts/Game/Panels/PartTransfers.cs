using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Transfer section of the part panels (milestone 18 step 5): with two compatible panels open (a storage bay and another storage bay, or a battery and
/// another battery) on the same ship or on ships docked together by any chain of links (crossfeed is ignored), each panel names the other part and offers
/// Send and Pull. Bays can move all matter, one matter, all finished parts or one type of part that either bay holds; batteries move charge. A transfer runs over time (TransferRunner, 25 Mass/s
/// and 500 kW), shows what it has moved on both panels while they are open, keeps running when they close, and ends when it is done, on Stop, or when the
/// link breaks. With more than one compatible panel open, a Choice picks the other part. The section is a Dynamic group: its rows are rebuilt when the set of
/// compatible panels, the choice or the matter list changes.
/// </summary>
public static class PartTransfers
{
    sealed class Ui
    {
        public int Other;      // index into the candidates
        public int What;       // index into Offers
        public string Picked;  // its name
    }

    /// <summary>One thing a bay can send: all matter, one matter, all parts or one type of part.</summary>
    struct Offer
    {
        public string Name;
        public bool Parts;
        public Matter? Matter;
        public PartType? Part;
    }

    /// <summary>Panels can transfer between parts of this kind.</summary>
    public static bool Applies(PartKind kind) => kind == PartKind.StorageBay || kind == PartKind.Battery;

    /// <summary>Adds the Transfer section to a bay's or battery's panel (called by PartPanels when the panel opens).</summary>
    public static void Describe(PartPanel panel, PartPanels panels)
    {
        if (!Applies(panel.Part.Kind)) return;
        panel.Tag = new Ui();
        panel.Section("Transfer");
        var scratch = new List<PartPanel>();
        panel.Dynamic(() => Signature(panel, panels, scratch), p => Rows(p, panel, panels));
    }

    static Ui UiOf(PartPanel panel) => panel.Tag as Ui ?? (Ui)(panel.Tag = new Ui());

    /// <summary>The other open panels this one can transfer with, in the order they were opened.</summary>
    static void Candidates(PartPanel panel, PartPanels panels, List<PartPanel> into)
    {
        into.Clear();
        foreach (PartPanel o in panels.Panels)
        {
            if (o == panel || o.Part.Kind != panel.Part.Kind || !o.Part.Built || o.Ship == null || o.Root == null) continue;
            if (!TransferRunner.CanTransfer(panel.Ship, o.Ship)) continue;
            into.Add(o);
        }
    }

    static int Signature(PartPanel panel, PartPanels panels, List<PartPanel> scratch)
    {
        Candidates(panel, panels, scratch);
        Ui ui = UiOf(panel);
        unchecked
        {
            int h = scratch.Count * 31 + ui.Other + 7;
            foreach (PartPanel o in scratch) h = h * 31 + o.Part.Id * 17 + o.Ship.Id;
            if (panel.Part.Kind == PartKind.StorageBay && scratch.Count > 0)
            {
                PartPanel other = scratch[Mathf.Clamp(ui.Other, 0, scratch.Count - 1)];
                h = h * 31 + KindsHash(panel, other) * 13 + ui.What;
            }
            TransferRunner runner = TransferRunner.Active;
            if (runner != null && scratch.Count > 0)
            {
                PartPanel other = scratch[Mathf.Clamp(ui.Other, 0, scratch.Count - 1)];
                TransferEntry e = runner.Find(panel.Ship, panel.Part, other.Ship, other.Part);
                h = h * 31 + (e != null ? 1 + (e.FromShip == panel.Ship.Id && e.FromKey == PartKey.Of(panel.Part) ? 1 : 0) : 0);
            }
            return h;
        }
    }

    static bool Held(PartState a, PartState b, Matter m) => a.Amount(m) >= 0.005f || b.Amount(m) >= 0.005f;
    static bool HeldPart(PartState s, int slot) => s.Stock != null && s.Stock[slot] > 0;

    /// <summary>Tells one set of matters and parts either bay holds from another (which the Choice offers).</summary>
    static int KindsHash(PartPanel a, PartPanel b)
    {
        PartState sa = a.Ship.Record.Parts.Get(a.Part), sb = b.Ship.Record.Parts.Get(b.Part);
        unchecked
        {
            int h = 17;
            for (int i = 0; i < ShipStorage.MatterCount; i++) if (Held(sa, sb, (Matter)i)) h = h * 31 + i;
            for (int i = 0; i < PartType.SlotCount; i++) if (HeldPart(sa, i) || HeldPart(sb, i)) h = h * 31 + 1000 + i;
            return h;
        }
    }

    /// <summary>What the Choice offers: all matter and each kind either bay holds, then, when either holds parts, all parts and each type.</summary>
    static List<Offer> Offers(PartPanel a, PartPanel b)
    {
        PartState sa = a.Ship.Record.Parts.Get(a.Part), sb = b.Ship.Record.Parts.Get(b.Part);
        var list = new List<Offer> { new Offer { Name = "All matter" } };
        for (int i = 0; i < ShipStorage.MatterCount; i++)
            if (Held(sa, sb, (Matter)i)) list.Add(new Offer { Name = MatterInfo.DisplayName((Matter)i), Matter = (Matter)i });
        int parts = list.Count;
        for (int i = 0; i < PartType.SlotCount; i++)
            if ((HeldPart(sa, i) || HeldPart(sb, i)) && PartType.TryFromSlot(i, out PartType p)) list.Add(new Offer { Name = p.Name, Parts = true, Part = p });
        if (list.Count > parts) list.Insert(parts, new Offer { Name = "All parts", Parts = true });
        return list;
    }

    static string NameOf(PartPanel p) => p.Part.Label + ", " + (p.Ship.Record != null ? p.Ship.Record.Name : p.Ship.name);

    static void Rows(PartPanel into, PartPanel panel, PartPanels panels)
    {
        var candidates = new List<PartPanel>();
        Candidates(panel, panels, candidates);
        Ui ui = UiOf(panel);
        bool bay = panel.Part.Kind == PartKind.StorageBay;
        if (candidates.Count == 0)
        {
            into.Readout("With", () => "Open another " + (bay ? "storage bay" : "battery") + " panel (same ship or docked)");
            return;
        }
        if (ui.Other >= candidates.Count) ui.Other = 0;
        var names = new List<string>();
        foreach (PartPanel o in candidates) names.Add(NameOf(o));
        if (candidates.Count > 1) into.Choice("Other part", () => names, () => ui.Other, i => ui.Other = i);
        else into.Readout("With", () => names[0]);
        PartPanel other = candidates[ui.Other];

        List<Offer> offers = bay ? Offers(panel, other) : new List<Offer> { default };
        if (bay)
        {
            var options = new List<string>();
            foreach (Offer o in offers) options.Add(o.Name);
            // Matter coming and going moves the list: stay on what was picked.
            int kept = options.IndexOf(ui.Picked);
            if (kept >= 0) ui.What = kept; else { ui.What = 0; ui.Picked = options[0]; }
            into.Choice("What", () => options, () => ui.What, i => { ui.What = i; ui.Picked = options[i]; });
        }

        Offer Chosen() => offers[ui.What < offers.Count ? ui.What : 0];
        string otherName = names[ui.Other];
        into.Button(() => Refusal(panel, other, panel, other, Chosen()) ?? "Send to " + otherName, () => Start(panel, other, panel, other, Chosen()), () => Refusal(panel, other, panel, other, Chosen()) == null);
        into.Button(() => Refusal(other, panel, panel, other, Chosen()) ?? "Pull from " + otherName, () => Start(other, panel, panel, other, Chosen()), () => Refusal(other, panel, panel, other, Chosen()) == null);
        into.Readout("Running", () => RunningText(panel, other));
        into.Button("Stop transfer", () => TransferRunner.Active?.Stop(panel.Ship, panel.Part, other.Ship, other.Part), () => Running(panel, other) != null);
        into.Readout("Rate", () => bay ? Transfer.MatterRate.ToString("0") + " Mass/s" : Transfer.ChargeRate.ToString("0") + " kW");
    }

    static TransferEntry Running(PartPanel a, PartPanel b) => TransferRunner.Active != null ? TransferRunner.Active.Find(a.Ship, a.Part, b.Ship, b.Part) : null;

    static string RunningText(PartPanel panel, PartPanel other)
    {
        TransferEntry e = Running(panel, other);
        if (e == null) return "Idle";
        bool sending = e.FromShip == panel.Ship.Id && e.FromKey == PartKey.Of(panel.Part);
        if (e.Transfer.What == Transfer.Kind.Parts) return (sending ? "Sending " : "Receiving ") + e.What + ": " + e.Transfer.PartsMoved + " moved";
        string unit = e.Transfer.What == Transfer.Kind.Charge ? " kJ" : " Mass";
        return (sending ? "Sending " : "Receiving ") + e.What + ": " + e.Transfer.Moved.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + unit;
    }

    /// <summary>Why a transfer from one panel's part to the other's can't start now, or null.</summary>
    static string Refusal(PartPanel from, PartPanel to, PartPanel a, PartPanel b, Offer what)
    {
        if (!TransferRunner.CanTransfer(from.Ship, to.Ship)) return "Not docked together";
        PartState f = from.Ship.Record.Parts.Get(from.Part), t = to.Ship.Record.Parts.Get(to.Part);
        if (from.Part.Kind == PartKind.StorageBay)
        {
            if (what.Parts)
            {
                if (Transfer.NextPart(f, t, to.Part.Storage, what.Part, out _)) return null;
                return Transfer.NextPart(f, t, float.MaxValue, what.Part, out _) ? "Destination is full" : "Nothing to send";
            }
            float have = what.Matter.HasValue ? f.Amount(what.Matter.Value) : AllMatter(f);
            if (have < 0.005f) return "Nothing to send";
            if (to.Part.Storage - t.Used < 0.005f) return "Destination is full";
            return null;
        }
        float charge = f.ChargeKJ < 0f ? from.Part.EnergyCapacity : f.ChargeKJ;
        float tc = t.ChargeKJ < 0f ? to.Part.EnergyCapacity : t.ChargeKJ;
        if (charge < 0.05f) return "No charge to send";
        if (to.Part.EnergyCapacity - tc < 0.05f) return "Destination is full";
        return null;
    }

    static float AllMatter(PartState s)
    {
        float sum = 0f;
        for (int i = 0; i < ShipStorage.MatterCount; i++) sum += s.Amount((Matter)i);
        return sum;
    }

    static void Start(PartPanel from, PartPanel to, PartPanel a, PartPanel b, Offer what)
    {
        TransferRunner runner = TransferRunner.Active;
        if (runner == null || Refusal(from, to, a, b, what) != null) return;
        if (from.Part.Kind != PartKind.StorageBay) runner.StartCharge(from.Ship, from.Part, to.Ship, to.Part);
        else if (what.Parts) runner.StartParts(from.Ship, from.Part, to.Ship, to.Part, what.Part);
        else runner.StartMatter(from.Ship, from.Part, to.Ship, to.Part, what.Matter);
    }
}
