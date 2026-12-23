using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The Cargo tab's Transport block (the same strip as the hold drawer's: the flown ship's Transport bay, a target list with the nearest Trade station
/// first, the quote, Send for the picked matter and Send all) and the small pop-ups the tab uses: the target list under the chip and the right-click
/// menu on a matter row. Both are made on demand as children of the window's canvas root (over the panel, under nothing), behind a clear blocker that
/// closes them when anything else is clicked; <see cref="CargoPopupWatch"/> closes them on the Close window key (Escape), on the wheel outside them and when the tab or the window closes.
/// </summary>
public partial class CraftingWindow
{
    sealed class TargetPick
    {
        public Button Button;
        public TMP_Text Name, Cost;
        public UnloadTarget Target;
        public string TargetName;
    }

    readonly List<UnloadTarget> cargoTargets = new List<UnloadTarget>();
    readonly List<string> cargoTargetNames = new List<string>();
    readonly List<TargetPick> cargoPickRows = new List<TargetPick>();
    UnloadTarget cargoSendTo = UnloadTarget.None;
    GameObject cargoPopupRoot;
    bool cargoPopupIsTargets;
    int cargoPopupPicked = -2;
    const int PopupRowsShown = 6;
    const float PopupRowHeight = 28f;

    // ------------------------------------------------------------------ the bays

