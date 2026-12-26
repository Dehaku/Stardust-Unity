using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The hold drawer's Send strip, under the matter rows. When the flown ship, or a ship docked with it that shares its hold (TransportBays.SourceFor), has a Transport bay it says whether the bays are ready and how much one
/// launch carries, has a target chip that opens a list of every place to send to (TransportTargets: the Celestial Engine, the nearest Trade station, then the rest;
/// each with its distance, and the launch's cost or why a drone can't go there; the mouse wheel scrolls it), says what the launch would fetch or
/// cost (or why it can't go), and has Send, which sends one launch's worth, or queues it while the bays cool or other sends wait (SendQueues): the queue is
/// listed under the buttons, with an X on each entry and Clear. Clicking a matter's squares in the grid picks that matter alone (its squares stay bright, the rest dim;
/// "All" puts it back); hovering a matter row shows a send button that does the same for that matter at once. The
/// Cargo tab and the Fleet menu's Transport tab send through the same queue. With no bay to use, dim lines say why and what to do.
/// </summary>
public partial class HoldDrawer
{
    const float SendLine = 20f, ChipHeight = 28f, ListRowHeight = 26f, QuoteHeight = 36f, SendButtonHeight = 30f, RowSendWidth = 48f, AllWidth = 84f;
    const float QueueRowHeight = 22f, QueueHead = 20f, QueueStatus = 34f;
    const int VisibleTargets = 6, VisibleQueued = 4;
    const string PickedSoft = "CFE6F0";

    sealed class TargetRow
    {
        public Button Button;
        public TMP_Text Name, Cost;
        public int Index;
    }

    sealed class QueueRow
    {
        public RectTransform Root;
        public Image Dot;
        public TMP_Text Name, Amount;
        public int EntryId, Shown;
    }

    RectTransform queueBox, queueTrack, queueThumb;
    TMP_Text queueHead, queueStatus;
    readonly List<QueueRow> queueRows = new List<QueueRow>();
    /// <summary>How tall the queue's part of the strip is (0: nothing waits), and the first entry shown.</summary>
    float queueHeight;
    int queueScroll;

    RectTransform sendBox, listBox, listThumb, listTrack;
    TMP_Text bayLine, quote, noBay, chipName;
    Button chip, sendAll, sendAllMatter;
    readonly List<TargetRow> targetRows = new List<TargetRow>();
    readonly List<UnloadTarget> targets = new List<UnloadTarget>();
    readonly List<string> targetNames = new List<string>();
    UnloadTarget sendTo = UnloadTarget.None;
    bool listOpen, hasBay, fleetUp, sendReady;
    int shownTargets = -1, pickedRow = -2, listScroll;
    /// <summary>The matter picked by clicking its squares (only it is sent), or -1 for none (nothing is sent until one is picked).</summary>
    int sendOnly = -1;
    /// <summary>Whose Transport bays send (the flown ship's, or a docked ship's), or why none can.</summary>
    TransportBays.Source source;
    Row hovered;

