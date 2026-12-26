using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A ship: the one component every ship root has (milestone 18; the starter ship and every fleet ship are the same prefab with every system on it).
/// It binds the ship's VesselRecord (the roster record stays the data truth while the ship is frozen), is the ship's autopilot (IFlightCommander:
/// FleetPilot flies it by its order, or holds position with none) whenever the player isn't flying it, and carries what is true of a ship as a
/// whole: Docked, Carried, the cargo hold. The player flies one ship at a time (Pilot.Ship); piloting moves the controls, the camera and the HUD
/// to another Ship object and copies nothing. Components read keys and do the player's business only while their ship IsPiloted; everything
/// else (grinding, drilling, heat, power, welds, damage, builder queues) runs on every ship. FleetManager freezes a ship (data only) when it is far
/// from the focus and wakes it again.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(ShipAssembly), typeof(ShipFlight))]
public class Ship : MonoBehaviour, IFlightCommander, IPartPanelSource
{
    /// <summary>Every live (active) ship.</summary>
    public static readonly List<Ship> All = new List<Ship>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    /// <summary>The live ship with this id, or null.</summary>
    public static Ship Find(int id)
    {
        for (int i = 0; i < All.Count; i++) if (All[i] != null && All[i].Id == id) return All[i];
        return null;
    }

    /// <summary>The Harvest order sets this: the goal to fly while the order is Harvest Nearest Asteroids. Null: hold position.</summary>
    public Func<Ship, AutopilotGoal> HarvestGoal;
    /// <summary>What the harvest order says it is doing (HarvestRunner sets it every step while the order is Harvest).</summary>
    public string HarvestStatus { get; set; }
    /// <summary>The Fetch asteroids for a grinder order sets this: the goal to fly while the order is Fetch (FetchRunner). Null: hold position.</summary>
    public Func<Ship, AutopilotGoal> FetchGoal;
    /// <summary>What the fetch order says it is doing (FetchRunner sets it every step while the order is Fetch).</summary>
    public string FetchStatus { get; set; }
    /// <summary>What the ship is docked for, when its order docked it (FetchRunner: to recharge). Null: the Fleet menu says who it is docked with.</summary>
    public string DockedStatus { get; set; }

    public VesselRecord Record { get; private set; }
    public FleetManager Fleet { get; private set; }
    /// <summary>The order-following autopilot (FleetPilot); it flies the ship while nobody pilots it.</summary>
    public FleetPilot Autopilot { get; } = new FleetPilot();
    public Rigidbody Body { get; private set; }
    public ShipAssembly Assembly { get; private set; }
    public ShipFlight Flight { get; private set; }
    public ShipPower Power { get; private set; }
    public ShipHeat Heat { get; private set; }
    public Grinder Grinder { get; private set; }
    /// <summary>The grinder's anchor (set from the Grinder part's panel).</summary>
    public GrinderAnchor Anchor { get; private set; }
    public TowingTether Tether { get; private set; }
    /// <summary>The Tractor beam (does nothing without its part).</summary>
    public TractorGrip Beam { get; private set; }
    public ShipBuildMode Build { get; private set; }
    public SensorArray Sensor { get; private set; }
    public MooringClamps Clamps { get; private set; }
    public CargoBays Bays { get; private set; }
    public ShipTools Tools { get; private set; }
    public Hyperdrive Hyper { get; private set; }
    /// <summary>The warp drive's controller (added at runtime when the ship has none).</summary>
    public WarpDrive Warp { get; private set; }
    public OrbitCamera Orbit { get; private set; }

