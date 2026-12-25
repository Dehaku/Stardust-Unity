using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The hold drawer's Send strip, under the matter rows. When the flown ship has a Transport bay it says whether the bays are ready and how much one
/// launch carries, has a target chip that opens a list of every place to send to (TransportTargets: the Celestial Engine, the nearest Trade station, then the rest;
/// each with its distance, and the launch's cost or why a drone can't go there; the mouse wheel scrolls it), says what the launch would fetch or
/// cost (or why it can't go), and has Send. Clicking a matter's squares in the grid picks that matter alone (its squares stay bright, the rest dim;
/// "All" puts it back); hovering a matter row shows a send button that launches that matter at once. Launches go through FleetManager.Launch, as the
/// Fleet menu's Transport tab does, so the bays' cooldowns are shared. A ship with no bay gets one dim line saying how to get one.
/// </summary>
public partial class HoldDrawer
{
    const float SendLine = 20f, ChipHeight = 28f, ListRowHeight = 26f, QuoteHeight = 36f, SendButtonHeight = 30f, RowSendWidth = 48f, AllWidth = 84f;
    const int VisibleTargets = 6;
    const string PickedSoft = "CFE6F0";

    sealed class TargetRow
    {
        public Button Button;
        public TMP_Text Name, Cost;
        public int Index;
    }

    RectTransform sendBox, listBox, listThumb, listTrack;
    TMP_Text bayLine, quote, noBay, chipName;
    Button chip, sendAll, sendAllMatter;
    readonly List<TargetRow> targetRows = new List<TargetRow>();
    readonly List<UnloadTarget> targets = new List<UnloadTarget>();
    readonly List<string> targetNames = new List<string>();
    UnloadTarget sendTo = UnloadTarget.None;
    bool listOpen, hasBay, fleetUp, sendReady;
    int bayCount, shownTargets = -1, pickedRow = -2, listScroll;
    /// <summary>The matter picked by clicking its squares (only it is sent), or -1 for none (nothing is sent until one is picked).</summary>
    int sendOnly = -1;
    float bayLoad;
    Row hovered;

