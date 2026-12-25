using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the Fetch asteroids for a grinder order for one fleet vessel (a tug). FetchBrain (Stardust.Core, where the rules and the tests are) says
/// what to do; this gives it what the tug sees and flies the tug (Ship.FetchGoal): to a loose asteroid within 2 km of the grinder that the tug
/// can tow, latches the Towing tether, reels it in against the nose, and tows it in front of the grinder's harvest zone: first to a staging point
/// 45 m out on the zone's axis, then slowly up to a post just off the face with the asteroid ahead of the nose. There it feeds the asteroid in as the
/// grinder eats it (FetchFeed: the mouth is kept over whatever sticks out most, measured by rays on the rock itself) until it is used up, then backs
/// clear to a holding spot off the flank. While the grinder can't take any (no power, off, a full hold) it keeps the asteroid just clear and waits.
/// It needs no clamps; if a clamp takes the asteroid, it lets go. While it waits it turns its solar generators to the star; where no charge is to be had
/// it docks with the grinder's ships and charges from them, or says why it can't go. Several tugs may work for one grinder (FetchRules.GoesFirst).
///
/// Floating origin: the asteroid is a BodyId looked up afresh each step; every goal point is
/// made from this step's transforms and handed over as a GalacticPosition; speeds come from Rigidbodies. Nothing is saved: a tug loaded
/// mid-order looks at its surroundings and carries on from Seeking. A tug that isn't live (frozen far away) isn't run at all, so it just holds.
/// Zero allocations per step once warm (goals are reused; the rock search is once a second).
/// </summary>
[RequireComponent(typeof(Ship))]
public class FetchRunner : MonoBehaviour, IStreamTarget
{
    [Tooltip("Seconds between looks for an asteroid while there is no target.")]
    [SerializeField, Range(0.2f, 5f)] float searchEvery = 1f;
    [Tooltip("Seconds an asteroid it gave up on is left alone.")]
    [SerializeField, Range(10f, 600f)] float banSeconds = 120f;
    [Tooltip("Metres out on the grinder's axis where the tow lines up before the slow final approach.")]
    [SerializeField, Min(10f)] float stagingMetres = 45f;
    [Tooltip("Top speed of the tow out to the staging point, m/s.")]
    [SerializeField, Min(0.5f)] float legSpeed = 6f;
    [Tooltip("Top speed of the final approach to the face, m/s.")]
    [SerializeField, Min(0.2f)] float finalSpeed = 1.6f;
    [Tooltip("The asteroid counts as reeled in when its surface is within this many metres of the tether's end.")]
    [SerializeField, Min(1f)] float noseGap = 4f;
    [Tooltip("Metres short of the asteroid the tug stops to latch (the tether reaches 60 m).")]
    [SerializeField, Min(2f)] float standOff = 18f;

    readonly FetchBrain brain = new FetchBrain();
    readonly List<StreamRock> found = new List<StreamRock>();
    readonly List<RockCandidate> candidates = new List<RockCandidate>();
    readonly List<StreamRock> sources = new List<StreamRock>();
    readonly Dictionary<BodyId, float> banned = new Dictionary<BodyId, float>();
    readonly List<int> group = new List<int>();

    Ship vessel;
    int orderRevision = -1;
    float nextSearch;
    int pickedIndex = -1;
    bool pickFound, searched;
    string pickName = "asteroid";
    FetchNone noneWhy;
    float lastLimit;

    // The chosen asteroid: by id (never a Unity position).
    bool hasRock;
    BodyId rockId;
    string rockName = "asteroid";
    float lastRockRadius = 8f;
    bool weLatched;

    // Feeding: which way to push, and the next of its samples of the rock's front to take.
    readonly FetchFeed feed = new FetchFeed();
    const int RaysPerStep = 9;
    FetchStage lastStage;

    // Goals (reused; their points are rewritten each step).
    readonly AutopilotGoal flyGoal = AutopilotGoal.FlyTo(GalacticPosition.Zero);
    AutopilotGoal approachGoal;
    Rigidbody approachBody;
    AutopilotGoal holdGoal;
    bool holding;
    /// <summary>How long a clamped body has sat at the grinder without being ground (out of its reach).</summary>
    float outOfReach;
    /// <summary>A clamped body the grinder doesn't take for this long is let go, so it can be fetched again and set deeper.</summary>
    const float OutOfReachSeconds = 20f;
    /// <summary>After that, a body by the zone that isn't being ground doesn't count as the grinder being busy until this time.</summary>
    float ignoreIdleZoneUntil;
    bool finalLeg, retreating, holdFull;
    /// <summary>The player's ship is in front of the grinder, or was until this time; and whether it goes before this tug.</summary>
    bool playerThere, playerFirst, playerFeeds;
    float playerUntil;
    /// <summary>How long after the player has left the space before the grinder it is still kept free, in seconds.</summary>
    const float PlayerGoneSeconds = 3f;
    bool retreated; // it has backed out since its last tow: the way to the wait spot may cross the space before the face again

    // Recharging, and docking to recharge.
    readonly RechargeWatch recharge = new RechargeWatch();
    bool atWaitSpot, docking, charging, canDock;
    float dockingFor, nextDockLook, noDockUntil, bornAt;
    int dockWith = -1, shownCharge = -1;
    /// <summary>Docking to recharge that takes longer than this is given up; after that, or a charge that didn't rise, it isn't tried again for a while.</summary>
    const float DockingSeconds = 180f, NoDockSeconds = 300f;
    /// <summary>What the grinder's ships must make beyond what they use, in kW, for docking with them to charge this one.</summary>
    const float SpareKW = 5f;
    /// <summary>Nearer the wait spot than this, the ship turns its generators to the star.</summary>
    const float NearWaitSpot = 30f;

