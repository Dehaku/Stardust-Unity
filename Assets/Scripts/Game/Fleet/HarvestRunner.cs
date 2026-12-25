using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the Harvest Nearest Asteroids order for one fleet vessel: it gives HarvestBrain (Stardust.Core, where the rules and the tests are)
/// what the vessel sees, flies the vessel by what the brain asks (Ship.HarvestGoal), and does the one-off acts (transfer the cargo,
/// sell it, launch a drone). It holds no Unity world position across frames: the asteroid is a BodyId (or a chip) looked up afresh, the
/// holding point is galactic, and the goals it makes are galactic points or bodies, so a floating-origin shift changes nothing. While the
/// order is Harvest and the vessel is live it is also an extra focus of the asteroid streamer, so asteroids near it load.
/// Nothing here is saved: a vessel loaded mid-harvest looks at its cargo and its surroundings and carries on from there.
/// </summary>
[RequireComponent(typeof(Ship))]
public class HarvestRunner : MonoBehaviour, IStreamTarget
{
    [Tooltip("Seconds between looks for the nearest asteroid while there is no target.")]
    [SerializeField, Range(0.2f, 5f)] float searchEvery = 1f;
    [Tooltip("Seconds an asteroid it gave up on is left alone.")]
    [SerializeField, Range(10f, 600f)] float banSeconds = 120f;
    [Tooltip("Metres from the unload vessel's centre within which cargo is handed over, added to both ships' radii.")]
    [SerializeField, Min(5f)] float transferRange = 20f;
    [Tooltip("A Trade station takes the cargo within this share of its dock radius.")]
    [SerializeField, Range(0.2f, 1f)] float stationRange = 0.7f;

    readonly HarvestBrain brain = new HarvestBrain();
    readonly List<StreamRock> found = new List<StreamRock>();
    readonly List<RockCandidate> candidates = new List<RockCandidate>();
    readonly List<(StreamRock rock, ChipBody chip)> sources = new List<(StreamRock, ChipBody)>();
    /// <summary>Asteroids (and chips) it gave up on, each left alone until its time (banSeconds after). Moons and planets are never picked.</summary>
    readonly Dictionary<BodyId, float> banned = new Dictionary<BodyId, float>();
    readonly Dictionary<ChipBody, float> bannedChips = new Dictionary<ChipBody, float>();
    readonly List<BodyId> pruneRocks = new List<BodyId>();
    readonly List<ChipBody> pruneChips = new List<ChipBody>();
    readonly List<ShipPart> readyBays = new List<ShipPart>();

    Ship vessel;
    DrillWork drill;
    ShipAssembly assembly;
    int orderRevision = -1;
    float nextSearch;
    bool searched, foundOne;
    int pickedIndex = -1;

    // The chosen target: a streamed rock (by id) or a chip. Never a Unity position.
    bool hasRock, hasChip;
    BodyId rockId;
    ChipBody chip;
    string targetName = "asteroid";
    bool lastSearchEmpty;

    // What the brain last asked for, and the goal that makes it.
    AutopilotGoal holdGoal;
    GalacticPosition holdPoint;
    bool holding;
    UnloadTarget lastUnload;

    public string Status { get; private set; }
    public HarvestStage Stage => brain.Stage;

    void Awake()
    {
        vessel = GetComponent<Ship>();
        drill = GetComponent<DrillWork>();
        assembly = GetComponent<ShipAssembly>();
        vessel.HarvestGoal = Goal;
    }

    /// <summary>Every harvesting vessel's runner, for VoxelLod (its target rock is meshed exactly near the drill).</summary>
    public static readonly List<HarvestRunner> All = new List<HarvestRunner>();

    void OnEnable() { AsteroidStreamer.AddTarget(this); All.Add(this); }
    void OnDisable() { AsteroidStreamer.RemoveTarget(this); All.Remove(this); }

    /// <summary>The ship is flying itself on the Harvest order right now (ShipDamage uses it: such ships take no collision damage).</summary>
    public bool IsHarvesting => Harvesting;