    /// <summary>How many built Transport bays the flown ship has, and what they carry per launch.</summary>
    static int CargoBayCount(out float load)
    {
        load = 0f;
        Ship ship = Pilot.Ship;
        if (ship == null || ship.Assembly == null || ship.Assembly.Design == null) return 0;
        int n = 0;
        IReadOnlyList<ShipPart> parts = ship.Assembly.Design.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            ShipPart p = parts[i];
            if (p.Kind != PartKind.TransportBay || !p.Built) continue;
            n++;
            load += TransportRules.LoadOf(p);
        }
        return n;
    }

    /// <summary>What the detail page's layout depends on besides the pick: whether there is a bay, and how wide the viewport is (the Used By text wraps to it).</summary>
    int TransportSig(RectTransform content)
    {
        float w = content != null && content.parent is RectTransform vp ? vp.rect.width : 0f;
        unchecked { return (FleetManager.Active != null ? 1 : 0) + CargoBayCount(out _) * 3 + Mathf.RoundToInt(w / 12f) * 17; }
    }

    /// <summary>Keeps the chosen target valid: when it is gone, the nearest Trade station (else the nearest ship).</summary>
    void CargoEnsureTarget(FleetManager fleet)
    {
        if (TransportTargets.Valid(fleet, cargoSendTo)) return;
        TransportTargets.Ordered(fleet, cargoTargets, cargoTargetNames);
        cargoSendTo = TransportTargets.Default(fleet, cargoTargets);
    }

    /// <summary>One launch of this matter to the chosen target. Says why when it can't go.</summary>
    void CargoSend(int only)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null) return;
        string why;
        if (cargoSendTo.Kind == UnloadKind.None) why = "No other ship or Trade station to send to";
        else if (fleet.Launch(fleet.Roster.PilotedId, cargoSendTo, only, out why)) { nextRefresh = 0f; return; }
        Ship ship = Pilot.Ship;
        if (!string.IsNullOrEmpty(why) && ship != null && ship.Assembly != null) ship.Assembly.Announce(why);
    }

    /// <summary>Send all / Cancel: starts the queue that launches all of this matter one launch after another, or stops the one running.</summary>
    void CargoSendAll(int matter)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null) return;
        int me = fleet.Roster.PilotedId;
        if (SendAllQueue.Running(me, matter)) { SendAllQueue.Cancel(me); nextRefresh = 0f; return; }
        if (cargoSendTo.Kind == UnloadKind.None)
        {
            Ship ship = Pilot.Ship;
            if (ship != null && ship.Assembly != null) ship.Assembly.Announce("No other ship or Trade station to send to");
            return;
        }
        SendAllQueue.Start(me, cargoSendTo, matter);
        nextRefresh = 0f;
    }

    /// <summary>The TRANSPORT block of a matter's detail, from y down. Returns the y below it.</summary>
    float BuildTransportBlock(Region region, RectTransform box, float y, Matter m)
    {
        Caption(box, "TRANSPORT").rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;
        FleetManager fleet = FleetManager.Active;
        int bays = CargoBayCount(out _);
        if (fleet == null || bays == 0)
        {
            Ui.Label(box, "Add a Transport bay (B) to send cargo from here", 15f, Ui.Faint, UiWeight.Medium).rectTransform.TopBand(0f, 0f, y, 22f);
            return y + 34f;
        }
        CargoEnsureTarget(fleet);

        TMP_Text bayLine = Ui.Label(box, "", 15f, Ui.Dim, UiWeight.Medium);
        bayLine.rectTransform.TopBand(0f, 0f, y, 22f);
        y += 26f;

        Button chip = Ui.Button(box, "", UiButton.Normal, () => ToggleTargetList(), 16f);
        var chipRt = (RectTransform)chip.transform;
        chipRt.TopBand(0f, 0f, y, 32f);
        TMP_Text chipName = Ui.LabelOf(chip);
        chipName.alignment = TextAlignmentOptions.MidlineLeft;
        chipName.rectTransform.Stretch(10f, 0f, 28f, 0f);
        Ui.Label(chip.transform, "▼", 11f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight).rectTransform.Stretch(0f, 0f, 10f, 0f);
        cargoChip = chipRt;
        y += 38f;

        TMP_Text quote = Ui.Label(box, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.TopLeft);
        quote.textWrappingMode = TextWrappingModes.Normal;
        quote.rectTransform.TopBand(0f, 0f, y, 40f);
        y += 44f;

        Button sendOne = Ui.Button(box, "Send " + MatterInfo.DisplayName(m), UiButton.Normal, () => CargoSend((int)m), 17f);
        Button sendAll = Ui.Button(box, "Send all", UiButton.Normal, () => CargoSendAll((int)m), 17f);
        var one = (RectTransform)sendOne.transform;
        one.anchorMin = new Vector2(0f, 1f); one.anchorMax = new Vector2(0.5f, 1f); one.pivot = new Vector2(0.5f, 1f);
        one.offsetMin = new Vector2(0f, -(y + 34f)); one.offsetMax = new Vector2(-3f, -y);
        var all = (RectTransform)sendAll.transform;
        all.anchorMin = new Vector2(0.5f, 1f); all.anchorMax = new Vector2(1f, 1f); all.pivot = new Vector2(0.5f, 1f);
        all.offsetMin = new Vector2(3f, -(y + 34f)); all.offsetMax = new Vector2(0f, -y);
        y += 44f;

        bool oneReady = false, allReady = false, wasRunning = false;
        string name = MatterInfo.DisplayName(m);
        region.Refresh.Add(() =>
        {
            FleetManager f = FleetManager.Active;
            Ship ship = Pilot.Ship;
            if (f == null || ship == null || ship.Assembly == null) return;
            CargoEnsureTarget(f);
            int count = CargoBayCount(out float load);
            float cooldown = TransportBays.CooldownLeft(ship.Assembly.Design, TransportBays.ReadyAt(f.Roster.PilotedId));
            string state = cooldown > 0f ? Ui.Colored("cooling " + cooldown.ToString("0.0", Ui.Culture) + " s", Ui.HexAmber) : Ui.Colored("ready", Ui.HexGood);
            bayLine.text = (count == 1 ? "Transport bay" : count + " Transport bays") + "  ·  " + state + "  ·  " + Ui.Num(load) + " per launch";

            bool any = cargoSendTo.Kind != UnloadKind.None;
            int me = f.Roster.PilotedId;
            ManualLaunchPlan planOne = any ? f.PlanLaunch(me, cargoSendTo, (int)m) : default;
            chipName.text = any ? "→ " + TransportTargets.Name(f, cargoSendTo) + Ui.Colored("  ·  " + TransportTargets.Distance(planOne.Metres), Ui.HexDim) : Ui.Colored("Nowhere to send to", Ui.HexDim);
            string queued = SendAllQueue.Status(me, (int)m);
            quote.text = TransportTargets.Quote(cargoSendTo, planOne) + (queued != null ? "\n" + queued : "");
            bool running = SendAllQueue.Running(me, (int)m);
            bool ok1 = any && planOne.CanLaunch, ok2 = running || ok1;
            if (ok1 != oneReady) { oneReady = ok1; Ui.Style(sendOne, ok1 ? UiButton.Primary : UiButton.Normal); }
            if (ok2 != allReady || running != wasRunning) { allReady = ok2; wasRunning = running; Ui.Style(sendAll, ok2 && !running ? UiButton.Primary : UiButton.Normal); }
            Ui.LabelOf(sendAll).text = running ? "Cancel" : "Send all";
            Ui.LabelOf(sendOne).text = "Send " + name;
        });
        return y;
    }

    RectTransform cargoChip;

    // ------------------------------------------------------------------ the target list

    void ToggleTargetList()
    {
        if (cargoPopupRoot != null && cargoPopupIsTargets) { ClosePopup(); return; }
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || cargoChip == null) return;
        ClosePopup();
        TransportTargets.Ordered(fleet, cargoTargets, cargoTargetNames);
        int count = cargoTargets.Count;
        if (count == 0) return;

        var corners = new Vector3[4];
        cargoChip.GetWorldCorners(corners);
        Vector2 bl = ToCanvas(corners[0]), tl = ToCanvas(corners[1]), br = ToCanvas(corners[3]);
        float width = br.x - bl.x;
        float h = Mathf.Min(count, PopupRowsShown) * (PopupRowHeight + 3f) + 10f;
        RectTransform frame = MakePopup(new Vector2(bl.x, bl.y - 2f), width, h, tl.y + 2f);
        cargoPopupIsTargets = true;

        RectTransform content = Ui.Scroll(Ui.Node("View", frame).Stretch(4f, 4f, 4f, 4f), 3f, 1f);
        cargoPickRows.Clear();
        for (int i = 0; i < count; i++)
        {
            var row = new TargetPick { Target = cargoTargets[i], TargetName = cargoTargetNames[i] };
            row.Button = Ui.Button(content, "", UiButton.Chip, () => { cargoSendTo = row.Target; ClosePopup(); nextRefresh = 0f; }, 15f);
            row.Button.gameObject.AddComponent<LayoutElement>().preferredHeight = PopupRowHeight;
            row.Name = Ui.LabelOf(row.Button);
            row.Name.alignment = TextAlignmentOptions.MidlineLeft;
            row.Name.rectTransform.Stretch(8f, 0f, 84f, 0f);
            row.Cost = Ui.Label(row.Button.transform, "", 14f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
            row.Cost.rectTransform.Stretch(0f, 0f, 8f, 0f);
            cargoPickRows.Add(row);
        }
        cargoPopupPicked = -2;
        RefreshTargetList();
    }

    /// <summary>The list's words and the picked row's highlight (while it is open).</summary>
    void RefreshTargetList()
    {
        FleetManager fleet = FleetManager.Active;
        if (cargoPopupRoot == null || !cargoPopupIsTargets || fleet == null) return;
        int picked = -1;
        for (int i = 0; i < cargoPickRows.Count; i++)
        {
            TargetPick row = cargoPickRows[i];
            bool on = row.Target.Equals(cargoSendTo);
            if (on) picked = i;
            ManualLaunchPlan p = fleet.PlanLaunch(fleet.Roster.PilotedId, row.Target, cargoPick);
            string soft = on ? "CFE6F0" : Ui.HexDim; // the picked row's fill is brighter: its quiet words need more contrast
            row.Name.text = row.TargetName + Ui.Colored("  ·  " + TransportTargets.Distance(p.Metres), soft);
            row.Cost.text = TransportTargets.Cost(p, soft);
        }
        if (picked == cargoPopupPicked) return;
        cargoPopupPicked = picked;
        for (int i = 0; i < cargoPickRows.Count; i++) Ui.Style(cargoPickRows[i].Button, i == picked ? UiButton.ChipOn : UiButton.Chip);
    }

    // ------------------------------------------------------------------ the right-click menu

    /// <summary>Right-click on a matter row: a small menu at the pointer with one Archives item (the same as Alt+click).</summary>
    void OpenMatterMenu(Matter m, Vector2 screen)
    {
        ClosePopup();
        Vector2 at = ToCanvas(new Vector3(screen.x, screen.y, 0f));
        RectTransform frame = MakePopup(at, 150f, 44f, at.y);
        cargoPopupIsTargets = false;
        Button b = Ui.Button(frame, "Archives", UiButton.Normal, () => { ClosePopup(); OpenArchive((int)m); }, 17f);
        ((RectTransform)b.transform).Stretch(4f, 4f, 4f, 4f);
    }

    // ------------------------------------------------------------------ pop-up plumbing

    Vector2 ToCanvas(Vector3 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, new Vector2(screen.x, screen.y), null, out Vector2 local);
        return local;
    }

    /// <summary>
    /// Makes a framed pop-up (W by H, canvas units) with its top-left at TopLeft, kept on screen: when it would run off the bottom it goes above
    /// AboveY instead (the line it opened from). A clear blocker behind it closes it on any other click.
    /// </summary>
    RectTransform MakePopup(Vector2 topLeft, float w, float h, float aboveY)
    {
        ClosePopup();
        var canvasRect = (RectTransform)root.transform;
        Rect r = canvasRect.rect;
        cargoPopupRoot = Ui.Node("Cargo popup", root.transform).Stretch().gameObject;
        RectTransform blocker = Ui.Node("Blocker", cargoPopupRoot.transform).Stretch();
        Ui.Flat(blocker, new Color(0f, 0f, 0f, 0f), true);
        blocker.gameObject.AddComponent<ClickCatcher>().On = _ => ClosePopup();

        float x = Mathf.Clamp(topLeft.x, r.xMin + 4f, Mathf.Max(r.xMin + 4f, r.xMax - w - 4f));
        float y = topLeft.y;
        if (y - h < r.yMin + 4f && aboveY + h <= r.yMax - 4f) y = aboveY + h;
        y = Mathf.Clamp(y, r.yMin + h + 4f, r.yMax - 4f);
        RectTransform frame = Ui.Node("Popup", cargoPopupRoot.transform);
        frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
        frame.pivot = new Vector2(0f, 1f);
        frame.anchoredPosition = new Vector2(x, y);
        frame.sizeDelta = new Vector2(w, h);
        Ui.Frame(frame, new Color(0.05f, 0.09f, 0.125f, 0.99f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f), true, 1f);

        var watch = cargoPopupRoot.AddComponent<CargoPopupWatch>();
        watch.Frame = frame;
        watch.Alive = () => panel != null && panel.gameObject.activeInHierarchy && pages[(int)Tab.Cargo] != null && pages[(int)Tab.Cargo].gameObject.activeInHierarchy;
        watch.Close = ClosePopup;
        return frame;
    }

    void ClosePopup()
    {
        if (cargoPopupRoot != null) Destroy(cargoPopupRoot);
        cargoPopupRoot = null;
        cargoPopupIsTargets = false;
        cargoPickRows.Clear();
    }

    /// <summary>Passes a click on its graphic to a callback (the right-click on a row; any click on the blocker).</summary>
    sealed class ClickCatcher : MonoBehaviour, IPointerClickHandler
    {
        public Action<PointerEventData> On;
        public void OnPointerClick(PointerEventData e) => On?.Invoke(e);
    }

    /// <summary>Closes its pop-up on the Close window key (Escape), on the wheel while the pointer is outside it, and when its tab or window is no longer showing.</summary>
    sealed class CargoPopupWatch : MonoBehaviour
    {
        public RectTransform Frame;
        public Func<bool> Alive;
        public Action Close;

        void Update()
        {
            Mouse mouse = Mouse.current;
            bool close = Alive != null && !Alive();
            if (ClosePressed() && !IsTyping() && !WaypointMenu.UsesEscape) close = true; // in a text field the key only leaves the field
            if (mouse != null && Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f && !RectTransformUtility.RectangleContainsScreenPoint(Frame, mouse.position.ReadValue(), null)) close = true;
            if (close) Close?.Invoke();
        }
    }
}