    public int Id => Record != null ? Record.Id : 0;
    /// <summary>The player flies this ship: its components read keys, and the camera and the HUD follow it.</summary>
    public bool IsPiloted => Pilot.Ship == this;
    /// <summary>The ship's cargo hold: its network's storage bays used as one (ShipHold). A ship docked with crossfeed on shares it with the ships docked to it.</summary>
    public ShipHold Hold { get; private set; }
    /// <summary>Where the parts it is built with come from and go back to: its hold, or the flown ship's when it is docked to it without crossfeed.</summary>
    public BuildSupply BuildParts { get; private set; }
    /// <summary>The cargo hold, as the matter store every system works with.</summary>
    public IMatterStore Storage => Hold;
    /// <summary>Where the thrusters and heaters burn Propellant from; null (free fuel) when the player flies it in creative mode.</summary>
    public IMatterStore FuelTank => Creative ? null : Hold;
    /// <summary>The ship's network (power and storage), rebuilt when the docking, a crossfeed switch or a part changes. Null while the ship is switched off.</summary>
    public ShipNet Net { get { ShipNetworkHub.Flush(); return NetRef; } }
    internal ShipNet NetRef;
    /// <summary>Creative mode is on and this is the ship the player flies: its weapons and thrusters cost no matter.</summary>
    public bool Creative => IsPiloted && Player.Active != null && Player.Active.Creative;
    public float Speed => Body != null ? Body.linearVelocity.magnitude : 0f;
    /// <summary>It travels with the player through a hyperdrive jump (it is switched off meanwhile).</summary>
    public bool Carried { get; set; }
    /// <summary>Half the ship's longest side, in metres.</summary>
    public float Radius => Assembly != null && Assembly.Stats != null ? Assembly.Extent * 0.5f : 1f;
    /// <summary>How far the ship and every ship docked with it reach from what moves them together (just Radius when it isn't docked).</summary>
    public float GroupRadius => DockGroups.Active != null ? DockGroups.Active.RadiusOf(this) : Radius;

    /// <summary>Held in a docked group as a member (not the root): its body is kinematic under the root, and its thrusters, gyroscopes and autopilot are dormant. Set by DockGroups.</summary>
    public bool Docked { get; private set; }
    /// <summary>What a Dock order says it is doing (set every step while the order is Dock with).</summary>
    public string DockStatus { get; private set; }
    int appliedRevision = -1;
    OrderKind appliedKind;

    void Awake()
    {
        Hold = new ShipHold(this);
        BuildParts = new BuildSupply(this);
        Body = GetComponent<Rigidbody>();
        Assembly = GetComponent<ShipAssembly>();
        if (Assembly != null)
        {
            Assembly.CargoMassOf = p => Record != null && Record.Parts.TryGet(PartKey.Of(p), out PartState s) ? s.Used : 0f; // the bays' load weighs on the ship
            if (GetComponent<CargoMassTick>() == null) gameObject.AddComponent<CargoMassTick>();
        }
        Flight = GetComponent<ShipFlight>();
        Power = GetComponent<ShipPower>();
        Heat = GetComponent<ShipHeat>();
        Grinder = GetComponent<Grinder>();
        Tether = GetComponent<TowingTether>();
        Build = GetComponent<ShipBuildMode>();
        Sensor = GetComponent<SensorArray>();
        Clamps = GetComponent<MooringClamps>();
        Bays = GetComponent<CargoBays>();
        Tools = GetComponent<ShipTools>();
        Hyper = GetComponent<Hyperdrive>();
        Warp = GetComponent<WarpDrive>();
        if (Warp == null) Warp = gameObject.AddComponent<WarpDrive>();
        if (GetComponent<FetchRunner>() == null) gameObject.AddComponent<FetchRunner>(); // the Fetch asteroids order, for every ship
        Anchor = GetComponent<GrinderAnchor>();
        if (Anchor == null) Anchor = gameObject.AddComponent<GrinderAnchor>(); // the grinder's anchor (does nothing without a grinder)
        Orbit = GetComponent<OrbitCamera>();
        Beam = GetComponent<TractorGrip>();
        if (Beam == null) Beam = gameObject.AddComponent<TractorGrip>();
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        ShipNetworkHub.Ensure();
        PartPanels.Ensure();
        TractorReadout.Ensure();
        TransferRunner.Ensure();
        ShipNetworkHub.MarkDirty();
        Pilot.Changed += OnPilotChanged;
        if (Assembly != null) { Assembly.Changed += OnPartsChanged; Assembly.WasReset += OnReset; Assembly.PartsLost += OnPartsLost; }
    }