    bool Harvesting => vessel != null && vessel.Record != null && isActiveAndEnabled && !vessel.Carried && vessel.Autonomous
                       && vessel.Record.Order.Kind == OrderKind.HarvestNearestAsteroids;

    /// <summary>Only the rock it is going for loads (not everything round the vessel).</summary>
    public bool TryGetStreamTarget(out BodyId id)
    {
        id = rockId;
        return hasRock && Harvesting;
    }

    /// <summary>The loaded rock it is going for, and where the vessel is: VoxelLod meshes that rock exactly near it (and no other).</summary>
    public bool TryGetDetail(out AsteroidBody rock, out Vector3 near)
    {
        rock = null; near = default;
        if (!hasRock || !Harvesting || AsteroidStreamer.Active == null || !AsteroidStreamer.Active.TryGetRock(rockId, out StreamRock r) || r.Body == null) return false;
        rock = r.Body;
        near = vessel.Body.worldCenterOfMass;
        return true;
    }

    // ------------------------------------------------------------------ the goal, once a physics step

    AutopilotGoal Goal(Ship v)
    {
        VesselRecord record = v.Record;
        if (record.Order.Revision != orderRevision)
        {
            orderRevision = record.Order.Revision;
            brain.Reset();
            ClearTarget();
            banned.Clear();
            bannedChips.Clear();
            holding = false;
        }


        float dt = Time.fixedDeltaTime;
        GalacticPosition here = WorldOrigin.ToGalactic(v.Body.worldCenterOfMass);
        IMatterStore cargo = v.Hold; // the ship's network of bays
        UnloadTarget unload = record.Order.Unload;

        var input = new HarvestInput
        {
            Dt = dt,
            HasDrill = drill != null && drill.DrillCount > 0,
            CargoUsed = cargo.Used, CargoCapacity = cargo.Capacity, CargoFull = cargo.IsFull,
            Unload = unload.Kind,
        };
        if (drill != null) { input.Touching = drill.Touching; input.DrillTookMass = drill.Working; input.Stall = drill.Stall; }

        // Looking for an asteroid; on the way to one, looking again now and then for a nearer one.
        if (brain.Stage == HarvestStage.Seeking || brain.Stage == HarvestStage.Approaching)
        {
            if (Time.time >= nextSearch)
            {
                Search(here, cargo.Free);
                nextSearch = Time.time + (brain.Stage == HarvestStage.Seeking ? searchEvery : searchEvery * 3f);
            }
            input.CandidateFound = foundOne;
            input.CandidateKey = 1;
            input.CandidateName = targetNameOfPick;
            input.CandidateGap = pickedGap;
            input.CandidateIsTarget = foundOne && pickedIndex >= 0 && pickedIndex < sources.Count && IsTarget(sources[pickedIndex]);
        }

        // The chosen asteroid.
        ResolveTarget(here, out Vector3 targetCentre, out Rigidbody targetBody, out float gap, out bool valid);
        input.TargetValid = valid;
        input.TargetName = targetName;
        input.TargetGap = gap;
        if (brain.Stage == HarvestStage.Repositioning) input.RepositionDone = !hasSide || targetBody == null || (SidePoint(targetBody) - v.Body.worldCenterOfMass).magnitude < SideArrive;

        // The unload target.
        float range = transferRange;
        GalacticPosition unloadAt = here;
        if (unload.Kind == UnloadKind.Vessel)
        {
            int unloadShip = v.Fleet.Roster.Resolve(unload.VesselId); // Me is whichever ship the player flies now
            bool exists = v.Fleet.Roster.Find(unloadShip) != null;
            input.UnloadExists = exists && unloadShip != record.Id;
            input.UnloadName = v.Fleet.NameOf(unload.VesselId);
            if (input.UnloadExists)
            {
                FleetTarget t = v.Fleet.Sample(unload.VesselId, v.Body.worldCenterOfMass);
                unloadAt = here + new Double3(t.ToTarget.x, t.ToTarget.y, t.ToTarget.z);
                range = transferRange + v.Radius + t.Radius;
                input.UnloadGap = t.ToTarget.magnitude;
                IMatterStore hold = v.Fleet.Cargo(unload.VesselId);
                input.UnloadHasRoom = hold != null && !hold.IsFull;
            }
        }
        else if (unload.Kind == UnloadKind.Station)
        {
            Station station = FindStation(unload.StationName);
            input.UnloadExists = station != null;
            input.UnloadName = unload.StationName;
            input.UnloadHasRoom = true;
            if (station != null)
            {
                unloadAt = WorldOrigin.ToGalactic(station.MarkerPosition);
                range = station.DockRadius * stationRange;
                input.UnloadGap = (float)(unloadAt - here).Length;
            }
        }
        else if (unload.Kind == UnloadKind.Engine)
        {
            input.UnloadExists = TransportTargets.EngineAt(out GalacticPosition site); // galactic data: the site needn't be loaded
            input.UnloadName = "the " + EngineDropOff.SiteName;
            input.UnloadHasRoom = input.UnloadExists && EngineDropOff.TakesAny(EngineRunner.Project, cargo);
            if (input.UnloadExists)
            {
                unloadAt = site;
                EngineSite loaded = EngineRunner.Active.Site;
                range = (loaded != null ? loaded.DockRadius : EngineDockRadius) * stationRange;
                input.UnloadGap = (float)(unloadAt - here).Length;
            }
        }
        input.UnloadRange = range;

        // The Transport bay.
        bool anyBay = TransportBays.Collect(assembly.Design, TransportBays.ReadyAt(record.Id), readyBays);
        input.HasTransportBay = anyBay && unload.Kind != UnloadKind.None && (unload.Kind != UnloadKind.Engine || !input.UnloadExists || input.UnloadHasRoom); // no drone goes to and fro with what the site won't take
        if (input.HasTransportBay) input.TransportAt = TransportPlanner.Threshold(record.Order.TransportAbove, TransportPlanner.TotalLoad(assembly.Design.Parts));
        if (input.HasTransportBay && input.UnloadExists)
        {
            ShipPower power = v.GetComponent<ShipPower>();
            input.StoredKJ = power != null ? power.Stored : 0f;
            double metres = (unloadAt - here).Length;
            // A launch carries up to the ready bays' load; a smaller load pays its share of a full launch (TransportRules.LoadShare).
            float load = readyBays.Count > 0 ? TransportBays.Load(readyBays, out _) : 0f;
            float share = TransportRules.LoadShare(Mathf.Min(cargo.Used, load), load);
            input.LaunchCostKJ = TransportRules.CostKJ(metres) * share;
            input.Launch = TransportRules.Decide(metres, input.StoredKJ, power != null ? power.Capacity : 0f, readyBays.Count > 0, share);
        }
        waitsForCharge = WaitForCharge(ref input, v);

        HarvestCommand cmd = brain.Step(input);
        Status = cmd.Status;
        v.HarvestStatus = cmd.Status;

        if (cmd.AbandonTarget && (hasRock || hasChip)) Ban();
        if (cmd.TakeCandidate && input.CandidateFound) AcceptPick();
        if (cmd.NewSide) PickSide(targetBody);
        else if (cmd.WantCandidate && !searched && brain.Stage == HarvestStage.Seeking) { Status = v.HarvestStatus = "Looking for an asteroid"; }
        if (brain.Stage == HarvestStage.Approaching && foundOne && input.CandidateIsTarget) foundOne = false; // the pick is the target already: nothing to switch to

        switch (cmd.Act)
        {
            case HarvestAct.Transfer when unload.Kind == UnloadKind.Engine:
            {
                EngineDrop drop = EngineDropOff.Deliver(EngineRunner.Project, cargo);
                if (drop.Credits > 0 && Player.Active != null) Player.Active.State.AddCredits(drop.Credits);
                if (drop.ContractFilled && Player.Active != null) Player.Active.Say($"Council contract filled by {record.Name}");
                if (drop.Taken > 0.01) Debug.Log($"[Stardust] {record.Name} {EngineDropOff.Describe(drop)} at the {EngineDropOff.SiteName}.");
                v.Fleet.MarkDirty();
                break;
            }
            case HarvestAct.Transfer:
            {
                IMatterStore hold = v.Fleet.Cargo(unload.VesselId);
                if (hold != null) CargoTransfer.MoveAll(cargo, hold);
                v.Fleet.MarkDirty();
                break;
            }
            case HarvestAct.Sell:
            {
                Player p = Player.Active;
                float rate = Economy.StationBuyRate;
                TradeStation ts = TradeStation.Named(unload.StationName);
                if (ts != null) rate = ts.BuyRate;
                if (p != null)
                {
                    // The station pays only what its credit pool holds: what it can't pay for stays in the hold, and the vessel tries again as the pool refills.
                    StationTrade ledger = ts != null ? ts.LedgerFor(p.State) : null;
                    bool worthTrying = ledger == null || ledger.Credits >= Mathf.Min(TradeRules.MinFleetSale, PlayerState.QuoteSellAll(cargo, rate));
                    SaleReceipt r = worthTrying ? CargoSale.SellAll(cargo, p.State, rate, ledger) : null;
                    if (r != null && r.TotalCredits > 0) Debug.Log($"[Stardust] {record.Name} sold {r.TotalMass:0.#} Mass at {unload.StationName} for {r.TotalCredits} credits.{(r.PoolShort ? " The station is out of credits: the rest stays in the hold." : "")}");
                }
                v.Fleet.MarkDirty();
                break;
            }
            case HarvestAct.Launch:
                if (readyBays.Count > 0 && TransportDrones.Active != null)
                {
                    ShipPower power = v.GetComponent<ShipPower>();
                    if (power == null || power.TrySpend(input.LaunchCostKJ))
                    {
                        TransportDrones.Active.Launch(record.Id, WorldOrigin.ToGalactic(v.Body.worldCenterOfMass), cargo, unload, TransportBays.Load(readyBays, out int bayTier), bayTier);
                        TransportBays.StartCooldown(readyBays, TransportBays.ReadyAt(record.Id));
                        v.Fleet.MarkDirty();
                    }
                }
                break;
        }

        return MakeGoal(cmd, here, unload, unloadAt, range, targetBody, targetCentre, valid);
    }

