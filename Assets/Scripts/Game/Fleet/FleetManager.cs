using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>What a ship looks like to a follower this physics step.</summary>
public struct FleetTarget
{
    public bool Valid;
    /// <summary>From the follower to the target, from galactic doubles.</summary>
    public Vector3 ToTarget;
    public Vector3 Velocity;
    public float Radius;
    /// <summary>Its Rigidbody while it is live (the pilot doesn't count it as an obstacle).</summary>
    public Rigidbody Body;
}

/// <summary>
/// The fleet: the roster (Stardust.Core's FleetRoster), the live Ship for each one near the focus, and ships.json. Every ship is the same prefab with every
/// system (milestone 18), the one the player flies (Roster.PilotedId, Pilot.Ship) included.
/// - A ship more than FarRules.FreezeDistance (2 km) from the focus, or BubbleFreeze (3 km) from Unity's origin, is stored as data
///   (GalacticPosition, rotation, cargo, order) and its object is switched off; it becomes a live body again within ThawDistance (1.5 km) of
///   the focus and BubbleThaw (2.6 km) of the origin. Nothing live is far from the origin. The ship the player flies, and the group it is docked in, never freeze.
/// - Ships that follow the player's ship (directly or through a chain) and are within 1 km come along on a hyperdrive jump: when the drive engages
///   they are switched off and remembered in the player ship's own frame; when it drops out they are put back at the same relative place,
///   with the ship's velocity. Everything else is left behind and freezes as the ship leaves.
/// - The player can fly any owned ship (Pilot in the Fleet menu): the pilot layer (Pilot) moves the controls, camera and HUD to that ship's object; nothing is
///   copied. The ship that was flown gets the order it had before (PilotRules.Leave). Ids belong to ships; FleetRoster.Me is "whichever ship the player flies".
/// - Saves to ships.json (through a temporary file) on changes, every 20 seconds and on quit; a broken file is kept as ships.json.broken and the
///   game starts new; a missing one (or another version) starts a new game: the starter ship, the test vessel and the other ships beside it.
/// Put it on a scene object. Positions are galactic, so a floating-origin shift changes nothing here.
/// </summary>
[DefaultExecutionOrder(100)]
public class FleetManager : MonoBehaviour
{
    public static FleetManager Active { get; private set; }

    [Tooltip("The ship prefab (made by Stardust/Build Game Scene): every ship, the player's too.")]
    [SerializeField] GameObject shipPrefab;
    [SerializeField] string saveFile = "ships.json";
    [Tooltip("Seconds between saves while nothing changes.")]
    [SerializeField, Range(5f, 120f)] float saveEvery = 20f;
    [Tooltip("Metres from the player the test vessel starts, when a game has no ships save.")]
    [SerializeField, Range(10f, 100f)] float testVesselDistance = 40f;

    public FleetRoster Roster { get; private set; } = new FleetRoster();
    /// <summary>ships.json of the profile being played (Profiles).</summary>
    public string SavePath => Path.Combine(Profiles.Folder, saveFile);

    readonly Dictionary<int, Ship> live = new Dictionary<int, Ship>();
    readonly Dictionary<int, (Vector3 position, Quaternion rotation)> carried = new Dictionary<int, (Vector3, Quaternion)>();
    Hyperdrive hyper;
    bool started, dirty;
    ShipsSaveData loadedData;
    TransportDrones drones;
    bool drillShipGiven, dockShipsGiven;
    DockGroups docks;
    readonly Dictionary<int, bool> wantedFrozen = new Dictionary<int, bool>();
    float nextSave, lastSave;
    int savedRevision = -1;
    int pilotTarget = -1;
    bool relocate;
    GalacticPosition relocateAt;
    Quat4 relocateRotation;
    WeldRestorer restorer;
    bool quitSaved;
    readonly List<ShipPart> manualBays = new List<ShipPart>();
    readonly List<(int bayPartId, BodyWeld weld)> heldScratch = new List<(int, BodyWeld)>();
    readonly List<int> dockGroupScratch = new List<int>();
    readonly HashSet<int> scuttling = new HashSet<int>();

    public event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void OnEnable()
    {
        Active = this;
        WebShell.PageHidden += SaveIfStarted;
        Pilot.Changed += OnPilotChanged;
    }

    /// <summary>The ships are loaded (or made) and may be saved.</summary>
    public bool Started => started;

    /// <summary>The player's ship is where the save (or the new game) wants it: the origin has moved there.</summary>
    public bool Placed => started && !relocate;

    /// <summary>The web page hid or is closing (a closed tab never quits): the fleet is written now.</summary>
    void SaveIfStarted() { if (started) Save(); }

    void OnDisable()
    {
        WebShell.PageHidden -= SaveIfStarted;
        Pilot.Changed -= OnPilotChanged;
        if (hyper != null) hyper.StateChanged -= OnHyper;
        hyper = null;
        if (started && !quitSaved && !BodyWeld.Quitting) Save(); // after a quit save the ships' bays have let go of what they held: don't write that over it
        restorer?.Clear();
        restorer = null;
        if (Active == this) Active = null;
        started = false;
    }

    void Start()
    {
        Player player = Player.Active;
        if (player == null || shipPrefab == null) { enabled = false; return; }
        if (File.Exists(SavePath)) LoadingStage.Say("Reading your ships");
        bool fresh = Load();
        if (fresh)
        {
            Roster = new FleetRoster();
            if (player.LoadedSave) player.StartNewGame(); // a player save without ships (or another version) is a new game too
        }
        docks = GetComponent<DockGroups>();
        if (docks == null) docks = gameObject.AddComponent<DockGroups>();
        docks.Init(this, loadedData != null ? loadedData.links : null);

        LoadingStage.Say("Building your ships");
        // The ship the player flies: a new game makes the starter ship; a load takes the saved one. It is made at Unity's origin and put at its place at the first
        // physics step, after the origin has moved there (relocate).
        StartKind? start = fresh ? player.NewGameStart : null; // the New Game page's choice: its own fleet instead of the old six ships
        if (Roster.Piloted == null)
        {
            GalacticPosition spawn = WorldOrigin.ToGalactic(new Vector3(-2.5f, -2.5f, -2.5f)); // where the starter ship always began
            if (start.HasValue) MakeStartPilotedShip(start.Value, spawn);
            else
            {
                VesselRecord first = Roster.EnsurePiloted(StarterShip.Create(), spawn, Quat4.Identity);
                PlayerState.GiveStarterMatter(first.SoloBays()); // the starter ship's bays
            }
            dirty = true;
        }
        VesselRecord flown = Roster.Piloted;
        Ship flownShip = Spawn(flown, (flown.Position - WorldOrigin.Origin).MaxAbs < 1000.0 ? WorldOrigin.ToUnity(flown.Position) : Vector3.zero);
        flownShip.Place(flownShip.transform.position, RotationOf(flown), Vector3.zero);
        Pilot.Set(flownShip);
        relocate = true;
        relocateAt = flown.Position;
        relocateRotation = flown.Rotation;
        WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(relocateAt));

