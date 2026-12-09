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
        public Toggle Marker;
        public Button Pilot;
    }

    ShipControls actions;
    InputAction aFleet;
    GameObject root;
    RectTransform panel, content;
    readonly List<Row> rows = new List<Row>();
    int builtRevision = -1;
    bool open;
    float blockedUntil;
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

        panel = FleetUi.Rect("Panel", root.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -90f), new Vector2(1180f, 760f), new Vector2(1f, 1f));
        FleetUi.Box(panel, FleetUi.PanelColor, true);
        FleetUi.Box(FleetUi.Rect("Accent line", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f)), FleetUi.Accent, false);
        FleetUi.Label("Title", panel, "FLEET", 30, Color.white, new Vector2(24f, -12f), new Vector2(300f, 40f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        FleetUi.Label("Hint", panel, "U closes   Click a name to rename   Pilot flies a ship   Marker shows it on the HUD", 20, FleetUi.Dim, new Vector2(240f, -12f), new Vector2(900f, 40f));

        RectTransform view = FleetUi.At("List", panel, new Vector2(12f, -64f), new Vector2(1156f, 684f));
        view.gameObject.AddComponent<RectMask2D>();
        content = FleetUi.Rect("Content", view, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f; layout.childControlWidth = true; layout.childControlHeight = false; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        FleetUi.Box(view, new Color(0f, 0f, 0f, 0.01f), true); // lets the wheel scroll over the gaps too
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content; scroll.horizontal = false; scroll.scrollSensitivity = 40f;
        panel.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ rows

    void RebuildRows(FleetManager fleet)
    {
        foreach (Row r in rows) Destroy(r.Root);
        rows.Clear();
        MakeRow(fleet, fleet.Roster.PilotedId);
        foreach (VesselRecord v in fleet.Roster.Vessels) MakeRow(fleet, v.Id);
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
        row.Status = FleetUi.Label("Status", rt, "", 22, Color.white, new Vector2(326f, -8f), new Vector2(620f, 40f));
        row.Cargo = FleetUi.Label("Cargo", rt, "", 20, FleetUi.Dim, new Vector2(950f, -8f), new Vector2(196f, 40f), TextAlignmentOptions.MidlineRight);
        if (id != fleet.Roster.PilotedId)
        {
            row.Marker = FleetUi.MakeToggle("Marker", rt, "Marker", new Vector2(944f, -56f), new Vector2(112f, 40f));
            row.Marker.onValueChanged.AddListener(on => { VesselRecord mr = fleet.Roster.Find(id); if (mr != null) fleet.SetMarker(mr, on); });
            row.Pilot = FleetUi.MakeButton("Pilot", rt, "Pilot", new Vector2(1062f, -56f), new Vector2(84f, 40f), out _);
            row.Pilot.onClick.AddListener(() => { if (!fleet.RequestPilot(id, out string why)) UnityEngine.Debug.Log("[Stardust] " + why); });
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
        }
        rows.Add(row);
        Refresh(fleet, row);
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

    /// <summary>Sets what a row shows and what its dropdowns offer, from the roster.</summary>
    void Refresh(FleetManager fleet, Row row)
    {
        if (!row.Name.isFocused) row.Name.SetTextWithoutNotify(fleet.Roster.NameOf(row.Id));
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null || row.Order == null) return;
        row.Marker.SetIsOnWithoutNotify(r.ShowMarker);
        var orderNames = new List<string>();
        foreach (OrderKind k in OrderInfo.All) orderNames.Add(OrderInfo.Name(k));
        row.Order.Set(orderNames, System.Array.IndexOf(OrderInfo.All, r.Order.Kind), index => ChooseOrder(fleet, row.Id, OrderInfo.All[index]));

        bool follow = r.Order.Kind == OrderKind.Follow, harvest = r.Order.Kind == OrderKind.HarvestNearestAsteroids;
        row.Target.gameObject.SetActive(follow);
        row.MinLabel.gameObject.SetActive(follow); row.MaxLabel.gameObject.SetActive(follow);
        row.Min.gameObject.SetActive(follow); row.Max.gameObject.SetActive(follow);
        row.UnloadLabel.gameObject.SetActive(harvest); row.Unload.gameObject.SetActive(harvest);
        if (follow)
        {
            List<int> ids = fleet.Roster.FollowChoices(r.Id);
            var names = new List<string>();
            foreach (int i in ids) names.Add(ShipLabel(fleet.Roster, i));
            row.Target.Set(names, ids.IndexOf(r.Order.FollowTargetId), index => { fleet.OrderFollow(r, ids[index], out _); Refresh(fleet, row); });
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
            row.Unload.Set(names, targets.IndexOf(r.Order.Unload), index => { r.Order.SetUnload(targets[index]); fleet.MarkDirty(); Refresh(fleet, row); });
        }
    }

    void ChooseOrder(FleetManager fleet, int id, OrderKind kind)
    {
        VesselRecord r = fleet.Roster.Find(id);
        if (r == null) return;
        if (kind == OrderKind.MaintainPosition) fleet.OrderMaintain(r);
        else if (kind == OrderKind.HarvestNearestAsteroids) fleet.OrderHarvest(r);
        else
        {
            List<int> choices = fleet.Roster.FollowChoices(id);
            int target = choices.Contains(r.Order.FollowTargetId) && r.Order.Kind == OrderKind.Follow ? r.Order.FollowTargetId : choices.Count > 0 ? choices[0] : -1;
            if (target >= 0) fleet.OrderFollow(r, target, out _);
        }
        foreach (Row row in rows) if (row.Id == id) Refresh(fleet, row);
    }

    void UpdateStatus(FleetManager fleet, Row row)
    {
        PlayerShip player = PlayerShip.Active;
        if (row.Id == fleet.Roster.PilotedId)
        {
            row.Status.text = "You are flying this ship";
            row.Cargo.text = player != null ? CargoText(player.State.Storage) : "";
            return;
        }
        VesselRecord r = fleet.Roster.Find(row.Id);
        if (r == null) return;
        if (row.Pilot != null) row.Pilot.interactable = fleet.PilotRefusal(r.Id) == null;
        FleetVessel v = fleet.LiveVessel(r.Id);
        string status;
        if (v != null) status = v.Status();
        else if (fleet.IsCarried(r.Id)) status = "Jumping with you";
        else status = "Frozen (far away)";
        if (v == null && player != null && !fleet.IsCarried(r.Id))
            status += $", {(r.Position - WorldOrigin.ToGalactic(player.Body.position)).Length / 1000.0:0.0} km";
        row.Status.text = status;
        row.Cargo.text = CargoText(r.Cargo);
    }

    /// <summary>A follow or unload target in a dropdown: Me, or a ship's name (the one the player flies says so).</summary>
    static string ShipLabel(FleetRoster roster, int id) => id == FleetRoster.Me ? "Me" : id == roster.PilotedId ? roster.NameOf(id) + " (piloting)" : roster.NameOf(id);

    static string CargoText(ShipStorage s) => $"Cargo {s.Used:0}/{s.Capacity:0}";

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
        return false;
    }

    void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        if (on) builtRevision = -1;
        else { ShipControls.Blocked = false; blockedUntil = 0f; }
    }
}
