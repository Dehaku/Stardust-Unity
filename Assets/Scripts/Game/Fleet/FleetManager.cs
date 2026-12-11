using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>What a vessel (or the player's ship) looks like to a follower this physics step.</summary>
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
/// The fleet: the roster (Stardust.Core's FleetRoster), the live vessel for each one near the focus, and fleet.json.
/// - A vessel more than FarRules.FreezeDistance (2 km) from the focus, or BubbleFreeze (3 km) from Unity's origin, is stored as data
///   (GalacticPosition, rotation, cargo, order) and its object is switched off; it becomes a live body again within ThawDistance (1.5 km) of
///   the focus and BubbleThaw (2.6 km) of the origin. Nothing live is far from the origin.
/// - Vessels that follow the player (directly or through a chain) and are within 1 km come along on a hyperdrive jump: when the drive engages
///   they are switched off and remembered in the player ship's own frame; when it drops out they are put back at the same relative place,
///   with the ship's velocity. Everything else is left behind and freezes as the ship leaves.
/// - The player can fly any owned ship (Pilot in the Fleet menu): the player's ship object takes that ship's design, hold and pose, and the ship that was
///   flown becomes a vessel (a live one beside the player, or data when far). Ids belong to ships; FleetRoster.Me is "whichever ship the player flies".
/// - Saves to fleet.json (through a temporary file) on changes, every 20 seconds and on quit; a broken file is kept as fleet.json.broken and the
///   game starts with no vessels; a missing one starts the test vessel beside the player.
/// Put it on a scene object. Positions are galactic, so a floating-origin shift changes nothing here.
/// </summary>
[DefaultExecutionOrder(100)]
public class FleetManager : MonoBehaviour
{
    public static FleetManager Active { get; private set; }

    [Tooltip("The fleet vessel prefab (made by Stardust/Build Game Scene).")]
    [SerializeField] GameObject vesselPrefab;
    [SerializeField] string saveFile = "fleet.json";
    [Tooltip("Seconds between saves while nothing changes.")]
    [SerializeField, Range(5f, 120f)] float saveEvery = 20f;
    [Tooltip("Metres from the player the test vessel starts, when a game has no fleet save.")]
    [SerializeField, Range(10f, 100f)] float testVesselDistance = 40f;

    public FleetRoster Roster { get; private set; } = new FleetRoster();
    public string SavePath => Path.Combine(Application.persistentDataPath, saveFile);

    readonly Dictionary<int, FleetVessel> live = new Dictionary<int, FleetVessel>();
    readonly Dictionary<int, (Vector3 position, Quaternion rotation)> carried = new Dictionary<int, (Vector3, Quaternion)>();
    Hyperdrive hyper;
    bool started, dirty;
    FleetSaveData loadedData;
    TransportDrones drones;
    bool drillShipGiven, dockShipsGiven;
    DockGroups docks;
    readonly Dictionary<int, bool> wantedFrozen = new Dictionary<int, bool>();
    float nextSave, lastSave;
    int savedRevision = -1;
    int pilotTarget = -1;
    bool relocate, pendingSwap, swapping;
    GalacticPosition relocateAt;
    Quat4 relocateRotation;
    WeldRestorer restorer;
    bool quitSaved;
    readonly Dictionary<int, float> manualReadyAt = new Dictionary<int, float>();
    readonly List<ShipPart> manualBays = new List<ShipPart>();
    readonly List<(int bayPartId, BodyWeld weld)> heldScratch = new List<(int, BodyWeld)>();

    public event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void OnEnable()
    {
        Active = this;
        WebShell.PageHidden += SaveIfStarted;
    }

    /// <summary>The web page hid or is closing (a closed tab never quits): the fleet is written now.</summary>
    void SaveIfStarted() { if (started) Save(); }

    void OnDisable()
    {
        WebShell.PageHidden -= SaveIfStarted;
        if (hyper != null) hyper.StateChanged -= OnHyper;
        hyper = null;
        if (started && !quitSaved && !BodyWeld.Quitting) Save(); // after a quit save the ship's bays have let go of what they held: don't write that over it
        restorer?.Clear();
        restorer = null;
        if (Active == this) Active = null;
        started = false;
    }

    void Start()
    {
        PlayerShip player = PlayerShip.Active;
        if (player == null) { enabled = false; return; }
        bool fresh = Load();
        docks = GetComponent<DockGroups>();
        if (docks == null) docks = gameObject.AddComponent<DockGroups>();
        MooringClamps clampSet = player.GetComponent<MooringClamps>();
        docks.Init(this, clampSet != null ? clampSet.Controls : null, loadedData != null ? loadedData.links : null);
        if (fresh) AddTestVessel(player);
        else if (!drillShipGiven) AddDrillVessel(player);
        drillShipGiven = true;
        if (!dockShipsGiven) AddDockShips(player);
        dockShipsGiven = true;
        PrepareFlownShip(player);
        restorer = new WeldRestorer(this);
        if (Roster.Piloted != null) restorer.Add(Roster.PilotedId, Roster.Piloted.Welds, Roster.Piloted.Position, Roster.Piloted.Rotation);
        foreach (VesselRecord r in Roster.Vessels) restorer.Add(r.Id, r.Welds, r.Position, r.Rotation);
        drones = GetComponent<TransportDrones>();
        if (drones == null) drones = gameObject.AddComponent<TransportDrones>();
        drones.Restore(loadedData != null ? loadedData.drones : null);
        hyper = player.GetComponent<Hyperdrive>();
        if (hyper != null) hyper.StateChanged += OnHyper;
        started = true;
        dirty = fresh;
        nextSave = Time.unscaledTime + saveEvery;
    }

    void OnApplicationQuit() { if (started) { Save(); quitSaved = true; } }

    // ------------------------------------------------------------------ the roster

    /// <summary>Tell the fleet something about the roster changed (a name, an order): the menu refreshes and the fleet is saved soon.</summary>
    public void MarkDirty() { dirty = true; Changed?.Invoke(); }

    public string NameOf(int id) => Roster.NameOf(id);

    /// <summary>The vessel is switched off and travelling with the player's ship (a hyperdrive jump).</summary>
    public bool IsCarried(int id) => carried.ContainsKey(id);

    /// <summary>The live vessel for an id, or null (frozen, carried or not a vessel).</summary>
    public FleetVessel LiveVessel(int id) => live.TryGetValue(id, out FleetVessel v) && v != null && v.gameObject.activeSelf ? v : null;

    /// <summary>The physics body of a ship while it is live (the player's, or a vessel that is switched on), else null.</summary>
    public Rigidbody LiveBody(int id)
    {
        if (Roster.Resolve(id) == Roster.PilotedId) return PlayerShip.Active != null ? PlayerShip.Active.Body : null;
        FleetVessel v = LiveVessel(id);
        return v != null ? v.Body : null;
    }

    /// <summary>The hold of the player's ship or a vessel (for moving cargo between them).</summary>
    public ShipStorage Cargo(int id)
    {
        if (Roster.Resolve(id) == Roster.PilotedId) return PlayerShip.Active != null ? PlayerShip.Active.State.Storage : null;
        return Roster.Find(id)?.Cargo;
    }

    /// <summary>Gives a vessel the order to maintain position where it is now.</summary>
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
        FleetVessel v = LiveVessel(record.Id);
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
        if (Roster.Resolve(id) == Roster.PilotedId)
        {
            PlayerShip p = PlayerShip.Active;
            if (p == null) return default;
            return new FleetTarget
            {
                Valid = true, Body = p.Body, Velocity = p.Body.linearVelocity, Radius = p.Assembly != null ? p.Assembly.Extent * 0.5f : 3f,
                ToTarget = WorldOrigin.ToVector3(WorldOrigin.ToGalactic(p.Body.worldCenterOfMass) - me),
            };
        }
        VesselRecord r = Roster.Find(id);
        if (r == null) return default;
        FleetVessel v = LiveVessel(id);
        if (v != null)
            return new FleetTarget { Valid = true, Body = v.Body, Velocity = v.Body.linearVelocity, Radius = v.Radius, ToTarget = WorldOrigin.ToVector3(WorldOrigin.ToGalactic(v.Body.worldCenterOfMass) - me) };
        return new FleetTarget { Valid = true, Radius = 3f, ToTarget = WorldOrigin.ToVector3(r.Position - me) };
    }

    // ------------------------------------------------------------------ live and frozen

    void FixedUpdate()
    {
        if (!started) return;
        if (relocate) PlaceAtSavedSpot();
        if (pilotTarget >= 0) { int id = pilotTarget; pilotTarget = -1; Pilot(id); }
        if (!relocate) restorer?.Step(Time.fixedDeltaTime);
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        Vector3 at = focus.TryGetComponent(out Rigidbody fb) ? fb.position : focus.position;
        GalacticPosition focusAt = WorldOrigin.ToGalactic(at);
        // Ships held together by docking arms freeze and thaw as one: only when every one of them wants to.
        wantedFrozen.Clear();
        foreach (VesselRecord r in Roster.Vessels)
        {
            FleetVessel wv = live.TryGetValue(r.Id, out FleetVessel lv2) ? lv2 : null;
            bool wLive = wv != null && wv.gameObject.activeSelf;
            GalacticPosition wAt = wLive ? WorldOrigin.ToGalactic(wv.Body.position) : r.Position;
            wantedFrozen[r.Id] = FarRules.IsFrozen(!wLive, (wAt - focusAt).Length, (wAt - WorldOrigin.Origin).Length);
        }
        var dockGroup = new List<int>();
        foreach (VesselRecord r in Roster.Vessels)
        {
            if (carried.ContainsKey(r.Id)) continue;
            FleetVessel v = live.TryGetValue(r.Id, out FleetVessel lv) ? lv : null;
            bool isLive = v != null && v.gameObject.activeSelf;
            bool frozen = wantedFrozen[r.Id];
            if (docks != null && docks.IsDocked(r.Id))
            {
                docks.GroupOf(r.Id, dockGroup);
                foreach (int g in dockGroup) if (g == Roster.PilotedId || !wantedFrozen.TryGetValue(g, out bool w) || !w) frozen = false;
            }
            if (frozen && isLive && docks != null && docks.IsDocked(r.Id)) docks.UnformAll(); // members must be free of the root before it is switched off
            if (frozen && isLive) Freeze(r, v);
            else if (!frozen && !isLive) Thaw(r);
            r.Frozen = frozen;
        }
    }

    void Freeze(VesselRecord r, FleetVessel v)
    {
        Store(r, v);
        r.Velocity = Vec3.Zero;
        v.gameObject.SetActive(false);
        dirty = true;
    }

    void Thaw(VesselRecord r)
    {
        if (vesselPrefab == null) return;
        if (!live.TryGetValue(r.Id, out FleetVessel v) || v == null) v = Spawn(r);
        else v.gameObject.SetActive(true);
        v.Place(WorldOrigin.ToUnity(r.Position), new Quaternion(r.Rotation.X, r.Rotation.Y, r.Rotation.Z, r.Rotation.W).normalized, Vector3.zero);
    }

    static void Store(VesselRecord r, FleetVessel v)
    {
        r.Position = WorldOrigin.ToGalactic(v.Body.position);
        Quaternion q = v.Body.rotation;
        r.Rotation = new Quat4(q.x, q.y, q.z, q.w);
        Vector3 vel = v.Body.linearVelocity;
        r.Velocity = new Vec3(vel.x, vel.y, vel.z);
    }

    // ------------------------------------------------------------------ flying another ship

    /// <summary>The vessel object of a ship (live or switched off), or null when it has none (it was never near the player).</summary>
    FleetVessel ObjectOf(int id) => live.TryGetValue(id, out FleetVessel v) && v != null ? v : null;

    /// <summary>Makes the object of a vessel, bound to its record and in the dictionary (active, at its record's place).</summary>
    FleetVessel Spawn(VesselRecord r)
    {
        GameObject go = Instantiate(vesselPrefab, WorldOrigin.ToUnity(r.Position), Quaternion.identity);
        FleetVessel v = go.GetComponent<FleetVessel>();
        v.Bind(r, this);
        live[r.Id] = v;
        return v;
    }

    /// <summary>Why the player can't fly this ship now (null when they can).</summary>
    public string PilotRefusal(int id)
    {
        if (pilotTarget >= 0 || relocate) return "Switching ships";
        return PilotRules.Refusal(Roster, id, hyper != null && hyper.Running);
    }

    /// <summary>
    /// The Pilot button: the player's ship takes this ship's place at the next physics step. When it is far from Unity's origin the origin moves
    /// to it first (the shift is done at the start of that step, then the swap), so nothing is ever put at a far float position.
    /// </summary>
    public bool RequestPilot(int id, out string why)
    {
        why = PilotRefusal(id);
        if (why != null) return false;
        VesselRecord x = Roster.Find(id);
        FleetVessel xv = ObjectOf(id);
        GalacticPosition at = xv != null && xv.gameObject.activeSelf ? WorldOrigin.ToGalactic(xv.Body.position) : x.Position;
        if ((at - WorldOrigin.Origin).MaxAbs > 1000.0) WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(at));
        pilotTarget = id;
        return true;
    }

    /// <summary>The Marker box of a ship's row.</summary>
    public void SetMarker(VesselRecord record, bool shown)
    {
        record.ShowMarker = shown;
        MarkDirty();
    }

    /// <summary>
    /// The player's ship becomes the ship with this id (called at the start of a physics step, after the origin has moved). The player's ship object
    /// keeps every component and takes the other ship's design, hold, pose and speed; the ship that was flown becomes a vessel object with the old
    /// player's design, hold, pose and speed, and the order it had before (PilotRules.Leave). Credits, the part inventory, crafting and the galaxy
    /// stay with the player. Bodies welded in cargo bays go with the ship they are in; the tractor, clamps and tools are let go.
    /// </summary>
    void Pilot(int id)
    {
        PlayerShip p = PlayerShip.Active;
        VesselRecord x = Roster.Find(id), s = Roster.Piloted;
        string why = p == null || x == null || s == null || vesselPrefab == null ? "Can't switch ships" : PilotRules.Refusal(Roster, id, hyper != null && hyper.Running);
        if (why != null) { if (p != null) p.Assembly.Announce(why); return; }

        // Ships held together by docking arms are let go for the swap (each keeps the group's speed); DockGroups holds them again, with the new root, right after.
        if (docks != null) docks.UnformAll();

        // The ship to fly, as it is now.
        FleetVessel xv = ObjectOf(id);
        if (xv != null && xv.gameObject.activeSelf) Store(x, xv); else x.Velocity = Vec3.Zero;
        var xWelds = new List<BodyWeld>();
        if (xv != null)
        {
            SyncVessel(x, xv); // its charge and the bodies it holds go into its record before the object goes
            xv.TakeWelds(xWelds);
        }

        // The ship that is left: nothing it holds stays hooked to the player's controls.
        if (p.Tether != null) p.Tether.Release("switched ships");
        MooringClamps clamps = p.GetComponent<MooringClamps>();
        if (p.TryGetComponent(out ShipTools tools)) tools.Select(ToolKind.None);
        if (p.Build != null && p.Build.Active) p.Build.Leave();
        var sWelds = new List<BodyWeld>();
        CargoBays bays = p.GetComponent<CargoBays>();
        ShipPower power = p.GetComponent<ShipPower>();
        SyncPiloted(s, p); // the ship that is left keeps its charge and the bodies in its bays
        if (bays != null) bays.TakeWelds(sWelds);
        if (clamps != null) clamps.TakeWelds(sWelds); // what the clamps hold stays held, on the ship that is left
        manualReadyAt.Clear();

        Rigidbody body = p.Body;
        GalacticPosition holdAt = WorldOrigin.ToGalactic(body.worldCenterOfMass);
        s.Position = WorldOrigin.ToGalactic(body.position);
        s.Rotation = ToQuat4(body.rotation);
        s.Velocity = new Vec3(body.linearVelocity.x, body.linearVelocity.y, body.linearVelocity.z);
        s.Design = p.Assembly.Design;
        s.Cargo.CopyFrom(p.State.Storage);
        s.RefreshCapacity();

        // The ships change places in the roster; the ship that was left gets its order back. The fleet is written first, marked as cut short until the player's own files are too.
        Roster.Pilot(id);
        PilotRules.Leave(Roster, s, holdAt);
        swapping = true;
        pendingSwap = true;
        Save();

        // The left ship's body (at the pose the player's ship has this instant), and the bodies welded in its bays.
        FleetVessel sv = ObjectOf(s.Id) ?? Spawn(s);
        sv.gameObject.SetActive(true);
        sv.Place(WorldOrigin.ToUnity(s.Position), RotationOf(s), new Vector3(s.Velocity.X, s.Velocity.Y, s.Velocity.Z));
        sv.AdoptWelds(sWelds);
        s.Frozen = false;
        // The player's ship takes the other ship.
        p.State.Storage.CopyFrom(x.Cargo);
        if (power != null) power.RestoreStored(x.ChargeKJ); // the charge goes with the ship: applied as the new design's batteries are measured
        p.Assembly.SwitchDesign(x.Design);
        x.Frozen = false;
        PlacePlayer(p, WorldOrigin.ToUnity(x.Position), RotationOf(x), new Vector3(x.Velocity.X, x.Velocity.Y, x.Velocity.Z));
        foreach (BodyWeld weld in xWelds)
        {
            if (weld.Clamped && clamps != null) clamps.Adopt(weld);
            else if (!weld.Clamped && bays != null) bays.Adopt(weld);
            else weld.Release();
        }
        if (xv != null) { live.Remove(id); xv.gameObject.SetActive(false); Destroy(xv.gameObject); } // only now: a body still parented to it would be switched off with it

        p.Save();
        p.Assembly.SaveDesign();
        pendingSwap = false;
        swapping = false;
        Save();
        MarkDirty();
        p.Assembly.Announce($"Now flying {x.Name}");
    }

    /// <summary>Puts the player's ship at a pose and speed (Unity coordinates) as a teleport: nothing glides, streaks or trails.</summary>
    static void PlacePlayer(PlayerShip p, Vector3 position, Quaternion rotation, Vector3 velocity)
    {
        Rigidbody b = p.Body;
        p.transform.SetPositionAndRotation(position, rotation);
        b.position = position;
        b.rotation = rotation;
        b.linearVelocity = velocity;
        b.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        foreach (TrailRenderer t in p.GetComponentsInChildren<TrailRenderer>(true)) t.Clear();
        foreach (ParticleSystem ps in p.GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(true);
        if (p.Pilot != null) p.Pilot.SnapCamera();
    }

    static Quaternion RotationOf(VesselRecord r) => new Quaternion(r.Rotation.X, r.Rotation.Y, r.Rotation.Z, r.Rotation.W).normalized;

    /// <summary>
    /// At the start of a game: the ship the player flies gets its record (a new game, or a save from before piloting), or takes up the saved one: the
    /// player's own design file is the truth for the design (the player may have built since the fleet was saved), unless a swap was cut short, when the
    /// fleet's ship is. A saved fleet puts the player back where the ship was left.
    /// </summary>
    void PrepareFlownShip(PlayerShip player)
    {
        if (Roster.Piloted == null)
        {
            Roster.EnsurePiloted(player.Assembly.Design, WorldOrigin.ToGalactic(player.Body.position), ToQuat4(player.Body.rotation));
            dirty = true;
            return;
        }
        VesselRecord flown = Roster.Piloted;
        ShipPower power = player.GetComponent<ShipPower>();
        if (power != null) power.RestoreStored(flown.ChargeKJ);
        if (loadedData != null && loadedData.pendingSwap)
        {
            player.State.Storage.CopyFrom(flown.Cargo);
            player.Assembly.SwitchDesign(flown.Design);
            player.Save();
            dirty = true;
        }
        else flown.Design = player.Assembly.Design;
        relocate = true;
        relocateAt = flown.Position;
        relocateRotation = flown.Rotation;
        WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(relocateAt));
    }

    /// <summary>The first physics step of a loaded game, after the origin has moved: the player's ship goes where it was left, at rest.</summary>
    void PlaceAtSavedSpot()
    {
        relocate = false;
        PlayerShip p = PlayerShip.Active;
        if (p == null) return;
        PlacePlayer(p, WorldOrigin.ToUnity(relocateAt), new Quaternion(relocateRotation.X, relocateRotation.Y, relocateRotation.Z, relocateRotation.W).normalized, Vector3.zero);
    }

    // ------------------------------------------------------------------ the hyperdrive

    void OnHyper(HyperState from, HyperState to)
    {
        PlayerShip player = PlayerShip.Active;
        if (player == null) return;
        Transform ship = player.transform;
        if (to == HyperState.Engaged && carried.Count == 0)
        {
            GalacticPosition shipAt = WorldOrigin.ToGalactic(player.Body.position);
            foreach (int id in FarRules.CarriedByJump(Roster, i => LiveVessel(i) != null ? (WorldOrigin.ToGalactic(LiveVessel(i).Body.position) - shipAt).Length : double.PositiveInfinity))
            {
                FleetVessel v = LiveVessel(id);
                if (v == null) continue;
                if (docks != null && docks.IsDocked(id)) continue; // a ship docked to the player's rides on its body: it comes along as part of it
                carried[id] =(ship.InverseTransformPoint(v.Body.position), Quaternion.Inverse(ship.rotation) * v.Body.rotation);
                v.Carried = true;
                v.gameObject.SetActive(false);
            }
        }
        else if (to == HyperState.Off && carried.Count > 0)
        {
            Vector3 velocity = player.Body.linearVelocity;
            foreach (KeyValuePair<int, (Vector3 position, Quaternion rotation)> c in carried)
            {
                if (!live.TryGetValue(c.Key, out FleetVessel v) || v == null) continue;
                v.Carried = false;
                v.gameObject.SetActive(true);
                v.Place(player.Body.position + player.Body.rotation * c.Value.position, player.Body.rotation * c.Value.rotation, velocity);
            }
            carried.Clear();
            dirty = true;
        }
    }

    // ------------------------------------------------------------------ saving and loading

    void Update()
    {
        if (!started) return;
        bool changed = dirty || Roster.Revision != savedRevision;
        if ((changed && Time.unscaledTime >= lastSave + 2f) || Time.unscaledTime >= nextSave) Save();
    }

    /// <summary>Writes fleet.json now.</summary>
    public void Save()
    {
        try
        {
            SyncRecords();
            FleetSaveData data = FleetSave.ToData(Roster);
            data.drillShipGiven = drillShipGiven;
            data.dockShipsGiven = dockShipsGiven;
            if (docks != null) data.links = docks.Graph.ToData();
            data.pendingSwap = pendingSwap;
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

    /// <summary>The live vessels' poses go into their records (a carried vessel's is where the ship carries it).</summary>
    void SyncRecords()
    {
        PlayerShip player = PlayerShip.Active;
        VesselRecord flown = Roster.Piloted;
        if (flown != null && player != null && !relocate && !swapping)
        {
            flown.Position = WorldOrigin.ToGalactic(player.Body.position);
            flown.Rotation = ToQuat4(player.Body.rotation);
            flown.Design = player.Assembly.Design;
            flown.Cargo.CopyFrom(player.State.Storage);
            flown.RefreshCapacity();
            SyncPiloted(flown, player);
        }
        foreach (VesselRecord r in Roster.Vessels)
        {
            FleetVessel obj = ObjectOf(r.Id);
            if (obj != null) SyncVessel(r, obj); // live or switched off: its charge and welds are still on the object
            if (carried.TryGetValue(r.Id, out var c) && player != null)
            {
                r.Position = WorldOrigin.ToGalactic(player.Body.position + player.Body.rotation * c.position);
                continue;
            }
            FleetVessel v = LiveVessel(r.Id);
            if (v != null) Store(r, v);
        }
    }

    /// <summary>The player's ship's battery charge and welded bodies go into its record (what is still waiting to be welded back stays in it).</summary>
    void SyncPiloted(VesselRecord record, PlayerShip player)
    {
        ShipPower power = player.GetComponent<ShipPower>();
        if (power != null) record.ChargeKJ = power.Stored;
        heldScratch.Clear();
        CargoBays bays = player.GetComponent<CargoBays>();
        if (bays != null) bays.CollectWelds(heldScratch);
        MooringClamps held = player.GetComponent<MooringClamps>();
        if (held != null)
        {
            var clamped = new List<BodyWeld>();
            held.CollectWelds(clamped);
            foreach (BodyWeld weld in clamped) heldScratch.Add((WeldRestorer.ClampedBay, weld));
        }
        WriteWelds(record);
    }

    /// <summary>A vessel's battery charge and welded bodies go into its record.</summary>
    void SyncVessel(VesselRecord record, FleetVessel v)
    {
        if (v.TryGetComponent(out ShipPower power)) record.ChargeKJ = power.Stored;
        heldScratch.Clear();
        foreach (BodyWeld weld in v.Welds) heldScratch.Add((weld.Clamped ? WeldRestorer.ClampedBay : BayIdFor(v.Assembly.Design, weld), weld));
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

    /// <summary>The cargo bay part a weld of a vessel is in: the one whose inside holds the body, else the first.</summary>
    static int BayIdFor(ShipDesign design, BodyWeld weld)
    {
        int first = -1;
        foreach (ShipPart part in design.Parts)
        {
            if (part.Kind != PartKind.CargoBay || !part.Built) continue;
            if (first < 0) first = part.Id;
            if (CargoGeometry.InInner(part, new Vec3(weld.LocalCentre.x, weld.LocalCentre.y, weld.LocalCentre.z))) return part.Id;
        }
        return first;
    }

    // ------------------------------------------------------------------ the Transport bay by hand

    /// <summary>
    /// What a manual launch of the flown ship's Transport bay to this vessel would do now, or why it can't go (the Fleet menu's strip). Costs and
    /// loads come from TransportRules and the ship's bays, the same numbers ManualLaunch charges.
    /// </summary>
    public ManualLaunchPlan PlanManualLaunch(int targetId)
    {
        PlayerShip player = PlayerShip.Active;
        if (player == null || player.Assembly == null) return TransportPlanner.Manual(false, false, 0f, 0f, 0.0, 0f, 0f, 0f);
        bool hasBay = TransportBays.Collect(player.Assembly.Design, manualReadyAt, manualBays);
        float cooldown = hasBay && manualBays.Count == 0 ? TransportBays.CooldownLeft(player.Assembly.Design, manualReadyAt) : 0f;
        float load = TransportBays.Load(manualBays, out int _);
        bool hasTarget = targetId > 0 && Roster.Find(targetId) != null && Roster.Resolve(targetId) != Roster.PilotedId;
        double metres = hasTarget ? Sample(targetId, player.Body.worldCenterOfMass).ToTarget.magnitude : 0.0;
        ShipPower power = player.GetComponent<ShipPower>();
        return TransportPlanner.Manual(hasBay, hasTarget, load, player.State.Storage.Used, metres,
            power != null ? power.Stored : 0f, power != null ? power.Capacity : 0f, cooldown);
    }

    /// <summary>
    /// The Launch button: spends the launch's electricity and sends a drone with the player's cargo (each matter's share, up to the bays' load) to the vessel.
    /// False, with the reason, when it can't go. The bays used cool down.
    /// </summary>
    public bool ManualLaunch(int targetId, out string why)
    {
        ManualLaunchPlan plan = PlanManualLaunch(targetId);
        why = plan.Why;
        PlayerShip player = PlayerShip.Active;
        if (!plan.CanLaunch || player == null) return false;
        if (drones == null) { why = "No drone system"; return false; }
        ShipPower power = player.GetComponent<ShipPower>();
        if (power != null && !power.TrySpend(plan.CostKJ)) { why = "Not enough charge"; return false; }
        float load = TransportBays.Load(manualBays, out int tier);
        float sent = drones.Launch(Roster.PilotedId, WorldOrigin.ToGalactic(player.Body.worldCenterOfMass), player.State.Storage, UnloadTarget.Vessel(targetId), load, tier);
        TransportBays.StartCooldown(manualBays, manualReadyAt);
        player.Assembly.Announce($"Transport drone launched: {sent:0} Mass to {NameOf(targetId)}, {plan.CostKJ:0} kJ");
        MarkDirty();
        return true;
    }

    /// <summary>Loads fleet.json. True when there was no file at all (a new game: the test vessel starts). A broken file is set aside and the fleet starts empty.</summary>
    bool Load()
    {
        if (!File.Exists(SavePath)) return true;
        try
        {
            loadedData = JsonUtility.FromJson<FleetSaveData>(File.ReadAllText(SavePath));
            drillShipGiven = loadedData != null && loadedData.drillShipGiven;
            dockShipsGiven = loadedData != null && loadedData.dockShipsGiven;
            FleetRoster loaded = FleetSave.FromData(loadedData, out string note);
            if (loaded == null) throw new InvalidDataException(note);
            if (note != null) Debug.LogWarning($"[Stardust] Fleet save: {note}");
            Roster = loaded;
            savedRevision = Roster.Revision;
            foreach (VesselRecord r in Roster.Vessels) r.Frozen = true;
            return false;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Stardust] Couldn't read the fleet save ({SavePath}): {e.Message}. Starting with no vessels.");
            try { File.Copy(SavePath, SavePath + ".broken", true); } catch { /* the copy is a courtesy */ }
            Roster = new FleetRoster();
            return false;
        }
    }

    /// <summary>The drill ship (a game with a fleet save from before it gets it once), beside the player.</summary>
    void AddDrillVessel(PlayerShip player)
    {
        Roster.Add(StarterFleet.DrillName, StarterFleet.DrillVessel(), FreeSpotBeside(player), ToQuat4(player.transform.rotation));
        dirty = true;
    }

    /// <summary>The test vessel, beside the player: the first free spot to the right, left, above, below or behind.</summary>
    void AddTestVessel(PlayerShip player)
    {
        Roster.Add(StarterFleet.Name, StarterFleet.TestVessel(), FreeSpotBeside(player), ToQuat4(player.transform.rotation));
        AddDrillVessel(player);
    }

    /// <summary>
    /// Grinder 1, Clamp 1 and Tug 1 (a game with a fleet save from before them gets them once): already docked together as one group beside the player, the
    /// Tug behind the Grinder ship and the Clamp ship on its right flank, all pointing the way the player's ship does.
    /// </summary>
    void AddDockShips(PlayerShip player)
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), clamp = StarterFleet.ClampVessel(), tug = StarterFleet.TugVessel();
        StarterFleet.DockedArrangement(grinder, clamp, tug, out DockLinkData tugLink, out DockLinkData clampLink);
        Quaternion rotation = player.transform.rotation;
        GalacticPosition origin;
        if (Roster.Piloted != null) { rotation = RotationOf(Roster.Piloted); origin = SpotBeside(Roster.Piloted.Position, rotation, 45f); } // a loaded game: beside where the ship was left (the player is put there next)
        else origin = FreeSpotFor(player, 45f);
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

    /// <summary>A spot 80 m to the right, left, above, below or behind a ship at a galactic point, with no vessel nearer than the clearance.</summary>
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

    /// <summary>A spot beside the player with this much room on every side (no vessel nearer than the clearance, nothing solid within a third of it).</summary>
    GalacticPosition FreeSpotFor(PlayerShip player, float clearance)
    {
        Transform ship = player.transform;
        Vector3[] sides = { ship.right, -ship.right, ship.up, -ship.up, -ship.forward };
        foreach (float distance in new[] { 70f, 100f, 140f })
            foreach (Vector3 side in sides)
            {
                Vector3 p = player.Body.worldCenterOfMass + side * distance;
                GalacticPosition g = WorldOrigin.ToGalactic(p);
                bool free = !Physics.CheckSphere(p, clearance * 0.4f, ~0, QueryTriggerInteraction.Ignore);
                foreach (VesselRecord r in Roster.Vessels) if ((r.Position - g).Length < clearance) free = false;
                if (free) return g;
            }
        return WorldOrigin.ToGalactic(player.Body.worldCenterOfMass + ship.up * 180f);
    }

    GalacticPosition FreeSpotBeside(PlayerShip player)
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