    void OnDisable()
    {
        All.Remove(this);
        NetRef = null;
        ShipNetworkHub.MarkDirty();
        Pilot.Changed -= OnPilotChanged;
        if (Assembly != null) { Assembly.Changed -= OnPartsChanged; Assembly.WasReset -= OnReset; Assembly.PartsLost -= OnPartsLost; }
    }

    /// <summary>Gives the ship its record: the design is built, the hold and the autopilot are connected.</summary>
    public void Bind(VesselRecord record, FleetManager fleet)
    {
        Record = record;
        Fleet = fleet;
        name = record.Name;
        record.Parts.Sync(record.Design); // parts that are gone from a loaded design drop out quietly
        DrillWork drill = GetComponent<DrillWork>();
        if (drill != null) drill.Sink = Hold; // the ship's hold (its network's bays), for any ship, piloted or not
        if (Grinder != null) Grinder.Sink = Hold;
        Assembly.PartOff = IsOff; // an Off Builder bay launches no drones
        Assembly.SetDesign(record.Design);
        Player.ApplyCreativeTo(this);
        RefreshControl();
    }

    /// <summary>The ship acts on its order: every ship the player doesn't fly, and the flown one while its Autopilot is on (the Fleet menu's box).</summary>
    public bool Autonomous => !IsPiloted || (Record != null && Record.Autopilot);

    /// <summary>
    /// Switches the flown ship's Autopilot (any ship's flag can be set; only the flown ship's matters). Switched on, a Maintain Position or Harvest holds
    /// where the ship is now (not where the order was first given) and the keys stop flying it; off, the player has it again. False, with why, when a
    /// Follow would now make a loop.
    /// </summary>
    public bool SetAutopilot(bool on, out string why)
    {
        why = null;
        if (Record == null) { why = "No ship"; return false; }
        if (on == Record.Autopilot) return true;
        if (on && IsPiloted && Fleet != null) { why = Fleet.Roster.AutopilotRefusal(); if (why != null) return false; }
        Record.Autopilot = on;
        if (on)
        {
            Quaternion q = Body.rotation;
            PilotRules.Carried(Record, WorldOrigin.ToGalactic(Body.worldCenterOfMass), new Quat4(q.x, q.y, q.z, q.w));
        }
        RefreshControl();
        Fleet?.MarkDirty();
        return true;
    }

    /// <summary>The ship is flown by the player (no commander: the keys) or by its order (this).</summary>
    void RefreshControl()
    {
        if (Flight == null) return;
        bool piloted = IsPiloted;
        bool auto = Autonomous;
        Flight.Commander = auto ? this : null;
        if (auto) { Autopilot.Reset(); appliedRevision = -1; }
        if (Orbit != null && !piloted) Orbit.SetActive(false);
    }

    void OnPilotChanged(Ship from, Ship to)
    {
        if (from != this && to != this) return;
        RefreshControl();
        Player.ApplyCreativeTo(this); // creative mode is the flown ship's: it follows the player
        if (from == this)
        {
            // What the player had hooked to the controls lets go: the tether, the tool in hand, build mode. Clamps and bay welds stay as they are.
            if (Tether != null) Tether.Release("switched ships");
            if (Tools != null) Tools.Select(ToolKind.None);
            if (Build != null && Build.Active) Build.Leave();
        }
    }

    /// <summary>The player threw the design away for the starter ship (build mode, Backspace twice): a new game. The hold, the crafting settings and the player's credits and parts start over.</summary>
    void OnReset()
    {
        if (!IsPiloted || Record == null) return;
        ShipNetworkHub.MarkDirty();
        PlayerState.GiveStarterMatter(Hold); // the part states were cleared with the design (OnPartsChanged)
        Record.Crafting.Reset();
        if (Player.Active != null) Player.Active.OnShipReset(this);
    }