    /// <summary>The grinder ship's flank it waits off (1 right, -1 left; 0 not chosen yet): the one it was on when the order began.</summary>
    int waitSide;
    float towSince;
    FetchStage stageBefore;

    FetchTurn Turn => new FetchTurn
    {
        Stage = brain.Stage, FinalLeg = finalLeg, Clearing = retreating && brain.Stage <= FetchStage.Waiting, Since = towSince, Id = vessel.Record.Id,
    };

    public string Status { get; private set; }
    public FetchStage Stage => brain.Stage;
    /// <summary>The grinder group's root id this tug works for this step (-1 when none).</summary>
    int workRoot = -1;

    public static readonly List<FetchRunner> All = new List<FetchRunner>();

    void Awake()
    {
        vessel = GetComponent<Ship>();
        vessel.FetchGoal = Goal;
    }

    void OnEnable() { AsteroidStreamer.AddTarget(this); All.Add(this); bornAt = Time.time; }

    void OnDisable()
    {
        AsteroidStreamer.RemoveTarget(this);
        All.Remove(this);
        ReleaseOwn();
        StopDocking();
        charging = false;
        if (vessel != null) vessel.DockedStatus = null;
    }

    // ------------------------------------------------------------------ docked to recharge

    /// <summary>A docked ship's own flight is off, so its order isn't run (Goal): this watches its charge meanwhile, and undocks it when it has enough.</summary>
    void FixedUpdate()
    {
        // Loaded while it was docked to recharge (nothing about the order is saved): it carries on.
        bool justLoaded = Time.time - bornAt < 10f;
        if (!charging && !docking && !justLoaded) return;
        DockGroups docks = DockGroups.Active;
        if (docks == null || vessel == null || vessel.Record == null || vessel.Fleet == null) return;
        int id = vessel.Record.Id;
        if (!Fetching)
        {
            StopDocking();
            if (charging) { charging = false; vessel.DockedStatus = null; }
            return;
        }
        if (!docks.IsDocked(id))
        {
            if (charging) { charging = false; vessel.DockedStatus = null; }
            return;
        }
        if (!charging)
        {
            docks.GroupOf(id, group);
            if (!group.Contains(vessel.Fleet.Roster.Resolve(vessel.Record.Order.FollowTargetId))) return;
            StopDocking(); // its other arms aren't to look for more ships
            charging = true;
            shownCharge = -1;
            recharge.Reset();
        }

        float charge = vessel.Power != null ? vessel.Power.OwnFraction : 1f;
        bool gaining = recharge.Step(Time.fixedDeltaTime, charge, FetchBrain.RechargedCharge, 0f, true, 0f, 0f, true) == SunCharge.Gaining;
        if (charge >= FetchBrain.RechargedCharge || !gaining)
        {
            if (!gaining) noDockUntil = Time.time + NoDockSeconds;
            charging = false;
            vessel.DockedStatus = null;
            recharge.Reset();
            docks.Undock(id);
            return;
        }
        int percent = (int)(charge * 100f);
        if (percent == shownCharge) return;
        shownCharge = percent;
        vessel.DockedStatus = $"Recharging from {vessel.Fleet.NameOf(vessel.Record.Order.FollowTargetId)} ({percent}%)";
    }

    void StopDocking()
    {
        if (!docking) return;
        docking = false;
        if (DockGroups.Active != null && vessel != null && vessel.Record != null) DockGroups.Active.SetEngaged(vessel.Record.Id, false, out _);
    }

    /// <summary>A ship of the grinder's group this one could dock with now and charge from (once a second: the arms are listed for it).</summary>
    bool LookForDock(int self, Ship grinderShip)
    {
        if (Time.time < noDockUntil) return false;
        if (Time.time < nextDockLook) return canDock;
        nextDockLook = Time.time + 1f;
        canDock = false;
        ShipPower theirs = grinderShip != null ? grinderShip.Power : null;
        if (DockGroups.Active == null || theirs == null) return false;
        if (!docking && theirs.Generation - theirs.Consumption < SpareKW) return false;
        for (int g = 0; g < group.Count && !canDock; g++)
            if (DockGroups.Active.CanDock(self, group[g]) == null) { dockWith = group[g]; canDock = true; }
        return canDock;
    }

    /// <summary>The flight to a free arm of the grinder's ships, as a Dock order flies it (Ship.ApplyOrder).</summary>
    AutopilotGoal DockGoal(Ship v, float dt)
    {
        if (!docking)
        {
            docking = true;
            dockingFor = 0f;
            DockGroups.Active.SetEngaged(v.Record.Id, true, out _);
        }
        dockingFor += dt;
        bool planned = DockGroups.Active.PlanStandOff(v, dockWith, out GalacticPosition point, out Quaternion facing, out bool hasFacing, out Rigidbody other, out bool close, out _);
        if (!planned || dockingFor > DockingSeconds) { noDockUntil = Time.time + NoDockSeconds; StopDocking(); return HoldHere(v.Body); }
        holding = false;
        return hasFacing ? AutopilotGoal.Dock(point, facing, other, close) : AutopilotGoal.FlyTo(point);
    }

    /// <summary>The way to turn while it waits: its solar generators to the star. Null when it has nothing to gain, or something in tow or in its clamps that would swing with it.</summary>
    Quaternion? SunFace(Ship v)
    {
        if (v.Power == null || v.Power.Fraction > 0.98f || weLatched || v.Clamps != null && v.Clamps.HeldBodies > 0) return null;
        return v.Power.SunFacing(v.Body.rotation, out Quaternion facing, out _) ? facing : (Quaternion?)null;
    }

