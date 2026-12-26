using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ship as built from parts. It owns the design (Stardust.Core's ShipDesign: which parts sit where on the 1 m grid), makes a
/// look for each part (a prefab per kind, made by Stardust/Build Game Scene) as children of the ship, and keeps the physics and the
/// ship's abilities in step with what is built: the Rigidbody's Mass, centre of mass and inertia come from the parts' cells; the
/// grinder, the tractor and the cargo capacity exist only if their parts do. A part placed is taken from the Supply and shows as a
/// scaffold until a Builder drone has built it (Stardust.Core's BuilderQueue runs the drones; BuilderDrones draws them); removing a
/// built part queues a drone to take it off and carry it home, and cancelling a scaffold refunds it at once. Damage destroys whole
/// parts and breaks the ship into pieces (DestroyPart), and the heaviest piece stays the ship. Undo and Redo take back the player's last
/// 50 placements, pastes and removals (Stardust.Core's BuildHistory). In creative (Instant) parts are built and removed at once. The design belongs to the ship's record (ships.json)
/// (unbuilt scaffolds too), and loaded at Play (the starter ship if there is no save). Put it on the ship root, which holds the Rigidbody.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ShipAssembly : MonoBehaviour, IPartPanelSource
{
    [Header("Part looks (made by Stardust/Build Game Scene)")]
    [Tooltip("A look for each kind of part, in PartKind order. Each is a prefab with a PartView, centred on the part's box and facing +Z.")]
    [SerializeField] PartView[] partPrefabs;
    [Tooltip("The open-works looks (made by Stardust/Build New Part Looks), in PartKind order. An empty slot uses the original look.")]
    [SerializeField] PartView[] newPartPrefabs;
    [Tooltip("Drawn on a part while it builds.")]
    [SerializeField] Material scaffoldMaterial;
    [SerializeField] Material ghostValidMaterial;
    [SerializeField] Material ghostInvalidMaterial;
    [Tooltip("A part that can be placed but won't work (a thruster with its exhaust blocked).")]
    [SerializeField] Material ghostWarnMaterial;
    [SerializeField] Color scaffoldFrom = new Color(0.35f, 0.9f, 1f, 0.18f);
    [SerializeField] Color scaffoldTo = new Color(0.35f, 0.9f, 1f, 0.6f);

    [Header("Grinder rig")]
    [Tooltip("The existing grinder rig (body, trim, harvest zone) as one object. It is moved onto the grinder part, and hidden when there is none.")]
    [SerializeField] Transform grinderRig;
    [Tooltip("The rig's body mesh: drawn see-through while flying so you can see past it, solid while building.")]
    [SerializeField] Renderer grinderBody;
    [SerializeField] Material seeThroughMaterial;

    [Header("Building")]
    [Tooltip("Tint of a part waiting for a drone to take it off, and of the same part with the drone at work.")]
    [SerializeField] Color removalFrom = new Color(1f, 0.8f, 0.65f, 1f);
    [SerializeField] Color removalTo = new Color(1f, 0.35f, 0.25f, 1f);


    Rigidbody body;
    Grinder grinder;
    TowingTether tractor;
    ShipDesign design;
    ShipStats stats;
    float[] throttles = new float[0];
    float[] shownFlame = new float[0];
    readonly Dictionary<int, PartView> views = new Dictionary<int, PartView>();
    ShipBuilder builder;
    IPartSupply supply;
    Material grinderBodyNormal;
    bool building, reapplyBody, buildersPowered = true, instant;

    public ShipDesign Design => design;
    /// <summary>What the built parts add up to (Mass, thrust, torque, capacity...).</summary>
    public ShipStats Stats => stats;
    /// <summary>How hard each thruster fires (0 to 1), in the order of Stats.Thrusters. The flight code fills it in; the flames follow it.</summary>
    public float[] Throttles => throttles;
    public Material GhostValid => ghostValidMaterial;
    public Material GhostInvalid => ghostInvalidMaterial;
    public Material GhostWarn => ghostWarnMaterial;
    /// <summary>The centre of mass in the ship's frame.</summary>
    public Vector3 ComLocal => stats.Com.ToVector3();
    /// <summary>The biggest dimension of the built ship, in metres (for framing the camera).</summary>
    public float Extent { get { Int3 s = stats.BoundsSize; return Mathf.Max(1, Mathf.Max(s.X, Mathf.Max(s.Y, s.Z))); } }
    /// <summary>Parts that are still scaffolds.</summary>
    public int ScaffoldCount { get { int n = 0; foreach (ShipPart p in design.Parts) if (!p.Built) n++; return n; } }
    /// <summary>The Builder bays' jobs and drones.</summary>
    public BuilderQueue Queue => builder.Queue;
    /// <summary>What the player placed and removed on this ship, for undo and redo (docked ships' are taken together: GroupHistory). Null before it has a design.</summary>
    public BuildHistory History => builder?.History;
    /// <summary>False while the bays' drones are out and the ship has no electricity for them (they hold still).</summary>
    public bool BuildersPowered => buildersPowered;
    /// <summary>True while the ship is in build mode (the grinder is drawn solid).</summary>
    public bool Building => building;

    /// <summary>The ship's stats were recomputed: a part was placed, completed or removed (or the design was reset).</summary>
    public event Action Changed;
    /// <summary>A part finished building.</summary>
    public event Action<ShipPart> PartCompleted;
    /// <summary>Something about the building worth telling the player (a removal that could not go ahead).</summary>
    public event Action<string> Notice;
    /// <summary>A part was destroyed by damage (not removed): the part and where it was in the world.</summary>
    public event Action<ShipPart, Vector3> PartDestroyed;
    /// <summary>Parts were lost to damage and are gone from the design (the destroyed part, and every part of a piece that broke off as a loose body), raised before the stats are recomputed: what they held is the ship's to spill.</summary>
    public event Action<IReadOnlyList<ShipPart>> PartsLost;
    /// <summary>ResetToStarter is replacing the design (a new game): the parts that go are not destroyed, and nothing they held spills.</summary>
    public bool Resetting { get; private set; }
    /// <summary>The design was thrown away and replaced by the starter ship (ResetToStarter finished).</summary>
    public event Action WasReset;
    /// <summary>The ship now has another design (SwitchDesign: the player flies another ship). Unlike WasReset it is no new game.</summary>
    public event Action DesignSwapped;

    /// <summary>Where placed parts come from and removed parts go home to. Null: parts are free and unlimited.</summary>
    public IPartSupply Supply { get => supply; set { supply = value; if (builder != null) builder.Supply = value; } }
    /// <summary>Creative: placing and pasting build at once and removing is at once, with no drones or power. Scaffolds already waiting still need a drone.</summary>
    public bool Instant { get => instant; set { instant = value; if (builder != null) builder.Instant = value; } }
    /// <summary>The ship's electricity, which the Builder bays draw on. Null: always powered.</summary>
    public IPowerSource Power { get; set; }
    /// <summary>Asks the ship's electricity for kW this step as one requester (a part's id, so two drills each get their own answer). True when there is no power source: everything runs.</summary>
    public bool DrawPower(PowerUser user, int id, float kW)
    {
        IPowerSource p = Power;
        if (p == null) return true;
        return p is IPowerRequester r ? r.Draw(user, id, kW) : p.Draw(user, kW);
    }
    /// <summary>The ship's heat. Parts that work report the heat they make to it. Null: nothing heats up.</summary>
    public IShipHeat Heat { get => heat; set { heat = value; if (builder != null) builder.Queue.Heat = value; } }
    IShipHeat heat;
    /// <summary>Says a part is switched Off (PartState.On): an Off Builder bay launches no drone and its drones out hold still. Null: none is.</summary>
    public Func<ShipPart, bool> PartOff { get => partOff; set { partOff = value; if (builder != null) builder.Queue.Off = value; } }
    Func<ShipPart, bool> partOff;

    readonly Dictionary<object, CarriedLoad> carried = new Dictionary<object, CarriedLoad>();
    readonly List<CarriedLoad> carriedList = new List<CarriedLoad>();
    readonly List<ShipPart> lostScratch = new List<ShipPart>();

    /// <summary>
    /// Adds (or moves) a load the ship carries that isn't a part, such as a body welded in a cargo bay or clamped on, so the ship's
    /// Mass, centre of mass and inertia count it. Key is whatever owns the load (the bay or clamp). Centre is in ship-local metres.
    /// </summary>
    public void SetCarried(object key, float mass, Vector3 localCentre, float radius)
    {
        if (key == null) return;
        carried[key] = new CarriedLoad(mass, Vec3Of(localCentre), radius);
        if (key is BodyWeld weld && !heldBodies.Contains(weld)) heldBodies.Add(weld);
        Recompute();
    }

    /// <summary>A load the ship counts already weighs something else now (a docked ship's hold filled, a held rock was ground): only the Mass, centre and inertia are worked out again, not the parts.</summary>
    public void UpdateCarried(object key, float mass, Vector3 localCentre, float radius)
    {
        if (key == null || !carried.ContainsKey(key)) { SetCarried(key, mass, localCentre, radius); return; }
        carried[key] = new CarriedLoad(mass, Vec3Of(localCentre), radius);
        Reweigh();
    }

    /// <summary>The held bodies among the carried loads: they get lighter as they are worked, so they are looked at a few times a second (RefreshCargo).</summary>
    readonly List<BodyWeld> heldBodies = new List<BodyWeld>();

    /// <summary>Takes the held bodies' loads as they are now; true when one had changed enough to matter (HeldLoadRules).</summary>
    bool RefreshHeldBodies()
    {
        bool any = false;
        for (int i = 0; i < heldBodies.Count; i++)
        {
            BodyWeld weld = heldBodies[i];
            if (!weld.Alive || !carried.TryGetValue(weld, out CarriedLoad counted)) continue;
            float mass = weld.Mass;
            Vec3 centre = Vec3Of(weld.LocalCentre);
            if (!HeldLoadRules.OutOfDate(counted, mass, centre)) continue;
            carried[weld] = new CarriedLoad(mass, centre, weld.Radius);
            any = true;
        }
        return any;
    }

    /// <summary>Stops counting a load set with SetCarried.</summary>
    public void ClearCarried(object key)
    {
        if (key is BodyWeld weld) heldBodies.Remove(weld);
        if (key != null && carried.Remove(key)) Recompute();
    }

    static Vec3 Vec3Of(Vector3 v) => new Vec3(v.x, v.y, v.z);

    // ------------------------------------------------------------------ cargo mass (what the storage bays hold)

    /// <summary>Says how much Mass a storage bay holds (its matter and parts). Set by the Ship from its part states; null: the bays carry nothing.</summary>
    public Func<ShipPart, float> CargoMassOf { get; set; }
    /// <summary>The Mass the storage bays held when the Rigidbody was last set (matter and parts, in Mass). Included in Stats.Mass.</summary>
    public float CargoMass => appliedCargo;
    /// <summary>The ship's Mass changed because its cargo or a body it holds did (RefreshCargo); DockGroups counts a docked ship's in the one that carries it. Part changes raise Changed instead.</summary>
    public event Action MassChanged;
    readonly List<CarriedLoad> cargoLoads = new List<CarriedLoad>();
    float appliedCargo;
    const float CargoRelative = 0.005f, CargoAbsolute = 1f;

    /// <summary>What the built storage bays hold right now, in Mass (no allocation).</summary>
    public float CargoNow()
    {
        Func<ShipPart, float> of = CargoMassOf;
        if (of == null || design == null) return 0f;
        float t = 0f;
        IReadOnlyList<ShipPart> parts = design.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            ShipPart p = parts[i];
            if (p.Built && p.Kind == PartKind.StorageBay) t += Mathf.Max(0f, of(p));
        }
        return t;
    }

    /// <summary>One load per storage bay holding something: its Mass as a solid box the size of the bay, at the bay's centre.</summary>
    void BuildCargoLoads()
    {
        cargoLoads.Clear();
        appliedCargo = 0f;
        Func<ShipPart, float> of = CargoMassOf;
        if (of == null) return;
        IReadOnlyList<ShipPart> parts = design.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            ShipPart p = parts[i];
            if (!p.Built || p.Kind != PartKind.StorageBay) continue;
            float m = of(p);
            if (!(m > 0f)) continue;
            cargoLoads.Add(CarriedLoad.Box(m, p.Center, new Vec3(p.Footprint.X, p.Footprint.Y, p.Footprint.Z)));
            appliedCargo += m;
        }
    }

    /// <summary>
    /// Called a few times a second: when the cargo's Mass has moved more than half a percent (or 1 Mass) since the Rigidbody was last set, or a held body's by
    /// a percent, works out the ship's Mass, centre of mass and inertia again with the bays' loads and sets the body, keeping its velocities. True when it did.
    /// </summary>
    public bool RefreshCargo()
    {
        float now = CargoNow();
        bool held = RefreshHeldBodies();
        if (!held && Mathf.Abs(now - appliedCargo) <= Mathf.Max(CargoAbsolute, CargoRelative * Mathf.Max(now, appliedCargo))) return false;
        Reweigh();
        return true;
    }

    /// <summary>The Mass, centre of mass and inertia from the parts and every load as they are now, onto the Rigidbody, keeping its velocities.</summary>
    void Reweigh()
    {
        carriedList.Clear();
        carriedList.AddRange(carried.Values);
        BuildCargoLoads();
        carriedList.AddRange(cargoLoads);
        stats = ShipStats.Compute(design, carriedList);
        bool moving = body != null && !body.isKinematic;
        Vector3 v = moving ? body.linearVelocity : Vector3.zero, w = moving ? body.angularVelocity : Vector3.zero;
        ApplyToBody();
        if (moving) { body.linearVelocity = v; body.angularVelocity = w; } // heavier or lighter, not pushed
        MassChanged?.Invoke();
    }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grinder = GetComponent<Grinder>();
        tractor = GetComponent<TowingTether>();
        if (grinderBody != null)
        {
            grinderBodyNormal = grinderBody.sharedMaterial;
            Collider c = grinderBody.GetComponent<Collider>();
            if (c != null) c.enabled = false; // the grinder part's own box is the collider
        }
        design = new ShipDesign(); // the ship has no design until its Ship gives it one (SetDesign)
        PartLooks.Changed += RemakeViews;
    }

    void OnDestroy() => PartLooks.Changed -= RemakeViews;

    /// <summary>The set of part models changed (Settings): every look is made again, as it was. Changed then has the tools and doors pick up the new ones.</summary>
    void RemakeViews()
    {
        if (builder == null) return;
        foreach (PartView v in views.Values) if (v != null) { v.gameObject.SetActive(false); Destroy(v.gameObject); }
        views.Clear();
        foreach (ShipPart p in design.Parts) CreateView(p, p.Built);
        foreach (BuildJob job in builder.Queue.Jobs)
            if (job.IsRemoval && !job.Cancelled && job.Part != null && views.TryGetValue(job.Part.Id, out PartView marked)) marked.SetTint(removalFrom);
        for (int i = 0; i < shownFlame.Length; i++) shownFlame[i] = 0f;
        Recompute();
    }

    /// <summary>Makes the looks and the build queue for the design: unbuilt scaffolds (from a save) wait for a drone again. The undo history starts empty.</summary>
    void UseDesign()
    {
        builder = new ShipBuilder(design, supply) { Instant = instant };
        builder.Queue.Heat = heat;
        builder.Queue.Off = partOff;
        builder.Queue.Built += OnPartBuilt;
        builder.Queue.TakenOff += OnTakenOff;
        builder.Queue.Refused += OnRefused;
        builder.QueueScaffolds();
        foreach (ShipPart p in design.Parts) CreateView(p, p.Built);
        Recompute();
    }

    /// <summary>The ship takes its design from its record (Ship.Bind): the looks are made and the physics set up. Parts are used as they are (all built).</summary>
    public void SetDesign(ShipDesign newDesign)
    {
        foreach (PartView v in views.Values) if (v != null) Destroy(v.gameObject);
        views.Clear();
        design = newDesign;
        UseDesign();
    }



    /// <summary>Throws the design away and goes back to the starter ship (saved at once). Parts already taken from the Supply are not given back.</summary>
    public void ResetToStarter()
    {
        Resetting = true;
        foreach (PartView v in views.Values) if (v != null) Destroy(v.gameObject);
        views.Clear();
        design = StarterShip.Create();
        UseDesign();
        Resetting = false;
        WasReset?.Invoke();
    }

    // ------------------------------------------------------------------ placing, pasting and removing

    /// <summary>Whether a part could be placed: the grid rules, and the Supply must hold one. When not, Reason says why.</summary>
    public bool CanPlace(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => builder.CanPlace(kind, 1, rotation, origin, out reason);

    /// <summary>Whether a part of a tier could be placed: the grid rules, and the Supply must hold one of that tier.</summary>
    public bool CanPlace(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason) => builder.CanPlace(kind, tier, rotation, origin, out reason);

    /// <summary>
    /// Places a part as a scaffold (taking one from the Supply); a Builder drone builds it. Null, with the reason, if the grid rules or
    /// the Supply refuse it.
    /// </summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => Place(kind, 1, rotation, origin, out reason);

    /// <summary>Places a part of a tier (taking one of that tier from the Supply) as a scaffold.</summary>
    public ShipPart Place(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        ShipPart part = builder.Place(kind, tier, rotation, origin, out reason);
        if (part == null) return null;
        CreateView(part, part.Built);
        Recompute(); // the new cells may block a thruster's exhaust
        return part;
    }

    /// <summary>Whether a copied group could be pasted with its lowest corner at Origin (see PartGroup.CanPlace).</summary>
    public bool CanPaste(PartGroup group, Int3 origin, out string reason) => builder.CanPaste(group, origin, out reason);

    /// <summary>Pastes a group as scaffolds, taking each part from the Supply. False, with the reason, when it can't be done.</summary>
    public bool Paste(PartGroup group, Int3 origin, out string reason)
    {
        List<ShipPart> placed = builder.Paste(group, origin, out reason);
        if (placed == null) return false;
        foreach (ShipPart part in placed) CreateView(part, part.Built);
        Recompute();
        return true;
    }

    /// <summary>
    /// Takes back the last placement, paste or removal (Ctrl+Z); the notice says what was done and what was skipped. False when nothing
    /// could be undone.
    /// </summary>
    public bool Undo() => Show(builder.History.Undo());

    /// <summary>Does the last undone step again (Ctrl+Y). False when nothing could be redone.</summary>
    public bool Redo() => Show(builder.History.Redo());

    /// <summary>Makes the looks match what an undo or redo did, and tells the player.</summary>
    bool Show(HistoryResult result)
    {
        foreach (ShipPart part in result.Gone) DiscardView(part);
        foreach (ShipPart part in result.Placed) CreateView(part, part.Built);
        foreach (ShipPart part in result.Marked) if (views.TryGetValue(part.Id, out PartView marked) && marked != null) marked.SetTint(removalFrom);
        foreach (ShipPart part in result.Kept)
        {
            if (!views.TryGetValue(part.Id, out PartView kept) || kept == null) continue;
            if (part.Built) kept.ShowBuilt();
            else kept.SetTint(scaffoldFrom);
        }
        if (result.Changed) { Recompute(); }
        Announce(result.Message);
        return result.Done > 0;
    }

    /// <summary>Tells the player something about the building (it shows with the build mode's messages).</summary>
    public void Announce(string message)
    {
        if (OnFlownShip) MessageLog.Add(message);
        Notice?.Invoke(message);
    }

    /// <summary>This is the ship the player flies: only its messages go into the message history (F1), not every fleet ship's.</summary>
    bool OnFlownShip => Pilot.Ship != null && Pilot.Ship.gameObject == gameObject;

    /// <summary>A Builder bay's panel: its drones and the ship's queue (the On/Off switch pauses its drones).</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.BuilderBay || builder == null) return;
        panel.Section("Builder bay");
        panel.Readout("Drones out", () =>
        {
            return builder.Queue.OutFrom(part) + " of " + part.Drones; // docked, its drones also build the ships docked to this one
        });
        panel.Readout("Queue", () => builder.Queue.Waiting + " waiting, " + builder.Queue.OwnBusy + " drones out on the ship"
            + (builder.Queue.Pool != null ? ", " + (builder.Queue.DronesBusy - builder.Queue.OwnBusy) + " on docked ships" : ""));
    }

    /// <summary>
    /// Removes a part. A scaffold is cancelled and refunded at once; a built part is queued for a drone to take off (it stays in place
    /// and working until then, then goes to the Supply when the drone docks). Refused if it is the last part or would split the ship.
    /// </summary>
    public RemoveOutcome Remove(ShipPart part, out string reason)
    {
        RemoveOutcome outcome = builder.Remove(part, out reason);
        if (outcome == RemoveOutcome.Queued)
        {
            if (views.TryGetValue(part.Id, out PartView marked) && marked != null) marked.SetTint(removalFrom);
        }
        else if (outcome == RemoveOutcome.Cancelled)
        {
            DiscardView(part);
            Recompute();
        }
        return outcome;
    }

    /// <summary>
    /// Removes the parts of a plan (ShipRemoval): built parts are queued for drones, outermost first, and redden; scaffolds are cancelled
    /// and refunded at once. Returns how many are queued; Cancelled is how many scaffolds went.
    /// </summary>
    public int Remove(RemovalPlan plan, out int cancelled)
    {
        var gone = new List<ShipPart>();
        int queued = builder.Remove(plan, gone);
        var cancelledSet = new HashSet<ShipPart>(gone);
        foreach (ShipPart part in plan.Parts)
            if (!cancelledSet.Contains(part) && views.TryGetValue(part.Id, out PartView marked) && marked != null) marked.SetTint(removalFrom);
        foreach (ShipPart part in gone) DiscardView(part);
        cancelled = gone.Count;
        if (gone.Count > 0) { Recompute(); }
        return queued;
    }

    /// <summary>The plan for taking off a selection of parts at once (see ShipRemoval.ForSelection).</summary>
    public RemovalPlan PlanRemoval(IEnumerable<ShipPart> picked) => builder.PlanRemoval(picked);

    /// <summary>The plan for taking off a part and everything cut off from the anchor without it (see ShipRemoval.WithDependents).</summary>
    public RemovalPlan PlanRemovalWithDependents(ShipPart part) => builder.PlanRemovalWithDependents(part);

    void DiscardView(ShipPart part)
    {
        if (!views.TryGetValue(part.Id, out PartView view)) return;
        views.Remove(part.Id);
        if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); }
    }

    // ------------------------------------------------------------------ what the drones do

    void OnPartBuilt(ShipPart part)
    {
        if (views.TryGetValue(part.Id, out PartView view) && view != null) view.ShowBuilt();
        Recompute();
        Juice.PartBuilt(this, part);
        PartCompleted?.Invoke(part);
    }

    void OnTakenOff(BuildJob job)
    {
        DiscardView(job.Part);
        Recompute();
    }

    void OnRefused(BuildJob job, string reason)
    {
        if (views.TryGetValue(job.Part.Id, out PartView view) && view != null) view.ShowBuilt();
        if (OnFlownShip) MessageLog.Add(reason, MessageKind.Warning);
        Notice?.Invoke(reason);
    }

    // ------------------------------------------------------------------ damage

    /// <summary>
    /// Destroys a whole part (a hard hit): it is lost, with no refund. If that leaves the ship in pieces the heaviest piece
    /// (the one with the cockpit on a tie) stays the ship and the others become loose bodies that drift away. The last part is never destroyed (false). Returns the loose bodies made.
    /// </summary>
    public bool DestroyPart(ShipPart part, List<LooseBody> loose = null)
    {
        if (part == null) return false;
        Vector3 where = transform.TransformPoint(part.Center.ToVector3());
        List<ShipDesign> pieces = builder.Destroy(part);
        if (pieces == null) return false;
        lostScratch.Clear();
        lostScratch.Add(part);
        foreach (ShipDesign lostPiece in pieces) foreach (ShipPart lp in lostPiece.Parts) lostScratch.Add(lp);
        PartsLost?.Invoke(lostScratch);
        DiscardView(part);
        foreach (ShipDesign piece in pieces)
        {
            var pieceViews = new List<PartView>();
            foreach (ShipPart p in piece.Parts)
            {
                if (views.TryGetValue(p.Id, out PartView v) && v != null) pieceViews.Add(v);
                views.Remove(p.Id);
            }
            LooseBody made = LooseBody.Spawn(this, body, piece, pieceViews);
            if (made != null && loose != null) loose.Add(made);
        }
        Recompute();
        PartDestroyed?.Invoke(part, where);
        return true;
    }

    public PartView ViewOf(ShipPart part) => part != null && views.TryGetValue(part.Id, out PartView v) ? v : null;
    /// <summary>The look of a kind of part, from the set the player chose (PartLooks).</summary>
    public PartView Prefab(PartKind kind)
    {
        int k = (int)kind;
        if (!PartLooks.Original && newPartPrefabs != null && k < newPartPrefabs.Length && newPartPrefabs[k] != null) return newPartPrefabs[k];
        return partPrefabs != null && k < partPrefabs.Length ? partPrefabs[k] : null;
    }

    /// <summary>Where a part of this kind, turned, with its box's lowest corner at Origin, sits on the ship (local position and rotation of its look).</summary>
    public static void PoseOf(PartKind kind, Rot24 rotation, Int3 origin, out Vector3 position, out Quaternion orientation) =>
        PoseOf(kind, 1, rotation, origin, out position, out orientation);

    /// <summary>Where a part of this kind and tier, turned, with its box's lowest corner at Origin, sits on the ship.</summary>
    public static void PoseOf(PartKind kind, int tier, Rot24 rotation, Int3 origin, out Vector3 position, out Quaternion orientation)
    {
        Int3 footprint = rotation.Footprint(PartDef.Of(kind).SizeAt(tier));
        position = origin.ToVector3() + footprint.ToVector3() * 0.5f;
        orientation = rotation.ToQuaternion();
    }

    // ------------------------------------------------------------------ looks

    void CreateView(ShipPart part, bool built)
    {
        PartView prefab = Prefab(part.Kind);
        if (prefab == null) { Debug.LogError($"[Stardust] No look for the {part.Label} (rebuild with Stardust/Build Game Scene)."); return; }
        PoseOf(part.Kind, part.Tier, part.Rotation, part.Origin, out Vector3 position, out Quaternion orientation);
        PartView view = Instantiate(prefab, transform);
        view.name = part.Label;
        view.transform.SetLocalPositionAndRotation(position, orientation);
        view.SetTier(part.Tier);
        view.Part = part;
        views[part.Id] = view;
        if (built) view.ShowBuilt();
        else { view.ShowMaterial(scaffoldMaterial); view.SetTint(scaffoldFrom); }
        reapplyBody = true;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipAssembly.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (builder == null || stats == null) return; // a fleet vessel before its design arrives
        // The drones work: a part goes together or comes apart piece by piece (PartAssembler). One too far away for that fills in, or reddens, as a whole.
        builder.Queue.Update(Time.deltaTime, buildersPowered); // a fleet vessel's unfinished parts wait for the player's drones
        IReadOnlyList<BuildJob> jobs = builder.Queue.Jobs;
        for (int i = 0; i < jobs.Count; i++)
        {
            BuildJob job = jobs[i];
            if (job.Cancelled || job.Carrying || job.Phase == BuildJobPhase.Returning || job.Part == null || !views.TryGetValue(job.Part.Id, out PartView v) || v == null) continue;
            if (job.Phase == BuildJobPhase.Working && Assemble(job, v)) continue;
            float fraction = job.WorkFraction;
            if (job.IsRemoval) { if (job.Phase == BuildJobPhase.Working) v.SetTint(Color.Lerp(removalFrom, removalTo, fraction)); }
            else v.SetTint(Color.Lerp(scaffoldFrom, scaffoldTo, fraction));
        }

        for (int i = assemblers.Count - 1; i >= 0; i--)
        {
            // A drone that left its work (cancelled, its bay gone, the part knocked off): the part looks as it did before.
            PartAssembler a = assemblers[i];
            if (a != null && a.Job.Phase == BuildJobPhase.Working && !a.Job.Cancelled && views.TryGetValue(a.Job.Part.Id, out PartView on) && on != null && on.gameObject == a.gameObject) continue;
            assemblers.RemoveAt(i);
            if (a == null || !a.TryGetComponent(out PartView left)) continue;
            a.End();
            if (a.Job.Part.Built) left.ShowBuilt();
            else { left.ShowMaterial(scaffoldMaterial); left.SetTint(scaffoldFrom); }
        }

        // Flames follow the throttles.
        IReadOnlyList<ThrusterSpec> list = stats.Thrusters;
        for (int i = 0; i < list.Count && i < throttles.Length; i++)
        {
            shownFlame[i] = Mathf.MoveTowards(shownFlame[i], throttles[i], 8f * Time.deltaTime);
            float level = shownFlame[i];
            // An omni-thruster is six thrusters in a row with one part: its glow follows the hardest one.
            while (i + 1 < list.Count && i + 1 < throttles.Length && list[i + 1].PartId == list[i].PartId)
            {
                i++;
                shownFlame[i] = Mathf.MoveTowards(shownFlame[i], throttles[i], 8f * Time.deltaTime);
                level = Mathf.Max(level, shownFlame[i]);
            }
            if (views.TryGetValue(list[i].PartId, out PartView view) && view != null) view.SetFlame(level);
        }
    }

    readonly List<PartAssembler> assemblers = new List<PartAssembler>();

    /// <summary>The piece by piece look of a drone's work on a part, if it has one now (the drone's beam follows its pieces).</summary>
    public PartAssembler AssemblerOf(BuildJob job)
    {
        for (int i = 0; i < assemblers.Count; i++) if (assemblers[i] != null && assemblers[i].Job == job) return assemblers[i];
        return null;
    }

    /// <summary>Shows the drone's work piece by piece. False when it isn't shown that way.</summary>
    bool Assemble(BuildJob job, PartView view)
    {
        PartAssembler a = AssemblerOf(job);
        if (a == null)
        {
            a = PartAssembler.Begin(view, job, transform);
            if (a == null) return false;
            assemblers.Add(a);
        }
        a.Tick();
        return true;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipAssembly.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (builder == null) return;
        if (reapplyBody) { reapplyBody = false; ApplyToBody(); } // colliders added this frame may have reset Unity's own centre of mass

        // Each bay (and the cockpit) with a drone out draws its power; with none to give, the drones hold still this step.
        float draw = builder.Queue.PowerDraw;
        buildersPowered = Power == null || draw <= 0f || Power.Draw(PowerUser.BuilderBays, draw);
    }

    /// <summary>The grinder is drawn see-through while flying so you can see past it, and solid while building.</summary>
    public void SetBuilding(bool on)
    {
        building = on;
        if (grinderBody != null && seeThroughMaterial != null && grinderBodyNormal != null)
            grinderBody.sharedMaterial = on ? grinderBodyNormal : seeThroughMaterial;
    }

    // ------------------------------------------------------------------ physics and abilities

    /// <summary>Works out what the built parts add up to and sets the ship up for it: Rigidbody, grinder, tractor, cargo capacity.</summary>
    void Recompute()
    {
        carriedList.Clear();
        carriedList.AddRange(carried.Values);
        BuildCargoLoads();
        carriedList.AddRange(cargoLoads);
        stats = ShipStats.Compute(design, carriedList);
        if (throttles.Length != stats.Thrusters.Count)
        {
            throttles = new float[stats.Thrusters.Count];
            shownFlame = new float[stats.Thrusters.Count];
        }
        ApplyToBody();
        reapplyBody = true;

        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (views.TryGetValue(stats.Thrusters[i].PartId, out PartView v) && v != null) v.SetBlocked(!stats.Thrusters[i].Active);

        // The grinder: its rig sits on the grinder part; with none (or while it is a scaffold) the grinder is off.
        ShipPart grinderPart = design.Find(PartKind.Grinder);
        bool hasGrinder = grinderPart != null && grinderPart.Built;
        if (grinderRig != null)
        {
            grinderRig.gameObject.SetActive(hasGrinder);
            if (hasGrinder)
            {
                PoseOf(PartKind.Grinder, grinderPart.Tier, grinderPart.Rotation, grinderPart.Origin, out Vector3 position, out Quaternion orientation);
                grinderRig.SetLocalPositionAndRotation(position, orientation);
            }
        }
        if (grinder != null)
        {
            grinder.enabled = hasGrinder;
            grinder.ShowLook(PartLooks.Original);
            if (hasGrinder) grinder.SinkFrom = grinderPart.Center;
            if (hasGrinder && grinder.Tier != grinderPart.Tier) grinder.Tier = grinderPart.Tier; // the part's tier sets the rig's width and the melt speed
        }
        if (grinderPart != null && views.TryGetValue(grinderPart.Id, out PartView gv) && gv != null) gv.SetVisible(!(hasGrinder && grinderRig != null)); // the rig is its look once built

        // The tractor beam starts at its part.
        ShipPart tractorPart = design.Find(PartKind.TowingTether);
        if (tractor != null)
        {
            PartView tv = tractorPart != null && tractorPart.Built ? ViewOf(tractorPart) : null;
            tractor.SetEmitter(tv != null ? tv.Emitter : null);
        }

        // The Sensor Array (the first built one) reads bodies for the HUD.
        if (TryGetComponent(out SensorArray sensor))
        {
            ShipPart sensorPart = null;
            foreach (ShipPart sp in design.Parts) if (sp.Kind == PartKind.SensorArray && sp.Built) { sensorPart = sp; break; }
            PartView sv = sensorPart != null ? ViewOf(sensorPart) : null;
            sensor.SetPart(sensorPart, sv != null ? sv.transform : null);
        }
        Changed?.Invoke();
    }

    void ApplyToBody()
    {
        if (body == null || stats == null || stats.PartCount == 0) return;
        body.mass = Mathf.Max(1f, stats.Mass);
        body.centerOfMass = stats.Com.ToVector3();
        Vec3 m = stats.PrincipalMoments;
        body.inertiaTensor = new Vector3(Mathf.Max(0.01f, m.X), Mathf.Max(0.01f, m.Y), Mathf.Max(0.01f, m.Z));
        body.inertiaTensorRotation = Quaternion.LookRotation(stats.PrincipalAxisZ.ToVector3(), stats.PrincipalAxisY.ToVector3());
    }
}
