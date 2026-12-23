using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu's Groups tab. Two kinds of group: ships docked together (they form a group by themselves and fly as one, steered by their
/// lead, the root DockGroups picks), and groups the player makes (FleetGroups, saved). Pick one on the left; the right shows its ships and
/// gives one order to all of them. A made group: Hold position, Follow (the lead follows the target, the rest follow the lead), Harvest (each,
/// unloading at one place) or Dock with. A docked group: the order goes to its lead, which flies the rest; Sharing switches the power and
/// storage flow through every arm of the group; Undock all parts it.
/// </summary>
public partial class FleetMenu
{
    const int GroupListRows = 10, MemberRows = 10;
    const float ListWidth = 380f, DetailX = 404f, DetailWidth = PageWidth - DetailX - 12f, MemberWidth = 508f, GroupOrderX = 540f, GroupOrderWidth = DetailWidth - GroupOrderX - 16f;

    sealed class ListedGroup
    {
        public bool Docked;
        public int MadeId;          // a made group's id
        public List<int> Members = new List<int>(); // the lead first
        public string Key => Docked ? "d" + Members[0] : "m" + MadeId;
    }

    sealed class GroupRow
    {
        public Button Button;
        public Image Back;
        public TMP_Text Name, Sub;
        public string Key;
    }

    sealed class MemberRow
    {
        public GameObject Root;
        public TMP_Text Name, Order, Status;
        public Button Lead, Remove;
        public int Id;
    }

    readonly List<ListedGroup> groupsListed = new List<ListedGroup>();
    readonly List<GroupRow> groupRows = new List<GroupRow>();
    readonly List<MemberRow> memberRows = new List<MemberRow>();
    readonly List<int> dockScratch = new List<int>();
    readonly HashSet<int> seenDocked = new HashSet<int>();
    string groupKey;
    ListedGroup shownGroup;

    RectTransform detail, madeTools, dockedTools;
    TMP_Text detailEmpty, groupKindLine, groupTotals, groupNameLabel, groupOrderHint, groupWhy, groupGoLabel, groupTargetLabel, sharingLabel, markersLabel;
    TMP_InputField groupName;
    readonly Button[] groupOrderButtons = new Button[5];
    SearchDropdown groupTarget, groupAdd;
    Button groupGo;
    OrderKind groupKind = OrderKind.MaintainPosition;
    int groupTargetId = -1;
    UnloadTarget groupUnload = UnloadTarget.None;
    readonly List<int> targetIds = new List<int>();
    readonly List<UnloadTarget> unloadChoices = new List<UnloadTarget>();
    readonly List<string> choiceNames = new List<string>();
    readonly List<int> addIds = new List<int>();
    string groupChoicesShown = "", addShown = "";
    float groupsSlowAt;
    int groupsRevision = -1;

    int GroupCount(FleetManager fleet)
    {
        if (Time.unscaledTime >= groupsSlowAt || groupsListed.Count == 0) ListGroups(fleet);
        return groupsListed.Count;
    }

    bool GroupDropdownOpen() => (groupTarget != null && groupTarget.IsOpen) || (groupAdd != null && groupAdd.IsOpen);

    void CloseGroupDropdowns() { groupTarget?.Close(); groupAdd?.Close(); }

    // ------------------------------------------------------------------ building

