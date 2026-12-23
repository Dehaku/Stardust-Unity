using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The engine window's Vault page: the flown ship's hold on the left, the planet vault on the right, and buttons on each row that move matter or parts
/// across. The vault's rows show what the matter is worth and what came in or went out over the last minute, and can throw it away (Trash).
/// </summary>
public sealed partial class EnginePanel
{
    LineList holdLines, vaultLines;
    TMP_Text holdNote, vaultNote, vaultWorth, roomNote;
    TMP_InputField vaultSearch;
    readonly List<KeyValuePair<PartType, int>> heldParts = new List<KeyValuePair<PartType, int>>();

    void BuildVault(RectTransform into)
    {
        RectTransform left = Ui.Node("Hold", into).Anchors(new Vector2(0f, 0f), new Vector2(0.43f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(left, "YOUR HOLD", "");
        holdNote = Ui.Label(body, "", 15f, Ui.Dim);
        holdNote.rectTransform.TopBand(12f, 12f, 2f, 26f);
        AmountRow(body, 12f, 34f);
        holdLines = new LineList(Ui.Node("List", body).Stretch(10f, 70f, 6f, 10f), 48f, 1, 96f);

        RectTransform right = Ui.Node("Vault", into).Anchors(new Vector2(0.43f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "PLANET VAULT", "");
        vaultNote = Ui.Label(body, "", 15f, Ui.Text);
        vaultNote.rectTransform.TopBand(12f, 320f, 2f, 26f);
        AmountRow(body, 12f, 2f);
        vaultSearch = Ui.Search(body, "search...", 17f);
        vaultSearch.GetComponent<RectTransform>().TopLeft(12f, 34f, 220f, 32f);
        vaultSearch.onValueChanged.AddListener(_ => nextRefresh = 0f);
        vaultWorth = Ui.Label(body, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        vaultWorth.rectTransform.TopBand(240f, 14f, 34f, 32f);
        roomNote = Ui.Label(body, "", 14f, Ui.Dim);
        roomNote.rectTransform.TopBand(12f, 12f, 68f, 24f);
        vaultLines = new LineList(Ui.Node("List", body).Stretch(10f, 96f, 6f, 10f), 58f, 2, 96f);
    }

    void RefreshVault(Player player, EngineProject p)
    {
        IMatterStore hold = Hold(player);
        ShipHold cargo = player.Ship != null ? player.Ship.Hold : null;
        bool there = p.Done(EngineSection.Vault);
        Put(holdNote, (hold != null ? $"{N(hold.Used)} / {N(hold.Capacity)} Mass" : "") + (here ? "" : "   " + DockFirstAmber));
        Put(vaultNote, there ? $"{N(p.Vault.Total)} / {N(p.Vault.Room)} Mass" : "Not built yet");
        double next = EngineRules.VaultCapacity(true, p.ProjectsDone + 1);
        Put(roomNote, !there ? $"It holds {N(next)} Mass once it is built, and more with every project after it"
            : next > p.Vault.Room ? $"The next project you finish raises its room to {N(next)} Mass" : "Its room is as big as it gets");
        FillHold(player, hold, cargo, p.Vault, there && here);
        FillVault(player, p.Vault, hold, cargo, there);
        Put(status, there ? "What the ground grinder makes comes here first. Hand over what you don't want to keep on the Project page." : "The Planet vault is a section of the Foundations: build it on the Project page.");
    }

    void FillHold(Player player, IMatterStore hold, IPartStore partsHeld, EngineVault vault, bool on)
    {
        holdLines.Begin();
        ListMatter(hold);
        foreach (KeyValuePair<Matter, float> h in held)
        {
            Matter m = h.Key;
            Line l = holdLines.Next();
            l.Set(MatterInfo.DisplayName(m), "", N(h.Value));
            l.Button(0, "Store " + AmountName, () => { if (!Docked) return; EngineVault.Move(hold, vault, m, Math.Min(Amount, EngineRunner.MayGive(player, hold, m)), Door(player)); player.Save(); },
                     on && vault.Free > 0.01f && EngineRunner.MayGive(player, hold, m) > 0.0);
        }
        heldParts.Clear();
        partsHeld?.PartsHeld(heldParts);
        foreach (KeyValuePair<PartType, int> h in heldParts)
        {
            if (h.Value <= 0) continue;
            PartType part = h.Key;
            Line l = holdLines.Next();
            l.Set("<color=#80DBFF>" + part.Name + "</color>", "", "x " + h.Value);
            l.Button(0, "Store " + AmountName, () => { if (!Docked) return; EngineVault.MoveParts(partsHeld, vault, part, (int)Math.Min(Amount, 1000000.0), Door(player)); player.Save(); }, on && vault.HasRoomFor(part));
        }
        if (held.Count == 0 && heldParts.Count == 0) Nothing(holdLines, "Empty");
        holdLines.End();
    }

    void FillVault(Player player, EngineVault vault, IMatterStore hold, IPartStore partsHold, bool there)
    {
        MinuteHistory minute = EngineRunner.Active != null ? EngineRunner.Active.VaultMinute : null;
        string filter = vaultSearch.text.Trim();
        bool Shown(string name) => filter.Length == 0 || name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        vaultLines.Begin();
        ListMatter(vault);
        heldParts.Clear();
        vault.PartsHeld(heldParts);
        int shown = 0;
        foreach (KeyValuePair<Matter, float> h in held)
        {
            Matter m = h.Key;
            string name = MatterInfo.DisplayName(m);
            if (!Shown(name)) continue;
            shown++;
            Line l = vaultLines.Next();
            string worth = MatterInfo.Tradeable(m) ? $"{Price(Economy.SellPrice(m))} cr each  ·  <color=#{Ui.HexGold}>{Credits(vault.Worth(m))} cr</color>" : "nobody buys it";
            string rate = Rate(minute, (int)m);
            l.Set(name, worth, rate.Length > 0 ? N(h.Value) + "\n<size=85%>" + rate + "</size>" : N(h.Value));
            l.Button(0, "Take " + AmountName, () => { if (!Docked) return; EngineVault.Move(vault, hold, m, Amount, Door(player)); player.Save(); }, here && hold != null && hold.Free > 0.01f);
            l.Button(1, "Trash " + AmountName, () => AskTrash(m, default, false), true, UiButton.Ghost);
        }
        foreach (KeyValuePair<PartType, int> h in heldParts)
        {
            PartType part = h.Key;
            if (h.Value <= 0 || !Shown(part.Name)) continue;
            shown++;
            Line l = vaultLines.Next();
            int price = PartShop.SellValue(part.Kind, Economy.StationBuyRate, part.Tier);
            l.Set("<color=#80DBFF>" + part.Name + "</color>", $"{Credits(price)} cr each  ·  <color=#{Ui.HexGold}>{Credits((double)price * h.Value)} cr</color>", "x " + h.Value);
            l.Button(0, "Take " + AmountName, () => { if (!Docked) return; EngineVault.MoveParts(vault, partsHold, part, (int)Math.Min(Amount, 1000000.0), Door(player)); player.Save(); }, here && partsHold != null && partsHold.HasRoomFor(part));
            l.Button(1, "Trash " + AmountName, () => AskTrash(default, part, true), true, UiButton.Ghost);
        }
        if (shown == 0) Nothing(vaultLines, held.Count + heldParts.Count > 0 ? "Nothing matches" : "Empty");
        vaultLines.End();
        string all = Rate(minute, -1);
        Put(vaultWorth, there ? $"Worth <color=#{Ui.HexGold}>{Credits(vault.WorthOfAll)} cr</color> at a Trade station" + (all.Length > 0 ? "   " + all : "") : "");
    }

    static void Nothing(LineList list, string text)
    {
        Line l = list.Next();
        l.Set("<color=#8FA3B2>" + text + "</color>", "", "");
        l.Button(0, null, null);
        l.Button(1, null, null);
    }

    static string Credits(double v) => Math.Round(v).ToString("N0", Ui.Culture);
    static string Price(float v) => v.ToString("0.##", Ui.Culture);

    /// <summary>"+120 / min": what came in less what went out over the last minute, as on the Cargo page; nothing when that is nothing or not known yet.</summary>
    static string Rate(MinuteHistory minute, int matter)
    {
        if (minute == null) return "";
        minute.LastMinute(matter, out double gained, out double used);
        double net = gained - used;
        return Math.Abs(net) < 0.05 ? "" : $"<color=#{(net > 0.0 ? Ui.HexGood : Ui.HexAmber)}>{(net > 0.0 ? "+" : "-")}{N(Math.Abs(net))} / min</color>";
    }

    // ------------------------------------------------------------------ throwing away

    readonly TrashGuard trashGuard = new TrashGuard();
    RectTransform trashAsk;
    TMP_Text trashTitle, trashText;
    Matter trashMatter;
    PartType trashPart;
    bool trashIsPart;
    double trashAmount;

    bool TrashOpen => trashAsk != null && trashAsk.gameObject.activeSelf;
    void CloseTrash() { if (TrashOpen) trashAsk.gameObject.SetActive(false); }

    /// <summary>The question, over the whole window so nothing behind it can be clicked meanwhile.</summary>
    void BuildTrash()
    {
        trashAsk = Ui.Node("Trash question", panel).Stretch(0f, TopBar + 1f, 0f, 0f);
        Ui.Flat(trashAsk, new Color(0f, 0f, 0f, 0.6f), true);
        RectTransform box = Ui.Node("Box", trashAsk);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(560f, 236f);
        Ui.Frame(box, Ui.Window, Ui.Amber, true, 0.8f);
        trashTitle = Ui.Label(box, "", 21f, Ui.Amber, UiWeight.Bold);
        trashTitle.rectTransform.TopBand(20f, 20f, 14f, 32f);
        trashText = Ui.Para(box, "", 17f, Ui.Text);
        trashText.rectTransform.TopBand(20f, 20f, 54f, 120f);
        Ui.Button(box, "Trash it", UiButton.Normal, () =>
        {
            CloseTrash();
            trashGuard.Confirmed(Time.unscaledTimeAsDouble);
            Trash();
        }, 17f).GetComponent<RectTransform>().TopRight(20f, 184f, 130f, 36f);
        Ui.Button(box, "Keep it", UiButton.Primary, CloseTrash, 17f).GetComponent<RectTransform>().TopRight(160f, 184f, 130f, 36f);
        trashAsk.gameObject.SetActive(false);
    }

    /// <summary>A Trash button: asks first, unless the player said yes within the last minute.</summary>
    void AskTrash(Matter matter, PartType part, bool isPart)
    {
        EngineProject p = EngineRunner.Project;
        if (p == null) return;
        trashMatter = matter; trashPart = part; trashIsPart = isPart;
        trashAmount = Math.Min(Amount, isPart ? p.Vault.PartCount(part) : p.Vault.Held(matter)); // what is there now: more that comes in while it asks is kept
        if (!(trashAmount > 0.0)) return;
        if (!trashGuard.Asks(Time.unscaledTimeAsDouble)) { Trash(); return; }
        Put(trashTitle, $"Trash {TrashName(trashAmount)}?");
        Put(trashText, (isPart ? "This destroys them for good. A station would buy them, and scrapping them from your hold gives their matter back."
            : "This destroys it for good. A Fission or Fusion converter on one of your ships could make something useful of it instead.")
            + "\n\n<size=88%><color=#" + Ui.HexDim + ">If you go ahead, you won't be asked again for a minute.</color></size>");
        trashAsk.gameObject.SetActive(true);
    }

    string TrashName(double amount) => trashIsPart ? $"{N(amount)} x {trashPart.Name}" : $"{N(amount)} {MatterInfo.DisplayName(trashMatter)}";

    void Trash()
    {
        EngineProject p = EngineRunner.Project;
        Player player = Player.Active;
        if (p == null || player == null) return;
        double gone = trashIsPart ? p.Vault.TrashParts(trashPart, (int)Math.Min(trashAmount, int.MaxValue)) : p.Vault.Trash(trashMatter, trashAmount);
        if (gone > 0.0) { player.Say($"Trashed {TrashName(gone)}"); player.Save(); }
        nextRefresh = 0f;
    }
}