        if (start.HasValue) AddStartFleet(start.Value);
        else
        {
            if (fresh) AddTestVessel(flownShip);
            else if (!drillShipGiven) AddDrillVessel(flownShip);
            if (!dockShipsGiven) AddDockShips();
        }
        drillShipGiven = true; // the old top-ups (the drill ship, the three docked ships) never add ships to a game that chose its start
        dockShipsGiven = true;
        restorer = new WeldRestorer(this);
        restorer.Add(Roster.PilotedId, Roster.Piloted.Welds, Roster.Piloted.Position, Roster.Piloted.Rotation);
        foreach (VesselRecord r in Roster.Vessels) restorer.Add(r.Id, r.Welds, r.Position, r.Rotation);
        drones = GetComponent<TransportDrones>();
        if (drones == null) drones = gameObject.AddComponent<TransportDrones>();
        drones.Restore(loadedData != null ? loadedData.drones : null);
        SubscribeHyper(Pilot.Ship);
        started = true;
        dirty = fresh;
        nextSave = Time.unscaledTime + saveEvery;
    }

    void OnApplicationQuit() { if (started) { Save(); quitSaved = true; } }

    /// <summary>Saves the fleet and keeps the save as it is: the game is about to be left for the main menu, and unloading the scene must not write over it.</summary>
    public void SaveAndStop() { if (started) { Save(); quitSaved = true; } }

    // ------------------------------------------------------------------ the roster

    /// <summary>Tell the fleet something about the roster changed (a name, an order): the menu refreshes and the fleet is saved soon.</summary>
    public void MarkDirty() { dirty = true; Changed?.Invoke(); }

    /// <summary>A ship's design changed: the fleet is saved soon.</summary>
    public void NoteChanged() => dirty = true;

    public string NameOf(int id) => Roster.NameOf(id);

    /// <summary>The ship is switched off and travelling with the player's ship (a hyperdrive jump).</summary>
    public bool IsCarried(int id) => carried.ContainsKey(id);

    /// <summary>The live ship for an id (the piloted one included), or null (frozen, carried or not a ship).</summary>
    public Ship LiveShip(int id)
    {
        id = Roster.Resolve(id);
        return live.TryGetValue(id, out Ship v) && v != null && v.gameObject.activeSelf ? v : null;
    }

    /// <summary>The physics body of a ship while it is live, else null.</summary>
    public Rigidbody LiveBody(int id)
    {
        Ship v = LiveShip(id);
        return v != null ? v.Body : null;
    }

    /// <summary>The hold of a ship (for moving cargo between them): a live ship's network of bays, or a frozen ship's own bays built from its record.</summary>
    public IMatterStore Cargo(int id)
    {
        id = Roster.Resolve(id);
        Ship live = LiveShip(id);
        if (live != null) return live.Hold; // a live ship: its whole network of bays
        VesselRecord r = Roster.Find(id);
        return r != null ? r.SoloBays() : null; // a ship that is only data: its own bays, from its part states
    }

    /// <summary>Gives a ship the order to maintain position where it is now.</summary>
    public void OrderMaintain(VesselRecord record)
    {
        Pose here = CurrentPose(record, out Vector3 centre);
        record.Order.SetMaintain(WorldOrigin.ToGalactic(centre), ToQuat4(here.rotation));
        MarkDirty();
    }

    public void OrderHarvest(VesselRecord record)
    {
        Pose here = CurrentPose(record, out Vector3 centre);
        record.Order.SetHarvest(WorldOrigin.ToGalactic(centre), ToQuat4(here.rotation));
        MarkDirty();
    }

    /// <summary>
    /// One order for a group of ships (the Fleet menu's Groups tab), the lead first. Hold position: each holds where it is. Follow: the lead
    /// follows Target and every other member follows the lead. Harvest: each harvests and unloads at Unload. Dock with: each docks with
    /// Target. Returns how many took the order; Why says what stopped the others (null when all did).
    /// </summary>
    public int OrderGroup(IReadOnlyList<int> members, OrderKind kind, int targetId, UnloadTarget unload, out string why)
    {
        why = null;
        int given = 0;
        var refusals = new List<string>();
        for (int i = 0; i < members.Count; i++)
        {
            VesselRecord r = Roster.Find(members[i]);
            if (r == null) continue;
            string no = null;
            switch (kind)
            {
                case OrderKind.MaintainPosition: OrderMaintain(r); break;
                case OrderKind.HarvestNearestAsteroids: OrderHarvest(r); r.Order.SetUnload(unload); break;
                case OrderKind.Follow: OrderFollow(r, i == 0 ? targetId : members[0], out no); break;
                case OrderKind.DockWith: OrderDock(r, targetId, out no); break;
                case OrderKind.FetchForGrinder: OrderFetch(r, targetId, out no); break;
            }
            if (no == null) given++; else refusals.Add($"{r.Name}: {no}");
        }
        if (refusals.Count > 0) why = string.Join("; ", refusals);
        MarkDirty();
        return given;
    }

    /// <summary>Follow: false, with the reason, when the roster refuses (itself, a loop).</summary>
    public bool OrderFollow(VesselRecord record, int targetId, out string why)
    {
        bool ok = Roster.SetFollow(record.Id, targetId, out why, record.Order.MinFollow, record.Order.MaxFollow);
        if (ok) MarkDirty();
        return ok;
    }

    /// <summary>Dock with: false, with the reason, when it can't (a ship with no free docking arm, itself, or one it is already docked to).</summary>
    public bool OrderDock(VesselRecord record, int targetId, out string why)
    {
        why = docks != null ? docks.CanDock(record.Id, targetId) : "No docking system";
        if (why != null) return false;
        Pose here = CurrentPose(record, out Vector3 centre);
        record.Order.SetDock(targetId, WorldOrigin.ToGalactic(centre), ToQuat4(here.rotation));
        MarkDirty();
        return true;
    }

    readonly List<int> grinderScratch = new List<int>();

    /// <summary>The ship, or a ship docked with it, has a grinder (from the records, so a frozen ship counts).</summary>
    public bool HasGrinder(int id)
    {
        id = Roster.Resolve(id);
        grinderScratch.Clear();
        if (docks != null && docks.IsDocked(id)) docks.GroupOf(id, grinderScratch);
        else grinderScratch.Add(id);
        foreach (int g in grinderScratch)
        {
            VesselRecord r = Roster.Find(g);
            if (r != null && r.Design != null && r.Design.Find(PartKind.Grinder) != null) return true;
        }
        return false;
    }

    /// <summary>The ships a Fetch order can serve for this one: every other ship that has a grinder or is docked with one, the one the player flies first.</summary>
    public void FetchChoices(int selfId, List<int> into)
    {
        into.Clear();
        int self = Roster.Resolve(selfId);
        foreach (VesselRecord v in Roster.AllShips())
            if (v.Id != self && HasGrinder(v.Id)) into.Add(v.Id);
    }

    /// <summary>Fetch asteroids for a grinder ship: false, with the reason, when the target is this ship, is gone or has no grinder (nor one docked to it).</summary>
    public bool OrderFetch(VesselRecord record, int targetId, out string why)
    {
        why = null;
        int target = Roster.Resolve(targetId);
        if (Roster.Find(target) == null) why = "No such ship";
        else if (target == Roster.Resolve(record.Id)) why = "A ship can't fetch for itself";
        else if (!HasGrinder(target)) why = $"{NameOf(target)} has no grinder";
        if (why != null) return false;
        if (IsDocked(record.Id)) Undock(record.Id); // a docked ship never flies its own order: the fetching ship lets go of the grinder's group first
        Pose here = CurrentPose(record, out Vector3 centre);
        record.Order.SetFetch(targetId, WorldOrigin.ToGalactic(centre), ToQuat4(here.rotation));
        MarkDirty();
        return true;
    }

    /// <summary>The Fleet menu's Undock button for a ship's row.</summary>
    public bool Undock(int id) => docks != null && docks.Undock(id);

    /// <summary>The ship is held together with another by docking arms.</summary>
    public bool IsDocked(int id) => docks != null && docks.IsDocked(id);

    /// <summary>"Docked with ..." for a ship's row (null when it is not docked).</summary>
    public string DockLabel(int id) => docks != null ? docks.Label(id) : null;

    Pose CurrentPose(VesselRecord record, out Vector3 centre)
    {
        Ship v = LiveShip(record.Id);
        if (v != null) { centre = v.Body.worldCenterOfMass; return new Pose(v.Body.position, v.Body.rotation); }
        Vector3 p = WorldOrigin.ToUnity(record.Position);
        centre = p;
        return new Pose(p, new Quaternion(record.Rotation.X, record.Rotation.Y, record.Rotation.Z, record.Rotation.W));
    }

    static Quat4 ToQuat4(Quaternion q) => new Quat4(q.x, q.y, q.z, q.w);

    // ------------------------------------------------------------------ what followers see

    public FleetTarget Sample(int id, Vector3 from)
    {
        GalacticPosition me = WorldOrigin.ToGalactic(from);
        VesselRecord r = Roster.Find(Roster.Resolve(id));
        if (r == null) return default;
        Ship v = LiveShip(id);
        if (v != null)
        {
            // A docked ship's own body is kinematic and says it stands still: its group's body has its speed, and the whole group is what a follower must miss.
            Rigidbody mover = v.Docked ? BodyHolds.Mover(v.transform) : null;
            if (mover == null) mover = v.Body;
            return new FleetTarget { Valid = true, Body = mover, Velocity = mover.GetPointVelocity(v.Body.worldCenterOfMass), Radius = v.GroupRadius, ToTarget = WorldOrigin.ToVector3(WorldOrigin.ToGalactic(v.Body.worldCenterOfMass) - me) };
        }
        return new FleetTarget { Valid = true, Radius = 3f, ToTarget = WorldOrigin.ToVector3(r.Position - me) };
    }

    // ------------------------------------------------------------------ live and frozen

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.FleetManager.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (!started) return;
        if (relocate) PlaceAtSavedSpot();
        if (pilotTarget >= 0) StartPilotTarget();
        if (!relocate) restorer?.Step(Time.fixedDeltaTime);
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        Vector3 at = focus.TryGetComponent(out Rigidbody fb) ? fb.position : focus.position;
        GalacticPosition focusAt = WorldOrigin.ToGalactic(at);
        int wanted = pilotTarget >= 0 ? pilotTarget : Pilot.PendingId;
        // Ships held together by docking arms freeze and thaw as one: only when every one of them wants to.
        wantedFrozen.Clear();
        foreach (VesselRecord r in Roster.Vessels)
        {
            Ship wv = live.TryGetValue(r.Id, out Ship lv2) ? lv2 : null;
            bool wLive = wv != null && wv.gameObject.activeSelf;
            GalacticPosition wAt = wLive ? WorldOrigin.ToGalactic(wv.Body.position) : r.Position;
            wantedFrozen[r.Id] = r.Id != wanted && FarRules.IsFrozen(!wLive, (wAt - focusAt).Length, (wAt - WorldOrigin.Origin).Length);
        }
        foreach (VesselRecord r in Roster.Vessels)
        {
            if (carried.ContainsKey(r.Id) || scuttling.Contains(r.Id)) continue; // a ship being scuttled stays live until it is gone
            Ship v = live.TryGetValue(r.Id, out Ship lv) ? lv : null;
            bool isLive = v != null && v.gameObject.activeSelf;
            bool frozen = wantedFrozen[r.Id];
            if (docks != null && docks.IsDocked(r.Id))
            {
                docks.GroupOf(r.Id, dockGroupScratch);
                foreach (int g in dockGroupScratch) if (g == Roster.PilotedId || !wantedFrozen.TryGetValue(g, out bool w) || !w) frozen = false;
            }
            if (frozen && isLive && docks != null && docks.IsDocked(r.Id)) docks.UnformAll(); // members must be free of the root before it is switched off
            if (frozen && isLive) Freeze(r, v);
            else if (!frozen && !isLive) Thaw(r);
            r.Frozen = frozen;
        }
    }

    void Freeze(VesselRecord r, Ship v)
    {
        SyncShip(r, v);
        Store(r, v);
        r.Velocity = Vec3.Zero;
        v.gameObject.SetActive(false);
        dirty = true;
    }

    void Thaw(VesselRecord r)
    {
        if (shipPrefab == null) return;
        if (!live.TryGetValue(r.Id, out Ship v) || v == null) v = Spawn(r);
        else v.gameObject.SetActive(true);
        v.Place(WorldOrigin.ToUnity(r.Position), new Quaternion(r.Rotation.X, r.Rotation.Y, r.Rotation.Z, r.Rotation.W).normalized, Vector3.zero);
    }

    static void Store(VesselRecord r, Ship v)
    {
        r.Position = WorldOrigin.ToGalactic(v.Body.position);
        Quaternion q = v.Body.rotation;
        r.Rotation = new Quat4(q.x, q.y, q.z, q.w);
        Vector3 vel = v.Body.linearVelocity;
        r.Velocity = new Vec3(vel.x, vel.y, vel.z);
    }

    // ------------------------------------------------------------------ flying another ship

    /// <summary>The ship object of a record (live or switched off), or null when it has none (it was never near the player).</summary>
    Ship ObjectOf(int id) => live.TryGetValue(id, out Ship v) && v != null ? v : null;

    /// <summary>Makes the object of a ship, bound to its record and in the dictionary (active, at its record's place, or at a Unity point).</summary>
    Ship Spawn(VesselRecord r, Vector3? at = null)
    {
        GameObject go = Instantiate(shipPrefab, at ?? WorldOrigin.ToUnity(r.Position), Quaternion.identity);
        Ship v = go.GetComponent<Ship>();
        v.Bind(r, this);
        live[r.Id] = v;
        return v;
    }

    /// <summary>Why the player can't fly this ship now (null when they can).</summary>
    public string PilotRefusal(int id)
    {
        if (scuttling.Contains(Roster.Resolve(id))) return "Being scuttled";
        if (pilotTarget >= 0 || relocate || Pilot.PendingId >= 0) return "Switching ships";
        if (Pilot.Ship != null && Pilot.Ship.Warp != null && Pilot.Ship.Warp.Active) return "Warping";
        return PilotRules.Refusal(Roster, id, hyper != null && hyper.Running);
    }

    /// <summary>
    /// The Pilot button: the player's controls, camera and HUD move to this ship at the next physics step (Pilot.Request). A ship that is only data (far away)
    /// is brought to life first: the origin moves to it, it is made, and the switch follows one step later.
    /// </summary>
    public bool RequestPilot(int id, out string why)
    {
        why = PilotRefusal(id);
        if (why != null) return false;
        VesselRecord x = Roster.Find(id);
        Ship s = LiveShip(id);
        if (s != null) return Pilot.Request(s, out why);
        if ((x.Position - WorldOrigin.Origin).MaxAbs > 1000.0) WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(x.Position));
        pilotTarget = id;
        return true;
    }

    /// <summary>The origin has moved to a far ship the player asked to fly: it is made live (and kept from freezing), then requested.</summary>
    void StartPilotTarget()
    {
        int id = pilotTarget;
        pilotTarget = -1;
        VesselRecord x = Roster.Find(id);
        if (x == null) return;
        Ship s = LiveShip(id);
        if (s == null)
        {
            Thaw(x);
            x.Frozen = false;
            s = LiveShip(id);
        }
        if (s != null && !Pilot.Request(s, out string why)) Debug.Log("[Stardust] " + why);
    }

    /// <summary>The Marker box of a ship's row.</summary>
    public void SetMarker(VesselRecord record, bool shown)
    {
        record.ShowMarker = shown;
        MarkDirty();
    }

    /// <summary>
    /// The player flies another ship (Pilot.Changed): the roster moves its piloted slot (the records swap places, nothing is copied) and the ship that was left
    /// gets the order it had before (PilotRules.Leave).
    /// </summary>
    void OnPilotChanged(Ship from, Ship to)
    {
        SubscribeHyper(to);
        if (from == null || to == null || !started) return;
        VesselRecord left = Roster.Pilot(to.Id);
        if (left == null) return;
        Store(left, from);
        PilotRules.Leave(Roster, left, WorldOrigin.ToGalactic(from.Body.worldCenterOfMass));
        // The ships docked to it were carried along too: they hold where they are now, or the group would fly back to where they were docked.
        if (DockGroups.Active != null)
        {
            dockGroupScratch.Clear();
            DockGroups.Active.GroupOf(left.Id, dockGroupScratch);
            foreach (Ship s in Ship.All)
            {
                if (s == null || s.Record == null || s == to || s == from || !dockGroupScratch.Contains(s.Id)) continue;
                Quaternion q = s.Body.rotation;
                PilotRules.Carried(s.Record, WorldOrigin.ToGalactic(s.Body.worldCenterOfMass), new Quat4(q.x, q.y, q.z, q.w));
            }
        }
        left.Frozen = false;
        to.Record.Frozen = false;
        Save();
        MarkDirty();
    }

    void SubscribeHyper(Ship to)
    {
        if (hyper != null) hyper.StateChanged -= OnHyper;
        hyper = to != null ? to.Hyper : null;
        if (hyper != null) hyper.StateChanged += OnHyper;
    }

    static Quaternion RotationOf(VesselRecord r) => new Quaternion(r.Rotation.X, r.Rotation.Y, r.Rotation.Z, r.Rotation.W).normalized;

    /// <summary>The first physics step of a game, after the origin has moved: the ship the player flies goes where it was left, at rest.</summary>
    void PlaceAtSavedSpot()
    {
        relocate = false;
        Ship p = Pilot.Ship;
        if (p == null) return;
        p.Place(WorldOrigin.ToUnity(relocateAt), new Quaternion(relocateRotation.X, relocateRotation.Y, relocateRotation.Z, relocateRotation.W).normalized, Vector3.zero);
        p.Flight.SnapCamera();
    }

    // ------------------------------------------------------------------ the hyperdrive

    void OnHyper(HyperState from, HyperState to)
    {
        Ship player = Pilot.Ship;
        if (player == null) return;
        if (to == HyperState.Engaged) CarryFollowers(player);
        else if (to == HyperState.Off) ReleaseFollowers(player, player.Body.linearVelocity);
    }

    /// <summary>
    /// The ships that follow the player's ship (directly or through a chain) within FarRules.CarryDistance: they come along on a jump (hyperdrive or
    /// warp). Ships docked to the player's ride on its body and aren't listed. A follower docked in some other group stands for its whole group: the
    /// group's root is listed once (its body carries the rest), so a docked group comes along as one ship.
    /// </summary>
    public void FollowersOf(Ship player, List<Ship> into)
    {
        into.Clear();
        if (player == null) return;
        GalacticPosition shipAt = WorldOrigin.ToGalactic(player.Body.position);
        followGroupScratch.Clear();
        if (docks != null) docks.GroupOf(player.Id, followGroupScratch);
        foreach (int id in FarRules.CarriedByJump(Roster, i => LiveShip(i) != null ? (WorldOrigin.ToGalactic(LiveShip(i).Body.position) - shipAt).Length : double.PositiveInfinity))
        {
            Ship v = LiveShip(id);
            if (v == null || v == player) continue;
            if (docks != null && docks.IsDocked(id))
            {
                int root = docks.GroupRoot(id);
                if (followGroupScratch.Contains(root) || followGroupScratch.Contains(Roster.Resolve(id))) continue; // docked to the player's: rides on its body
                v = LiveShip(root);
                if (v == null || v == player) continue;
            }
            if (!into.Contains(v)) into.Add(v);
        }
        followGroupScratch.Clear();
    }

    readonly List<int> followGroupScratch = new List<int>();

    readonly List<Ship> followerScratch = new List<Ship>();

    /// <summary>The followers are switched off and remembered in the player ship's own frame (a hyperdrive jump engages, or a warp's bubble is full).</summary>
    public void CarryFollowers(Ship player)
    {
        if (player == null || carried.Count != 0) return;
        Transform ship = player.transform;
        FollowersOf(player, followerScratch);
        foreach (Ship v in followerScratch)
        {
            carried[v.Id] = (ship.InverseTransformPoint(v.Body.position), Quaternion.Inverse(ship.rotation) * v.Body.rotation);
            v.Carried = true;
            v.gameObject.SetActive(false);
        }
        followerScratch.Clear();
    }

    /// <summary>The carried followers are put back at the same relative places around the player's ship, with this velocity.</summary>
    public void ReleaseFollowers(Ship player, Vector3 velocity)
    {
        if (player == null || carried.Count == 0) return;
        foreach (KeyValuePair<int, (Vector3 position, Quaternion rotation)> c in carried)
        {
            if (!live.TryGetValue(c.Key, out Ship v) || v == null) continue;
            v.Carried = false;
            v.gameObject.SetActive(true);
            v.Place(player.Body.position + player.Body.rotation * c.Value.position, player.Body.rotation * c.Value.rotation, velocity);
        }
        carried.Clear();
        dirty = true;
    }

    /// <summary>
    /// Just before a warp moves the origin across a great distance: every live ship that stays behind (not the player's, not its docked group, not a
    /// follower that comes along) is stored as data at its exact position and switched off, so nothing is read from a far float position afterwards.
    /// Ships in some other docked group are left alone.
    /// </summary>
    public void FreezeLeftBehind(Ship player)
    {
        if (player == null) return;
        GroupScratch(player.Id);
        FollowersOf(player, followerScratch);
        var stay = new List<(VesselRecord r, Ship v)>();
        foreach (VesselRecord r in Roster.Vessels)
        {
            Ship v = live.TryGetValue(r.Id, out Ship lv) ? lv : null;
            if (v == null || !v.gameObject.activeSelf || v == player || carried.ContainsKey(r.Id) || followerScratch.Contains(v)) continue;
            if (dockGroupScratch.Contains(r.Id) || (docks != null && docks.IsDocked(r.Id))) continue;
            stay.Add((r, v));
        }
        followerScratch.Clear();
        foreach ((VesselRecord r, Ship v) in stay)
        {
            Freeze(r, v);
            r.Frozen = true;
        }
    }

    void GroupScratch(int id)
    {
        dockGroupScratch.Clear();
        if (docks != null) docks.GroupOf(id, dockGroupScratch);
    }

    // ------------------------------------------------------------------ saving and loading

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.FleetManager.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (!started) return;
        bool changed = dirty || Roster.Revision != savedRevision;
        if ((changed && Time.unscaledTime >= lastSave + 2f) || Time.unscaledTime >= nextSave) Save();
    }

    /// <summary>Writes ships.json now. False when it couldn't be written.</summary>
    public bool Save()
    {
        try
        {
            SyncRecords();
            ShipsSaveData data = ShipsSave.ToData(Roster);
            data.drillShipGiven = drillShipGiven;
            data.dockShipsGiven = dockShipsGiven;
            if (docks != null) data.links = docks.Graph.ToData();
            if (drones != null) data.drones = drones.ToData();
            HitchLog.Tag("save ships");
            string json = JsonUtility.ToJson(data, false);
            SaveProfiles.SafeWrite(SavePath, json);
            dirty = false;
            savedRevision = Roster.Revision;
            lastSave = Time.unscaledTime;
            nextSave = lastSave + saveEvery;
            SaveHealth.Fine("ships");
            return true;
        }
        catch (Exception e)
        {
            lastSave = Time.unscaledTime; // tried again in 2 s, not every frame
            nextSave = lastSave + saveEvery;
            SaveHealth.Failed("ships", e);
            return false;
        }
    }

    /// <summary>The ships' poses, batteries and welded bodies go into their records (a carried ship's pose is where the player's ship carries it).</summary>
    void SyncRecords()
    {
        Ship player = Pilot.Ship;
        foreach (VesselRecord r in Roster.AllShips())
        {
            Ship obj = ObjectOf(r.Id);
            if (obj != null) SyncShip(r, obj); // live or switched off: its charge and welds are still on the object
            if (r.Id != Roster.PilotedId && carried.TryGetValue(r.Id, out var c) && player != null)
            {
                r.Position = WorldOrigin.ToGalactic(player.Body.position + player.Body.rotation * c.position);
                continue;
            }
            if (r.Id == Roster.PilotedId && relocate) continue; // not placed yet: the record's own pose is the truth
            Ship v = LiveShip(r.Id);
            if (v != null) Store(r, v);
        }
    }

    /// <summary>A ship's welded bodies go into its record (its charge and matter already are in its part states) (what is still waiting to be welded back stays in it).</summary>
    void SyncShip(VesselRecord record, Ship ship)
    {
        heldScratch.Clear();
        ship.CollectWelds(heldScratch);
        WriteWelds(record);
    }

    /// <summary>The record's welds become the bodies in heldScratch (those that can be saved: they have a streamed body) and the ones still waiting to be welded back.</summary>
    void WriteWelds(VesselRecord record)
    {
        record.Welds.Clear();
        foreach ((int bayPartId, BodyWeld weld) in heldScratch)
        {
            if (!weld.Alive || !weld.Body.TryGetComponent(out StreamedBody streamed) || !streamed.Registered) continue;
            weld.LocalPose(out Vector3 position, out Quaternion rotation);
            record.Welds.Add(new WeldRecord
            {
                BodyKey = streamed.Id.Key, BayPartId = bayPartId,
                LocalPosition = new Vec3(position.x, position.y, position.z), LocalRotation = new Quat4(rotation.x, rotation.y, rotation.z, rotation.w),
            });
        }
        heldScratch.Clear();
        restorer?.AppendPending(record.Id, record.Welds);
    }

    // ------------------------------------------------------------------ the Transport bay by hand

    /// <summary>
    /// What a manual launch of the flown ship's Transport bay to this ship would do now, or why it can't go (the Fleet menu's strip). Costs and
    /// loads come from TransportRules and the ship's bays, the same numbers ManualLaunch charges.
    /// </summary>
    public ManualLaunchPlan PlanManualLaunch(int targetId) => PlanManualLaunch(UnloadTarget.Vessel(targetId));

    /// <summary>The same, for a vessel or a Trade station (a drone sent to a station sells what it carries there, as a Harvest order's drones do).</summary>
    public ManualLaunchPlan PlanManualLaunch(UnloadTarget target) => PlanLaunch(Roster.PilotedId, target);

    /// <summary>The ship a launch by hand goes from: the flown one, or a vessel that is live (a frozen one can't launch).</summary>
    public Ship LaunchShip(int fromId) => Roster.Resolve(fromId) == Roster.PilotedId ? Pilot.Ship : LiveShip(fromId);

    /// <summary>
    /// What a launch by hand from this ship's Transport bays would do now, or why it can't go (the Fleet menu). Only, when 0 or more, sends
    /// that matter alone. Costs and loads come from TransportRules and the ship's bays, the same numbers Launch charges; SaleCredits is what
    /// a Trade station (or a hand-over at the Celestial Engine) would pay for the load.
    /// </summary>
    public ManualLaunchPlan PlanLaunch(int fromId, UnloadTarget target, int only = -1)
    {
        Ship from = LaunchShip(fromId);
        if (from == null || from.Assembly == null || from.Storage == null)
        {
            ManualLaunchPlan away = TransportPlanner.Manual(false, false, 0f, 0f, 0.0, 0f, 0f, 0f);
            away.Why = from == null ? "That ship is too far away to launch (frozen)" : away.Why;
            return away;
        }
        int sourceId = Roster.Resolve(fromId);
        Dictionary<int, float> readyAt = TransportBays.ReadyAt(sourceId);
        bool hasBay = TransportBays.Collect(from.Assembly.Design, readyAt, manualBays);
        float cooldown = hasBay && manualBays.Count == 0 ? TransportBays.CooldownLeft(from.Assembly.Design, readyAt) : 0f;
        float load = TransportBays.Load(manualBays, out int _);
        if (hasBay && manualBays.Count == 0) load = TransportPlanner.TotalLoad(from.Assembly.Design.Parts); // cooling: still say what it would carry
        Vector3 origin = from.Body.worldCenterOfMass;
        bool hasTarget;
        double metres = 0.0;
        float rate = Economy.StationBuyRate;
        StationTrade ledger = null;
        if (target.Kind == UnloadKind.Station)
        {
            Station station = FindTradeStation(target.StationName);
            hasTarget = station != null;
            if (hasTarget) metres = (WorldOrigin.ToGalactic(station.MarkerPosition) - WorldOrigin.ToGalactic(origin)).Length;
            if (station is TradeStation trade) { rate = trade.BuyRate; ledger = trade.LedgerFor(Player.Active != null ? Player.Active.State : null); }
        }
        else if (target.Kind == UnloadKind.Engine)
        {
            hasTarget = TransportTargets.EngineAt(out GalacticPosition site);
            if (hasTarget) metres = (site - WorldOrigin.ToGalactic(origin)).Length;
        }
        else
        {
            int targetId = target.Kind == UnloadKind.Vessel ? target.VesselId : -1;
            hasTarget = targetId >= 0 && Roster.Exists(targetId) && Roster.Resolve(targetId) != sourceId;
            if (hasTarget) metres = Sample(targetId, origin).ToTarget.magnitude;
        }
        float held = only >= 0 ? from.Storage.Amount((Matter)only) : from.Storage.Used;
        ShipPower power = from.Power;
        ManualLaunchPlan plan = TransportPlanner.Manual(hasBay, hasTarget, load, held, metres,
            power != null ? power.Stored : 0f, power != null ? power.Capacity : 0f, cooldown);
        if (target.Kind == UnloadKind.Station && hasTarget) plan.SaleCredits = CargoSale.Quote(TransportDrone.Mix(from.Storage, load, only), rate, ledger);
        if (target.Kind == UnloadKind.Engine && hasTarget)
        {
            EngineDrop drop = EngineDropOff.Quote(EngineRunner.Project, TransportDrone.Mix(from.Storage, load, only));
            plan.SaleCredits = drop.Credits;
            plan.VaultMass = drop.Stored;
            if (plan.CanLaunch && drop.Taken < 0.01)
            {
                plan.CanLaunch = false;
                plan.Why = only >= 0 ? $"The Celestial Engine can't take {MatterInfo.DisplayName((Matter)only)}: no room in the planet vault" : "The Celestial Engine can't take this: no room in the planet vault";
            }
        }
        return plan;
    }

    /// <summary>
    /// The Launch button: spends the launch's electricity and sends a drone with the player's cargo (each matter's share, up to the bays' load) to the ship.
    /// False, with the reason, when it can't go. The bays used cool down.
    /// </summary>
    public bool ManualLaunch(int targetId, out string why) => ManualLaunch(UnloadTarget.Vessel(targetId), out why);

    /// <summary>The same, for a vessel or a Trade station (the drone sells the cargo when it gets there).</summary>
    public bool ManualLaunch(UnloadTarget target, out string why) => Launch(Roster.PilotedId, target, -1, out why);

    /// <summary>
    /// A launch by hand from any live ship's Transport bays (Only: one matter, or -1 for a share of all): spends the launch's electricity from
    /// that ship and sends a drone. False, with the reason, when it can't go. The bays used cool down.
    /// </summary>
    public bool Launch(int fromId, UnloadTarget target, int only, out string why)
    {
        ManualLaunchPlan plan = PlanLaunch(fromId, target, only);
        why = plan.Why;
        Ship from = LaunchShip(fromId);
        if (!plan.CanLaunch || from == null) return false;
        return SendDrone(from, Roster.Resolve(fromId), target, plan.CostKJ, null, only, out why);
    }

    /// <summary>
    /// A launch of these amounts (Mass by Matter: several matters may go together) with every bay of this ship that is ready, for the electricity SendPlanner
    /// worked out from its total Mass. False, with the reason, when it can't go. SendQueues has checked the target.
    /// </summary>
    public bool LaunchCargo(int fromId, UnloadTarget target, float[] cargo, float costKJ, out string why)
    {
        why = null;
        Ship from = LaunchShip(fromId);
        if (from == null || from.Assembly == null || from.Storage == null) { why = "That ship is too far away to launch (frozen)"; return false; }
        int sourceId = Roster.Resolve(fromId);
        TransportBays.Collect(from.Assembly.Design, TransportBays.ReadyAt(sourceId), manualBays);
        if (manualBays.Count == 0) { why = "The bay is cooling down"; return false; }
        return SendDrone(from, sourceId, target, costKJ, cargo, -1, out why);
    }

    /// <summary>Spends the electricity and sends the drone from the bays in manualBays: Cargo's amounts, or (null) Only's matter, or a share of all.</summary>
    bool SendDrone(Ship from, int sourceId, UnloadTarget target, float costKJ, float[] cargo, int only, out string why)
    {
        why = null;
        if (drones == null) { why = "No drone system"; return false; }
        ShipPower power = from.Power;
        if (power != null && !power.TrySpend(costKJ)) { why = "Not enough charge"; return false; }
        float load = TransportBays.Load(manualBays, out int tier);
        GalacticPosition at = WorldOrigin.ToGalactic(from.Body.worldCenterOfMass);
        float sent = cargo != null ? drones.Launch(sourceId, at, from.Storage, target, cargo, tier) : drones.Launch(sourceId, at, from.Storage, target, load, tier, only);
        TransportBays.StartCooldown(manualBays, TransportBays.ReadyAt(sourceId));
        string to = target.Kind == UnloadKind.Station ? target.StationName + ", to sell there" : target.Kind == UnloadKind.Engine ? EngineDropOff.Label(EngineRunner.Project) : NameOf(target.VesselId);
        string what = cargo != null ? CargoText.Total(cargo) : $"{sent:0} Mass";
        string line = $"Transport drone launched from {NameOf(sourceId)}: {what} to {to}, {costKJ:0} kJ";
        if (Pilot.Ship != null && Pilot.Ship.Assembly != null) Pilot.Ship.Assembly.Announce(line);
        MarkDirty();
        return true;
    }

    /// <summary>What a new ship is called (then "New ship 2", ...).</summary>
    public const string NewShipName = "New ship";

    /// <summary>
    /// Why a new ship can't be started on this docking arm now, or null when it can: the arm must be a built, free arm of a live ship, the
    /// space in front of it empty, and a Docking arm part in the ship's storage (or Creative mode).
    /// </summary>
    public string NewShipRefusal(Ship from, ShipPart arm)
    {
        if (from == null || from.Record == null || arm == null || arm.Kind != PartKind.DockingArm) return "Not a docking arm";
        if (!arm.Built) return "The arm isn't built yet";
        if (docks == null) return "No docking system";
        if (docks.LinkAt(from, arm) != null) return "This arm is docked: undock it first";
        if (Pilot.PendingId >= 0 || pilotTarget >= 0) return "Switching ships";
        if (hyper != null && hyper.Running) return "Switch the hyperdrive off first";
        bool creative = Player.Active != null && Player.Active.Creative;
        IPartSupply supply = from.Assembly != null ? from.Assembly.Supply : null;
        if (!creative && (supply == null || supply.Count(PartKind.DockingArm) < 1)) return "Needs a Docking arm in storage (make one at a Factory)";
        NewShipPose(from, arm, out _, out DockPose pose, out Vector3 at, out Quaternion _);
        if (from.Assembly.Design.IsOccupied(Cell(pose.Apply(new Vec3(0.5f, 0.5f, 0.5f))))) return "No room in front of the arm";
        foreach (Collider c in Physics.OverlapBox(at, Vector3.one * 0.4f, from.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
            if (c != null && c.attachedRigidbody != null) return "No room in front of the arm";
        return null;
    }

    static Int3 Cell(Vec3 p) => new Int3((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));

    /// <summary>
    /// The new ship's one Docking arm, face to face with this arm (its own up kept as near the ship's up as the four turns allow): its design,
    /// its pose in the ship's frame, and where its centre and its frame are in Unity.
    /// </summary>
    static void NewShipPose(Ship from, ShipPart arm, out ShipDesign design, out DockPose pose, out Vector3 centre, out Quaternion rotation)
    {
        pose = DockRules.NewShipPose(arm, out design);
        Rot24 best = pose.Rotation;
        Vec3 c = pose.Apply(design.Parts[0].Center);
        centre = from.transform.TransformPoint(new Vector3(c.X, c.Y, c.Z));
        Int3 z = best.ColumnZ, y = best.ColumnY;
        rotation = from.transform.rotation * Quaternion.LookRotation(new Vector3(z.X, z.Y, z.Z), new Vector3(y.X, y.Y, y.Z));
    }

    /// <summary>
    /// "Build a new ship" on a docking arm: a new ship of one Docking arm (taken from storage) is made docked to it, face to face, and the
    /// player flies it. Docked, it builds from the group's storage with the group's Builder drones. False, with the reason, when it can't.
    /// </summary>
    public bool BuildShipOnArm(Ship from, ShipPart arm, out string why)
    {
        why = NewShipRefusal(from, arm);
        if (why != null) return false;
        bool creative = Player.Active != null && Player.Active.Creative;
        if (!creative && !from.Assembly.Supply.TryTake(PartKind.DockingArm)) { why = "Needs a Docking arm in storage"; return false; }
        NewShipPose(from, arm, out ShipDesign design, out DockPose pose, out Vector3 _, out Quaternion rotation);
        Vec3 t = pose.Translation;
        Vector3 origin = from.transform.TransformPoint(new Vector3(t.X, t.Y, t.Z));
        VesselRecord r = Roster.Add(Roster.UniqueName(NewShipName, -1), design, WorldOrigin.ToGalactic(origin), ToQuat4(rotation));
        r.Order.SetMaintain(WorldOrigin.ToGalactic(origin), ToQuat4(rotation));
        Ship ship = Spawn(r, origin);
        ship.Place(origin, rotation, from.Body.GetPointVelocity(origin));
        docks.Graph.Add(from.Id, arm.Origin, r.Id, new Int3(0, 0, 0), pose);
        dirty = true;
        MarkDirty();
        if (!RequestPilot(r.Id, out string pilotWhy)) why = $"{r.Name} is docked, but you can't fly it yet: {pilotWhy}";
        Save();
        return true;
    }

    // ------------------------------------------------------------------ the Ship catalog

    /// <summary>A ship's save data as it is now (the live ships' poses, charge and welds read first), for the Ship catalog. Null: no such ship.</summary>
    public ShipSaveData ShipData(int id)
    {
        VesselRecord r = Roster.Find(Roster.Resolve(id));
        if (r == null) return null;
        SyncRecords();
        return ShipsSave.ShipToData(r);
    }

    /// <summary>
    /// The catalog's debug button: a catalog ship made whole and built beside the flown ship, facing its way, with the blueprint's settings, crafting
    /// and order (given again where it is: Hold position holds there, Harvest mines from there). Null, with the reason, when it can't be made.
    /// </summary>
    public VesselRecord SpawnFromCatalog(CatalogShipData entry, out string why)
    {
        Ship player = Pilot.Ship;
        if (player == null) { why = "Fly a ship first: the new one is made beside it"; return null; }
        Quaternion rotation = player.transform.rotation;
        Quat4 q4 = ToQuat4(rotation);
        VesselRecord r = ShipCatalog.ToRecord(entry, Roster.NextId, Roster.UniqueName(entry.name, -1), WorldOrigin.ToGalactic(player.transform.position), q4, out why);
        if (r == null) return null;
        float radius = 2f;
        foreach (ShipPart p in r.Design.Parts) radius = Mathf.Max(radius, new Vector3(p.Center.X, p.Center.Y, p.Center.Z).magnitude + 1f);
        Vector3 spot = SpotFor(player, radius);
        GalacticPosition at = WorldOrigin.ToGalactic(spot);
        r.Position = at;
        if (r.Order.Kind == OrderKind.HarvestNearestAsteroids) r.Order.SetHarvest(at, q4); else r.Order.SetMaintain(at, q4);
        Roster.AddLoaded(r);
        Ship ship = Spawn(r, spot);
        ship.Place(spot, rotation, player.Body.linearVelocity);
        dirty = true;
        MarkDirty();
        Save();
        return r;
    }

    /// <summary>A free spot beside the flown ship for a ship of this radius (to its right, left, above, below or behind), clear of bodies and ships.</summary>
    Vector3 SpotFor(Ship player, float radius)
    {
        Transform t = player.transform;
        float own = 4f;
        if (player.Assembly != null)
            foreach (ShipPart p in player.Assembly.Design.Parts) own = Mathf.Max(own, new Vector3(p.Center.X, p.Center.Y, p.Center.Z).magnitude + 1f);
        Vector3[] sides = { t.right, -t.right, t.up, -t.up, -t.forward };
        Vector3 centre = player.Body.worldCenterOfMass;
        foreach (float extra in new[] { 12f, 30f, 60f, 120f })
            foreach (Vector3 side in sides)
            {
                Vector3 p = centre + side * (own + radius + extra);
                if (Physics.CheckSphere(p, radius + 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                GalacticPosition g = WorldOrigin.ToGalactic(p);
                bool free = true;
                foreach (VesselRecord v in Roster.Vessels) if ((v.Position - g).Length < radius + 6.0) free = false;
                if (free) return p;
            }
        return centre + sides[0] * (own + radius + 200f);
    }

    /// <summary>The ships that can launch by hand now: live, with a built Transport bay (the flown ship first).</summary>
    public void LaunchSources(List<int> into)
    {
        into.Clear();
        Ship flown = Pilot.Ship;
        if (flown != null && flown.Assembly != null && TransportPlanner.TotalLoad(flown.Assembly.Design.Parts) > 0f) into.Add(Roster.PilotedId);
        foreach (VesselRecord v in Roster.Vessels)
        {
            if (Roster.Resolve(v.Id) == Roster.PilotedId) continue;
            Ship s = LiveShip(v.Id);
            if (s != null && s.Assembly != null && TransportPlanner.TotalLoad(s.Assembly.Design.Parts) > 0f) into.Add(v.Id);
        }
    }

    /// <summary>Where a launch from this ship may go: the Celestial Engine, the nearest Trade station (to sell there), every other ship (the flown one says so), then the other stations.</summary>
    public void LaunchTargets(int fromId, List<UnloadTarget> into, List<string> names)
    {
        into.Clear(); names.Clear();
        int source = Roster.Resolve(fromId);
        if (source != Roster.PilotedId && Roster.Piloted != null) { into.Add(UnloadTarget.Vessel(Roster.PilotedId)); names.Add(NameOf(Roster.PilotedId) + " (you)"); }
        foreach (VesselRecord v in Roster.Vessels) if (Roster.Resolve(v.Id) != source && Roster.Resolve(v.Id) != Roster.PilotedId) { into.Add(UnloadTarget.Vessel(v.Id)); names.Add(v.Name); }
        TransportTargets.AddPlaces(PlaceOf(source), into, names);
    }

    /// <summary>Where a ship is, live or stored (galactic zero when there is none).</summary>
    public GalacticPosition PlaceOf(int id) => TransportDrones.PlaceOf(UnloadTarget.Vessel(id), out GalacticPosition at) ? at : GalacticPosition.Zero;

    /// <summary>The Trade station of this name (null when there is none loaded).</summary>
    public static Station FindTradeStation(string name)
    {
        foreach (Station s in Station.All) if (s != null && s.Kind == StationKind.Trade && s.StationName == name) return s;
        return null;
    }

    /// <summary>Where the flown ship's Transport bay may send its cargo by hand: the Celestial Engine, the nearest Trade station (to sell there), every other vessel, then the other stations.</summary>
    public void ManualTargets(List<UnloadTarget> into, List<string> names)
    {
        into.Clear(); names.Clear();
        foreach (VesselRecord v in Roster.Vessels) if (Roster.Resolve(v.Id) != Roster.PilotedId) { into.Add(UnloadTarget.Vessel(v.Id)); names.Add(v.Name); }
        TransportTargets.AddPlaces(PlaceOf(Roster.PilotedId), into, names);
    }

    /// <summary>Loads ships.json. True when there is no usable save (a new game starts). A broken or other-version file is set aside (.broken) and a new game starts; the old files of earlier versions are never touched.</summary>
    bool Load()
    {
        if (!File.Exists(SavePath)) return true;
        string whyNot = Read(SavePath);
        if (whyNot == null) return false;
        // The one from the save before it (Profiles.Repair has put that back already when the file isn't JSON at all; this one reads, but holds no usable fleet).
        string backup = SavePath + ".bak";
        if (File.Exists(backup) && Read(backup) == null)
        {
            SaveProfiles.Backup(SavePath, "broken", DateTime.UtcNow);
            Profiles.Warn($"ships.json couldn't be used ({whyNot}), so your ships are as they were one save earlier. The damaged file is kept.");
            return false;
        }
        Debug.LogWarning($"[Stardust] Couldn't read the ships save ({SavePath}): {whyNot}. Starting a new game.");
        Profiles.KeepBroken(SavePath, whyNot);
        loadedData = null;
        drillShipGiven = dockShipsGiven = false;
        return true;
    }

    /// <summary>Reads a ships save into the roster. Null when it did, else why not (and nothing has changed).</summary>
    string Read(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            loadedData = SaveV3.LoadShips(text, JsonUtility.FromJson<ShipsSaveData>);
            if (loadedData == null) throw new InvalidDataException("not a version 3 ships save");
            FleetRoster loaded = ShipsSave.FromData(loadedData, out string note);
            if (loaded == null) throw new InvalidDataException(note);
            if (note != null)
            {
                // A ship that can't be read is left out, and the next save is written without it: the file is kept first.
                string kept = SaveProfiles.Backup(path, "broken", DateTime.UtcNow);
                Profiles.Warn($"Some ships couldn't be loaded. {note}." + (kept != null ? $" The save as it was is kept as {Path.GetFileName(kept)}." : ""));
            }
            if (loaded.Piloted == null) throw new InvalidDataException("no piloted ship");
            drillShipGiven = loadedData.drillShipGiven;
            dockShipsGiven = loadedData.dockShipsGiven;
            Roster = loaded;
            savedRevision = Roster.Revision;
            foreach (VesselRecord r in Roster.Vessels) r.Frozen = true;
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The drill ship, beside the player's ship.</summary>
    void AddDrillVessel(Ship player)
    {
        Roster.Add(StarterFleet.DrillName, StarterFleet.DrillVessel(), FreeSpotBeside(player), ToQuat4(player.transform.rotation));
        dirty = true;
    }

    /// <summary>The test vessel, beside the player: the first free spot to the right, left, above, below or behind.</summary>
    void AddTestVessel(Ship player)
    {
        Roster.Add(StarterFleet.Name, StarterFleet.TestVessel(), FreeSpotBeside(player), ToQuat4(player.transform.rotation));
        AddDrillVessel(player);
    }

    /// <summary>
    /// Grinder 1, Clamp 1 and Tug 1: already docked together as one group beside the player, the Tug behind the Grinder ship and the Clamp ship on its right
    /// flank, all pointing the way the player's ship does.
    /// </summary>
    void AddDockShips()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out DockLinkData clampLink);
        Quaternion rotation = RotationOf(Roster.Piloted);
        GalacticPosition origin = SpotBeside(Roster.Piloted.Position, rotation, 45f);
        Quat4 q4 = ToQuat4(rotation);
        VesselRecord g = Roster.Add(StarterFleet.GrinderName, grinder, origin, q4);
        VesselRecord t = AddDocked(StarterFleet.TugName, tug, origin, rotation, tugLink);
        t.SoloBays().Deposit(Matter.Propellant, StarterFleet.TugPropellant, default); // its chemical thrusters' fuel
        VesselRecord c = AddDocked(StarterFleet.ClampName, clamp, origin, rotation, clampLink);
        c.SoloBays().Deposit(Matter.Propellant, StarterFleet.ClampPropellant, default);
        docks.Graph.Add(g.Id, new Int3(tugLink.ax, tugLink.ay, tugLink.az), t.Id, new Int3(tugLink.bx, tugLink.by, tugLink.bz), PoseOf(tugLink));
        docks.Graph.Add(g.Id, new Int3(clampLink.ax, clampLink.ay, clampLink.az), c.Id, new Int3(clampLink.bx, clampLink.by, clampLink.bz), PoseOf(clampLink));
        dirty = true;
    }

    // ------------------------------------------------------------------ the New Game page's starts

    /// <summary>
    /// The ship the player flies in a new game with a chosen start, at the place the starter ship always began. Standard and Fleet: Tug 1, docked to
    /// Grinder 1 (the grinder group is put around it by AddStartFleet). Nothing: a small drill ship, Drill 1.
    /// </summary>
    void MakeStartPilotedShip(StartKind start, GalacticPosition spawn)
    {
        VesselRecord first;
        if (start == StartKind.Nothing)
        {
            first = Roster.EnsurePiloted(StarterFleet.SmallDrillVessel(), spawn, Quat4.Identity);
            Roster.Rename(first.Id, StarterFleet.DrillName);
            PlayerState.GiveStarterMatter(first.SoloBays());
            return;
        }
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out _);
        DockedFrame(tugLink, Quaternion.identity, out Quaternion q, out _);
        first = Roster.EnsurePiloted(tug, spawn, ToQuat4(q));
        Roster.Rename(first.Id, StarterFleet.TugName);
        first.SoloBays().Deposit(Matter.Propellant, StarterFleet.TugPropellant, default); // its chemical thrusters' fuel
    }

    /// <summary>
    /// The rest of a chosen start's fleet, around the piloted ship. Standard and Fleet: Grinder 1 (with a Transport bay), Clamp 1 and its mirror Clamp 2 docked to the piloted
    /// Tug 1 exactly as AddDockShips docks them, the grinder placed so the Tug stays where it is. Fleet also: Drill 1 and Drill 2 beside them on the
    /// Harvest nearest asteroids order, unloading into Grinder 1, and Pathfinder (a tier 3 Warp Drive) holding position. Nothing adds nothing.
    /// </summary>
    void AddStartFleet(StartKind start)
    {
        if (start == StartKind.Nothing) return;
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out DockLinkData clampLink);
        VesselRecord t = Roster.Piloted;
        // The grinder group is unrotated; the Tug sits at the dock offset in its frame, so the grinder's origin is that far from the Tug the other way.
        DockedFrame(tugLink, Quaternion.identity, out _, out Vector3 tugOffset);
        GalacticPosition origin = t.Position - new Double3(tugOffset.x, tugOffset.y, tugOffset.z);
        VesselRecord g = Roster.Add(StarterFleet.GrinderName, grinder, origin, Quat4.Identity);
        VesselRecord c = AddDocked(StarterFleet.ClampName, clamp, origin, Quaternion.identity, clampLink);
        c.SoloBays().Deposit(Matter.Propellant, StarterFleet.ClampPropellant, default); // its chemical thrusters' fuel
        docks.Graph.Add(g.Id, new Int3(tugLink.ax, tugLink.ay, tugLink.az), t.Id, new Int3(tugLink.bx, tugLink.by, tugLink.bz), PoseOf(tugLink));
        docks.Graph.Add(g.Id, new Int3(clampLink.ax, clampLink.ay, clampLink.az), c.Id, new Int3(clampLink.bx, clampLink.by, clampLink.bz), PoseOf(clampLink));
        // A second one on the other side, to fly while the first fetches (or to fetch too).
        ShipDesign clampTwo = StarterFleet.SecondClampVessel();
        DockLinkData twoLink = StarterFleet.SecondClampLink(grinder, clampTwo);
        VesselRecord c2 = AddDocked(StarterFleet.ClampTwoName, clampTwo, origin, Quaternion.identity, twoLink);
        c2.SoloBays().Deposit(Matter.Propellant, StarterFleet.ClampPropellant, default);
        docks.Graph.Add(g.Id, new Int3(twoLink.ax, twoLink.ay, twoLink.az), c2.Id, new Int3(twoLink.bx, twoLink.by, twoLink.bz), PoseOf(twoLink));
        dirty = true;
        if (start != StartKind.Fleet) return;

        for (int i = 1; i <= 2; i++)
        {
            VesselRecord drill = Roster.Add("Drill " + i, StarterFleet.DrillVessel(), SpotBeside(t.Position, Quaternion.identity, 45f), Quat4.Identity);
            drill.Order.SetHarvest(drill.Position, drill.Rotation);
            drill.Order.SetUnload(UnloadTarget.Vessel(g.Id)); // their Transport bays send the ore to Grinder 1
        }
        Roster.Add(StarterFleet.PathfinderName, StarterFleet.PathfinderVessel(), SpotBeside(t.Position, Quaternion.identity, 70f), Quat4.Identity); // holds position (Add's order)
    }

    /// <summary>Where a docked ship sits in its base ship's frame: its rotation (the base's turned by the link) and its offset from the base's origin.</summary>
    static void DockedFrame(DockLinkData link, Quaternion baseRotation, out Quaternion rotation, out Vector3 offset)
    {
        DockPose pose = PoseOf(link);
        rotation = baseRotation * Quaternion.LookRotation(new Vector3(pose.Rotation.ColumnZ.X, pose.Rotation.ColumnZ.Y, pose.Rotation.ColumnZ.Z), new Vector3(pose.Rotation.ColumnY.X, pose.Rotation.ColumnY.Y, pose.Rotation.ColumnY.Z));
        offset = baseRotation * new Vector3(pose.Translation.X, pose.Translation.Y, pose.Translation.Z);
    }

    static DockPose PoseOf(DockLinkData d) => new DockPose(Rot24.FromIndex(d.rot), new Vec3(d.tx, d.ty, d.tz));

    VesselRecord AddDocked(string name, ShipDesign design, GalacticPosition baseOrigin, Quaternion baseRotation, DockLinkData link)
    {
        DockedFrame(link, baseRotation, out Quaternion q, out Vector3 offset);
        return Roster.Add(name, design, baseOrigin + new Double3(offset.x, offset.y, offset.z), ToQuat4(q));
    }

    /// <summary>A spot 80 m to the right, left, above, below or behind a ship at a galactic point, with no ship nearer than the clearance.</summary>
    GalacticPosition SpotBeside(GalacticPosition at, Quaternion rotation, float clearance)
    {
        Vector3[] sides = { rotation * Vector3.right, rotation * Vector3.left, rotation * Vector3.up, rotation * Vector3.down, rotation * Vector3.back };
        foreach (float distance in new[] { 80f, 120f, 170f })
            foreach (Vector3 side in sides)
            {
                Vector3 d = side * distance;
                GalacticPosition g = at + new Double3(d.x, d.y, d.z);
                bool free = true;
                foreach (VesselRecord r in Roster.Vessels) if ((r.Position - g).Length < clearance) free = false;
                if (free) return g;
            }
        return at + new Double3(0, 220, 0);
    }

    GalacticPosition FreeSpotBeside(Ship player)
    {
        Transform ship = player.transform;
        Vector3[] sides = { ship.right, -ship.right, ship.up, -ship.up, -ship.forward };
        foreach (float distance in new[] { testVesselDistance, testVesselDistance * 1.6f, testVesselDistance * 2.2f })
            foreach (Vector3 side in sides)
            {
                Vector3 p = player.Body.worldCenterOfMass + side * distance;
                GalacticPosition g = WorldOrigin.ToGalactic(p);
                bool free = !Physics.CheckSphere(p, 6f, ~0, QueryTriggerInteraction.Ignore);
                foreach (VesselRecord r in Roster.Vessels) if ((r.Position - g).Length < 12.0) free = false;
                if (free) return g;
            }
        return WorldOrigin.ToGalactic(player.Body.worldCenterOfMass + sides[0] * testVesselDistance * 3f);
    }

    // ------------------------------------------------------------------ scuttling

    /// <summary>The ship is blowing up (Scuttle): it can't be flown, and it stays live until it is gone.</summary>
    public bool IsScuttling(int id) => scuttling.Contains(Roster.Resolve(id));

    /// <summary>Why a ship can't be scuttled now (null when it can): the flown ship can't (pilot another first), nor one jumping with the player.</summary>
    public string ScuttleRefusal(int id)
    {
        id = Roster.Resolve(id);
        if (Roster.Find(id) == null) return "No such ship";
        if (id == Roster.PilotedId) return "Pilot another ship first";
        if (id == Pilot.PendingId || id == pilotTarget) return "Switching ships";
        if (scuttling.Contains(id)) return "Already being scuttled";
        if (carried.ContainsKey(id)) return "Jumping with you";
        return null;
    }

    /// <summary>
    /// Destroys a ship the player owns, for good: it is undocked (the ships docked to it stay), its clamps let go, and every part still on it blows up
    /// (ShipScuttler, over a second or so) before it leaves the fleet. A ship that is only data (far away) leaves at once.
    /// </summary>
    public bool Scuttle(int id, out string why)
    {
        id = Roster.Resolve(id);
        why = ScuttleRefusal(id);
        if (why != null) return false;
        VesselRecord r = Roster.Find(id);
        if (docks != null && docks.IsDocked(id)) docks.Undock(id);
        Ship ship = LiveShip(id);
        if (ship == null) { RemoveShip(id); return true; }
        scuttling.Add(id);
        OrderMaintain(r); // no more orders: it just drifts while it comes apart
        ShipScuttler.Begin(this, ship);
        return true;
    }

    /// <summary>The ship is gone (blown up, or never loaded): its object, welds, record, groups and every order that pointed at it go.</summary>
    internal void RemoveShip(int id)
    {
        scuttling.Remove(id);
        if (id == Roster.PilotedId) { Debug.LogWarning("[Stardust] The ship being flown can't be removed."); return; } // the refusals keep it from getting here
        if (docks != null && docks.IsDocked(id)) docks.Undock(id); // an arm that caught it while it was coming apart
        carried.Remove(id);
        wantedFrozen.Remove(id);
        restorer?.Forget(id);
        if (live.TryGetValue(id, out Ship v))
        {
            live.Remove(id);
            if (v != null)
            {
                if (v.Clamps != null) v.Clamps.ReleaseEveryClamp();
                heldScratch.Clear();
                v.CollectWelds(heldScratch);
                foreach ((int _, BodyWeld weld) in heldScratch) if (weld != null && weld.Alive) weld.Release();
                heldScratch.Clear();
                v.gameObject.SetActive(false);
                Destroy(v.gameObject);
            }
        }
        if (Roster.RemoveVessel(id)) MarkDirty();
    }
}