    string targetNameOfPick = "asteroid";
    float pickedGap;
    const double StandOff = 100.0;

    bool IsTarget((StreamRock rock, ChipBody chip) s) => s.chip != null ? hasChip && s.chip == chip : hasRock && s.rock.Id.Equals(rockId);

    AutopilotGoal MakeGoal(in HarvestCommand cmd, GalacticPosition here, UnloadTarget unload, GalacticPosition unloadAt, float range, Rigidbody targetBody, Vector3 targetCentre, bool valid)
    {
        switch (cmd.Move)
        {
            case HarvestMove.ToAsteroid:
            case HarvestMove.PressAsteroid:
                holding = false;
                if (!valid) break;
                if (targetBody != null)
                {
                    AutopilotGoal approach = AutopilotGoal.Approach(targetBody, 0f);
                    if (drill != null && drill.TryGetAim(out Vector3 aim)) { approach.HasAim = true; approach.AimLocal = aim; }
                    return holdGoalFor(approach, targetBody);
                }
                {
                    // Not a real body yet: fly to a point 100 m off its surface, which is inside the load radius. Already nearer than that
                    // (it was a body a moment ago, or it is loading): hold here until it is one, rather than backing away from it.
                    ResolveFar(here, out GalacticPosition at, out float radius);
                    Double3 away = here - at;
                    double len = away.Length;
                    if (len - radius - vessel.Radius <= StandOff + 20.0) break;
                    GalacticPosition stand = len > 1e-3 ? at + away * ((radius + StandOff) / len) : at;
                    return AutopilotGoal.FlyTo(stand);
                }
            case HarvestMove.Reposition:
                holding = false;
                if (!valid || targetBody == null || !hasSide) break;
                sideGoal.Point = WorldOrigin.ToGalactic(SidePoint(targetBody)); // re-read every step: the rock drifts and turns
                return sideGoal;
            case HarvestMove.ToUnloadTarget:
                holding = false;
                if (unload.Kind == UnloadKind.Vessel) return followGoal(unload.VesselId);
                if (unload.Kind == UnloadKind.Station) return AutopilotGoal.FlyTo(unloadAt);
                if (unload.Kind == UnloadKind.Engine && EngineRunner.Active != null && EngineRunner.Active.PlanetKnown) return AutopilotGoal.FlyTo(AboveEngine(unloadAt));
                break;
        }
        // Hold where it is (the point is taken when the hold starts).
        if (!holding)
        {
            holding = true;
            holdPoint = WorldOrigin.ToGalactic(vessel.Body.worldCenterOfMass);
            holdGoal = AutopilotGoal.Hold(holdPoint);
        }
        // Holding until it can pay for a drone: its solar generators turned to the star. A docked ship doesn't turn.
        Quaternion facing = Quaternion.identity;
        holdGoal.HasFacing = waitsForCharge && vessel.Power != null && !(DockGroups.Active != null && DockGroups.Active.IsDocked(vessel.Record.Id))
                             && vessel.Power.SunFacing(vessel.Body.rotation, out facing, out _);
        holdGoal.Facing = facing;
        return holdGoal;
    }