    /// <summary>The order is Fetch, the tug is live and flies itself.</summary>
    bool Fetching => vessel != null && vessel.Record != null && isActiveAndEnabled && !vessel.Carried && vessel.Autonomous
                     && vessel.Record.Order.Kind == OrderKind.FetchForGrinder;

    public bool TryGetStreamTarget(out BodyId id)
    {
        id = rockId;
        return hasRock && Fetching;
    }

    /// <summary>Another tug is bringing the same grinder group a body now. With ahead, only one that goes before this one (FetchRules.GoesFirst).</summary>
    static bool OtherDelivering(FetchRunner self, int root, bool ahead)
    {
        for (int i = 0; i < All.Count; i++)
        {
            FetchRunner o = All[i];
            if (o == self || o == null || o.workRoot != root || !o.Fetching) continue;
            if (ahead ? FetchRules.GoesFirst(o.Turn, self.Turn) : o.brain.Stage == FetchStage.Feeding || o.brain.Stage == FetchStage.Towing) return true;
        }
        return false;
    }

    /// <summary>A tug is going for this rock, or has it (so no harvesting ship starts on it).</summary>
    public static bool Claims(in BodyId id) => ClaimedByOther(null, id);

    /// <summary>A harvesting ship is working this rock.</summary>
    static bool Harvested(in BodyId id)
    {
        List<HarvestRunner> all = HarvestRunner.All;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].TryGetStreamTarget(out BodyId its) && its.Equals(id)) return true;
        return false;
    }

    static bool ClaimedByOther(FetchRunner self, in BodyId id)
    {
        for (int i = 0; i < All.Count; i++)
        {
            FetchRunner o = All[i];
            if (o != self && o != null && o.hasRock && o.rockId.Equals(id) && o.Fetching) return true;
        }
        return false;
    }

    /// <summary>Another tug is after the asteroid this one is going for, and keeps it (FetchRules.Yields).</summary>
    bool LeavesToOther(in BodyId id)
    {
        for (int i = 0; i < All.Count; i++)
        {
            FetchRunner o = All[i];
            if (o != this && o != null && o.hasRock && o.rockId.Equals(id) && o.Fetching
                && FetchRules.Yields(brain.Stage, vessel.Record.Id, o.brain.Stage, o.vessel.Record.Id)) return true;
        }
        return false;
    }

    void ReleaseOwn()
    {
        TowingTether t = vessel != null ? vessel.Tether : null;
        if (weLatched && t != null && t.Latched) t.Release("order changed");
        weLatched = false;
    }

    void ClearRock()
    {
        hasRock = false;
        pickFound = false; searched = false; pickedIndex = -1;
        approachGoal = null; approachBody = null;
        finalLeg = false;
    }

    void Ban()
    {
        if (hasRock) banned[rockId] = Time.time + banSeconds;
        ClearRock();
    }

    // ------------------------------------------------------------------ the goal, once a physics step

    AutopilotGoal Goal(Ship v)
    {
        VesselRecord record = v.Record;
        FleetManager fleet = v.Fleet;
        if (record.Order.Revision != orderRevision)
        {
            orderRevision = record.Order.Revision;
            ReleaseOwn();
            brain.Reset();
            ClearRock();
            banned.Clear();
            holding = false; retreating = false; retreated = false;
            StopDocking();
            recharge.Reset();
            noDockUntil = 0f; waitSide = 0; atWaitSpot = false;
            v.FetchStatus = null;
        }

        float dt = Time.fixedDeltaTime;
        Rigidbody body = v.Body;
        Vector3 tugPos = body.worldCenterOfMass;
        GalacticPosition here = WorldOrigin.ToGalactic(tugPos);
        TowingTether tether = v.Tether;

        // The target group: the grinder ship and whatever is docked with it.
        int targetId = fleet.Roster.Resolve(record.Order.FollowTargetId);
        bool exists = targetId != record.Id && fleet.Roster.Find(targetId) != null;
        Ship targetShip = exists ? fleet.LiveShip(targetId) : null;
        group.Clear();
        if (exists)
        {
            if (DockGroups.Active != null && DockGroups.Active.IsDocked(targetId)) DockGroups.Active.GroupOf(targetId, group);
            else group.Add(targetId);
        }
        if (exists && group.Contains(record.Id))
        {
            // Docked with the grinder's ships, and the one that flies for all of them (the others' flight is off): it holds still until it undocks.
            workRoot = -1;
            v.FetchStatus = charging && v.DockedStatus != null ? v.DockedStatus : "Docked: undock it to fetch";
            return HoldHere(body);
        }
        workRoot = exists && DockGroups.Active != null ? DockGroups.Active.GroupRoot(targetId) : targetId;

        Ship gShip = null;
        bool grinderWorking = false, clampHolding = false, idleGrinder = true;
        for (int g = 0; g < group.Count && targetShip != null; g++)
        {
            Ship s = fleet.LiveShip(group[g]);
            if (s == null) continue;
            Grinder gr = s.Grinder;
            if (gr != null && gr.enabled && gr.HarvestZone != null && s.Assembly != null && s.Assembly.Design != null && s.Assembly.Design.Find(PartKind.Grinder) != null)
            {
                if (gShip == null) gShip = s;
                if (gr.Working || gr.BodyInZone) grinderWorking = true;
                if (gr.Working || !gr.BodyInZone || !gr.Powered || !gr.SwitchedOn) idleGrinder = false;
            }
            if (s.Clamps != null && s.Clamps.HeldBodies > 0) clampHolding = true;
        }
        string stopped = gShip != null ? WhyStopped(gShip) : null;
        bool others = OtherDelivering(this, workRoot, false);
        // A rock clamped just out of the grinder's reach would keep it "busy" for ever: after a while the clamps let it go (and disengage, so they
        // don't grip it again at once). It is then an asteroid like any other, fetched again and set deeper.
        if (gShip != null && idleGrinder && grinderWorking && stopped == null && !others && brain.Stage != FetchStage.Feeding) outOfReach += dt; else outOfReach = 0f;
        if (outOfReach > OutOfReachSeconds)
        {
            outOfReach = 0f;
            ignoreIdleZoneUntil = Time.time + 90f;
            if (clampHolding)
                for (int g = 0; g < group.Count; g++) { Ship s = fleet.LiveShip(group[g]); if (s != null && s.Clamps != null && s.Clamps.HeldBodies > 0) s.Clamps.ReleaseEveryClamp(); }
        }
        if (idleGrinder && Time.time < ignoreIdleZoneUntil) grinderWorking = false; // a body by the face the grinder can't take: not busy
        bool hasGrinder = exists && fleet.HasGrinder(targetId) && (targetShip == null || gShip != null);

        ShipPart tractorPart = v.Assembly != null && v.Assembly.Design != null ? v.Assembly.Design.Find(PartKind.TowingTether) : null;
        bool hasTractor = tether != null && tractorPart != null && tractorPart.Built && tether.Installed;
        Vector3 emitter = hasTractor ? tether.EmitterPosition : tugPos;

        // What the tug can tow: the tether's pull and the tug's own thrust (the weaker of forward and back, since it must brake too).
        float thrust = v.Flight != null ? Mathf.Min(v.Flight.UsableAcceleration(4), v.Flight.UsableAcceleration(5)) * body.mass : 0f;
        float limit = hasTractor ? FetchRules.TowLimit(thrust, tether.MaxPull) : 0f;
        if (limit > 0f) lastLimit = limit;

        // The chosen asteroid.
        bool rockValid = false, rockHeavy = false, leftToOther = false;
        AsteroidBody rockAst = null;
        Rigidbody rockRb = null;
        float rockR = lastRockRadius, rockMass = -1f;
        GalacticPosition rockAt = here;
        Vector3 rockCentre = tugPos;
        if (hasRock && AsteroidStreamer.Active != null && AsteroidStreamer.Active.TryGetRock(rockId, out StreamRock r))
        {
            rockValid = true;
            rockR = r.Radius; lastRockRadius = r.Radius; rockMass = r.Mass; rockAt = r.Position; rockAst = r.Body;
            if (rockAst != null)
            {
                rockRb = rockAst.GetComponentInParent<Rigidbody>() ?? rockAst.GetComponent<Rigidbody>();
                if (rockRb != null) { rockCentre = rockRb.worldCenterOfMass; rockAt = WorldOrigin.ToGalactic(rockCentre); }
            }
            if (rockMass >= 0f && rockMass < AsteroidPicker.UsedUpMass) rockValid = false;           // used up
            if (rockMass >= 0f && limit > 0f && rockMass > limit * 1.3f) rockHeavy = true;           // measured now, and too much
            if (rockAst != null && (BodyWeld.IsHeld(rockAst) || HeldByAnother(rockAst, v))) rockValid = false; // (our own clamps' hold is the delivery: see below)
            if (LeavesToOther(rockId)) { rockValid = false; leftToOther = true; }
        }
        else if (hasRock) hasRock = false; // it is gone

        bool clamped = false;
        if (rockAst != null)
            for (int g = 0; g < group.Count; g++)
            {
                Ship s = fleet.LiveShip(group[g]);
                if (s != null && s.Clamps != null && s.Clamps.Holds(rockAst)) { clamped = true; break; }
            }
        if (clamped) rockValid = true; // held by our clamps: that is the delivery, not someone else's hold

        bool latched = rockAst != null && tether != null && tether.LatchedBody == rockAst;
        // Still on the crumbs of a rock that was ground up (or lost): let go, or the next rock can't be latched and the tractor drains the battery for ever.
        if (weLatched && !latched && tether != null && tether.Latched) { tether.Release("rock used up"); weLatched = false; }

        // Geometry at the grinder's face, on the physics poses (the transforms are drawn a little behind them); used only within this step.
        Vector3 zonePos = tugPos, face = tugPos, u = Vector3.forward, right = Vector3.right, up = Vector3.up, rockWanted = tugPos, post = tugPos, staging = tugPos, nose = emitter;
        float mouthHalf = 2.5f;
        Rigidbody gRoot = null;
        bool geometry = gShip != null && hasTractor;
        if (geometry)
        {
            int rootId = DockGroups.Active != null ? DockGroups.Active.GroupRoot(targetId) : targetId;
            gRoot = fleet.LiveBody(rootId) ?? gShip.Body;
            Transform zone = gShip.Grinder.HarvestZone, drawn = gRoot.transform;
            Quaternion ahead = gRoot.rotation * Quaternion.Inverse(drawn.rotation);
            zonePos = gRoot.position + ahead * (zone.position - drawn.position);
            Quaternion mouth = ahead * zone.rotation;
            u = mouth * Vector3.forward; right = mouth * Vector3.right; up = mouth * Vector3.up;
            face = zonePos - u * (zone.lossyScale.z * 0.5f);
            mouthHalf = zone.lossyScale.x * 0.5f;

            Quaternion turned = body.rotation * Quaternion.Inverse(v.transform.rotation);
            nose = body.position + turned * (emitter - v.transform.position);
            // The post: the tug facing the grinder with its nose on the mouth's axis, and the rock (its real middle, its bounding radius) a metre off the face.
            float inFront = latched && rockRb != null ? Mathf.Min(Vector3.Distance(emitter, rockCentre), rockR + noseGap) : rockR;
            rockWanted = face + u * (rockR + 1f);
            post = rockWanted + u * inFront - Quaternion.LookRotation(-u, up) * (Quaternion.Inverse(body.rotation) * (nose - tugPos));
            staging = post + u * stagingMetres;
        }

        // The player in front of the grinder goes first, but not one behind a tug that is nearly there. What the player holds counts as the player: a big rock
        // is brought in from beside it. A rock in that space is left to the player too.
        playerFirst = false;
        bool inLane = false;
        if (geometry)
        {
            Ship player = Pilot.Ship;
            float mine = Vector3.Dot(tugPos - face, u), theirs = float.MaxValue;
            bool there = false;
            if (player != null && player != v && player.Body != null && !group.Contains(player.Id))
            {
                Vector3 off = player.Body.worldCenterOfMass - face;
                theirs = Vector3.Dot(off, u);
                there = FetchRules.InLane(theirs, (off - u * theirs).magnitude, player.Radius, playerThere);
                if (!there) theirs = float.MaxValue;
                float nearest = HeldInFront(player, face, u, playerFeeds);
                playerFeeds = nearest < float.MaxValue;
                there |= playerFeeds;
                theirs = Mathf.Min(theirs, nearest);
            }
            else playerFeeds = false;
            playerThere = there;
            if (there && !(finalLeg && mine < theirs)) playerUntil = Time.time + PlayerGoneSeconds;
            playerFirst = Time.time < playerUntil;
            float big = v.Radius + (latched ? rockR * 2f : 0f);
            inLane = FetchRules.InLane(mine, (tugPos - face - u * mine).magnitude, big, brain.Stage == FetchStage.Towing && playerFirst);
            if (playerFirst && rockValid && !latched && !clamped && (brain.Stage == FetchStage.Approaching || brain.Stage == FetchStage.Latching))
            {
                float out1 = Vector3.Dot(rockCentre - face, u);
                if (rockRb != null && FetchRules.InLane(out1, (rockCentre - face - u * out1).magnitude, rockR, false)) { rockValid = false; leftToOther = true; }
            }
        }

        // Whether the charge it waits for is coming.
        SunCharge sun = SunCharge.Gaining;
        bool parked = brain.Stage == FetchStage.Parked;
        if (v.Power != null && (brain.Recharging && brain.Stage == FetchStage.Seeking || parked))
        {
            v.Power.SunFacing(body.rotation, out _, out float sunKW);
            float otherKW = v.Power.SunlessGeneration;
            sun = recharge.Step(dt, v.Power.Fraction, parked ? FetchBrain.ParkedCharge : FetchBrain.RechargedCharge, v.Power.Capacity, v.Power.HasWorkingPanel || otherKW > 0f,
                sunKW + otherKW, v.Power.Shaded, parked || atWaitSpot);
        }
        else recharge.Reset();

        // What the brain is told.
        var input = new FetchInput
        {
            Dt = dt,
            HasTractor = hasTractor,
            ChargeKnown = v.Power != null && v.Power.Capacity > 0f,
            BurnsPropellant = v.FuelTank != null && v.Assembly != null && v.Assembly.Stats != null && v.Assembly.Stats.ChemicalCount > 0,
            Propellant = v.FuelTank != null ? v.FuelTank.Amount(Matter.Propellant) : 0f,
            ChargeFraction = v.Power != null ? v.Power.Fraction : 0f,
            Sun = sun,
            CanDockToCharge = sun != SunCharge.Gaining && !parked && geometry && LookForDock(record.Id, gShip),
            TractorHot = hasTractor && tether.Overheated && !tether.Latched,
            TargetExists = exists,
            TargetLive = targetShip != null,
            TargetName = exists ? fleet.NameOf(targetId) : "",
            SelfName = record.Name,
            TargetHasGrinder = hasGrinder,
            GrinderBusy = grinderWorking || others,
            OthersBusy = OtherDelivering(this, workRoot, true),
            PlayerFirst = playerFirst,
            PlayerFeeds = playerFeeds,
            InLane = inLane,
            GrinderStopped = stopped,
            GrinderWorking = gShip != null && gShip.Grinder.Working,
            Clamped = clamped,
            RockValid = rockValid,
            RockTooHeavy = rockHeavy,
            Latched = latched,
            TowLimit = limit > 0f ? limit : lastLimit,
            Search = FetchRules.SearchMetres,
        };
        if (hasRock && rockValid)
        {
            input.Gap = Mathf.Max(0f, (float)((rockAt - here).Length) - rockR - v.Radius);
            float reach = Mathf.Max(5f, (tether != null ? tether.Range : 0f) - 8f);
            input.CanLatch = hasTractor && rockRb != null && Mathf.Max(0f, Vector3.Distance(emitter, rockCentre) - rockR) <= reach;
            input.AtNose = latched && Vector3.Distance(emitter, rockCentre) - rockR <= noseGap;
            if (geometry && rockRb != null)
            {
                input.RockToDeliver = Vector3.Distance(rockCentre, rockWanted);
                input.RockSpeed = (rockRb.linearVelocity - gRoot.GetPointVelocity(rockCentre)).magnitude;
                input.AtPost = (tugPos - post).sqrMagnitude < 6f && (body.linearVelocity - gRoot.GetPointVelocity(tugPos)).sqrMagnitude < 0.16f
                               && Vector3.Dot(body.rotation * Vector3.forward, -u) > 0.985f;
                Vector3 off = nose - face;
                float ahead = Vector3.Dot(off, u);
                input.AtFace = ahead > -1f && ahead < rockR * 2f + 15f && (off - u * ahead).magnitude < mouthHalf + rockR * 2f + 5f;
            }
        }
        if (brain.Stage == FetchStage.Seeking && geometry)
        {
            if (Time.time >= nextSearch)
            {
                Search(WorldOrigin.ToGalactic(zonePos), limit, v);
                nextSearch = Time.time + searchEvery;
            }
            // The pick can be a second old: another ship may have gone for it since (two tugs that waited for the same grinder set out in the same step).
            else if (pickFound && Taken(sources[pickedIndex], v)) Search(WorldOrigin.ToGalactic(zonePos), limit, v);
            input.CandidateFound = pickFound;
            input.CandidateName = pickName;
            input.NoneWhy = noneWhy;
        }

        FetchCommand cmd = brain.Step(input);
        Status = cmd.Status;
        v.FetchStatus = cmd.Status;
        if (brain.Stage == FetchStage.Towing && stageBefore != FetchStage.Towing && stageBefore != FetchStage.Feeding) towSince = Time.time;
        stageBefore = brain.Stage;
        if (docking && cmd.Move != FetchMove.DockToCharge) StopDocking();

        switch (cmd.Act)
        {
            case FetchAct.Latch:
                if (hasTractor && rockAst != null && rockRb != null && !tether.Latched)
                {
                    Vector3 toEmitter = emitter - rockCentre;
                    Vector3 point = rockCentre + (toEmitter.sqrMagnitude > 1e-4f ? toEmitter.normalized : Vector3.up) * rockR;
                    if (tether.LatchTo(rockAst, point)) { tether.SetTetherLength(0f); weLatched = true; } // fully reeled in: the tether holds it at the nose
                }
                break;
            case FetchAct.ReleaseTether:
                if (tether != null && tether.Latched && (rockAst == null || tether.LatchedBody == rockAst)) tether.Release("delivered");
                weLatched = false;
                if (clamped) { ClearRock(); }
                break;
        }
        if (cmd.AbandonRock && hasRock) { if (leftToOther) ClearRock(); else Ban(); } // the other tug's asteroid is no bad one
        if (cmd.TakeCandidate && pickFound) AcceptPick();
        if (hasRock && (brain.Stage == FetchStage.Seeking || brain.Stage == FetchStage.Waiting)) ClearRock(); // an asteroid is only the target from Approaching on

        if (!geometry) return HoldHere(body);
        if (cmd.Move == FetchMove.DockToCharge) return DockGoal(v, dt);
        if (cmd.Move == FetchMove.Feed)
        {
            holding = false; retreated = false; finalLeg = true;
            if (lastStage != FetchStage.Feeding) feed.Reset(Mathf.Clamp(rockR, 1.5f, 10f));
            lastStage = brain.Stage;
            Measure(rockAst, gShip.Grinder.HarvestZone, emitter, rockR);
            Vector3 off = nose - face;
            Vector3 push = feed.Measured ? feed.Step(Vector3.Dot(off, right), Vector3.Dot(off, up), Vector3.Dot(off, u), mouthHalf, stopped != null).ToVector3() : Vector3.zero;
            return Fly(tugPos, 0f, 1f, rockRb, gRoot, gRoot.GetPointVelocity(tugPos) + right * push.x + up * push.y + u * push.z, Quaternion.LookRotation(-u, up));
        }
        lastStage = brain.Stage;
        return MakeGoal(cmd.Move, v, fleet, gShip, gRoot, tugPos, zonePos, u, up, post, staging, rockRb, rockR, latched, rockAt, here);
    }

    /// <summary>Why the grinder can't take rock now, as the end of "Grinder 1 ...", or null when it can.</summary>
    string WhyStopped(Ship ship)
    {
        Grinder g = ship.Grinder;
        if (!g.SwitchedOn) return "is switched off";
        if (!g.Powered) return "has no power";
        IMatterStore hold = ship.Storage;
        if (hold == null) return null;
        holdFull = FetchRules.HoldFull(holdFull, hold.Free, hold.Capacity);
        return holdFull ? "has a full hold" : null;
    }

    /// <summary>Takes a few samples of the rock's front: how far it sticks out ahead of the nose, by rays from the grinder's side. All on the drawn poses, which the
    /// rock's voxels are read on too, so a moving pair measures true.</summary>
    void Measure(AsteroidBody rock, Transform zone, Vector3 drawnNose, float reach)
    {
        if (rock == null) return;
        Vector3 outward = zone.forward, right = zone.right, up = zone.up;
        float from = reach * 2f + 3f;
        for (int k = 0; k < RaysPerStep; k++)
        {
            feed.Next(out float x, out float y);
            var ray = new Ray(drawnNose + right * x + up * y - outward * from, outward);
            feed.Set(BodyRaycast.RaycastBody(rock, ray, from + 1.5f, out float d) ? from - d : float.NaN);
        }
    }

    /// <summary>A Tractor beam, or the tether of a ship other than this one, holds the rock.</summary>
    public static bool HeldByAnother(AsteroidBody rock, Ship self)
    {
        if (TractorGrip.Holds(rock)) return true;
        for (int i = 0; i < Ship.All.Count; i++)
        {
            Ship s = Ship.All[i];
            if (s != null && s != self && s.Tether != null && s.Tether.LatchedBody == rock) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ where to fly

    AutopilotGoal MakeGoal(FetchMove move, Ship v, FleetManager fleet, Ship gShip, Rigidbody gRoot, Vector3 tugPos, Vector3 zonePos, Vector3 u, Vector3 up,
        Vector3 post, Vector3 staging, Rigidbody rockRb, float rockR, bool latched, GalacticPosition rockAt, GalacticPosition here)
    {
        Rigidbody body = v.Body;
        switch (move)
        {
            case FetchMove.ToWaitSpot:
            {
                holding = false;
                // Near the face (just delivered): back straight out along the axis first, clear of the rock and the clamps.
                float retreatS = lastRockRadius * 2f + 35f;
                Vector3 off = tugPos - zonePos;
                float s = Vector3.Dot(off, u);
                float lateral = (off - u * s).magnitude;
                if (!retreating && !retreated && s > -5f && s < retreatS - 6f && lateral < 18f + lastRockRadius) retreating = true;
                else if (retreating && (s >= retreatS - 3f || lateral > 30f + lastRockRadius)) { retreating = false; retreated = true; }
                if (waitSide == 0) waitSide = gShip.transform.InverseTransformPoint(tugPos).x < 0f ? -1 : 1;
                Vector3 point = retreating ? (playerFirst ? zonePos + u * s + Aside(off - u * s, gShip) * (40f + lastRockRadius) : zonePos + u * retreatS) : gShip.transform.TransformPoint(FetchRules.WaitOffset(v.Record.Id, Mathf.Max(10f, gShip.Radius), waitSide).ToVector3());
                atWaitSpot = !retreating && (point - tugPos).sqrMagnitude < NearWaitSpot * NearWaitSpot;
                return Fly(point, retreating ? 5f : 0f, 1f, null, null, gRoot.GetPointVelocity(tugPos), atWaitSpot ? SunFace(v) : null);
            }
            case FetchMove.MakeWay:
            {
                holding = false; retreating = false; finalLeg = false;
                Vector3 off = tugPos - zonePos;
                float s = Vector3.Dot(off, u);
                float clear = FetchRules.LaneHalfWidth + v.Radius + rockR * 2f + 20f;
                float scale = body.mass / Mathf.Max(1f, body.mass + (latched && rockRb != null ? rockRb.mass : 0f));
                // Straight out sideways, facing as it is, so the asteroid at its nose doesn't swing across the player.
                return Fly(zonePos + u * Mathf.Max(s, stagingMetres * 0.5f) + Aside(off - u * s, gShip) * clear, legSpeed, scale, latched ? rockRb : null, gRoot, gRoot.GetPointVelocity(tugPos), body.rotation);
            }
            case FetchMove.Park:
            {
                if (rockRb == null) return HoldHere(body);
                holding = false; retreating = false;
                Vector3 away = tugPos - rockRb.worldCenterOfMass;
                Vector3 beside = rockRb.worldCenterOfMass + (away.sqrMagnitude > 1e-4f ? away.normalized : u) * (rockR + v.Radius + standOff);
                return Fly(beside, 2f, 1f, null, null, rockRb.linearVelocity, SunFace(v));
            }
            case FetchMove.ToRock:
            {
                holding = false; retreating = false;
                if (rockRb != null)
                {
                    if (approachGoal == null || approachBody != rockRb)
                    {
                        approachBody = rockRb;
                        approachGoal = AutopilotGoal.Approach(rockRb, standOff);
                        approachGoal.HasAim = true;
                    }
                    if (v.Tether != null) approachGoal.AimLocal = v.transform.InverseTransformPoint(v.Tether.EmitterPosition);
                    return approachGoal;
                }
                // Not a real body yet: fly to a point 100 m off its surface (inside the load radius); nearer than that, hold until it loads.
                Double3 away = here - rockAt;
                double len = away.Length;
                if (len - rockR - v.Radius <= 120.0) return HoldHere(body);
                GalacticPosition stand = len > 1e-3 ? rockAt + away * ((rockR + 100.0) / len) : rockAt;
                flyGoal.Point = stand; flyGoal.Velocity = Vector3.zero; flyGoal.SpeedCap = 0f; flyGoal.AccelScale = 1f; flyGoal.Ignore = null; flyGoal.Ignore2 = null; flyGoal.HasFacing = false;
                return flyGoal;
            }
            case FetchMove.Tow:
            {
                holding = false; retreated = false;
                if (!finalLeg && (tugPos - staging).sqrMagnitude < 144f) finalLeg = true;
                else if (finalLeg && (tugPos - post).magnitude > stagingMetres + 40f) finalLeg = false;
                bool final = finalLeg;
                float tug = body.mass, load = latched && rockRb != null ? rockRb.mass : 0f;
                float scale = tug / Mathf.Max(1f, tug + load);
                Vector3 drift = gRoot.GetPointVelocity(tugPos);
                {
                    // Behind the grinder's face (a tug that just undocked from its rear arm, or a rock on the far side): the line to the staging
                    // point runs through the grinder group, which the flight ignores as an obstacle. Swing out to the side first, clear of it.
                    float clear = Mathf.Max(25f, (gShip != null ? gShip.Radius * 2f : 10f) + 15f) + rockR;
                    Vector3 off = tugPos - zonePos;
                    float along = Vector3.Dot(off, u);
                    Vector3 side = off - u * along;
                    if (along < 2f)
                    {
                        finalLeg = false;
                        Vector3 dir = side.sqrMagnitude > 1f ? side.normalized : Vector3.Cross(u, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(u, Vector3.up).normalized : Vector3.right;
                        if (side.magnitude < clear * 0.9f) return Fly(zonePos + dir * clear + u * along, legSpeed, scale, latched ? rockRb : null, gRoot, drift); // out to the side
                        return Fly(zonePos + dir * clear + u * clear, legSpeed, scale, latched ? rockRb : null, gRoot, drift);              // then round to the front
                    }
                }
                // On the last leg the tug faces the grinder, so the rock at its nose is between them (the post assumes it).
                Quaternion? face = final ? Quaternion.LookRotation(-u, up) : (Quaternion?)null;
                return Fly(final ? post : staging, final ? finalSpeed : legSpeed, scale, latched ? rockRb : null, gRoot, drift, face);
            }
            case FetchMove.ReelIn:
            default:
                return HoldHere(body);
        }
    }

    static readonly List<BodyWeld> playerWelds = new List<BodyWeld>();

    /// <summary>How far out from the grinder's face the nearest body is that a ship holds in front of it (by its tether, Tractor beam or clamps); MaxValue when there is none.</summary>
    static float HeldInFront(Ship ship, Vector3 face, Vector3 u, bool was)
    {
        float nearest = float.MaxValue;
        void Look(AsteroidBody held)
        {
            Rigidbody rb = held != null ? held.GetComponentInParent<Rigidbody>() : null;
            if (rb == null) return;
            Vector3 off = rb.worldCenterOfMass - face;
            float ahead = Vector3.Dot(off, u), radius = (float)BodyResolution.RadiusOfMass(held.VisibleMass);
            if (ahead < nearest && FetchRules.InLane(ahead, (off - u * ahead).magnitude, radius, was)) nearest = ahead;
        }
        if (ship.Tether != null) Look(ship.Tether.LatchedBody);
        if (ship.Beam != null) Look(ship.Beam.HeldBody);
        if (ship.Clamps != null && ship.Clamps.HeldBodies > 0)
        {
            playerWelds.Clear();
            ship.Clamps.CollectWelds(playerWelds);
            foreach (BodyWeld w in playerWelds) if (w != null) Look(w.Body);
            playerWelds.Clear();
        }
        return nearest;
    }

    /// <summary>The way out to the side from in front of the grinder: the side this ship is on already, away from the player when it is in the middle.</summary>
    static Vector3 Aside(Vector3 side, Ship gShip)
    {
        Vector3 right = gShip.Grinder.HarvestZone.right;
        if (side.sqrMagnitude > 9f) return side.normalized;
        Ship player = Pilot.Ship;
        return player != null && Vector3.Dot(player.transform.position - gShip.Grinder.HarvestZone.position, right) > 0f ? -right : right;
    }

    AutopilotGoal Fly(Vector3 point, float speedCap, float accelScale, Rigidbody ignore, Rigidbody ignore2, Vector3 with, Quaternion? facing = null)
    {
        flyGoal.HasFacing = facing.HasValue;
        flyGoal.Facing = facing ?? Quaternion.identity;
        flyGoal.Point = WorldOrigin.ToGalactic(point);
        flyGoal.Velocity = with;
        flyGoal.SpeedCap = speedCap;
        flyGoal.AccelScale = accelScale;
        flyGoal.Ignore = ignore;
        flyGoal.Ignore2 = ignore2;
        return flyGoal;
    }

    /// <summary>Stay where it is (the point is taken when the hold starts).</summary>
    AutopilotGoal HoldHere(Rigidbody body)
    {
        if (!holding)
        {
            holding = true;
            holdGoal = AutopilotGoal.Hold(WorldOrigin.ToGalactic(body.worldCenterOfMass));
        }
        return holdGoal;
    }

    // ------------------------------------------------------------------ finding an asteroid

    /// <summary>Looks for the loose asteroid nearest the grinder that this tug can tow (within 2 km of the grinder) and remembers the pick.</summary>
    void Search(GalacticPosition grinderAt, float limit, Ship tug)
    {
        searched = true;
        sources.Clear();
        candidates.Clear();
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer != null)
        {
            streamer.RocksNear(grinderAt, FetchRules.SearchMetres, found);
            bool anyBanned = banned.Count > 0;
            for (int i = 0; i < found.Count; i++)
            {
                StreamRock r = found[i];
                bool held = r.Body != null && (BodyWeld.IsHeld(r.Body) || HeldByAnother(r.Body, tug));
                candidates.Add(new RockCandidate
                {
                    Key = sources.Count, Kind = r.Piece ? RockKind.Piece : RockKind.Asteroid,
                    Gap = Mathf.Max(0f, (float)(r.Position - grinderAt).Length - r.Radius), Mass = r.Mass,
                    Held = held || ClaimedByOther(this, r.Id) || Harvested(r.Id),
                    Banned = anyBanned && banned.TryGetValue(r.Id, out float until) && Time.time < until,
                });
                sources.Add(r);
            }
            found.Clear(); // only scratch: don't keep unloaded bodies (and their data) alive until the next search
        }
        pickedIndex = FetchRules.Pick(candidates, limit);
        pickFound = pickedIndex >= 0;
        if (pickFound) pickName = candidates[pickedIndex].Kind == RockKind.Piece ? "piece" : "asteroid";
        else noneWhy = FetchRules.Why(candidates, limit);
    }

    /// <summary>A rock from the last search that another ship has gone for, or taken hold of, since.</summary>
    bool Taken(in StreamRock rock, Ship tug) =>
        ClaimedByOther(this, rock.Id) || Harvested(rock.Id) || rock.Body != null && (BodyWeld.IsHeld(rock.Body) || HeldByAnother(rock.Body, tug));

    /// <summary>The brain took the pick: the target becomes that rock.</summary>
    void AcceptPick()
    {
        if (pickedIndex < 0 || pickedIndex >= sources.Count) { pickFound = false; return; }
        hasRock = true;
        rockId = sources[pickedIndex].Id;
        rockName = pickName;
        pickFound = false; searched = false; pickedIndex = -1;
        approachGoal = null; approachBody = null;
        finalLeg = false;
    }
}