    void BuildSend()
    {
        sendBox = Ui.Node("Send", panel);
        Ui.Flat(Ui.Node("Divider", sendBox).TopBand(0f, 0f, 0f, 1f), new Color(1f, 1f, 1f, 0.1f));
        noBay = Ui.Label(sendBox, "Add a Transport bay (B) to send cargo from here", 13f, Ui.Faint, UiWeight.Medium);
        noBay.rectTransform.TopBand(0f, 0f, 8f, SendLine);
        bayLine = Ui.Label(sendBox, "", 14f, Ui.Dim, UiWeight.Medium);
        bayLine.rectTransform.TopBand(0f, 0f, 8f, SendLine);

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
        bayCount = 0;
        bayLoad = 0f;
        if (ship != null && ship.Assembly != null && ship.Assembly.Design != null)
        {
            IReadOnlyList<ShipPart> parts = ship.Assembly.Design.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                ShipPart p = parts[i];
                if (p.Kind != PartKind.TransportBay || !p.Built) continue;
                bayCount++;
                bayLoad += TransportRules.LoadOf(p);
            }
        }
        hasBay = fleetUp && bayCount > 0;
        if (sendOnly >= 0 && !(amounts[sendOnly] > 0.05f)) sendOnly = -1; // it's all gone: back to none
        if (!hasBay) { listOpen = false; sendOnly = -1; return fleetUp ? 1 : 0; }
        bool valid = TransportTargets.Valid(fleet, sendTo);
        if (listOpen || !valid) TransportTargets.Ordered(fleet, targets, targetNames);
        if (!valid) sendTo = TransportTargets.Default(fleet, targets);
        ClampListScroll();
        unchecked
        {
            return 2 + (listOpen ? 4 * (1 + Mathf.Min(targets.Count, VisibleTargets)) + 1000 * listScroll : 0) + 100000 * (sendOnly + 1);
        }
    }

    /// <summary>How tall the strip is now (0: hidden).</summary>
    float SendHeight()
    {
        if (sendBox == null || !fleetUp) return 0f;
        if (!hasBay) return 8f + SendLine + 2f;
        return 64f + ListHeight() + QuoteHeight + 4f + SendButtonHeight + 4f;
    }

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
        if (!hasBay) return;

        float y = 64f;
        float list = ListHeight();
        listBox.TopBand(0f, 0f, y, list);
        y += list;
        quote.rectTransform.TopBand(0f, 0f, y, QuoteHeight);
        y += QuoteHeight + 4f;
        ((RectTransform)sendAll.transform).TopBand(0f, sendOnly >= 0 ? AllWidth + 6f : 0f, y, SendButtonHeight);
        ((RectTransform)sendAllMatter.transform).TopRight(0f, y, AllWidth, SendButtonHeight);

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
        int me = fleet.Roster.PilotedId;

        float cooldown = TransportBays.CooldownLeft(ship.Assembly.Design, TransportBays.ReadyAt(me));
        string bays = bayCount == 1 ? "Transport bay" : bayCount + " Transport bays";
        string state = cooldown > 0f ? Ui.Colored("cooling " + cooldown.ToString("0.0", Ui.Culture) + " s", Ui.HexAmber) : Ui.Colored("ready", Ui.HexGood);
        bayLine.text = bays + "  ·  " + state + "  ·  " + Ui.Num(bayLoad) + " per launch";

        bool any = sendTo.Kind != UnloadKind.None;
        ManualLaunchPlan plan = any ? fleet.PlanLaunch(me, sendTo, sendOnly) : default;
        bool isPicked = sendOnly >= 0;
        bool running = isPicked && SendAllQueue.Running(me, sendOnly);
        chipName.text = any ? "→ " + TransportTargets.Name(fleet, sendTo) + Ui.Colored("  ·  " + TransportTargets.Distance(plan.Metres), Ui.HexDim) : Ui.Colored("Nowhere to send to", Ui.HexDim);
        string queued = isPicked ? SendAllQueue.Status(me, sendOnly) : null;
        quote.text = (isPicked ? TransportTargets.Quote(sendTo, plan) : Ui.Colored("Click a matter's squares to pick what to send", Ui.HexDim)) + (queued != null ? "\n" + queued : "");

        bool ready = isPicked && plan.CanLaunch;
        if (sendReady != ready)
        {
            sendReady = ready;
            Ui.Style(sendAll, sendReady ? UiButton.Primary : UiButton.Normal);
        }
        sendAll.interactable = isPicked;
        string what = isPicked ? MatterInfo.DisplayName((Matter)sendOnly) + " " : "";
        Ui.LabelOf(sendAll).text = !isPicked ? "Pick a matter" : plan.CanLaunch ? "Send " + what + Ui.Num(plan.Mass) : "Send " + what.TrimEnd();
        Ui.LabelOf(sendAllMatter).text = running ? "Cancel" : "Send all";

        if (!listOpen) return;
        int picked = -1;
        for (int i = 0; i < shownTargets; i++)
        {
            int at = listScroll + i;
            if (at >= targets.Count) break;
            TargetRow row = targetRows[i];
            UnloadTarget t = targets[at];
            if (t.Equals(sendTo)) picked = i;
            ManualLaunchPlan p = fleet.PlanLaunch(me, t, sendOnly);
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

    /// <summary>The "Send all" chip beside Send: queues launches of the picked matter until none is left, or (while it runs) cancels them. Shared with the Cargo tab.</summary>
    void SendAllToggle()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || sendOnly < 0) return;
        int me = fleet.Roster.PilotedId;
        if (SendAllQueue.Running(me, sendOnly)) { SendAllQueue.Cancel(me); nextPoll = 0f; return; }
        if (sendTo.Kind == UnloadKind.None) { if (ship != null && ship.Assembly != null) ship.Assembly.Announce(TransportTargets.Nowhere); return; }
        SendAllQueue.Start(me, sendTo, sendOnly);
        nextPoll = 0f;
    }

    /// <summary>One launch of this matter to the chosen target. Says why when it can't go.</summary>
    void SendNow(int only)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || only < 0) return;
        string why;
        if (sendTo.Kind == UnloadKind.None) why = TransportTargets.Nowhere;
        else if (fleet.Launch(fleet.Roster.PilotedId, sendTo, only, out why)) { nextPoll = 0f; return; }
        if (!string.IsNullOrEmpty(why) && ship != null && ship.Assembly != null) ship.Assembly.Announce(why);
    }

    void ForgetSendShip()
    {
        if (hovered != null) ShowRowSend(hovered, false);
        hovered = null;
        listOpen = false;
        sendOnly = -1;
        listScroll = 0;
    }
}