    // ------------------------------------------------------------------ waiting for the charge a drone's launch takes

    readonly RechargeWatch recharge = new RechargeWatch();
    bool waitsForCharge, noCharge;

    /// <summary>
    /// The vessel waits for charge to launch a drone. When that charge isn't coming (no working generator, a shadow, too dim, or it uses all it makes) it
    /// flies its cargo there itself instead of waiting for ever, until a launch can be paid for again.
    /// </summary>
    bool WaitForCharge(ref HarvestInput input, Ship v)
    {
        ShipPower power = v.Power;
        if (input.Launch != LaunchDecision.WaitForCharge || !input.HasTransportBay || power == null || !(power.Capacity > 0f))
        {
            recharge.Reset();
            if (input.Launch == LaunchDecision.Launch) noCharge = false;
            return false;
        }
        if (brain.Stage == HarvestStage.Unloading && !noCharge)
        {
            power.SunFacing(v.Body.rotation, out _, out float sunKW);
            float otherKW = power.SunlessGeneration;
            noCharge = recharge.Step(Time.fixedDeltaTime, power.Fraction, input.LaunchCostKJ / power.Capacity, power.Capacity, power.HasWorkingPanel || otherKW > 0f,
                sunKW + otherKW, power.Shaded, true) != SunCharge.Gaining;
        }
        else recharge.Reset();
        if (noCharge) input.Launch = LaunchDecision.FlyInstead;
        return !noCharge && brain.Stage == HarvestStage.Unloading;
    }