    void BuildGroups()
    {
        RectTransform page = groupsPage;
        SectionAt("List back", page, new Vector2(8f, -Top + 10f), new Vector2(ListWidth + 8f, PanelHeight - Top - 6f));
        Title(page, "GROUPS", 24f, Top);
        for (int i = 0; i < GroupListRows; i++)
        {
            var row = new GroupRow();
            row.Button = Btn("Group " + i, page, "", new Vector2(12f, -Top - 32f - i * 60f), new Vector2(ListWidth, 56f), out TMP_Text unused, 18f);
            unused.text = "";
            row.Back = (Image)row.Button.targetGraphic;
            row.Name = FleetUi.Label("Name", row.Button.transform, "", 20, Color.white, new Vector2(14f, -4f), new Vector2(ListWidth - 28f, 28f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            row.Sub = FleetUi.Label("Sub", row.Button.transform, "", 15, FleetUi.Dim, new Vector2(14f, -30f), new Vector2(ListWidth - 28f, 22f));
            row.Name.raycastTarget = false; row.Sub.raycastTarget = false;
            row.Button.onClick.AddListener(() => { groupKey = row.Key; shownGroup = null; });
            groupRows.Add(row);
        }
        Button create = Btn("New group", page, "+ New group", new Vector2(12f, -(PanelHeight - 68f)), new Vector2(ListWidth, 52f), out TMP_Text createLabel, 20f);
        createLabel.alignment = TextAlignmentOptions.Center;
        create.onClick.AddListener(() =>
        {
            FleetManager fleet = FleetManager.Active;
            if (fleet == null) return;
            FleetGroup g = fleet.Roster.Groups.Create();
            fleet.MarkDirty();
            groupKey = "m" + g.Id;
            shownGroup = null;
        });

        detail = FleetUi.At("Group detail", page, new Vector2(DetailX, -Top), new Vector2(DetailWidth, PanelHeight - Top - 16f));
        SectionBack(detail);
        detailEmpty = Para("Empty", page, "Pick a group on the left, or make one with + New group.\n\nShips docked together form a group by themselves.",
            20, FleetUi.Dim, new Vector2(DetailX + 24f, -Top - 24f), new Vector2(DetailWidth - 48f, 120f));

        groupName = Field("Group name", detail, new Vector2(16f, -16f), new Vector2(420f, 46f), "Group name", TMP_InputField.ContentType.Standard, 26);
        groupName.characterLimit = FleetGroups.MaxNameLength;
        groupName.onEndEdit.AddListener(text =>
        {
            FleetManager fleet = FleetManager.Active;
            FleetGroup g = fleet != null && shownGroup != null && !shownGroup.Docked ? fleet.Roster.Groups.Find(shownGroup.MadeId) : null;
            if (g == null) return;
            groupName.SetTextWithoutNotify(fleet.Roster.Groups.Rename(g, text));
            fleet.MarkDirty();
        });
        groupNameLabel = FleetUi.Label("Docked name", detail, "", 26, Color.white, new Vector2(16f, -16f), new Vector2(560f, 46f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        groupKindLine = FleetUi.Label("Kind", detail, "", 17, FleetUi.Dim, new Vector2(452f, -16f), new Vector2(DetailWidth - 468f, 46f), TextAlignmentOptions.MidlineRight);
        groupTotals = FleetUi.Label("Totals", detail, "", 18, new Color(0.79f, 0.84f, 0.87f), new Vector2(16f, -68f), new Vector2(DetailWidth - 32f, 26f));

        Title(detail, "SHIPS", 16f, 104f);
        for (int i = 0; i < MemberRows; i++)
        {
            float y = -132f - i * 42f;
            RectTransform rt = FleetUi.At("Member " + i, detail, new Vector2(16f, y), new Vector2(MemberWidth, 40f));
            FleetUi.Box(FleetUi.Rect("Line", rt, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), new Vector2(0.5f, 0f)), RowLine, false);
            var row = new MemberRow { Root = rt.gameObject };
            row.Name = FleetUi.Label("Name", rt, "", 18, Color.white, new Vector2(4f, 0f), new Vector2(190f, 40f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            row.Order = FleetUi.Label("Order", rt, "", 16, FleetUi.Dim, new Vector2(196f, 0f), new Vector2(110f, 40f));
            row.Status = FleetUi.Label("Status", rt, "", 15, FleetUi.Dim, new Vector2(306f, 0f), new Vector2(112f, 40f));
            row.Status.overflowMode = TextOverflowModes.Ellipsis;
            row.Lead = Btn("Lead", rt, "Lead", new Vector2(MemberWidth - 88f, -4f), new Vector2(54f, 32f), out TMP_Text leadLabel, 15f);
            leadLabel.alignment = TextAlignmentOptions.Center;
            row.Remove = Btn("Remove", rt, "X", new Vector2(MemberWidth - 30f, -4f), new Vector2(30f, 32f), out TMP_Text removeLabel, 15f);
            removeLabel.alignment = TextAlignmentOptions.Center;
            row.Lead.onClick.AddListener(() => EditMade((groups, g) => groups.MakeLead(g, row.Id)));
            row.Remove.onClick.AddListener(() => EditMade((groups, g) => groups.Remove(g, row.Id)));
            memberRows.Add(row);
        }

        float toolsY = -(PanelHeight - Top - 16f - 150f);
        madeTools = FleetUi.At("Made tools", detail, new Vector2(16f, toolsY), new Vector2(MemberWidth, 134f));
        FleetUi.Label("Add label", madeTools, "Add a ship", 17, FleetUi.Dim, new Vector2(0f, 0f), new Vector2(MemberWidth, 24f));
        groupAdd = SearchDropdown.Create("Add ship", madeTools, new Vector2(0f, -26f), new Vector2(MemberWidth, 40f), true);
        Button markers = Btn("Markers", madeTools, "Markers on", new Vector2(0f, -80f), new Vector2(MemberWidth / 2f - 4f, 46f), out markersLabel, 18f);
        markersLabel.alignment = TextAlignmentOptions.Center;
        markers.onClick.AddListener(ToggleGroupMarkers);
        Button breakUp = Btn("Break up", madeTools, "Break up group", new Vector2(MemberWidth / 2f + 4f, -80f), new Vector2(MemberWidth / 2f - 4f, 46f), out TMP_Text breakLabel, 18f);
        breakLabel.alignment = TextAlignmentOptions.Center;
        breakUp.onClick.AddListener(() => EditMade((groups, g) => { groups.Delete(g); groupKey = null; }));

        dockedTools = FleetUi.At("Docked tools", detail, new Vector2(16f, toolsY), new Vector2(MemberWidth, 134f));
        Para("Sharing note", dockedTools, "Sharing lets power and storage flow between the docked ships through their arms.", 16, FleetUi.Dim,
            new Vector2(0f, 0f), new Vector2(MemberWidth, 50f));
        float third = (MemberWidth - 12f) / 3f;
        Button sharing = Btn("Sharing", dockedTools, "Sharing", new Vector2(0f, -80f), new Vector2(third, 46f), out sharingLabel, 18f);
        sharingLabel.alignment = TextAlignmentOptions.Center;
        sharing.onClick.AddListener(ToggleSharing);
        Button undock = Btn("Undock all", dockedTools, "Undock all", new Vector2(third + 6f, -80f), new Vector2(third, 46f), out TMP_Text undockLabel, 18f);
        undockLabel.alignment = TextAlignmentOptions.Center;
        undock.onClick.AddListener(UndockAll);
        Button pilotLead = Btn("Pilot lead", dockedTools, "Pilot the lead", new Vector2(2f * third + 12f, -80f), new Vector2(third, 46f), out TMP_Text pilotLabel, 18f);
        pilotLabel.alignment = TextAlignmentOptions.Center;
        pilotLead.onClick.AddListener(() =>
        {
            FleetManager fleet = FleetManager.Active;
            if (fleet != null && shownGroup != null && !fleet.RequestPilot(shownGroup.Members[0], out string why) && why != null) Announce(why);
        });

        // The order, on the right.
        RectTransform orders = FleetUi.At("Group orders", detail, new Vector2(GroupOrderX, -104f), new Vector2(GroupOrderWidth, PanelHeight - Top - 140f));
        Title(orders, "GROUP ORDER", 0f, 0f);
        for (int i = 0; i < OrderInfo.All.Length; i++)
        {
            OrderKind kind = OrderInfo.All[i];
            float cell = (GroupOrderWidth + 4f) / 3f; // three to a row: five orders fit in two rows
            var at = new Vector2((i % 3) * cell, -30f - (i / 3) * 48f);
            groupOrderButtons[i] = Btn("Group " + kind, orders, ShortName(kind), at, new Vector2(cell - 4f, 42f), out TMP_Text label, 17f);
            label.alignment = TextAlignmentOptions.Center;
            groupOrderButtons[i].onClick.AddListener(() => { groupKind = kind; groupChoicesShown = ""; groupWhy.text = ""; });
        }
        groupTargetLabel = FleetUi.Label("Target label", orders, "", 17, FleetUi.Dim, new Vector2(0f, -134f), new Vector2(GroupOrderWidth, 24f));
        groupTarget = SearchDropdown.Create("Group target", orders, new Vector2(0f, -160f), new Vector2(GroupOrderWidth, 40f));
        groupGo = Btn("Give order", orders, "Order the group", new Vector2(0f, -214f), new Vector2(GroupOrderWidth, 50f), out groupGoLabel, 20f);
        groupGoLabel.alignment = TextAlignmentOptions.Center;
        groupGo.onClick.AddListener(GiveGroupOrder);
        groupOrderHint = Para("Order hint", orders, "", 17, FleetUi.Dim, new Vector2(0f, -276f), new Vector2(GroupOrderWidth, 140f));
        groupWhy = Para("Why", orders, "", 17, Warm, new Vector2(0f, -420f), new Vector2(GroupOrderWidth, 120f));
    }

    // ------------------------------------------------------------------ the list

    /// <summary>The docked groups (every ship docked to another, the lead first), then the made ones.</summary>
    void ListGroups(FleetManager fleet)
    {
        groupsSlowAt = Time.unscaledTime + 0.25f;
        groupsRevision = fleet.Roster.Groups.Revision;
        groupsListed.Clear();
        seenDocked.Clear();
        DockGroups docks = DockGroups.Active;
        if (docks != null)
        {
            void Docked(int id)
            {
                if (seenDocked.Contains(id) || !docks.IsDocked(id)) return;
                docks.GroupOf(id, dockScratch);
                var g = new ListedGroup { Docked = true };
                int root = DockGraph.ChooseRoot(dockScratch, fleet.Roster.PilotedId);
                g.Members.Add(root);
                foreach (int m in dockScratch) { seenDocked.Add(m); if (m != root) g.Members.Add(m); }
                groupsListed.Add(g);
            }
            Docked(fleet.Roster.PilotedId);
            foreach (VesselRecord v in fleet.Roster.Vessels) Docked(v.Id);
        }
        foreach (FleetGroup made in fleet.Roster.Groups.All)
        {
            var g = new ListedGroup { MadeId = made.Id };
            foreach (int id in made.Members) if (fleet.Roster.Exists(id)) g.Members.Add(id);
            if (g.Members.Count == 0) g.Members.Add(0); // an empty group still lists (its key needs no member)
            groupsListed.Add(g);
        }
    }

    ListedGroup FindListed(string key)
    {
        if (key == null) return null;
        foreach (ListedGroup g in groupsListed) if (g.Key == key) return g;
        return null;
    }

    string GroupTitle(FleetManager fleet, ListedGroup g)
    {
        if (!g.Docked) return fleet.Roster.Groups.Find(g.MadeId)?.Name ?? "Group";
        return fleet.NameOf(g.Members[0]) + (g.Members.Count > 1 ? $" + {g.Members.Count - 1}" : "");
    }

    static int RealCount(ListedGroup g) => g.Docked ? g.Members.Count : g.Members.Count == 1 && g.Members[0] == 0 ? 0 : g.Members.Count;

    // ------------------------------------------------------------------ every frame

    void UpdateGroups(FleetManager fleet, Ship player)
    {
        if (Time.unscaledTime >= groupsSlowAt || fleet.Roster.Groups.Revision != groupsRevision) ListGroups(fleet);
        if (FindListed(groupKey) == null) groupKey = groupsListed.Count > 0 ? groupsListed[0].Key : null;
        ListedGroup g = FindListed(groupKey);

        for (int i = 0; i < groupRows.Count; i++)
        {
            GroupRow row = groupRows[i];
            bool shown = i < groupsListed.Count;
            if (row.Button.gameObject.activeSelf != shown) row.Button.gameObject.SetActive(shown);
            if (!shown) continue;
            ListedGroup lg = groupsListed[i];
            row.Key = lg.Key;
            Set(row.Name, GroupTitle(fleet, lg));
            int count = RealCount(lg);
            Set(row.Sub, (lg.Docked ? "Docked, flies as one" : "Made by you") + $"  ·  {count} ship{(count == 1 ? "" : "s")}");
            Picked(row.Button, lg.Key == groupKey);
        }

        bool any = g != null;
        detail.gameObject.SetActive(any);
        detailEmpty.gameObject.SetActive(!any);
        if (!any) { shownGroup = null; return; }
        if (shownGroup == null || shownGroup.Key != g.Key)
        {
            groupWhy.text = "";
            groupTargetId = -1;
            groupUnload = UnloadTarget.None;
            groupChoicesShown = "";
            addShown = "";
            if (!g.Docked) groupName.SetTextWithoutNotify(GroupTitle(fleet, g));
        }
        shownGroup = g;
        int real = RealCount(g);

        groupName.gameObject.SetActive(!g.Docked);
        groupNameLabel.gameObject.SetActive(g.Docked);
        if (g.Docked) Set(groupNameLabel, GroupTitle(fleet, g));
        Set(groupKindLine, g.Docked ? "Docked together: the lead flies them all" : "Made by you: each ship flies itself");
        madeTools.gameObject.SetActive(!g.Docked);
        dockedTools.gameObject.SetActive(g.Docked);

        // Members and totals.
        float used = 0f, capacity = 0f;
        for (int i = 0; i < memberRows.Count; i++)
        {
            MemberRow row = memberRows[i];
            bool shown = i < real;
            if (row.Root.activeSelf != shown) row.Root.SetActive(shown);
            if (!shown) continue;
            int id = g.Members[i];
            row.Id = id;
            VesselRecord r = fleet.Roster.Find(id);
            string name = fleet.NameOf(id);
            if (id == fleet.Roster.PilotedId) name += " <size=70%><color=#80E3FF>YOU</color></size>";
            if (i == 0) name += " <size=70%><color=#FFB873>LEAD</color></size>";
            Set(row.Name, name);
            if (r != null)
            {
                bool manual = id == fleet.Roster.PilotedId && !r.Autopilot;
                ChipColours(r.Order.Kind, out Color _, out Color text);
                row.Order.color = manual ? FleetUi.Dim : text;
                Set(row.Order, manual ? "You fly" : g.Docked && i > 0 ? "Carried" : ShortName(r.Order.Kind));
            }
            Set(row.Status, DistanceOf(fleet, id, player));
            row.Lead.gameObject.SetActive(!g.Docked && i > 0);
            row.Remove.gameObject.SetActive(!g.Docked);
            CargoOf(fleet, id, player, out float u, out float c);
            used += u; capacity += c;
        }
        Set(groupTotals, real == 0 ? "No ships yet: add some below."
            : $"{real} ship{(real == 1 ? "" : "s")}  ·  cargo {used:0}/{capacity:0}" + (real > MemberRows ? $"  ·  {real - MemberRows} more not shown" : ""));

        if (g.Docked) UpdateDockedTools(fleet, g); else UpdateMadeTools(fleet, g);
        UpdateGroupOrder(fleet, g, real);
    }

    void UpdateMadeTools(FleetManager fleet, ListedGroup g)
    {
        addIds.Clear();
        var names = new List<string>();
        void Offer(int id, string name) { if (!g.Members.Contains(id)) { addIds.Add(id); names.Add(name); } }
        if (fleet.Roster.Piloted != null) Offer(fleet.Roster.PilotedId, fleet.NameOf(fleet.Roster.PilotedId) + " (you)");
        foreach (VesselRecord v in fleet.Roster.Vessels) if (fleet.Roster.Resolve(v.Id) != fleet.Roster.PilotedId) Offer(v.Id, v.Name);
        for (int i = 0; i < addIds.Count; i++)
        {
            FleetGroup other = fleet.Roster.Groups.Of(addIds[i]);
            if (other != null) names[i] += $"  (in {other.Name})";
        }
        string key = g.Key + "|" + string.Join("|", names);
        if (key != addShown && !groupAdd.IsOpen)
        {
            addShown = key;
            groupAdd.Set(names, -1, index => { int id = addIds[index]; EditMade((groups, made) => groups.Add(made, id)); addShown = ""; },
                addIds.Count > 0 ? "Choose a ship..." : "Every ship is in this group");
        }
        bool anyShown = false;
        for (int i = 0; i < RealCount(g); i++) { VesselRecord r = fleet.Roster.Find(g.Members[i]); if (r != null && r.ShowMarker) anyShown = true; }
        Set(markersLabel, anyShown ? "Markers off" : "Markers on");
    }

    void UpdateDockedTools(FleetManager fleet, ListedGroup g)
    {
        SharingState(fleet, g, out int on, out int arms);
        Set(sharingLabel, arms == 0 ? "Sharing" : on == arms ? "Sharing: on" : on == 0 ? "Sharing: off" : $"Sharing: {on}/{arms}");
    }

    /// <summary>A made group's edit (from a button), saved.</summary>
    void EditMade(System.Action<FleetGroups, FleetGroup> edit)
    {
        FleetManager fleet = FleetManager.Active;
        FleetGroup g = fleet != null && shownGroup != null && !shownGroup.Docked ? fleet.Roster.Groups.Find(shownGroup.MadeId) : null;
        if (g == null) return;
        edit(fleet.Roster.Groups, g);
        fleet.MarkDirty();
        groupsSlowAt = 0f;
        shownGroup = null;
    }

    void ToggleGroupMarkers()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || shownGroup == null) return;
        bool anyShown = false;
        foreach (int id in shownGroup.Members) { VesselRecord r = fleet.Roster.Find(id); if (r != null && r.ShowMarker) anyShown = true; }
        foreach (int id in shownGroup.Members)
        {
            VesselRecord r = fleet.Roster.Find(id);
            if (r != null && id != fleet.Roster.PilotedId) fleet.SetMarker(r, !anyShown);
        }
    }

    // ------------------------------------------------------------------ docked groups

    Ship ShipOf(FleetManager fleet, int id) => fleet.LaunchShip(id);

    /// <summary>How many of the group's linked arms let power and storage through, of how many.</summary>
    void SharingState(FleetManager fleet, ListedGroup g, out int on, out int arms)
    {
        on = 0; arms = 0;
        DockGroups docks = DockGroups.Active;
        if (docks == null) return;
        foreach (DockLink link in docks.Graph.Links)
        {
            if (!g.Members.Contains(link.ShipA)) continue;
            Count(link.ShipA, link.CellA, ref on, ref arms);
            Count(link.ShipB, link.CellB, ref on, ref arms);
        }

        void Count(int id, Int3 cell, ref int onCount, ref int all)
        {
            Ship s = ShipOf(fleet, id);
            ShipPart arm = s != null && s.Assembly != null ? s.Assembly.Design.PartAt(cell) : null;
            if (arm == null) return;
            all++;
            if (docks.GetCrossfeed(s, arm)) onCount++;
        }
    }

    void ToggleSharing()
    {
        FleetManager fleet = FleetManager.Active;
        DockGroups docks = DockGroups.Active;
        if (fleet == null || docks == null || shownGroup == null || !shownGroup.Docked) return;
        SharingState(fleet, shownGroup, out int on, out int arms);
        bool want = on < arms; // anything off: switch all on; all on: switch all off
        foreach (DockLink link in docks.Graph.Links)
        {
            if (!shownGroup.Members.Contains(link.ShipA)) continue;
            Switch(link.ShipA, link.CellA);
            Switch(link.ShipB, link.CellB);
        }
        Announce(want ? "Docked ships share power and storage" : "Docked ships keep their own power and storage");

        void Switch(int id, Int3 cell)
        {
            Ship s = ShipOf(fleet, id);
            ShipPart arm = s != null && s.Assembly != null ? s.Assembly.Design.PartAt(cell) : null;
            if (arm != null) docks.SetCrossfeed(s, arm, want);
        }
    }

    void UndockAll()
    {
        DockGroups docks = DockGroups.Active;
        if (docks == null || shownGroup == null || !shownGroup.Docked) return;
        foreach (int id in new List<int>(shownGroup.Members)) docks.Undock(id);
        groupsSlowAt = 0f;
        groupKey = null;
    }

    // ------------------------------------------------------------------ the order

    void UpdateGroupOrder(FleetManager fleet, ListedGroup g, int real)
    {
        for (int i = 0; i < groupOrderButtons.Length; i++)
            Picked(groupOrderButtons[i], OrderInfo.All[i] == groupKind);

        bool needsTarget = groupKind == OrderKind.Follow || groupKind == OrderKind.DockWith || groupKind == OrderKind.FetchForGrinder;
        bool needsUnload = groupKind == OrderKind.HarvestNearestAsteroids;
        groupTargetLabel.gameObject.SetActive(needsTarget || needsUnload);
        groupTarget.gameObject.SetActive(needsTarget || needsUnload);
        Set(groupTargetLabel, groupKind == OrderKind.Follow ? "The lead follows" : groupKind == OrderKind.DockWith ? "Dock with" : groupKind == OrderKind.FetchForGrinder ? "Fetch asteroids for" : "Unload at");

        // The choices: ships outside the group (and, to unload, the Celestial Engine and the Trade stations).
        targetIds.Clear(); unloadChoices.Clear(); choiceNames.Clear();
        if (needsTarget || needsUnload)
        {
            void Offer(int id, string name)
            {
                if (g.Members.Contains(id)) return;
                if (groupKind == OrderKind.FetchForGrinder && !fleet.HasGrinder(id)) return; // only ships with a grinder (or docked with one)
                targetIds.Add(id); unloadChoices.Add(UnloadTarget.Vessel(id)); choiceNames.Add(name);
            }
            if (fleet.Roster.Piloted != null) Offer(fleet.Roster.PilotedId, fleet.NameOf(fleet.Roster.PilotedId) + " (you)");
            foreach (VesselRecord v in fleet.Roster.Vessels) if (fleet.Roster.Resolve(v.Id) != fleet.Roster.PilotedId) Offer(v.Id, v.Name);
            if (needsUnload)
            {
                TransportTargets.AddPlaces(fleet.PlaceOf(real > 0 ? g.Members[0] : fleet.Roster.PilotedId), unloadChoices, choiceNames);
                targetIds.Clear(); // the places moved the ships down the list
                foreach (UnloadTarget t in unloadChoices) targetIds.Add(t.Kind == UnloadKind.Vessel ? t.VesselId : -1);
            }
        }
        int selected = needsUnload ? unloadChoices.IndexOf(groupUnload) : targetIds.IndexOf(groupTargetId);
        if (selected < 0) { groupTargetId = -1; groupUnload = UnloadTarget.None; }
        string key = groupKind + "|" + string.Join("|", choiceNames) + "#" + selected;
        if ((needsTarget || needsUnload) && key != groupChoicesShown && !groupTarget.IsOpen)
        {
            groupChoicesShown = key;
            groupTarget.Set(new List<string>(choiceNames), selected, index =>
            {
                if (groupKind == OrderKind.HarvestNearestAsteroids) groupUnload = unloadChoices[index]; else groupTargetId = targetIds[index];
                groupChoicesShown = "";
            }, choiceNames.Count > 0 ? "Choose..." : "No ship outside the group");
        }

        bool ready = real > 0 && (!needsTarget || groupTargetId >= 0) && (!needsUnload || groupUnload.Kind != UnloadKind.None);
        groupGo.interactable = ready;
        Set(groupGoLabel, g.Docked ? $"Order {fleet.NameOf(g.Members[0])}" : $"Order all {real}");

        string lead = real > 0 ? fleet.NameOf(g.Members[0]) : "the lead";
        string hint;
        if (g.Docked)
            hint = groupKind switch
            {
                OrderKind.Follow => $"{lead} flies the docked ships after the ship you choose. Every other ship rides along.",
                OrderKind.HarvestNearestAsteroids => $"{lead} flies the docked ships to the nearest rocks; every drill and grinder in the group works, and full bays unload where you choose.",
                OrderKind.DockWith => $"{lead} brings the whole group to dock with the ship you choose (it needs a free arm).",
                OrderKind.FetchForGrinder => $"{lead} tows loose asteroids to the grinder ship you choose (it needs a Towing Tether).",
                _ => $"{lead} holds the docked ships where they are now.",
            };
        else
            hint = groupKind switch
            {
                OrderKind.Follow => $"{lead} follows the ship you choose; every other ship follows {lead}, at its own follow distance.",
                OrderKind.HarvestNearestAsteroids => "Each ship harvests the rocks nearest to it and unloads where you choose (its drones too, if it has a Transport bay).",
                OrderKind.DockWith => "Each ship flies to the one you choose and docks with a free arm. Ships with no arm, or with no free arm to reach, say so.",
                OrderKind.FetchForGrinder => "Each ship tows loose asteroids to the grinder ship you choose, where its clamps weld them. Ships with no Towing Tether hold and say so.",
                _ => "Each ship holds where it is now.",
            };
        if (fleet.Roster.Piloted != null && g.Members.Contains(fleet.Roster.PilotedId) && !fleet.Roster.Piloted.Autopilot)
            hint += " Your own ship follows its order only with Autopilot on.";
        Set(groupOrderHint, hint);
    }

    void GiveGroupOrder()
    {
        FleetManager fleet = FleetManager.Active;
        ListedGroup g = shownGroup;
        if (fleet == null || g == null || RealCount(g) == 0) return;
        IReadOnlyList<int> who = g.Docked ? new List<int> { g.Members[0] } : g.Members;
        int given = fleet.OrderGroup(who, groupKind, groupTargetId, groupUnload, out string why);
        groupWhy.color = why != null ? Warm : FleetUi.Dim;
        groupWhy.text = why ?? $"{ShortName(groupKind)}: {given} ship{(given == 1 ? "" : "s")} ordered.";
        groupsSlowAt = 0f;
    }
}