    void BuildSend()
    {
        sendBox = Ui.Node("Send", panel);
        Ui.Flat(Ui.Node("Divider", sendBox).TopBand(0f, 0f, 0f, 1f), new Color(1f, 1f, 1f, 0.1f));
        noBay = Ui.Para(sendBox, "", 13f, Ui.Faint);
        noBay.rectTransform.TopBand(0f, 0f, 8f, SendLine);
        bayLine = Ui.Label(sendBox, "", 14f, Ui.Dim, UiWeight.Medium);
        bayLine.rectTransform.TopBand(0f, 0f, 8f, SendLine);
        bayLine.enableAutoSizing = true; // a docked ship's name makes the line long
        bayLine.fontSizeMin = 11f; bayLine.fontSizeMax = 14f;

        chip = Ui.Button(sendBox, "", UiButton.Normal, ToggleList, 15f);
        ((RectTransform)chip.transform).TopBand(0f, 0f, 32f, ChipHeight);
        chipName = Ui.LabelOf(chip);
        chipName.alignment = TextAlignmentOptions.MidlineLeft;
        chipName.rectTransform.Stretch(8f, 0f, 24f, 0f);
        TMP_Text caret = Ui.Label(chip.transform, "▼", 10f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        caret.rectTransform.Stretch(0f, 0f, 8f, 0f);

        listBox = Ui.Node("Targets", sendBox);
        listTrack = Ui.Node("Scroll track", listBox);
        Ui.Flat(listTrack, new Color(1f, 1f, 1f, 0.06f));
        listThumb = Ui.Node("Scroll thumb", listTrack);
        Ui.Flat(listThumb, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f));

        quote = Ui.Label(sendBox, "", 14f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.TopLeft);
        quote.textWrappingMode = TextWrappingModes.Normal;
        sendAll = Ui.Button(sendBox, "Send all", UiButton.Primary, () => SendNow(sendOnly), 16f);
        GuideTag.Set(sendAll, FirstHourGuide.HoldSendKey);
        sendAllMatter = Ui.Button(sendBox, "Send all", UiButton.Chip, SendAllToggle, 14f);
        sendReady = true;

        queueBox = Ui.Node("Queue", sendBox);
        queueHead = Ui.Label(queueBox, "", 13f, Ui.Accent, UiWeight.SemiBold);
        queueHead.rectTransform.TopBand(0f, 60f, 0f, QueueHead);
        Button clear = Ui.Button(queueBox, "Clear", UiButton.Link, () => { SendQueues.Clear(ship); Relayout(); }, 13f);
        ((RectTransform)clear.transform).TopRight(0f, 0f, 56f, QueueHead);
        queueStatus = Ui.Para(queueBox, "", 13f, Ui.Dim);
        queueTrack = Ui.Node("Scroll track", queueBox);
        Ui.Flat(queueTrack, new Color(1f, 1f, 1f, 0.06f));
        queueThumb = Ui.Node("Scroll thumb", queueTrack);
        Ui.Flat(queueThumb, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f));
    }

    void ToggleList()
    {
        listOpen = !listOpen;
        if (listOpen) ScrollListTo(sendTo);
        Relayout();
    }

    void Pick(int index)
    {
        if (index >= 0 && index < targets.Count) sendTo = targets[index];
        listOpen = false;
        Relayout();
    }

    /// <summary>Picks a matter to send (from its squares); picking the picked one again puts it back to none.</summary>
    void PickMatter(int matter)
    {
        sendOnly = matter >= 0 && matter != sendOnly ? matter : -1;
        Relayout();
    }

    /// <summary>Lays the drawer out again at the next frame (a scroll, a pick, the list opening).</summary>
    void Relayout()
    {
        lastHash = int.MinValue;
        nextPoll = 0f;
    }

    /// <summary>Scrolls the target list so this target shows.</summary>
    void ScrollListTo(UnloadTarget t)
    {
        TransportTargets.Ordered(FleetManager.Active, targets, targetNames);
        int i = targets.IndexOf(t);
        if (i < 0) return;
        if (i < listScroll) listScroll = i;
        else if (i >= listScroll + VisibleTargets) listScroll = i - VisibleTargets + 1;
        ClampListScroll();
    }

    void ClampListScroll() => listScroll = Mathf.Clamp(listScroll, 0, Mathf.Max(0, targets.Count - VisibleTargets));

    /// <summary>Reads the bays and the targets (each poll, before the drawer's hash); returns what the layout depends on.</summary>
    int SendPoll()
    {
        FleetManager fleet = FleetManager.Active;
        fleetUp = fleet != null;
        source = TransportBays.SourceFor(fleet, ship);
        hasBay = source.HasBay;
        if (sendOnly >= 0 && !(amounts[sendOnly] > 0.05f)) sendOnly = -1; // it's all gone: back to none
        if (!hasBay) { listOpen = false; sendOnly = -1; return fleetUp ? -source.Signature : 0; }
        bool valid = TransportTargets.Offered(fleet, sendTo);
        if (listOpen || !valid) TransportTargets.Ordered(fleet, targets, targetNames);
        if (!valid) sendTo = TransportTargets.Default(fleet, targets);
        ClampListScroll();
        SendQueue queue = SendQueues.Of(ship);
        int waiting = queue != null ? queue.Count : 0;
        queueScroll = Mathf.Clamp(queueScroll, 0, Mathf.Max(0, waiting - VisibleQueued));
        unchecked
        {
            return waiting * 7919 + queueScroll * 104729 + 2 + (listOpen ? 4 * (1 + Mathf.Min(targets.Count, VisibleTargets)) + 1000 * listScroll : 0) + 100000 * (sendOnly + 1);
        }
    }

    /// <summary>How tall the strip is now (0: hidden).</summary>
    float SendHeight()
    {
        SendQueue queue = hasBay && fleetUp ? SendQueues.Of(ship) : null;
        queueHeight = queue == null ? 0f : 8f + QueueHead + Mathf.Min(queue.Count, VisibleQueued) * QueueRowHeight + QueueStatus;
        if (sendBox == null || !fleetUp) return 0f;
        if (!hasBay) return 8f + NoBayHeight + 2f;
        return 64f + ListHeight() + QuoteHeight + 4f + SendButtonHeight + 4f + queueHeight;
    }

    float NoBayHeight => SendLine + 16f * (TransportSource.Lines(source.Why) - 1);

    float ListHeight() => listOpen ? Mathf.Max(1, Mathf.Min(targets.Count, VisibleTargets)) * ListRowHeight + 6f : 0f;

    /// <summary>Places the strip and its pieces (from Refill, when the layout changed).</summary>
    void LayoutSend(float top, float height)
    {
        bool on = height > 0f;
        if (sendBox.gameObject.activeSelf != on) sendBox.gameObject.SetActive(on);
        if (!on) return;
        sendBox.TopBand(Pad, Pad, top, height);
        noBay.gameObject.SetActive(!hasBay);
        bayLine.gameObject.SetActive(hasBay);
        chip.gameObject.SetActive(hasBay);
        quote.gameObject.SetActive(hasBay);
        sendAll.gameObject.SetActive(hasBay);
        sendAllMatter.gameObject.SetActive(hasBay && sendOnly >= 0);
        listBox.gameObject.SetActive(hasBay && listOpen);
        queueBox.gameObject.SetActive(queueHeight > 0f);
        if (!hasBay)
        {
            noBay.text = source.WhyText(FleetManager.Active);
            noBay.rectTransform.TopBand(0f, 0f, 8f, NoBayHeight);
            return;
        }

        float y = 64f;
        float list = ListHeight();
        listBox.TopBand(0f, 0f, y, list);
        y += list;
        quote.rectTransform.TopBand(0f, 0f, y, QuoteHeight);
        y += QuoteHeight + 4f;
        ((RectTransform)sendAll.transform).TopBand(0f, sendOnly >= 0 ? AllWidth + 6f : 0f, y, SendButtonHeight);
        ((RectTransform)sendAllMatter.transform).TopRight(0f, y, AllWidth, SendButtonHeight);

        LayoutQueue(y + SendButtonHeight + 8f);

        int shown = listOpen ? Mathf.Min(targets.Count, VisibleTargets) : 0;
        bool scrolls = listOpen && targets.Count > VisibleTargets;
        while (targetRows.Count < shown) targetRows.Add(MakeTargetRow());
        for (int i = 0; i < targetRows.Count; i++)
        {
            bool rowOn = i < shown;
            TargetRow row = targetRows[i];
            if (row.Button.gameObject.activeSelf != rowOn) row.Button.gameObject.SetActive(rowOn);
            if (!rowOn) continue;
            row.Index = listScroll + i;
            ((RectTransform)row.Button.transform).TopBand(0f, scrolls ? 8f : 0f, 2f + i * ListRowHeight, ListRowHeight - 3f);
        }
        listTrack.gameObject.SetActive(scrolls);
        if (scrolls)
        {
            float trackHeight = shown * ListRowHeight - 3f;
            listTrack.TopRight(0f, 2f, 3f, trackHeight);
            float thumb = Mathf.Max(12f, trackHeight * VisibleTargets / targets.Count);
            float travel = trackHeight - thumb;
            int maxScroll = Mathf.Max(1, targets.Count - VisibleTargets);
            listThumb.TopBand(0f, 0f, travel * listScroll / maxScroll, thumb);
        }
        shownTargets = shown;
        pickedRow = -2;
    }

    TargetRow MakeTargetRow()
    {
        var row = new TargetRow { Index = targetRows.Count };
        row.Button = Ui.Button(listBox, "", UiButton.Chip, () => Pick(row.Index), 14f);
        row.Name = Ui.LabelOf(row.Button);
        row.Name.alignment = TextAlignmentOptions.MidlineLeft;
        row.Name.rectTransform.Stretch(8f, 0f, 72f, 0f);
        row.Cost = Ui.Label(row.Button.transform, "", 13f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        row.Cost.rectTransform.Stretch(0f, 0f, 8f, 0f);
        return row;
    }

    /// <summary>The strip's words, every poll (the cooldown counts down and the distances change).</summary>
    void RefreshSend()
    {
        if (!hasBay || sendBox == null || !sendBox.gameObject.activeInHierarchy) return;
        FleetManager fleet = FleetManager.Active;
        int from = source.ShipId;

        float cooldown = source.Cooldown;
        string state = cooldown > 0f ? Ui.Colored("cooling " + cooldown.ToString("0.0", Ui.Culture) + " s", Ui.HexAmber) : Ui.Colored("ready", Ui.HexGood);
        bayLine.text = source.Label(fleet) + "  ·  " + state + "  ·  " + Ui.Num(source.Load) + (source.Flown ? " per launch" : "");

        bool any = sendTo.Kind != UnloadKind.None;
        ManualLaunchPlan plan = any ? fleet.PlanLaunch(from, sendTo, sendOnly) : default;
        bool isPicked = sendOnly >= 0;
        float next = isPicked ? SendQueues.NextAmount(ship, sendOnly, source.Load) : 0f; // what a press adds
        chipName.text = any ? "→ " + TransportTargets.Name(fleet, sendTo) + Ui.Colored("  ·  " + TransportTargets.Distance(plan.Metres), Ui.HexDim) : Ui.Colored("Nowhere to send to", Ui.HexDim);
        string dropped = queueHeight > 0f ? null : SendQueues.Status(fleet, ship); // with a queue it is said under it
        quote.text = (isPicked ? TransportTargets.Quote(sendTo, plan) : Ui.Colored("Click a matter's squares to pick what to send", Ui.HexDim)) + (dropped != null ? "\n" + dropped : "");

        bool ready = next > 0f && plan.CanQueue;
        if (sendReady != ready)
        {
            sendReady = ready;
            Ui.Style(sendAll, sendReady ? UiButton.Primary : UiButton.Normal);
        }
        sendAll.interactable = next > 0f;
        string what = isPicked ? MatterInfo.DisplayName((Matter)sendOnly) : "";
        Ui.LabelOf(sendAll).text = !isPicked ? "Pick a matter" : !(next > 0f) ? "All " + what + " queued" : plan.CanQueue ? "Send " + what + " " + Ui.Num(next) : "Send " + what;
        Ui.LabelOf(sendAllMatter).text = isPicked && SendQueues.SendsAll(ship, sendOnly) ? "Cancel" : "Send all";
        RefreshQueue(fleet);

        if (!listOpen) return;
        int picked = -1;
        for (int i = 0; i < shownTargets; i++)
        {
            int at = listScroll + i;
            if (at >= targets.Count) break;
            TargetRow row = targetRows[i];
            UnloadTarget t = targets[at];
            if (t.Equals(sendTo)) picked = i;
            ManualLaunchPlan p = fleet.PlanLaunch(from, t, sendOnly);
            string soft = t.Equals(sendTo) ? PickedSoft : Ui.HexDim; // the picked row's fill is brighter: its quiet words need more contrast
            row.Name.text = targetNames[at] + Ui.Colored("  ·  " + TransportTargets.Distance(p.Metres), soft);
            row.Cost.text = TransportTargets.Cost(p, soft);
        }
        if (picked != pickedRow)
        {
            pickedRow = picked;
            for (int i = 0; i < shownTargets; i++)
            {
                Ui.Style(targetRows[i].Button, i == picked ? UiButton.ChipOn : UiButton.Chip);
                targetRows[i].Name.alignment = TextAlignmentOptions.MidlineLeft;
            }
        }
    }

    /// <summary>The mouse wheel over the target list scrolls it (Step: +1 down, -1 up). True when it did.</summary>
    bool WheelTargets(Vector2 at, int step)
    {
        if (!listOpen || listBox == null || !listBox.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(listBox, at, null)) return false;
        int before = listScroll;
        listScroll += step;
        ClampListScroll();
        if (listScroll != before) Relayout();
        return true;
    }

    /// <summary>Shows the send button on the matter row under the pointer (only with a bay and the drawer out).</summary>
    void HoverRows(Vector2 at, bool over)
    {
        Row now = null;
        if (over && hasBay && open)
            foreach (Row r in rows)
                if (r.Matter >= 0 && r.Root.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r.Root, at, null)) { now = r; break; }
        if (now == hovered) return;
        if (hovered != null) ShowRowSend(hovered, false);
        hovered = now;
        if (hovered != null) ShowRowSend(hovered, true);
    }

    void ShowRowSend(Row r, bool on)
    {
        if (r.Send.gameObject.activeSelf != on) r.Send.gameObject.SetActive(on);
        r.Amount.rectTransform.TopRight(on ? 6f + RowSendWidth + 6f : 6f, 0f, 70f, RowHeight);
    }

    // ------------------------------------------------------------------ the queue

    /// <summary>Places the queue's rows, as many as wait (up to VisibleQueued; the wheel scrolls the rest).</summary>
    void LayoutQueue(float y)
    {
        if (!(queueHeight > 0f)) return;
        queueBox.TopBand(0f, 0f, y, queueHeight - 8f);
        SendQueue queue = SendQueues.Of(ship);
        int count = queue != null ? queue.Count : 0, shown = Mathf.Min(count, VisibleQueued);
        bool scrolls = count > shown;
        while (queueRows.Count < shown) queueRows.Add(MakeQueueRow());
        for (int i = 0; i < queueRows.Count; i++)
        {
            QueueRow row = queueRows[i];
            bool on = i < shown;
            if (row.Root.gameObject.activeSelf != on) row.Root.gameObject.SetActive(on);
            row.Shown = 0; // its words are written again
            if (on) row.Root.TopBand(0f, scrolls ? 8f : 0f, QueueHead + i * QueueRowHeight, QueueRowHeight - 2f);
        }
        queueStatus.rectTransform.TopBand(0f, 0f, QueueHead + shown * QueueRowHeight + 2f, QueueStatus - 2f);
        queueTrack.gameObject.SetActive(scrolls);
        if (!scrolls) return;
        float track = shown * QueueRowHeight - 2f, thumb = Mathf.Max(12f, track * shown / count);
        queueTrack.TopRight(0f, QueueHead, 3f, track);
        queueThumb.TopBand(0f, 0f, (track - thumb) * queueScroll / Mathf.Max(1, count - shown), thumb);
    }

    QueueRow MakeQueueRow()
    {
        var row = new QueueRow { Root = Ui.Node("Queued", queueBox) };
        Ui.Flat(row.Root, new Color(1f, 1f, 1f, 0.05f));
        row.Dot = Ui.Swatch(row.Root, Color.white, 10f);
        row.Dot.rectTransform.TopLeft(5f, 5f, 10f, 10f);
        row.Name = Ui.Label(row.Root, "", 14f, Ui.Text, UiWeight.SemiBold);
        row.Name.rectTransform.TopBand(22f, 98f, 0f, QueueRowHeight - 2f);
        row.Amount = Ui.Label(row.Root, "", 14f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        row.Amount.rectTransform.TopRight(26f, 0f, 70f, QueueRowHeight - 2f);
        Sprite icon = UiSkin.Active != null ? UiSkin.Active.iconClose : null;
        Button x = Ui.Button(row.Root, icon != null ? "" : "X", UiButton.Ghost, () => { SendQueues.Remove(ship, row.EntryId); Relayout(); }, 12f);
        ((RectTransform)x.transform).TopRight(0f, 0f, 22f, QueueRowHeight - 2f);
        if (icon != null)
        {
            Image image = Ui.Flat(Ui.Node("Icon", x.transform).Stretch(6f, 5f, 6f, 5f), Ui.Dim);
            image.sprite = icon;
            image.preserveAspect = true;
        }
        return row;
    }

    /// <summary>The queue's words, every poll; a row's only when it shows something else than before.</summary>
    void RefreshQueue(FleetManager fleet)
    {
        SendQueue queue = queueHeight > 0f ? SendQueues.Of(ship) : null;
        if (queue == null) return; // it emptied since the last layout: the next poll takes the box away
        queueHead.text = "QUEUED  " + Ui.Colored(queue.Count.ToString(Ui.Culture), Ui.HexDim);
        queueStatus.text = SendQueues.Status(fleet, ship) ?? "";
        for (int i = 0; i < queueRows.Count && i < VisibleQueued; i++)
        {
            int at = queueScroll + i;
            if (at >= queue.Count) break;
            QueueRow row = queueRows[i];
            SendEntry e = queue.Entries[at];
            bool here = e.To.Equals(sendTo);
            float waits = queue.Waiting(at, amounts);
            int says;
            unchecked { says = 1 + ((((e.Id * 31 + (int)e.Matter) * 31 + Mathf.RoundToInt(waits * 10f)) * 31 + (e.All ? 2 : 0) + (here ? 1 : 0)) * 31 + e.To.GetHashCode()); }
            row.EntryId = e.Id;
            if (row.Shown == says) continue;
            row.Shown = says;
            row.Dot.color = CraftingWindow.ColorOfMatter(e.Matter);
            GooLook.Apply(row.Dot, e.Matter == Matter.OrganicGoo);
            row.Name.text = MatterInfo.DisplayName(e.Matter) + (here ? "" : Ui.Colored("  → " + SendQueues.PlaceName(fleet, e.To), Ui.HexDim)); // only a target other than the chip's is named
            row.Amount.text = (e.All ? "all " : "") + Ui.Num(waits);
        }
    }

    /// <summary>The mouse wheel over the queue scrolls it (Step: +1 down, -1 up). True when the pointer is on it.</summary>
    bool WheelQueue(Vector2 at, int step)
    {
        if (!(queueHeight > 0f) || !queueBox.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(queueBox, at, null)) return false;
        queueScroll = Mathf.Max(0, queueScroll + step); // the poll keeps it inside
        Relayout();
        return true;
    }

    /// <summary>The "Send all" chip beside Send: queues launches of the picked matter until none is left, or (while they are queued) cancels them. Shared with the Cargo tab.</summary>
    void SendAllToggle()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || sendOnly < 0) return;
        if (!SendQueues.ToggleAll(fleet, ship, sendTo, sendOnly, out string why) && why != null && ship != null && ship.Assembly != null) ship.Assembly.Announce(why);
        nextPoll = 0f;
    }

    /// <summary>One launch's worth of this matter to the chosen target, now or queued. Says why when it can't go at all.</summary>
    void SendNow(int only)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || only < 0) return;
        if (SendQueues.Send(fleet, ship, sendTo, only, out string why)) { nextPoll = 0f; return; }
        if (!string.IsNullOrEmpty(why) && ship != null && ship.Assembly != null) ship.Assembly.Announce(why);
    }

    void ForgetSendShip()
    {
        if (hovered != null) ShowRowSend(hovered, false);
        hovered = null;
        listOpen = false;
        sendOnly = -1;
        listScroll = 0;
        queueScroll = 0;
    }
}