    // ------------------------------------------------------------------ a fresh spot on the same rock

    /// <summary>How far round the rock each fresh spot is from the last, in degrees.</summary>
    const float SideTurn = 60f;
    /// <summary>Metres clear of the rock's surface the vessel moves round at, and how near the spot counts as there.</summary>
    const float SideClearance = 3f, SideArrive = 2.5f;

    readonly AutopilotGoal sideGoal = AutopilotGoal.FlyTo(GalacticPosition.Zero);
    bool hasSide;
    Vector3 sideLocal; // the direction from the rock's centre, in the rock's own frame (so it turns with the rock and needs nothing on a shift)
    float rockRadius;

    /// <summary>A side of the rock SideTurn degrees round from where the vessel is now, about a random axis across that direction.</summary>
    void PickSide(Rigidbody rock)
    {
        hasSide = false;
        if (rock == null) return;
        Vector3 from = vessel.Body.worldCenterOfMass - rock.worldCenterOfMass;
        if (from.sqrMagnitude < 1e-6f) from = rock.rotation * Vector3.up;
        Vector3 across = Vector3.Cross(from, Random.onUnitSphere);
        if (across.sqrMagnitude < 1e-6f) across = Vector3.Cross(from, Vector3.right);
        Vector3 to = Quaternion.AngleAxis(SideTurn, across.normalized) * from.normalized;
        sideLocal = Quaternion.Inverse(rock.rotation) * to;
        hasSide = true;
    }

