using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A ship the player owns but doesn't fly (fleet control). It has the same physics body, parts, thrusters, gyroscopes, power and heat as
/// the player's ship, with its own cargo; its design, cargo and order come from a VesselRecord (kept by FleetManager). Its autopilot
/// (FleetPilot) flies it by its order through ShipFlight: Follow another vessel, Maintain Position, or Harvest (until the harvest behaviour
/// exists it holds position). Parts that need a player (build mode, builder drones, the grinder, tractor beam, tools, crafting, clamps,
/// cargo doors, the hyperdrive) do nothing on a vessel. FleetManager freezes it (data only) when it is far from the focus and wakes it again.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(ShipAssembly), typeof(ShipFlight))]
public class FleetVessel : MonoBehaviour, IFlightCommander
{
    /// <summary>The Harvest milestone sets this: the goal to fly while the order is Harvest Nearest Asteroids. Null: hold position.</summary>
    public System.Func<FleetVessel, AutopilotGoal> HarvestGoal;
    /// <summary>What the harvest order says it is doing (HarvestRunner sets it every step while the order is Harvest).</summary>
    public string HarvestStatus { get; set; }

    public VesselRecord Record { get; private set; }
    public FleetManager Fleet { get; private set; }
    public FleetPilot Pilot { get; } = new FleetPilot();
    public Rigidbody Body { get; private set; }
    public ShipAssembly Assembly { get; private set; }
    public ShipFlight Flight { get; private set; }
    /// <summary>It travels with the player through a hyperdrive jump (it is switched off meanwhile).</summary>
    public bool Carried { get; set; }
    /// <summary>Half the ship's longest side, in metres.</summary>
    public float Radius => Assembly != null && Assembly.Stats != null ? Assembly.Extent * 0.5f : 1f;
    /// <summary>The ship's cargo hold (the record's).</summary>
    public ShipStorage Cargo => Record.Cargo;
    /// <summary>Bodies welded in this ship's cargo bays or clamps when the player left it. Vessels run no cargo doors, so they stay welded (moving with the ship, their Mass counted in its) until the player flies it again.</summary>
    public List<BodyWeld> Welds { get; } = new List<BodyWeld>();