    /// <summary>A body held in a cargo bay or by clamps is welded to this ship again (a load: it was held when the game was saved). False when it can't be held.</summary>
    public bool WeldBody(AsteroidBody found, int bayPartId, bool clamped)
    {
        if (clamped) return Clamps != null && Clamps.WeldBody(found) != null;
        return Bays != null && Bays.WeldBody(found, bayPartId) != null;
    }

    /// <summary>The bodies this ship holds (cargo bays and clamps), for a save: the cargo bay part id each is in (WeldRestorer.ClampedBay for a clamp).</summary>
    public void CollectWelds(List<(int bayPartId, BodyWeld weld)> into)
    {
        if (Bays != null) Bays.CollectWelds(into);
        if (Clamps != null)
        {
            var clamped = new List<BodyWeld>();
            Clamps.CollectWelds(clamped);
            foreach (BodyWeld weld in clamped) into.Add((WeldRestorer.ClampedBay, weld));
        }
    }

    /// <summary>DockGroups holds this ship in a group (or lets it go): the flight system stops (or starts) with it.</summary>
    public void SetDocked(bool docked)
    {
        Docked = docked;
        if (Flight != null) Flight.enabled = !docked;
        if (!docked) Autopilot.Reset();
    }

    /// <summary>The design changed (a part built, removed, destroyed or the ship reset): the record follows, and the fleet is saved soon.</summary>
    void OnPartsChanged()
    {
        if (Record == null) return;
        Record.Design = Assembly.Design;
        removedStates.Clear();
        if (Assembly.Resetting) Record.Parts.Clear(); // a new game: the old parts are not destroyed, what they held is gone with them
        Record.Parts.Sync(Assembly.Design, removedStates);
        ShipNetworkHub.MarkDirty();
        if (removedStates.Count > 0 && !Assembly.Resetting) Rehome(removedStates);
        Fleet?.NoteChanged();
    }

    readonly List<KeyValuePair<PartKey, PartState>> removedStates = new List<KeyValuePair<PartKey, PartState>>();

    /// <summary>
    /// Parts were taken off by the drones (or by undo, or at once in creative mode): the matter a storage bay held goes into the rest of the network first
    /// and only what doesn't fit is spilled as chips where the bay was. A battery taken off takes its charge with it.
    /// </summary>
    void Rehome(List<KeyValuePair<PartKey, PartState>> gone)
    {
        foreach (KeyValuePair<PartKey, PartState> kv in gone)
        {
            var at = new Vec3(kv.Key.Origin.X + 0.5f, kv.Key.Origin.Y + 0.5f, kv.Key.Origin.Z + 0.5f);
            NetworkBuild.RehomeParts(kv.Value, Hold, at); // parts go back into the other bays whole, even past their room: nothing is lost
            float[] matter = kv.Value.Matter;
            if (matter == null) continue;
            if (NetworkBuild.Rehome(kv.Value, Hold, at) > 0f) PartSpill.Spill(this, matter, transform.TransformPoint(at.ToVector3()));
        }
    }

    /// <summary>Parts were destroyed by damage (or broke off with a piece): each storage bay spills all its matter as chips and each battery's charge is lost.</summary>
    void OnPartsLost(IReadOnlyList<ShipPart> lost)
    {
        if (Record == null) return;
        foreach (ShipPart p in lost)
        {
            if (!Record.Parts.Remove(PartKey.Of(p), out PartState state)) continue;
            NetworkBuild.ScrapParts(state); // the parts in a destroyed bay are wrecked: they spill as the materials they were made of
            if (state.Matter == null) continue;
            PartSpill.Spill(this, state.Matter, transform.TransformPoint(p.Center.ToVector3()));
        }
        ShipNetworkHub.MarkDirty();
    }