    /// <summary>Where the fresh side is now, in Unity space (only used within this step).</summary>
    Vector3 SidePoint(Rigidbody rock) => rock.worldCenterOfMass + rock.rotation * sideLocal * (rockRadius + vessel.Radius + SideClearance);

    Rigidbody lastApproachBody;
    AutopilotGoal lastApproach;
    AutopilotGoal holdGoalFor(AutopilotGoal fresh, Rigidbody body)
    {
        if (lastApproach != null && lastApproachBody == body) return lastApproach;
        lastApproachBody = body;
        return lastApproach = fresh;
    }

    int lastFollowId = int.MinValue;
    AutopilotGoal lastFollow;
    AutopilotGoal followGoal(int id)
    {
        if (lastFollow != null && lastFollowId == id) return lastFollow;
        lastFollowId = id;
        return lastFollow = AutopilotGoal.Follow(id, 8f, 16f);
    }

    // ------------------------------------------------------------------ finding and keeping a target

    /// <summary>The Celestial Engine's dock radius while its site isn't loaded (EngineSite's own when it is).</summary>
    const float EngineDockRadius = 300f;
    /// <summary>How far above the site's deck, and to one side of its middle, a vessel unloads: off the ground, and out of the way of what falls into the grinder.</summary>
    const double EngineHover = 105.0;

    static GalacticPosition AboveEngine(GalacticPosition site)
    {
        Double3 up = EngineRules.SiteUp(EngineRunner.Active.Planet);
        // Any direction square to up: from the axis up leans on least.
        Double3 side = System.Math.Abs(up.X) < 0.7 ? new Double3(0, up.Z, -up.Y) : new Double3(-up.Z, 0, up.X);
        return site + up * EngineHover + side.Normalized * EngineHover;
    }

    static Station FindStation(string name)
    {
        foreach (Station s in Station.All) if (s != null && s.Kind == StationKind.Trade && s.StationName == name) return s;
        return null;
    }

    void ClearTarget() { hasSide = false; hasRock = hasChip = false; chip = null; foundOne = false; searched = false; pickedIndex = -1; lastApproach = null; lastApproachBody = null; }

    void Ban()
    {
        if (hasRock) banned[rockId] = Time.time + banSeconds;
        else if (chip != null) bannedChips[chip] = Time.time + banSeconds;
        ClearTarget();
    }

    /// <summary>Drops bans that have run out (and chips that are gone) so the lists don't grow for ever.</summary>
    void PruneBans()
    {
        float now = Time.time;
        if (banned.Count > 0)
        {
            pruneRocks.Clear();
            foreach (var kv in banned) if (now >= kv.Value) pruneRocks.Add(kv.Key);
            for (int i = 0; i < pruneRocks.Count; i++) banned.Remove(pruneRocks[i]);
        }
        if (bannedChips.Count > 0)
        {
            pruneChips.Clear();
            foreach (var kv in bannedChips) if (kv.Key == null || now >= kv.Value) pruneChips.Add(kv.Key);
            for (int i = 0; i < pruneChips.Count; i++) bannedChips.Remove(pruneChips[i]);
        }
    }

