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
    public string SavePath => Path.Combine(Application.persistentDataPath, saveFile);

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
    readonly Dictionary<int, float> manualReadyAt = new Dictionary<int, float>();
    readonly List<ShipPart> manualBays = new List<ShipPart>();
    readonly List<(int bayPartId, BodyWeld weld)> heldScratch = new List<(int, BodyWeld)>();
    readonly List<int> dockGroupScratch = new List<int>();

    public event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void OnEnable()
    {
        Active = this;
        WebShell.PageHidden += SaveIfStarted;
        Pilot.Changed += OnPilotChanged;
    }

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
        bool fresh = Load();
        if (fresh)
        {
            Roster = new FleetRoster();
            if (player.LoadedSave) player.StartNewGame(); // a player save without ships (or another version) is a new game too
        }
        docks = GetComponent<DockGroups>();
        if (docks == null) docks = gameObject.AddComponent<DockGroups>();
        docks.Init(this, loadedData != null ? loadedData.links : null);

        // The ship the player flies: a new game makes the starter ship; a load takes the saved one. It is made at Unity's origin and put at its place at the first
        // physics step, after the origin has moved there (relocate).
        if (Roster.Piloted == null)
        {
            VesselRecord first = Roster.EnsurePiloted(StarterShip.Create(), WorldOrigin.ToGalactic(new Vector3(-2.5f, -2.5f, -2.5f)), Quat4.Identity);
            PlayerState.GiveStarterMatter(first.SoloBays()); // the starter ship's bays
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

        if (fresh) AddTestVessel(flownShip);
        else if (!drillShipGiven) AddDrillVessel(flownShip);
        drillShipGiven = true;
        if (!dockShipsGiven) AddDockShips();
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
            return new FleetTarget { Valid = true, Body = v.Body, Velocity = v.Body.linearVelocity, Radius = v.Radius, ToTarget = WorldOrigin.ToVector3(WorldOrigin.ToGalactic(v.Body.worldCenterOfMass) - me) };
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
            if (carried.ContainsKey(r.Id)) continue;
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
        if (pilotTarget >= 0 || relocate || Pilot.PendingId >= 0) return "Switching ships";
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
        manualReadyAt.Clear();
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
        Transform ship = player.transform;
        if (to == HyperState.Engaged && carried.Count == 0)
        {
            GalacticPosition shipAt = WorldOrigin.ToGalactic(player.Body.position);
            foreach (int id in FarRules.CarriedByJump(Roster, i => LiveShip(i) != null ? (WorldOrigin.ToGalactic(LiveShip(i).Body.position) - shipAt).Length : double.PositiveInfinity))
            {
                Ship v = LiveShip(id);
                if (v == null) continue;
                if (docks != null && docks.IsDocked(id)) continue; // a ship docked to the player's rides on its body: it comes along as part of it
                carried[id] = (ship.InverseTransformPoint(v.Body.position), Quaternion.Inverse(ship.rotation) * v.Body.rotation);
                v.Carried = true;
                v.gameObject.SetActive(false);
            }
        }
        else if (to == HyperState.Off && carried.Count > 0)
        {
            Vector3 velocity = player.Body.linearVelocity;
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

    /// <summary>Writes ships.json now.</summary>
    public void Save()
    {
        try
        {
            SyncRecords();
            ShipsSaveData data = ShipsSave.ToData(Roster);
            data.drillShipGiven = drillShipGiven;
            data.dockShipsGiven = dockShipsGiven;
            if (docks != null) data.links = docks.Graph.ToData();
            if (drones != null) data.drones = drones.ToData();
            string json = JsonUtility.ToJson(data, true);
            string temp = SavePath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(SavePath)) File.Delete(SavePath);
            File.Move(temp, SavePath);
            dirty = false;
            savedRevision = Roster.Revision;
            lastSave = Time.unscaledTime;
            nextSave = lastSave + saveEvery;
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the fleet: {e.Message}"); }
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
    public ManualLaunchPlan PlanManualLaunch(UnloadTarget target)
    {
        Ship player = Pilot.Ship;
        if (player == null || player.Assembly == null) return TransportPlanner.Manual(false, false, 0f, 0f, 0.0, 0f, 0f, 0f);
        bool hasBay = TransportBays.Collect(player.Assembly.Design, manualReadyAt, manualBays);
        float cooldown = hasBay && manualBays.Count == 0 ? TransportBays.CooldownLeft(player.Assembly.Design, manualReadyAt) : 0f;
        float load = TransportBays.Load(manualBays, out int _);
        bool hasTarget;
        double metres = 0.0;
        if (target.Kind == UnloadKind.Station)
        {
            Station station = FindTradeStation(target.StationName);
            hasTarget = station != null;
            if (hasTarget) metres = (WorldOrigin.ToGalactic(station.MarkerPosition) - WorldOrigin.ToGalactic(player.Body.worldCenterOfMass)).Length;
        }
        else
        {
            int targetId = target.Kind == UnloadKind.Vessel ? target.VesselId : -1;
            hasTarget = targetId > 0 && Roster.Find(targetId) != null && Roster.Resolve(targetId) != Roster.PilotedId;
            if (hasTarget) metres = Sample(targetId, player.Body.worldCenterOfMass).ToTarget.magnitude;
        }
        ShipPower power = player.Power;
        return TransportPlanner.Manual(hasBay, hasTarget, load, player.Storage.Used, metres,
            power != null ? power.Stored : 0f, power != null ? power.Capacity : 0f, cooldown);
    }

    /// <summary>
    /// The Launch button: spends the launch's electricity and sends a drone with the player's cargo (each matter's share, up to the bays' load) to the ship.
    /// False, with the reason, when it can't go. The bays used cool down.
    /// </summary>
    public bool ManualLaunch(int targetId, out string why) => ManualLaunch(UnloadTarget.Vessel(targetId), out why);

    /// <summary>The same, for a vessel or a Trade station (the drone sells the cargo when it gets there).</summary>
    public bool ManualLaunch(UnloadTarget target, out string why)
    {
        ManualLaunchPlan plan = PlanManualLaunch(target);
        why = plan.Why;
        Ship player = Pilot.Ship;
        if (!plan.CanLaunch || player == null) return false;
        if (drones == null) { why = "No drone system"; return false; }
        ShipPower power = player.Power;
        if (power != null && !power.TrySpend(plan.CostKJ)) { why = "Not enough charge"; return false; }
        float load = TransportBays.Load(manualBays, out int tier);
        float sent = drones.Launch(Roster.PilotedId, WorldOrigin.ToGalactic(player.Body.worldCenterOfMass), player.Storage, target, load, tier);
        TransportBays.StartCooldown(manualBays, manualReadyAt);
        string to = target.Kind == UnloadKind.Station ? target.StationName + ", to sell there" : NameOf(target.VesselId);
        player.Assembly.Announce($"Transport drone launched: {sent:0} Mass to {to}, {plan.CostKJ:0} kJ");
        MarkDirty();
        return true;
    }

    /// <summary>The Trade station of this name (null when there is none loaded).</summary>
    public static Station FindTradeStation(string name)
    {
        foreach (Station s in Station.All) if (s != null && s.Kind == StationKind.Trade && s.StationName == name) return s;
        return null;
    }

    /// <summary>Where the flown ship's Transport bay may send its cargo by hand: every other vessel, then every Trade station (to sell there).</summary>
    public void ManualTargets(List<UnloadTarget> into, List<string> names)
    {
        into.Clear(); names.Clear();
        foreach (VesselRecord v in Roster.Vessels) if (Roster.Resolve(v.Id) != Roster.PilotedId) { into.Add(UnloadTarget.Vessel(v.Id)); names.Add(v.Name); }
        foreach (Station s in Station.All)
            if (s != null && s.Kind == StationKind.Trade) { into.Add(UnloadTarget.Station(s.StationName)); names.Add(s.StationName + " (sell)"); }
    }

    /// <summary>Loads ships.json. True when there is no usable save (a new game starts). A broken or other-version file is set aside (.broken) and a new game starts; the old files of earlier versions are never touched.</summary>
    bool Load()
    {
        if (!File.Exists(SavePath)) return true;
        try
        {
            string text = File.ReadAllText(SavePath);
            loadedData = SaveV3.LoadShips(text, JsonUtility.FromJson<ShipsSaveData>);
            if (loadedData == null) throw new InvalidDataException("not a version 3 ships save");
            FleetRoster loaded = ShipsSave.FromData(loadedData, out string note);
            if (loaded == null) throw new InvalidDataException(note);
            if (note != null) Debug.LogWarning($"[Stardust] Ships save: {note}");
            if (loaded.Piloted == null) throw new InvalidDataException("no piloted ship");
            drillShipGiven = loadedData.drillShipGiven;
            dockShipsGiven = loadedData.dockShipsGiven;
            Roster = loaded;
            savedRevision = Roster.Revision;
            foreach (VesselRecord r in Roster.Vessels) r.Frozen = true;
            return false;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Stardust] Couldn't read the ships save ({SavePath}): {e.Message}. Starting a new game.");
            try { File.Copy(SavePath, SavePath + ".broken", true); } catch { /* the copy is a courtesy */ }
            loadedData = null;
            drillShipGiven = dockShipsGiven = false;
            return true;
        }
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
        VesselRecord c = AddDocked(StarterFleet.ClampName, clamp, origin, rotation, clampLink);
        docks.Graph.Add(g.Id, new Int3(tugLink.ax, tugLink.ay, tugLink.az), t.Id, new Int3(tugLink.bx, tugLink.by, tugLink.bz), PoseOf(tugLink));
        docks.Graph.Add(g.Id, new Int3(clampLink.ax, clampLink.ay, clampLink.az), c.Id, new Int3(clampLink.bx, clampLink.by, clampLink.bz), PoseOf(clampLink));
        dirty = true;
    }

    static DockPose PoseOf(DockLinkData d) => new DockPose(Rot24.FromIndex(d.rot), new Vec3(d.tx, d.ty, d.tz));

    VesselRecord AddDocked(string name, ShipDesign design, GalacticPosition baseOrigin, Quaternion baseRotation, DockLinkData link)
    {
        DockPose pose = PoseOf(link);
        Quaternion q = baseRotation * Quaternion.LookRotation(new Vector3(pose.Rotation.ColumnZ.X, pose.Rotation.ColumnZ.Y, pose.Rotation.ColumnZ.Z), new Vector3(pose.Rotation.ColumnY.X, pose.Rotation.ColumnY.Y, pose.Rotation.ColumnY.Z));
        Vector3 offset = baseRotation * new Vector3(pose.Translation.X, pose.Translation.Y, pose.Translation.Z);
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
}
