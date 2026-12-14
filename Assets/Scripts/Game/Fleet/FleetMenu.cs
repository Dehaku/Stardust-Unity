using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu (U, the Hud map's Fleet action): a panel listing the player's ship first, then each vessel, with its name (type in it
/// to rename), what it is doing, its cargo, and an order dropdown. Follow shows a searchable dropdown of the vessels it may follow and
/// Min / Max distance fields; Harvest shows a searchable unload-target dropdown (vessels and trade stations). The cursor is always free in
/// this game, so the menu just takes clicks. While a text field has focus (or the pointer is over the menu) every game action is switched off
/// (ShipControls.Blocked), so typing "w" or "b" in a name flies nothing. The UI is made in code when the game starts (FleetUi).
/// </summary>
public class FleetMenu : MonoBehaviour
{
    [Tooltip("Input Actions asset (StardustControls): the Hud map's Fleet action (U) opens and closes the menu.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField, Range(0f, 1f)] float releaseDelay = 0.25f;

    sealed class Row
    {
        public int Id;
        public GameObject Root;
        public TMP_InputField Name;
        public TMP_Text Status, Cargo, MinLabel, MaxLabel, UnloadLabel;
        public SearchDropdown Order, Target, Unload;
        public TMP_InputField Min, Max;
        public TMP_Text SendLabel, SendHint;
        public TMP_InputField Send;
        public bool SendShown;
        public Toggle Marker;
        public Toggle Autopilot; // the flown ship's row only
        public Button Pilot;
        /// <summary>An order picked that needs a target (Follow, Dock With) or an unload choice (Harvest) first: shown, not given, until one is picked ("...").</summary>
        public OrderKind? Pending;
        public Button Undock;
    }

    ShipControls actions;
    InputAction aFleet;
    GameObject root;
    RectTransform panel, content;
    readonly List<Row> rows = new List<Row>();
    int builtRevision = -1;
    bool open;
    float blockedUntil;
    // The manual Transport bay strip at the bottom: the vessel to send to, the Launch button and the estimate.
    SearchDropdown manualTarget;
    Button manualLaunch;
    TMP_Text manualLine;
    UnloadTarget manualDest = UnloadTarget.None;
    readonly List<UnloadTarget> manualDests = new List<UnloadTarget>();
    readonly List<string> manualNames = new List<string>();
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public bool IsOpen => open;

    void OnEnable()
    {
        if (controls == null) return;
        actions = new ShipControls(controls, "Hud", true);
        aFleet = actions.FindAction("Fleet");
        actions.Enable();
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
        ShipControls.Blocked = false;
    }

    void Awake() => Build();

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            var module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
        root = new GameObject("Fleet Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = FleetUi.Rect("Fleet menu", root.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -90f), new Vector2(1180f, 820f), new Vector2(1f, 1f));
        FleetUi.Box(panel, FleetUi.PanelColor, true);
        FleetUi.Box(FleetUi.Rect("Accent line", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f)), FleetUi.Accent, false);
        FleetUi.Label("Title", panel, "FLEET", 30, Color.white, new Vector2(24f, -12f), new Vector2(300f, 40f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        FleetUi.Label("Hint", panel, "U closes   Click a name to rename   Pilot flies a ship   Marker shows it on the HUD", 20, FleetUi.Dim, new Vector2(240f, -12f), new Vector2(900f, 40f));

        RectTransform view = FleetUi.At("List", panel, new Vector2(12f, -64f), new Vector2(1156f, 600f));
        view.gameObject.AddComponent<RectMask2D>();
        content = FleetUi.Rect("Content", view, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f; layout.childControlWidth = true; layout.childControlHeight = false; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        FleetUi.Box(view, new Color(0f, 0f, 0f, 0.01f), true); // lets the wheel scroll over the gaps too
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content; scroll.horizontal = false; scroll.scrollSensitivity = 40f;
        BuildStrip();
        panel.gameObject.SetActive(false);
        HudArranger.AddPanel(panel, canvas); // hold Tab to move and scale it like the HUD's panels
    }

    /// <summary>The strip for the ship the player flies: pick a vessel and send a drone with the cargo by hand (the bay's own rules: its cooldown, the launch's electricity).</summary>
    void BuildStrip()
    {
        RectTransform strip = FleetUi.At("Transport strip", panel, new Vector2(12f, -672f), new Vector2(1156f, 140f));
        FleetUi.Box(strip, new Color(1f, 1f, 1f, 0.05f), false);
        FleetUi.Label("Transport title", strip, "TRANSPORT BAY (your ship)   sends your cargo by drone to another vessel, or to a Trade station to sell it", 22, FleetUi.Accent, new Vector2(12f, -6f), new Vector2(1100f, 32f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        manualTarget = SearchDropdown.Create("Transport target", strip, new Vector2(12f, -44f), new Vector2(460f, 40f), true);
        manualLaunch = FleetUi.MakeButton("Launch", strip, "Launch", new Vector2(484f, -44f), new Vector2(140f, 40f), out _);
        manualLaunch.onClick.AddListener(() =>
        {
            FleetManager fleet = FleetManager.Active;
            if (fleet != null && !fleet.ManualLaunch(manualDest, out string why) && why != null) UnityEngine.Debug.Log("[Stardust] " + why);
        });
        manualLine = FleetUi.Label("Transport line", strip, "", 22, Color.white, new Vector2(12f, -92f), new Vector2(1130f, 40f));
    }

    /// <summary>The strip's choices: every vessel but the flown one, then every Trade station (the drone sells the cargo there).</summary>
    void RefreshStrip(FleetManager fleet)
    {
        fleet.ManualTargets(manualDests, manualNames);
        if (!manualDests.Contains(manualDest)) manualDest = UnloadTarget.None;
        manualTarget.Set(new List<string>(manualNames), manualDests.IndexOf(manualDest), index => { manualDest = manualDests[index]; RefreshStrip(fleet); }, "Choose a vessel or station...");
    }

    /// <summary>Every frame: the estimate, or why it can't go; Launch is live only when it can.</summary>
    void UpdateStrip(FleetManager fleet)
    {
        ManualLaunchPlan plan = fleet.PlanManualLaunch(manualDest);
        manualLaunch.interactable = plan.CanLaunch;
        manualLine.text = plan.CanLaunch ? plan.Line : plan.Why;
        manualLine.color = plan.CanLaunch ? Color.white : new Color(1f, 0.72f, 0.45f);
    }

    // ------------------------------------------------------------------ rows

    void RebuildRows(FleetManager fleet)
    {
        foreach (Row r in rows) Destroy(r.Root);
        rows.Clear();
        MakeRow(fleet, fleet.Roster.PilotedId);
        foreach (VesselRecord v in fleet.Roster.Vessels) MakeRow(fleet, v.Id);
        RefreshStrip(fleet);
        builtRevision = fleet.Roster.Revision;
    }

    void MakeRow(FleetManager fleet, int id)
    {
        var row = new Row { Id = id };
        RectTransform rt = FleetUi.Rect("Row " + id, content, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 104f));
        FleetUi.Box(rt, new Color(1f, 1f, 1f, 0.05f), false);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = 104f;
        row.Root = rt.gameObject;
        row.Name = FleetUi.MakeInput("Name", rt, new Vector2(10f, -8f), new Vector2(300f, 40f), "Name", TMP_InputField.ContentType.Standard, 24);
        row.Name.characterLimit = FleetRoster.MaxNameLength;
        row.Name.onEndEdit.AddListener(text =>
        {
            string now = fleet.Roster.Rename(id, text);
            row.Name.SetTextWithoutNotify(now);
            fleet.MarkDirty();
        });
        row.Status = FleetUi.Label("Status", rt, "", 22, Color.white, new Vector2(326f, -8f), new Vector2(480f, 40f));
        row.Cargo = FleetUi.Label("Cargo", rt, "", 20, FleetUi.Dim, new Vector2(950f, -8f), new Vector2(196f, 40f), TextAlignmentOptions.MidlineRight);
        row.Undock = FleetUi.MakeButton("Undock", rt, "Undock", new Vector2(812f, -8f), new Vector2(130f, 40f), out _);
        row.Undock.onClick.AddListener(() => fleet.Undock(id));
        row.Undock.gameObject.SetActive(false);
        if (id != fleet.Roster.PilotedId)
        {
            row.Marker = FleetUi.MakeToggle("Marker", rt, "Marker", new Vector2(944f, -56f), new Vector2(112f, 40f));
            row.Marker.onValueChanged.AddListener(on => { VesselRecord mr = fleet.Roster.Find(id); if (mr != null) fleet.SetMarker(mr, on); });
            row.Pilot = FleetUi.MakeButton("Pilot", rt, "Pilot", new Vector2(1062f, -56f), new Vector2(84f, 40f), out _);
            row.Pilot.onClick.AddListener(() => { if (!fleet.RequestPilot(id, out string why)) UnityEngine.Debug.Log("[Stardust] " + why); });
        }
        else
        {
            // The flown ship has an order too: it acts on it only while Autopilot is on (off whenever the player takes a ship).
            row.Autopilot = FleetUi.MakeToggle("Autopilot", rt, "Autopilot", new Vector2(944f, -56f), new Vector2(202f, 40f));
            row.Autopilot.onValueChanged.AddListener(on =>
            {
                Ship ship = fleet.LiveShip(id);
                string why = ship == null ? "That ship isn't here" : null;
                if (ship != null && ship.SetAutopilot(on, out why)) { Refresh(fleet, row); return; }
                if (why != null) Announce(why);
                VesselRecord ar = fleet.Roster.Find(id);
                row.Autopilot.SetIsOnWithoutNotify(ar != null && ar.Autopilot);
            });
        }
        {
            row.Order = SearchDropdown.Create("Order", rt, new Vector2(10f, -56f), new Vector2(300f, 40f));
            row.Target = SearchDropdown.Create("Follow target", rt, new Vector2(326f, -56f), new Vector2(300f, 40f));
            row.MinLabel = FleetUi.Label("Min label", rt, "Min", 20, FleetUi.Dim, new Vector2(646f, -56f), new Vector2(40f, 40f));
            row.Min = FleetUi.MakeInput("Min", rt, new Vector2(690f, -56f), new Vector2(90f, 40f), "30", TMP_InputField.ContentType.DecimalNumber);
            row.MaxLabel = FleetUi.Label("Max label", rt, "Max", 20, FleetUi.Dim, new Vector2(800f, -56f), new Vector2(46f, 40f));
            row.Max = FleetUi.MakeInput("Max", rt, new Vector2(850f, -56f), new Vector2(90f, 40f), "80", TMP_InputField.ContentType.DecimalNumber);
            row.UnloadLabel = FleetUi.Label("Unload label", rt, "Unload at", 20, FleetUi.Dim, new Vector2(326f, -56f), new Vector2(110f, 40f));
            row.Unload = SearchDropdown.Create("Unload target", rt, new Vector2(440f, -56f), new Vector2(360f, 40f));
            row.Min.onEndEdit.AddListener(_ => ApplyBand(fleet, row));
            row.Max.onEndEdit.AddListener(_ => ApplyBand(fleet, row));
            row.SendLabel = FleetUi.Label("Send label", rt, "Transport when Mass is above", 20, FleetUi.Dim, new Vector2(326f, -104f), new Vector2(290f, 40f));
            row.Send = FleetUi.MakeInput("Send at", rt, new Vector2(620f, -104f), new Vector2(110f, 40f), "100", TMP_InputField.ContentType.DecimalNumber);
            row.SendHint = FleetUi.Label("Send hint", rt, "", 20, FleetUi.Dim, new Vector2(740f, -104f), new Vector2(400f, 40f));
            row.Send.onEndEdit.AddListener(_ => ApplySend(fleet, row));
        }
        rows.Add(row);
        Refresh(fleet, row);
    }

    /// <summary>A line on the ship's notice board (why a Dock order can't be given).</summary>
    static void Announce(string message)
    {
        if (Pilot.Ship != null && Pilot.Ship.Assembly != null) Pilot.Ship.Assembly.Announce(message);
        UnityEngine.Debug.Log("[Stardust] " + message);
    }

    static float Parse(string text, float fallback) => float.TryParse(text, NumberStyles.Float, Culture, out float f) ? f : fallback;

    void ApplyBand(FleetManager fleet, Row row)
    {
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null || r.Order.Kind != OrderKind.Follow) return;
        r.Order.SetBand(Parse(row.Min.text, r.Order.MinFollow), Parse(row.Max.text, r.Order.MaxFollow));
        fleet.MarkDirty();
        Refresh(fleet, row);
    }

    /// <summary>"Transport when Mass is above": the number typed is kept between 1 and the bays' load (empty: back to the default).</summary>
    void ApplySend(FleetManager fleet, Row row)
    {
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null || r.Order.Kind != OrderKind.HarvestNearestAsteroids) return;
        float load = TransportPlanner.TotalLoad(r.Design.Parts);
        if (!(load > 0f)) return;
        float typed = string.IsNullOrWhiteSpace(row.Send.text) ? 0f : Parse(row.Send.text, 0f);
        r.Order.SetTransportAbove(typed > 0f ? TransportPlanner.Threshold(typed, load) : 0f);
        fleet.MarkDirty();
        Refresh(fleet, row);
    }

    /// <summary>The Harvest row has a third line for the threshold only while the vessel has a built Transport bay; the row grows to hold it.</summary>
    static void ShowSend(Row row, bool on)
    {
        row.SendShown = on;
        row.SendLabel.gameObject.SetActive(on); row.Send.gameObject.SetActive(on); row.SendHint.gameObject.SetActive(on);
        float height = on ? 152f : 104f;
        ((RectTransform)row.Root.transform).sizeDelta = new Vector2(0f, height);
        row.Root.GetComponent<LayoutElement>().preferredHeight = height;
    }

    /// <summary>Sets what a row shows and what its dropdowns offer, from the roster.</summary>
    void Refresh(FleetManager fleet, Row row)
    {
        if (!row.Name.isFocused) row.Name.SetTextWithoutNotify(fleet.Roster.NameOf(row.Id));
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null || row.Order == null) return;
        if (row.Marker != null) row.Marker.SetIsOnWithoutNotify(r.ShowMarker);
        if (row.Autopilot != null) row.Autopilot.SetIsOnWithoutNotify(r.Autopilot);
        if (row.Pending == r.Order.Kind) row.Pending = null; // given meanwhile (by its panel, a load...)
        OrderKind shown = row.Pending ?? r.Order.Kind;
        bool pending = row.Pending != null;
        var orderNames = new List<string>();
        foreach (OrderKind k in OrderInfo.All) orderNames.Add(OrderInfo.Name(k));
        row.Order.Set(orderNames, System.Array.IndexOf(OrderInfo.All, shown), index => ChooseOrder(fleet, row.Id, OrderInfo.All[index]));

        bool follow = shown == OrderKind.Follow, harvest = shown == OrderKind.HarvestNearestAsteroids, dock = shown == OrderKind.DockWith;
        row.Target.gameObject.SetActive(follow || dock);
        row.MinLabel.gameObject.SetActive(follow); row.MaxLabel.gameObject.SetActive(follow);
        row.Min.gameObject.SetActive(follow); row.Max.gameObject.SetActive(follow);
        if (dock)
        {
            List<int> dockIds = fleet.Roster.FollowChoices(r.Id);
            var dockNames = new List<string>();
            foreach (int i in dockIds) dockNames.Add(ShipLabel(fleet.Roster, i));
            row.Target.Set(dockNames, pending ? -1 : dockIds.IndexOf(r.Order.FollowTargetId), index =>
            {
                if (fleet.OrderDock(r, dockIds[index], out string why)) row.Pending = null; else Announce(why);
                Refresh(fleet, row);
            }, "...");
        }
        row.UnloadLabel.gameObject.SetActive(harvest); row.Unload.gameObject.SetActive(harvest);
        float bayLoad = harvest ? TransportPlanner.TotalLoad(r.Design.Parts) : 0f;
        ShowSend(row, bayLoad > 0f);
        if (bayLoad > 0f)
        {
            float at = TransportPlanner.Threshold(r.Order.TransportAbove, bayLoad);
            row.Send.placeholder.GetComponent<TMP_Text>().text = at.ToString("0.#", Culture);
            if (!row.Send.isFocused) row.Send.SetTextWithoutNotify(at.ToString("0.#", Culture));
            row.SendHint.text = $"1 to {bayLoad:0.#} (a launch carries up to {bayLoad:0.#})";
        }
        if (follow)
        {
            List<int> ids = fleet.Roster.FollowChoices(r.Id);
            var names = new List<string>();
            foreach (int i in ids) names.Add(ShipLabel(fleet.Roster, i));
            row.Target.Set(names, pending ? -1 : ids.IndexOf(r.Order.FollowTargetId), index =>
            {
                if (fleet.OrderFollow(r, ids[index], out string why)) row.Pending = null; else Announce(why);
                Refresh(fleet, row);
            }, "...");
            if (!row.Min.isFocused) row.Min.SetTextWithoutNotify(r.Order.MinFollow.ToString("0.#", Culture));
            if (!row.Max.isFocused) row.Max.SetTextWithoutNotify(r.Order.MaxFollow.ToString("0.#", Culture));
        }
        if (harvest)
        {
            var targets = new List<UnloadTarget> { UnloadTarget.None };
            foreach (int i in fleet.Roster.OtherVessels(r.Id)) targets.Add(UnloadTarget.Vessel(i));
            foreach (Station s in Station.All) if (s.Kind == StationKind.Trade) targets.Add(UnloadTarget.Station(s.StationName));
            var names = new List<string>();
            foreach (UnloadTarget t in targets) names.Add(t.Kind == UnloadKind.None ? "(nowhere yet)" : t.Kind == UnloadKind.Vessel ? ShipLabel(fleet.Roster, t.VesselId) : t.StationName);
            row.Unload.Set(names, pending ? -1 : targets.IndexOf(r.Order.Unload), index =>
            {
                if (row.Pending == OrderKind.HarvestNearestAsteroids) { fleet.OrderHarvest(r); row.Pending = null; } // the unload choice starts the harvest
                r.Order.SetUnload(targets[index]);
                fleet.MarkDirty();
                Refresh(fleet, row);
            }, "...");
        }
    }

    /// <summary>
    /// An order picked in a row's Order dropdown. Maintain Position is given at once (hold here). Follow, Dock With and Harvest wait: the row shows them with
    /// "..." in their target (or unload) dropdown, and the order is given only when one is picked, so the ship never sets off towards a default.
    /// </summary>
    void ChooseOrder(FleetManager fleet, int id, OrderKind kind)
    {
        VesselRecord r = fleet.Roster.Find(id);
        if (r == null) return;
        Row row = null;
        foreach (Row x in rows) if (x.Id == id) row = x;
        if (kind == OrderKind.MaintainPosition) { fleet.OrderMaintain(r); if (row != null) row.Pending = null; }
        else if (row != null) row.Pending = kind == r.Order.Kind ? (OrderKind?)null : kind;
        if (row != null) Refresh(fleet, row);
    }

    void UpdateStatus(FleetManager fleet, Row row)
    {
        Ship player = Pilot.Ship;
        string dockLine = fleet.DockLabel(row.Id);
        if (row.Undock != null && row.Undock.gameObject.activeSelf != (dockLine != null)) row.Undock.gameObject.SetActive(dockLine != null);
        if (row.Id == fleet.Roster.PilotedId)
        {
            VesselRecord pr = fleet.Roster.Find(row.Id);
            bool auto = pr != null && pr.Autopilot;
            if (row.Autopilot != null && row.Autopilot.isOn != auto) row.Autopilot.SetIsOnWithoutNotify(auto);
            string flying = auto && player != null ? "Autopilot: " + player.Status() : "You are flying this ship";
            row.Status.text = dockLine != null ? flying + ". " + dockLine : flying;
            row.Cargo.text = player != null ? CargoText(player.Storage) : "";
            return;
        }
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null) return;
        if (row.Pilot != null) row.Pilot.interactable = fleet.PilotRefusal(r.Id) == null;
        if (row.Send != null && r.Order.Kind == OrderKind.HarvestNearestAsteroids && row.SendShown != (TransportPlanner.TotalLoad(r.Design.Parts) > 0f)) Refresh(fleet, row); // a bay was built or taken off
        Ship v = fleet.LiveShip(r.Id);
        string status;
        if (v != null) status = v.Status();
        else if (fleet.IsCarried(r.Id)) status = "Jumping with you";
        else status = "Frozen (far away)";
        if (v == null && player != null && !fleet.IsCarried(r.Id))
            status += $", {(r.Position - WorldOrigin.ToGalactic(player.Body.position)).Length / 1000.0:0.0} km";
        row.Status.text = status;
        row.Cargo.text = CargoText(r);
    }

    /// <summary>A follow or unload target in a dropdown: Me, or a ship's name (the one the player flies says so).</summary>
    static string ShipLabel(FleetRoster roster, int id) => id == FleetRoster.Me ? "Me" : id == roster.PilotedId ? roster.NameOf(id) + " (piloting)" : roster.NameOf(id);

    static string CargoText(IMatterStore s) => $"Cargo {s.Used:0}/{s.Capacity:0}";

    /// <summary>A ship's own bays (not the network it may be docked into).</summary>
    static string CargoText(VesselRecord r)
    {
        NetworkBuild.OwnCargo(r.Design, r.Parts, out float used, out float capacity);
        return $"Cargo {used:0}/{capacity:0}";
    }

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        FleetManager fleet = FleetManager.Active;
        bool typing = IsTyping();
        if (aFleet != null && aFleet.WasPressedThisFrame() && !typing) SetOpen(!open);
        if (open && fleet != null)
        {
            if (fleet.Roster.Revision != builtRevision) RebuildRows(fleet);
            foreach (Row row in rows) UpdateStatus(fleet, row);
            UpdateStrip(fleet);
        }

        bool block = open && (typing || PointerOverMenu() || AnyDropdownOpen());
        if (block) blockedUntil = Time.unscaledTime + releaseDelay; // a little after, so Enter ending an edit isn't read by the game
        ShipControls.Blocked = open && Time.unscaledTime < blockedUntil;
    }

    bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    bool PointerOverMenu()
    {
        Mouse mouse = Mouse.current;
        return mouse != null && RectTransformUtility.RectangleContainsScreenPoint(panel, mouse.position.ReadValue(), null);
    }

    bool AnyDropdownOpen()
    {
        foreach (Row r in rows) if ((r.Order != null && r.Order.IsOpen) || (r.Target != null && r.Target.IsOpen) || (r.Unload != null && r.Unload.IsOpen)) return true;
        return manualTarget != null && manualTarget.IsOpen;
    }

    void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        if (on) builtRevision = -1;
        else { ShipControls.Blocked = false; blockedUntil = 0f; }
    }
}