    /// <summary>Puts the ship at a pose and speed (Unity coordinates) and starts its autopilot afresh.</summary>
    public void Place(Vector3 position, Quaternion rotation, Vector3 velocity, bool clearEffects = true)
    {
        rotation = rotation.normalized;
        transform.SetPositionAndRotation(position, rotation);
        Body.position = position;
        Body.rotation = rotation;
        Body.linearVelocity = velocity;
        Body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        if (clearEffects)
        {
            foreach (TrailRenderer t in GetComponentsInChildren<TrailRenderer>(true)) t.Clear();
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(true);
        }
        Autopilot.Reset();
        appliedRevision = -1;
    }

    public FlightCommand Command(ShipFlight flight, float dt)
    {
        ApplyOrder();
        return Autopilot.Step(Body, flight, Assembly, Fleet, Radius, GroupRadius);
    }

    /// <summary>Makes the autopilot's goal match the order (rebuilt only when an order is given or changed).</summary>
    void ApplyOrder()
    {
        VesselOrder o = Record.Order;
        if (!o.HasHold && o.Kind != OrderKind.Follow) o.SetMaintain(WorldOrigin.ToGalactic(Body.worldCenterOfMass), new Quat4(Body.rotation.x, Body.rotation.y, Body.rotation.z, Body.rotation.w)); // a ship nobody ordered holds where it is
        if (o.Kind == OrderKind.DockWith && DockGroups.Active != null)
        {
            if (DockGroups.Active.PlanDock(this, o.FollowTargetId, out AutopilotGoal dock, out string dockStatus))
            {
                DockStatus = dockStatus;
                Autopilot.Goal = dock;
                appliedRevision = -1;
                return;
            }
            DockStatus = dockStatus;
            if (Autopilot.Goal == null || Autopilot.Goal.Kind != GoalKind.Hold) Autopilot.Goal = AutopilotGoal.Hold(WorldOrigin.ToGalactic(Body.worldCenterOfMass), Body.rotation);
            appliedRevision = -1;
            return;
        }
        DockStatus = null;
        if (o.Kind == OrderKind.FetchForGrinder && FetchGoal != null)
        {
            AutopilotGoal fg = FetchGoal(this);
            if (fg != null) { Autopilot.Goal = fg; appliedRevision = -1; return; }
        }
        if (o.Kind == OrderKind.HarvestNearestAsteroids && HarvestGoal != null)
        {
            AutopilotGoal g = HarvestGoal(this);
            if (g != null) { Autopilot.Goal = g; appliedRevision = -1; return; }
        }
        if (o.Revision == appliedRevision && o.Kind == appliedKind && Autopilot.Goal != null) return;
        appliedRevision = o.Revision;
        appliedKind = o.Kind;
        Autopilot.Reset();
        if (o.Kind == OrderKind.Follow) Autopilot.Goal = AutopilotGoal.Follow(o.FollowTargetId, o.MinFollow, o.MaxFollow);
        else Autopilot.Goal = AutopilotGoal.Hold(o.HoldPosition, o.HasHold ? (Quaternion?)new Quaternion(o.HoldRotation.X, o.HoldRotation.Y, o.HoldRotation.Z, o.HoldRotation.W) : null);
    }

    void OnCollisionStay(Collision collision) => Autopilot.NoteContact(collision.rigidbody);

    // ------------------------------------------------------------------ part panels (storage bay, docking arm, cockpit)

    // ------------------------------------------------------------------ the On/Off switches (PartState.On)

    /// <summary>The part is switched on (the default). An Off part draws no power, makes no heat and does nothing; every system asks this.</summary>
    public bool IsOn(ShipPart part) => Record == null || PartSwitches.IsOn(Record.Parts, part);

    /// <summary>The part is switched Off.</summary>
    public bool IsOff(ShipPart part) => !IsOn(part);

    /// <summary>Switches one part on or off. The networks are rebuilt (a battery that is Off leaves its network) and the ship is saved soon.</summary>
    public void SetOn(ShipPart part, bool on)
    {
        if (Record == null || part == null) return;
        PartState s = Record.Parts.Get(part);
        if (s.On == on) return;
        s.On = on;
        ShipNetworkHub.MarkDirty();
        Fleet?.NoteChanged();
    }

