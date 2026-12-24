using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The engine window's Project page (every section with what it takes, and handing matter over from the hold or the vault) and its Contracts page.</summary>
public sealed partial class EnginePanel
{
    LineList sectionLines, giveLines, contractLines;
    Button fromHold, fromVault;
    TMP_Text giveNote, contractNote;
    bool giveFromVault;
    readonly List<KeyValuePair<Matter, float>> held = new List<KeyValuePair<Matter, float>>();
    readonly StringBuilder sb = new StringBuilder(160);

    void BuildProject(RectTransform into)
    {
        RectTransform left = Ui.Node("Sections", into).Anchors(new Vector2(0f, 0f), new Vector2(0.55f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(left, "THE ENGINE", "each section pays off the moment it is done");
        sectionLines = new LineList(Ui.Node("List", body).Stretch(10f, 0f, 6f, 10f), 92f, 1, 110f);

        RectTransform right = Ui.Node("Hand over", into).Anchors(new Vector2(0.55f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "HAND OVER", "for good, for credits");
        fromHold = Ui.Button(body, "From the hold", UiButton.ChipOn, () => { giveFromVault = false; }, 14f);
        fromHold.GetComponent<RectTransform>().TopLeft(12f, 2f, 112f, 26f);
        fromVault = Ui.Button(body, "From the vault", UiButton.Chip, () => { giveFromVault = true; }, 14f);
        fromVault.GetComponent<RectTransform>().TopLeft(128f, 2f, 112f, 26f);
        foreach (Button b in new[] { fromHold, fromVault }) b.onClick.AddListener(() => nextRefresh = 0f);
        AmountRow(body, 12f, 34f);
        giveNote = Ui.Para(body, "", 14f, Ui.Dim);
        giveNote.rectTransform.TopBand(12f, 12f, 66f, 40f);
        giveLines = new LineList(Ui.Node("List", body).Stretch(10f, 108f, 6f, 10f), 52f, 1, 84f);
    }

    void RefreshProject(Player player, EngineProject p)
    {
        sectionLines.Begin();
        foreach (EngineSectionDef d in EngineRules.Sections)
        {
            Line l = sectionLines.Next();
            EngineSection section = d.Section;
            bool done = p.Done(section), building = p.Building(section);
            sb.Clear();
            for (int i = 0; i < d.Needs.Count && !done; i++)
            {
                if (i > 0) sb.Append("   ");
                double have = p.Given(section, i);
                bool full = have >= d.Needs[i].Mass - 0.01;
                sb.Append("<color=#").Append(full ? "5FE08A" : building ? "E6F0F5" : Ui.HexDim).Append('>').Append(d.Needs[i].Name).Append(' ');
                if (building) sb.Append(N(Math.Floor(have))).Append(" / ");
                sb.Append(N(d.Needs[i].Mass)).Append("</color>");
            }
            l.Set($"<color=#{(done ? "5FE08A" : building ? "80DBFF" : "8FA3B2")}>{d.Name}</color>  <size=75%><color=#{Ui.HexDim}>stage {d.Stage}, {EngineRules.StageName(d.Stage)}</color></size>",
                  d.Gives + (done ? "" : "\n" + sb), done ? "<color=#5FE08A>DONE</color>" : building ? Math.Floor(p.Progress(section) * 100.0) + "%" : $"after {EngineRules.StageName(d.Stage - 1)}",
                  done || !building ? -1f : (float)p.Progress(section));
            if (building && player.Creative) l.Button(0, "Finish (free)", () => { p.Finish(section); player.Save(); });
            else if (building && p.Done(EngineSection.SurveyCamp)) l.Button(0, p.Focus == section ? "First" : "Build first", () => p.Focus = p.Focus == section ? (EngineSection?)null : section, true, p.Focus == section ? UiButton.ChipOn : UiButton.Chip);
            else l.Button(0, null, null);
        }
        Line last = sectionLines.Next();
        last.Set("<color=#8FA3B2>Ignition</color>  <size=75%><color=#" + Ui.HexDim + ">stage 6</color></size>", "The planet flies to a new star. Not in the game yet.", "after Power core");
        last.Button(0, null, null);
        sectionLines.End();

        bool vaultThere = p.Done(EngineSection.Vault);
        if (fromVault.interactable != vaultThere) fromVault.interactable = vaultThere;
        if (!vaultThere) giveFromVault = false;
        Ui.Style(fromHold, giveFromVault ? UiButton.Chip : UiButton.ChipOn);
        Ui.Style(fromVault, giveFromVault ? UiButton.ChipOn : UiButton.Chip);
        bool paid = p.Done(EngineSection.SurveyCamp);
        Put(giveNote, paid ? $"The site pays {EngineRules.PayRate * 100f:0}% of the price for any matter, needed or not, and {p.ContractRate * 100f:0}% for what a contract asks for. Trade stations pay {Economy.StationBuyRate * 100f:0}%."
                           : "Until the Survey camp stands nobody can pay: the site only takes what the camp needs.");
        bool reach = giveFromVault || here; // the vault is at the site already
        IMatterStore from = giveFromVault ? p.Vault : Hold(player);
        ListMatter(from);
        // What the project needs comes first, then the most valuable.
        held.Sort((a, b) =>
        {
            int need = (p.Needed(b.Key) > 0.0 ? 1 : 0).CompareTo(p.Needed(a.Key) > 0.0 ? 1 : 0);
            return need != 0 ? need : (b.Value * Economy.BasePrice(b.Key)).CompareTo(a.Value * Economy.BasePrice(a.Key));
        });
        giveLines.Begin();
        foreach (KeyValuePair<Matter, float> h in held)
        {
            if (!MatterInfo.Tradeable(h.Key)) continue;
            Line l = giveLines.Next();
            Matter m = h.Key;
            double may = EngineRunner.MayGive(player, from, m);
            EngineDelivery quote = p.Quote(m, Math.Min(may, Amount));
            string tag = may <= 0.0 ? "kept in reserve" : quote.Contract > 0.0 ? "<color=#FFD54D>a contract asks for it</color>" : quote.Built > 0.0 ? $"<color=#5FE08A>the project needs {N(p.Needed(m))}</color>" : paid ? "not needed" : "the camp doesn't need it";
            l.Set(MatterInfo.DisplayName(m), N(h.Value) + (giveFromVault ? " in the vault  ·  " : " held  ·  ") + (reach ? tag : DockFirstAmber), paid && quote.Credits > 0 ? $"<color=#FFD54D>{quote.Credits.ToString("N0", Ui.Culture)} cr</color>" : "");
            l.Button(0, "Give " + AmountName, () => { if (from is EngineVault || Docked) EngineRunner.HandOver(from, m, Amount); }, reach && quote.Taken > 0.0, quote.Built > 0.0 || quote.Contract > 0.0 ? UiButton.Primary : UiButton.Normal);
        }
        giveLines.End();
        double have2 = 0.0, all = 0.0;
        foreach (EngineSectionDef d in EngineRules.Sections) { all += d.Mass; have2 += d.Mass * p.Progress(d.Section); }
        Put(status, $"{N(Math.Floor(have2))} of {N(all)} Mass built up to the Power core     Credits {player.State.Credits.ToString("N0", Ui.Culture)}");
    }

    void ListMatter(IMatterStore store)
    {
        held.Clear();
        if (store != null) store.Top(held, MatterInfo.Count);
        held.RemoveAll(h => h.Value < 0.05f);
    }

    // ------------------------------------------------------------------ contracts

    void BuildContracts(RectTransform into)
    {
        RectTransform body = Ui.Section(into, "COUNCIL CONTRACTS", "what our world is short of");
        contractNote = Ui.Para(body, "", 15f, Ui.Dim);
        contractNote.rectTransform.TopBand(16f, 16f, 2f, 44f);
        contractLines = new LineList(Ui.Node("List", body).Stretch(12f, 52f, 8f, 12f), 84f, 3, 130f);
    }

    void RefreshContracts(Player player, EngineProject p)
    {
        bool camp = p.Done(EngineSection.SurveyCamp);
        Put(contractNote, camp ? $"The council pays {p.ContractRate * 100f:0}% of the price for these instead of {EngineRules.PayRate * 100f:0}%. What a section also needs goes into it as well. A new contract comes {TradeRules.Duration(EngineRules.ContractSeconds)} after one is filled or turned down." + (p.SunStage > 0 ? " It pays more with every stage of the dying sun." : "") + (here ? "" : " " + DockFirstAmber.Replace("this", "what is in your hold") + ".")
                               : "The council posts contracts once the Survey camp stands.");
        IMatterStore hold = Hold(player);
        contractLines.Begin();
        for (int i = 0; camp && i < p.Contracts.Count; i++)
        {
            EngineContract c = p.Contracts[i];
            Line l = contractLines.Next();
            int slot = i;
            if (!c.Open)
            {
                double wait = Math.Max(0.0, new TimeSpan(c.NextTicks - StationBook.Now().Ticks).TotalSeconds);
                l.Set("<color=#8FA3B2>No contract</color>", "The council is thinking: next in " + TradeRules.Duration(wait), "");
                for (int b = 0; b < 3; b++) l.Button(b, null, null);
                continue;
            }
            Matter m = c.Matter;
            double left = c.Left;
            float have = hold != null ? hold.Amount(m) : 0f, stored = p.Vault.Amount(m);
            l.Set($"{N(c.Mass)} {MatterInfo.DisplayName(m)}", $"{N(Math.Floor(c.Given))} given, {N(Math.Ceiling(left))} to go     {N(have)} in the hold" + (p.Vault.Room > 0.0 ? $", {N(stored)} in the vault" : ""),
                  $"<color=#FFD54D>{Economy.Credits((float)(c.Mass * Economy.BasePrice(m) * p.ContractRate)).ToString("N0", Ui.Culture)} cr in all</color>", (float)(c.Given / Math.Max(1.0, c.Mass)));
            l.Button(0, "Turn down", () => { p.Decline(slot); player.Save(); }, true, UiButton.Ghost);
            l.Button(1, p.Vault.Room > 0.0 ? "From the vault" : null, () => EngineRunner.HandOver(p.Vault, m, left), stored > 0f);
            l.Button(2, "From the hold", () => { if (Docked) EngineRunner.HandOver(hold, m, left); }, here && EngineRunner.MayGive(player, hold, m) > 0.0, UiButton.Primary);
        }
        if (camp && !p.AllDone)
        {
            Line l = contractLines.Next();
            l.Set($"<color=#{Ui.HexFaint}>Empty slot</color>", $"<color=#{Ui.HexFaint}>Finish another project and the council opens one more contract here</color>", "");
            for (int b = 0; b < 3; b++) l.Button(b, null, null);
        }
        contractLines.End();
        Put(status, $"Credits {player.State.Credits.ToString("N0", Ui.Culture)}");
    }
}
