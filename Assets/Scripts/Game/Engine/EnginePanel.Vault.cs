using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>The engine window's Vault page: the flown ship's hold on the left, the planet vault on the right, and a button on each row that moves matter or parts across.</summary>
public sealed partial class EnginePanel
{
    LineList holdLines, vaultLines;
    TMP_Text holdNote, vaultNote;
    readonly List<KeyValuePair<PartType, int>> heldParts = new List<KeyValuePair<PartType, int>>();

    void BuildVault(RectTransform into)
    {
        RectTransform left = Ui.Node("Hold", into).Anchors(new Vector2(0f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(left, "YOUR HOLD", "");
        holdNote = Ui.Label(body, "", 15f, Ui.Dim);
        holdNote.rectTransform.TopBand(12f, 320f, 2f, 26f);
        AmountRow(body, 12f, 2f);
        holdLines = new LineList(Ui.Node("List", body).Stretch(10f, 36f, 6f, 10f), 48f, 1, 96f);
        RectTransform right = Ui.Node("Vault", into).Anchors(new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "PLANET VAULT", "");
        vaultNote = Ui.Label(body, "", 15f, Ui.Dim);
        vaultNote.rectTransform.TopBand(12f, 320f, 2f, 26f);
        AmountRow(body, 12f, 2f);
        vaultLines = new LineList(Ui.Node("List", body).Stretch(10f, 36f, 6f, 10f), 48f, 1, 96f);
    }

    void RefreshVault(Player player, EngineProject p)
    {
        IMatterStore hold = Hold(player);
        bool there = p.Done(EngineSection.Vault);
        Put(holdNote, hold != null ? $"{N(hold.Used)} / {N(hold.Capacity)} Mass" : "");
        Put(vaultNote, there ? $"{N(p.Vault.Total)} / {N(p.Vault.Room)} Mass" : "Not built yet");
        Fill(holdLines, player, hold, player.Ship != null ? player.Ship.Hold : null, p.Vault, p.Vault, "Store ", there);
        Fill(vaultLines, player, p.Vault, p.Vault, hold, player.Ship != null ? player.Ship.Hold : null, "Take ", there);
        Put(status, there ? "What the ground grinder makes comes here first. Hand over what you don't want to keep on the Project page." : "The Planet vault is a section of the Foundations: build it on the Project page.");
    }

    void Fill(LineList list, Player player, IMatterStore from, IPartStore partsFrom, IMatterStore to, IPartStore partsTo, string verb, bool on)
    {
        list.Begin();
        ListMatter(from);
        foreach (KeyValuePair<Matter, float> h in held)
        {
            Matter m = h.Key;
            Line l = list.Next();
            l.Set(MatterInfo.DisplayName(m), "", N(h.Value));
            l.Button(0, verb + AmountName, () => { EngineVault.Move(from, to, m, Math.Min(Amount, EngineRunner.MayGive(player, from, m)), Door(player)); player.Save(); }, on && to != null && to.Free > 0.01f && EngineRunner.MayGive(player, from, m) > 0.0);
        }
        heldParts.Clear();
        partsFrom?.PartsHeld(heldParts);
        foreach (KeyValuePair<PartType, int> h in heldParts)
        {
            if (h.Value <= 0) continue;
            PartType part = h.Key;
            Line l = list.Next();
            l.Set("<color=#80DBFF>" + part.Name + "</color>", "", "x " + h.Value);
            l.Button(0, verb + AmountName, () => { EngineVault.MoveParts(partsFrom, partsTo, part, (int)Math.Min(Amount, 1000000.0), Door(player)); player.Save(); }, on && partsTo != null && partsTo.HasRoomFor(part));
        }
        if (held.Count == 0 && heldParts.Count == 0)
        {
            Line l = list.Next();
            l.Set("<color=#8FA3B2>Empty</color>", "", "");
            l.Button(0, null, null);
        }
        list.End();
    }
}