    /// <summary>Switches every built part of a kind on this ship; returns how many changed.</summary>
    public int SetAllOn(PartKind kind, bool on)
    {
        if (Record == null || Assembly == null || Assembly.Design == null) return 0;
        int changed = PartSwitches.SetAll(Assembly.Design, Record.Parts, kind, on);
        if (changed > 0) { ShipNetworkHub.MarkDirty(); Fleet?.NoteChanged(); }
        return changed;
    }

    /// <summary>
    /// The N key: every radiator on this ship goes to the opposite of the majority (more than half on: all off; otherwise all on). Returns the new
    /// state, or null when the ship has no radiator.
    /// </summary>
    public bool? ToggleRadiators()
    {
        if (Record == null || Assembly == null || Assembly.Design == null) return null;
        PartSwitches.Count(Assembly.Design, Record.Parts, PartKind.Radiator, out int on, out int total);
        if (total == 0) return null;
        bool next = PartSwitches.NextForAll(on, total);
        SetAllOn(PartKind.Radiator, next);
        return next;
    }

    /// <summary>The switch rows of a part that has them: its own On/Off and the "all on this ship" buttons.</summary>
    void DescribeSwitch(ShipPart part, PartPanel panel)
    {
        panel.Section("Switch");
        string what = part.Kind == PartKind.BuilderBay ? "On (off pauses its drones)" : "On";
        panel.Toggle(what, () => IsOn(part), on => SetOn(part, on));
        string plural = PartSwitches.Plural(part.Kind);
        panel.Button("All " + plural + " on this ship: On", () => SetAllOn(part.Kind, true));
        panel.Button("All " + plural + " on this ship: Off", () => SetAllOn(part.Kind, false));
    }

    /// <summary>Right after the heat read-outs: the switches head each part's own rows.</summary>
    public int PanelOrder => -5;

    public void Describe(ShipPart part, PartPanel panel)
    {
        if (PartSwitches.IsSwitchable(part.Kind)) DescribeSwitch(part, panel);
        switch (part.Kind)
        {
            case PartKind.StorageBay: DescribeBay(part, panel); break;
            case PartKind.DockingArm: DescribeArm(part, panel); break;
            case PartKind.Cockpit: DescribeCockpit(panel); break;
            case PartKind.TransportBay: DescribeTransport(part, panel); break;
        }
    }