    /// <summary>Held in a docked group as a member (not the root): its body is kinematic under the root, and its thrusters, gyroscopes and autopilot are dormant. Set by DockGroups.</summary>
    public bool Docked { get; private set; }
    /// <summary>What a Dock order says it is doing (set every step while the order is Dock with).</summary>
    public string DockStatus { get; private set; }
    int appliedRevision = -1;
    OrderKind appliedKind;

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        Assembly = GetComponent<ShipAssembly>();
        Flight = GetComponent<ShipFlight>();
    }

    /// <summary>Gives the vessel its record: the design is built, the hold and the autopilot are connected.</summary>
    public void Bind(VesselRecord record, FleetManager fleet)
    {
        Record = record;
        Fleet = fleet;
        name = record.Name;
        Assembly.Changed += OnPartsChanged;
        if (TryGetComponent(out ShipPower power)) power.RestoreStored(record.ChargeKJ); // before the design: its batteries are measured then
        Assembly.SetDesign(record.Design);
        Flight.PropellantSource = record.Cargo;
        Flight.Commander = this;
        if (TryGetComponent(out DrillWork drill)) drill.Sink = record.Cargo;
        if (TryGetComponent(out Grinder grinder)) grinder.Sink = record.Cargo; // a grinder works on a vessel, piloted or not, into the vessel's own hold
    }

    /// <summary>Takes over welds the player's ship carried when the player left it: they move to this body where they are, and their Mass joins its.</summary>
    public void AdoptWelds(List<BodyWeld> welds)
    {
        foreach (BodyWeld weld in welds)
        {
            if (!weld.Alive) continue;
            weld.Rebind(Body);
            Assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
            Welds.Add(weld);
        }
    }

    /// <summary>Welds a body to this ship again (a load: it was held when the game was saved), at the pose it already has. False when it can't be held.</summary>
    public bool WeldBody(AsteroidBody found, bool clamped = false)
    {
        BodyWeld weld = BodyWeld.Create(Body, found);
        if (weld == null) return false;
        weld.Clamped = clamped;
        Assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
        Welds.Add(weld);
        return true;
    }

    /// <summary>Hands the welds over (the player flies this ship now): their Mass stops counting here.</summary>
    public void TakeWelds(List<BodyWeld> into)
    {
        foreach (BodyWeld weld in Welds)
        {
            Assembly.ClearCarried(weld);
            if (weld.Alive) into.Add(weld);
        }
        Welds.Clear();
    }

    /// <summary>Held rocks of a vessel: one that was ground away is forgotten; the clamps' rocks draw their power from the vessel's battery and are let go when it runs dry (as on the player's ship).</summary>
    void FixedUpdate()
    {
        if (Welds.Count == 0 || Assembly == null) return;
        for (int i = Welds.Count - 1; i >= 0; i--)
            if (!Welds[i].Alive) { Assembly.ClearCarried(Welds[i]); Welds.RemoveAt(i); }
        float kw = 0f;
        foreach (BodyWeld weld in Welds) if (weld.Clamped) kw += weld.Grips * PartDef.Of(PartKind.MooringClamp).PowerUse;
        if (kw <= 0f || Assembly.Power == null || Assembly.Power.Draw(PowerUser.Clamps, kw)) return;
        for (int i = Welds.Count - 1; i >= 0; i--)
        {
            if (!Welds[i].Clamped) continue;
            Assembly.ClearCarried(Welds[i]);
            Welds[i].Release();
            Welds.RemoveAt(i);
        }
        ClampsLostPowerAt = Time.time;
    }

    /// <summary>When the vessel's clamps last let go because its battery ran dry.</summary>
    public float ClampsLostPowerAt { get; private set; } = -100f;

    /// <summary>DockGroups holds this ship in a group (or lets it go): the flight system stops (or starts) with it.</summary>
    public void SetDocked(bool docked)
    {
        Docked = docked;
        if (Flight != null) Flight.enabled = !docked;
        if (!docked) Pilot.Reset();
    }

    void OnDestroy() { if (Assembly != null) Assembly.Changed -= OnPartsChanged; }

    void OnPartsChanged() { if (Record != null) Record.RefreshCapacity(); }

    /// <summary>Puts the vessel at a pose and speed (Unity coordinates) and starts its autopilot afresh.</summary>
    public void Place(Vector3 position, Quaternion rotation, Vector3 velocity)
    {
        transform.SetPositionAndRotation(position, rotation);
        Body.position = position;
        Body.rotation = rotation;
        Body.linearVelocity = velocity;
        Body.angularVelocity = Vector3.zero;
        Pilot.Reset();
        appliedRevision = -1;
    }

    public FlightCommand Command(ShipFlight flight, float dt)
    {
        ApplyOrder();
        return Pilot.Step(Body, flight, Assembly, Fleet, Radius);
    }

    /// <summary>Makes the pilot's goal match the order (rebuilt only when an order is given or changed).</summary>
    void ApplyOrder()
    {
        VesselOrder o = Record.Order;
        if (o.Kind == OrderKind.DockWith && DockGroups.Active != null)
        {
            if (DockGroups.Active.PlanStandOff(this, o.FollowTargetId, out GalacticPosition point, out Quaternion facing, out bool hasFacing, out Rigidbody targetBody, out bool close, out string dockStatus))
            {
                DockStatus = dockStatus;
                if (hasFacing) { Pilot.Goal = AutopilotGoal.Dock(point, facing, targetBody, close); appliedRevision = -1; }
                else { Pilot.Goal = AutopilotGoal.FlyTo(point); appliedRevision = -1; }
                return;
            }
            DockStatus = dockStatus;
            if (Pilot.Goal == null || Pilot.Goal.Kind != GoalKind.Hold) Pilot.Goal = AutopilotGoal.Hold(WorldOrigin.ToGalactic(Body.worldCenterOfMass), Body.rotation);
            appliedRevision = -1;
            return;
        }
        DockStatus = null;
        if (o.Kind == OrderKind.HarvestNearestAsteroids && HarvestGoal != null)
        {
            AutopilotGoal g = HarvestGoal(this);
            if (g != null) { Pilot.Goal = g; appliedRevision = -1; return; }
        }
        if (o.Revision == appliedRevision && o.Kind == appliedKind && Pilot.Goal != null) return;
        appliedRevision = o.Revision;
        appliedKind = o.Kind;
        Pilot.Reset();
        if (o.Kind == OrderKind.Follow) Pilot.Goal = AutopilotGoal.Follow(o.FollowTargetId, o.MinFollow, o.MaxFollow);
        else Pilot.Goal = AutopilotGoal.Hold(o.HoldPosition, o.HasHold ? (Quaternion?)new Quaternion(o.HoldRotation.X, o.HoldRotation.Y, o.HoldRotation.Z, o.HoldRotation.W) : null);
    }

    void OnCollisionStay(Collision collision) => Pilot.NoteContact(collision.rigidbody);

    /// <summary>What the vessel is doing, for the Fleet menu ("Following Nomad, 52 m", "Holding, drift 2.3 m", "Frozen (far away)").</summary>
    public string Status()
    {
        if (Carried) return "Jumping with you";
        if (Docked && DockGroups.Active != null) return DockGroups.Active.Label(Record.Id) ?? "Docked";
        if (Record.Order.Kind == OrderKind.DockWith && !string.IsNullOrEmpty(DockStatus)) return DockStatus;
        VesselOrder o = Record.Order;
        float d = Pilot.Distance;
        if (o.Kind == OrderKind.HarvestNearestAsteroids && !string.IsNullOrEmpty(HarvestStatus)) return HarvestStatus;
        switch (Pilot.Phase)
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
        return $"Holding, drift {d:0.0} m";
    }
}
