using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the Harvest Nearest Asteroids order for one fleet vessel: it gives HarvestBrain (Stardust.Core, where the rules and the tests are)
/// what the vessel sees, flies the vessel by what the brain asks (FleetVessel.HarvestGoal), and does the one-off acts (transfer the cargo,
/// sell it, launch a drone). It holds no Unity world position across frames: the asteroid is a BodyId (or a chip) looked up afresh, the
/// holding point is galactic, and the goals it makes are galactic points or bodies, so a floating-origin shift changes nothing. While the
/// order is Harvest and the vessel is live it is also an extra focus of the asteroid streamer, so asteroids near it load.
/// Nothing here is saved: a vessel loaded mid-harvest looks at its cargo and its surroundings and carries on from there.
/// </summary>
[RequireComponent(typeof(FleetVessel))]
public class HarvestRunner : MonoBehaviour, IStreamFocus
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
    readonly Dictionary<string, float> banned = new Dictionary<string, float>();
    readonly Dictionary<int, float> bayReadyAt = new Dictionary<int, float>();

    FleetVessel vessel;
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
        vessel = GetComponent<FleetVessel>();
        drill = GetComponent<DrillWork>();
        assembly = GetComponent<ShipAssembly>();
        vessel.HarvestGoal = Goal;
    }

    void OnEnable() => AsteroidStreamer.AddFocus(this);
    void OnDisable() => AsteroidStreamer.RemoveFocus(this);

    public bool TryGetStreamFocus(out GalacticPosition at)
    {
        at = GalacticPosition.Zero;
        if (vessel == null || vessel.Record == null || !isActiveAndEnabled || vessel.Carried) return false;
        if (vessel.Record.Order.Kind != OrderKind.HarvestNearestAsteroids) return false;
        at = WorldOrigin.ToGalactic(vessel.Body.position);
        return true;
    }

    // ------------------------------------------------------------------ the goal, once a physics step

    AutopilotGoal Goal(FleetVessel v)
    {
        VesselRecord record = v.Record;
        if (record.Order.Revision != orderRevision)
        {
            orderRevision = record.Order.Revision;
            brain.Reset();
            ClearTarget();
            banned.Clear();
            holding = false;
        }
        if (drill != null && drill.Sink == null) drill.Sink = record.Cargo;

        float dt = Time.fixedDeltaTime;
        GalacticPosition here = WorldOrigin.ToGalactic(v.Body.worldCenterOfMass);
        ShipStorage cargo = record.Cargo;
        UnloadTarget unload = record.Order.Unload;

        var input = new HarvestInput
        {
            Dt = dt,
            HasDrill = drill != null && drill.DrillCount > 0,
            CargoUsed = cargo.Used, CargoCapacity = cargo.Capacity, CargoFull = cargo.IsFull,
            Unload = unload.Kind,
        };
        if (drill != null) { input.Touching = drill.Touching; input.DrillTookMass = drill.Working; }

        // Looking for an asteroid.
        if (brain.Stage == HarvestStage.Seeking)
        {
            if (Time.time >= nextSearch) { Search(here, cargo.Free); nextSearch = Time.time + searchEvery; }
            input.CandidateFound = foundOne;
            input.CandidateKey = 1;
            input.CandidateName = targetNameOfPick;
        }

        // The chosen asteroid.
        ResolveTarget(here, out Vector3 targetCentre, out Rigidbody targetBody, out float gap, out bool valid);
        input.TargetValid = valid;
        input.TargetName = targetName;
        input.TargetGap = gap;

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
                ShipStorage hold = v.Fleet.Cargo(unload.VesselId);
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
        input.UnloadRange = range;

        // The Transport bay.
        ShipPart bay = ReadyBay(out bool anyBay);
        input.HasTransportBay = anyBay && unload.Kind != UnloadKind.None;
        if (input.HasTransportBay && input.UnloadExists)
        {
            ShipPower power = v.GetComponent<ShipPower>();
            input.StoredKJ = power != null ? power.Stored : 0f;
            double metres = (unloadAt - here).Length;
            input.LaunchCostKJ = TransportRules.CostKJ(metres);
            input.Launch = TransportRules.Decide(metres, input.StoredKJ, power != null ? power.Capacity : 0f, bay != null);
        }

        HarvestCommand cmd = brain.Step(input);
        Status = cmd.Status;
        v.HarvestStatus = cmd.Status;

        if (cmd.AbandonTarget && (hasRock || hasChip)) Ban();
        if (cmd.WantCandidate && input.CandidateFound && (brain.Stage == HarvestStage.Approaching)) AcceptPick();
        else if (cmd.WantCandidate && !searched) { Status = v.HarvestStatus = "Looking for an asteroid"; }

        switch (cmd.Act)
        {
            case HarvestAct.Transfer:
            {
                ShipStorage hold = v.Fleet.Cargo(unload.VesselId);
                if (hold != null) CargoTransfer.MoveAll(cargo, hold);
                v.Fleet.MarkDirty();
                break;
            }
            case HarvestAct.Sell:
            {
                PlayerShip p = PlayerShip.Active;
                float rate = Economy.StationBuyRate;
                foreach (Station s in Station.All) if (s is TradeStation ts && ts.StationName == unload.StationName) rate = ts.BuyRate;
                if (p != null)
                {
                    SaleReceipt r = CargoSale.SellAll(cargo, p.State, rate);
                    if (r.TotalCredits > 0) Debug.Log($"[Stardust] {record.Name} sold {r.TotalMass:0.#} Mass at {unload.StationName} for {r.TotalCredits} credits.");
                }
                v.Fleet.MarkDirty();
                break;
            }
            case HarvestAct.Launch:
                if (bay != null && TransportDrones.Active != null)
                {
                    ShipPower power = v.GetComponent<ShipPower>();
                    if (power == null || power.TrySpend(input.LaunchCostKJ))
                    {
                        TransportDrones.Active.Launch(record.Id, WorldOrigin.ToGalactic(v.Body.worldCenterOfMass), cargo, unload, TransportRules.LoadOf(bay), bay.Tier);
                        bayReadyAt[bay.Id] = Time.time + TransportRules.CooldownSeconds;
                        v.Fleet.MarkDirty();
                    }
                }
                break;
        }

        return MakeGoal(cmd, here, unload, unloadAt, range, targetBody, targetCentre, valid);
    }

    string targetNameOfPick = "asteroid";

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
                    // Not a real body yet: fly to a point 100 m off its surface, which is inside the load radius.
                    ResolveFar(here, out GalacticPosition at, out float radius);
                    Double3 away = here - at;
                    double len = away.Length;
                    GalacticPosition stand = len > 1e-3 ? at + away * ((radius + 100.0) / len) : at;
                    return AutopilotGoal.FlyTo(stand);
                }
            case HarvestMove.ToUnloadTarget:
                holding = false;
                if (unload.Kind == UnloadKind.Vessel) return followGoal(unload.VesselId);
                if (unload.Kind == UnloadKind.Station) return AutopilotGoal.FlyTo(unloadAt);
                break;
        }
        // Hold where it is (the point is taken when the hold starts).
        if (!holding)
        {
            holding = true;
            holdPoint = WorldOrigin.ToGalactic(vessel.Body.worldCenterOfMass);
            holdGoal = AutopilotGoal.Hold(holdPoint);
        }
        return holdGoal;
    }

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

    static Station FindStation(string name)
    {
        foreach (Station s in Station.All) if (s != null && s.Kind == StationKind.Trade && s.StationName == name) return s;
        return null;
    }

    /// <summary>The first built Transport bay that is ready to launch (or null), and whether the vessel has one at all.</summary>
    ShipPart ReadyBay(out bool any)
    {
        any = false;
        ShipPart best = null;
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.TransportBay) continue;
            any = true;
            if (bayReadyAt.TryGetValue(part.Id, out float at) && Time.time < at) continue;
            if (best == null || TransportRules.LoadOf(part) > TransportRules.LoadOf(best)) best = part;
        }
        return best;
    }

    void ClearTarget() { hasRock = hasChip = false; chip = null; foundOne = false; searched = false; pickedIndex = -1; lastApproach = null; lastApproachBody = null; }

    void Ban()
    {
        string key = hasRock ? rockId.Key : (chip != null ? "chip" + chip.GetEntityId() : null);
        if (key != null) banned[key] = Time.time + banSeconds;
        ClearTarget();
    }

    /// <summary>Looks for the nearest valid asteroid (or chip) within 2 km of the vessel and remembers the pick.</summary>
    void Search(GalacticPosition here, float freeCapacity)
    {
        searched = true;
        sources.Clear();
        candidates.Clear();
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        PlayerShip player = PlayerShip.Active;
        float radius = vessel.Radius;
        if (streamer != null)
        {
            streamer.RocksNear(here, AsteroidPicker.SearchMetres + radius, found);
            foreach (StreamRock r in found)
            {
                bool held = r.Body != null && (BodyWeld.IsHeld(r.Body) || (player != null && player.Tractor != null && player.Tractor.LatchedBody == r.Body));
                candidates.Add(new RockCandidate
                {
                    Key = sources.Count, Kind = r.Piece ? RockKind.Piece : RockKind.Asteroid,
                    Gap = Mathf.Max(0f, (float)((r.Position - here).Length - r.Radius - radius)), Mass = r.Mass, Held = held,
                    Banned = banned.TryGetValue(r.Id.Key, out float until) && Time.time < until,
                });
                sources.Add((r, null));
            }
        }
        foreach (ChipBody c in ChipBody.All)
        {
            if (c == null || c.Collected) continue;
            GalacticPosition at = WorldOrigin.ToGalactic(c.transform.position);
            candidates.Add(new RockCandidate
            {
                Key = sources.Count, Kind = RockKind.Chip, Gap = Mathf.Max(0f, (float)((at - here).Length - radius)), Mass = c.Mass,
                Banned = banned.TryGetValue("chip" + c.GetEntityId(), out float until) && Time.time < until,
            });
            sources.Add((default, c));
        }
        pickedIndex = AsteroidPicker.Pick(candidates, freeCapacity);
        foundOne = pickedIndex >= 0;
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
            valid = true; body = chip.Body; centre = chip.transform.position;
            gap = Mathf.Max(0f, (centre - vessel.Body.worldCenterOfMass).magnitude - vessel.Radius);
            return;
        }
        if (!hasRock) return;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || !streamer.TryGetRock(rockId, out StreamRock r)) { hasRock = false; return; }
        PlayerShip player = PlayerShip.Active;
        if (r.Body != null)
        {
            if (BodyWeld.IsHeld(r.Body) || (player != null && player.Tractor != null && player.Tractor.LatchedBody == r.Body)) return; // the player has it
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