    void DescribeBay(ShipPart part, PartPanel panel)
    {
        panel.Section("Storage");
        panel.Readout("Network", NetworkLabel);
        panel.Readout("Stored", () => part.Built ? PanelText.Fill(Record.Parts.Get(part).Used, part.Storage) : "Not built yet");
        var lines = new List<KeyValuePair<Matter, float>>();
        panel.Dynamic(() =>
        {
            PartState held = Record.Parts.Get(part);
            PanelText.SortedMatter(held, lines);
            int sig = PanelText.Signature(lines);
            for (int i = 0; held.Stock != null && i < held.Stock.Length; i++) if (held.Stock[i] > 0) sig = unchecked(sig * 31 + i);
            return sig;
        }, p =>
        {
            int[] stock = Record.Parts.Get(part).Stock;
            bool parts = false;
            for (int i = 0; stock != null && i < stock.Length; i++)
            {
                if (stock[i] <= 0 || !PartType.TryFromSlot(i, out PartType type)) continue;
                parts = true;
                int slot = i;
                p.Readout(type.Name, () =>
                {
                    int n = Record.Parts.Get(part).Stock is int[] now ? now[slot] : 0;
                    return n + " (" + (n * type.Mass).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " Mass)";
                });
            }
            if (lines.Count == 0 && parts) return;
            if (lines.Count == 0) { p.Readout("Contents", () => "Empty"); return; }
            for (int i = 0; i < lines.Count; i++)
            {
                Matter matter = lines[i].Key;
                p.Readout(MatterInfo.DisplayName(matter), () => Record.Parts.Get(part).Amount(matter).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass");
            }
        });
    }

    /// <summary>The ship's name, or how many ships share its storage network (docked with crossfeed on).</summary>
    string NetworkLabel()
    {
        ShipNet net = Net;
        return net != null && net.Shared ? "docked network: " + net.Ships.Count + " ships" : Record != null ? Record.Name : name;
    }

    void DescribeArm(ShipPart part, PartPanel panel)
    {
        panel.Section("Docking arm");
        panel.Readout("Linked to", () => LinkedTo(part));
        // First: it is what the panel is opened for most.
        panel.Button("Undock this link", () => DockGroups.Active?.UndockLink(this, part), () => DockGroups.Active != null && DockGroups.Active.LinkAt(this, part) != null, null, FirstHourGuide.UndockKey(Id, part.Id));
        panel.Readout("Arms", () => DockGroups.Active != null && DockGroups.Active.IsEngaged(Id) ? "engaged: looking for a free arm in reach" : "off");
        panel.Button(() => DockGroups.Active != null && DockGroups.Active.IsEngaged(Id) ? "Disengage docking arms" : DockGroups.Active?.EngageRefusal(Id) ?? "Engage docking arms (dock with the nearest free arm)",
                     () =>
                     {
                         DockGroups docks = DockGroups.Active;
                         if (docks == null) return;
                         bool engaged = docks.IsEngaged(Id);
                         if (docks.SetEngaged(Id, !engaged, out string why)) Assembly.Announce(engaged ? "Docking arms off" : "Docking arms engaged: bring an arm near another ship's free arm");
                         else if (why != null) Assembly.Announce(why);
                     },
                     () => DockGroups.Active != null && (DockGroups.Active.IsEngaged(Id) || DockGroups.Active.EngageRefusal(Id) == null));
        panel.Button(() => FleetManager.Active == null ? "Build a new ship here" : FleetManager.Active.NewShipRefusal(this, part) is string no ? "Build a new ship here: " + no : "Build a new ship here (uses 1 Docking arm)",
                     () =>
                     {
                         FleetManager fleet = FleetManager.Active;
                         if (fleet == null) return;
                         if (!fleet.BuildShipOnArm(this, part, out string why)) { if (why != null) Assembly.Announce(why); }
                         else if (why != null) Assembly.Announce(why);
                         else Assembly.Announce("New ship started on the arm: you fly it now. Build it with B; it uses the docked ships' parts and drones");
                     },
                     () => FleetManager.Active != null && FleetManager.Active.NewShipRefusal(this, part) == null);
        panel.Button("Undock this ship from everything", () => DockGroups.Active?.Undock(Id), () => DockGroups.Active != null && DockGroups.Active.Graph.IsDocked(Id));
        panel.Toggle("Allow Crossfeed", () => DockGroups.Active == null || DockGroups.Active.GetCrossfeed(this, part),
                     on => { if (DockGroups.Active != null) DockGroups.Active.SetCrossfeed(this, part, on); }, () => DockGroups.Active != null);
    }

    /// <summary>The Transport bay: the vessel to send the hold's cargo to and a Launch button (the flown ship's: FleetManager.ManualLaunch), with the plan's reason when it can't go.</summary>
    void DescribeTransport(ShipPart part, PartPanel panel)
    {
        panel.Section("Transport bay");
        // The Celestial Engine, the nearest Trade station (a drone sent to a station sells the cargo there), every other vessel, the other stations.
        var names = new List<string>();
        var dests = new List<UnloadTarget>();
        UnloadTarget chosen = UnloadTarget.None;
        UnloadTarget Chosen() => dests.Contains(chosen) ? chosen : TransportTargets.Default(Fleet, dests);
        panel.Choice("Send to", () =>
        {
            if (Fleet != null) Fleet.ManualTargets(dests, names); else { dests.Clear(); names.Clear(); }
            if (names.Count == 0) names.Add("(nowhere to send)");
            return names;
        }, () => dests.IndexOf(Chosen()) is int i && i >= 0 ? i : 0, i => { if (i >= 0 && i < dests.Count) chosen = dests[i]; });
        panel.Readout("Plan", () =>
        {
            if (!IsPiloted) return "Pilot this ship to launch";
            if (Fleet == null) return "-";
            ManualLaunchPlan plan = Fleet.PlanManualLaunch(Chosen());
            return plan.CanLaunch ? plan.Line : plan.Why;
        });
        panel.Button("Launch transport drone", () =>
        {
            if (Fleet == null) return;
            if (!Fleet.ManualLaunch(Chosen(), out string why) && why != null) Assembly.Announce(why);
        }, () => IsPiloted && Fleet != null && Fleet.PlanManualLaunch(Chosen()).CanLaunch);
    }

    /// <summary>The ship this docking arm is linked to, or "free".</summary>
    string LinkedTo(ShipPart arm)
    {
        DockGroups docks = DockGroups.Active;
        if (docks == null || Record == null) return "free";
        foreach (DockLink link in docks.Graph.Links)
        {
            if (!link.Involves(Id) || link.CellOf(Id) != arm.Origin) continue;
            int other = link.Other(Id);
            VesselRecord record = Fleet != null ? Fleet.Roster.Find(other) : null;
            return record != null ? record.Name : "ship " + other;
        }
        return "free";
    }

    void DescribeCockpit(PartPanel panel)
    {
        panel.Section("Cockpit");
        panel.Readout("Pilot", () => IsPiloted ? "You are flying this ship" : Status());
        panel.Button(() => Pilot.Refusal(this) ?? "Pilot this ship", () => Pilot.Request(this, out _), () => Pilot.Refusal(this) == null, () => !IsPiloted);
    }

    /// <summary>What the ship is doing, for the Fleet menu ("Following Nomad, 52 m", "Holding, drift 2.3 m", "Frozen (far away)").</summary>
    public string Status()
    {
        if (IsPiloted && !Autonomous) return "You are flying this ship";
        if (Carried) return "Jumping with you";
        if (Docked && !string.IsNullOrEmpty(DockedStatus)) return DockedStatus;
        if (Docked && DockGroups.Active != null) return DockGroups.Active.Label(Record.Id) ?? "Docked";
        if (Record.Order.Kind == OrderKind.DockWith && GrinderAnchor.Holds(this)) return "Anchored: release it to dock"; // its thrusters are off, so its order isn't run
        if (Record.Order.Kind == OrderKind.DockWith && !string.IsNullOrEmpty(DockStatus)) return DockStatus;
        VesselOrder o = Record.Order;
        float d = Autopilot.Distance;
        if (o.Kind == OrderKind.HarvestNearestAsteroids && !string.IsNullOrEmpty(HarvestStatus)) return HarvestStatus;
        if (o.Kind == OrderKind.FetchForGrinder && !string.IsNullOrEmpty(FetchStatus)) return FetchStatus;
        switch (Autopilot.Phase)
        {
            case PilotPhase.Closing: return $"Following {Fleet.Roster.Label(o.FollowTargetId)}, {d:0} m (closing in)";
            case PilotPhase.BackingOff: return $"Following {Fleet.Roster.Label(o.FollowTargetId)}, {d:0} m (backing off)";
            case PilotPhase.LostTarget: return "Target lost: holding";
            case PilotPhase.Returning: return $"Returning to its position, {d:0} m to go";
            case PilotPhase.Flying: return $"Flying, {d:0} m to go";
            case PilotPhase.Approaching: return $"Approaching, {d:0} m";
            case PilotPhase.Touching: return "Touching";
        }
        if (o.Kind == OrderKind.Follow) return $"Following {Fleet.Roster.Label(o.FollowTargetId)}, {d:0} m";
        if (o.Kind == OrderKind.HarvestNearestAsteroids) return $"Harvest (not ready yet): holding, drift {d:0.0} m";
        if (o.Kind == OrderKind.FetchForGrinder) return $"Fetch (not ready yet): holding, drift {d:0.0} m";
        return $"Holding, drift {d:0.0} m";
    }
}