    /// <summary>Looks for the nearest valid asteroid (or chip) within 2 km of the vessel and remembers the pick.</summary>
    void Search(GalacticPosition here, float freeCapacity)
    {
        searched = true;
        sources.Clear();
        candidates.Clear();
        PruneBans();
        bool anyBanned = banned.Count > 0, anyBannedChips = bannedChips.Count > 0;
        float now = Time.time;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        float radius = vessel.Radius;
        if (streamer != null)
        {
            streamer.RocksNear(here, AsteroidPicker.SearchMetres + radius, found);
            foreach (StreamRock r in found)
            {
                bool held = FetchRunner.Claims(r.Id) || (r.Body != null && (BodyWeld.IsHeld(r.Body) || FetchRunner.HeldByAnother(r.Body, vessel)));
                candidates.Add(new RockCandidate
                {
                    Key = sources.Count, Kind = r.Piece ? RockKind.Piece : RockKind.Asteroid,
                    Gap = Mathf.Max(0f, (float)((r.Position - here).Length - r.Radius - radius)), Mass = r.Mass, Held = held,
                    Banned = anyBanned && banned.TryGetValue(r.Id, out float until) && now < until,
                });
                sources.Add((r, null));
            }
            found.Clear(); // only scratch: don't keep unloaded bodies (and their data) alive until the next search
        }
        foreach (ChipBody c in ChipBody.All)
        {
            if (c == null || c.Collected) continue;
            GalacticPosition at = WorldOrigin.ToGalactic(c.transform.position);
            candidates.Add(new RockCandidate
            {
                Key = sources.Count, Kind = RockKind.Chip, Gap = Mathf.Max(0f, (float)((at - here).Length - radius)), Mass = c.Mass,
                Banned = anyBannedChips && bannedChips.TryGetValue(c, out float until) && now < until,
            });
            sources.Add((default, c));
        }
        pickedIndex = AsteroidPicker.Pick(candidates, freeCapacity);
        foundOne = pickedIndex >= 0;
        pickedGap = foundOne ? candidates[pickedIndex].Gap : 0f;
        if (foundOne)
        {
            targetNameOfPick = candidates[pickedIndex].Kind == RockKind.Chip ? "chip" : candidates[pickedIndex].Kind == RockKind.Piece ? "piece" : "asteroid";
        }
    }

    /// <summary>The brain took the pick: the target becomes that rock or chip.</summary>
    void AcceptPick()
    {
        if (pickedIndex < 0 || pickedIndex >= sources.Count) return;
        var (rock, c) = sources[pickedIndex];
        hasRock = c == null; hasChip = c != null;
        rockId = rock.Id; chip = c;
        targetName = targetNameOfPick;
        foundOne = false; searched = false; pickedIndex = -1;
        lastApproach = null; lastApproachBody = null;
    }

    /// <summary>Where the chosen target is now: its body when it is a real one, how far, and whether it is still a valid thing to harvest.</summary>
    void ResolveTarget(GalacticPosition here, out Vector3 centre, out Rigidbody body, out float gap, out bool valid)
    {
        centre = default; body = null; gap = 0f; valid = false;
        if (hasChip)
        {
            if (chip == null || chip.Collected) { hasChip = false; return; }
            valid = true; body = chip.Body; centre = chip.transform.position; rockRadius = 0.5f;
            gap = Mathf.Max(0f, (centre - vessel.Body.worldCenterOfMass).magnitude - vessel.Radius);
            return;
        }
        if (!hasRock) return;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || !streamer.TryGetRock(rockId, out StreamRock r)) { hasRock = false; return; }
        rockRadius = r.Radius;
        if (r.Body != null)
        {
            if (BodyWeld.IsHeld(r.Body) || FetchRunner.HeldByAnother(r.Body, vessel)) return; // the player, or a tug, has it
            if (r.Mass >= 0f && r.Mass < AsteroidPicker.UsedUpMass) return;               // used up
            body = r.Body.GetComponentInParent<Rigidbody>() ?? r.Body.GetComponent<Rigidbody>();
        }
        valid = true;
        centre = r.Body != null ? r.Body.transform.position : Vector3.zero;
        gap = Mathf.Max(0f, (float)((r.Position - here).Length - r.Radius - vessel.Radius));
    }

    void ResolveFar(GalacticPosition here, out GalacticPosition at, out float radius)
    {
        at = here; radius = 0f;
        if (hasRock && AsteroidStreamer.Active != null && AsteroidStreamer.Active.TryGetRock(rockId, out StreamRock r)) { at = r.Position; radius = r.Radius; }
        else if (hasChip && chip != null) at = WorldOrigin.ToGalactic(chip.transform.position);
    }
}
