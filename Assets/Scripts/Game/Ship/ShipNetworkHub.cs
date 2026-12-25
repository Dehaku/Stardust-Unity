using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One network of live ships: a ship alone, or ships docked together through links whose both arms allow crossfeed (ShipNetworks). It holds the
/// network's electricity (PowerNetwork: every member's batteries, every member's generation, every requester) and its storage (BayNetwork: every
/// member's storage bays, centres in the frame of the network's first ship). Matter and charge themselves live in the ships' part states
/// (VesselRecord.Parts), never here: a network is rebuilt whenever the docking, a crossfeed switch, a ship's parts or the set of live ships changes.
/// </summary>
public sealed class ShipNet
{
    /// <summary>Its live ships, lowest id first; the first one's frame is the frame of the bay centres.</summary>
    public readonly List<Ship> Ships = new List<Ship>();
    public readonly PowerNetwork Power = new PowerNetwork();
    public readonly BayNetwork Bays = new BayNetwork();
    /// <summary>The lowest ship id in it (the network is kept under this key when it is rebuilt, so its request history carries over).</summary>
    public int Key;
    /// <summary>Its ships' crafting as one (ShipCrafting makes it, and makes a new one when the ships in it change).</summary>
    internal CraftingPlan Crafting;
    /// <summary>More than one ship share it (docked with crossfeed on).</summary>
    public bool Shared => Ships.Count > 1;
    public Ship Root => Ships.Count > 0 ? Ships[0] : null;
    /// <summary>What the members' generators make, in kW (set every step).</summary>
    public float GenerationKW { get; internal set; }
}

/// <summary>
/// The scene's owner of the ship networks (milestone 18 step 3). Ships tell it when they come and go or their parts change, the docking tells it when
/// the links change, and it rebuilds the networks lazily (the next time anyone asks a ship for its network, or the next physics step). Each physics
/// step, after every user has drawn (execution order 1000), it sets each network's generation and steps its PowerNetwork once. Batteries are listed again
/// 10 times a second, so one that is shut down by heat drops out and comes back; as often, docked ships fill their reserves from each other (ReserveRefill). Nothing here keeps a position: the bay centres are in the first ship's
/// local frame (DockGraph poses), so an origin shift changes nothing.
/// </summary>
[DefaultExecutionOrder(1000)]
public class ShipNetworkHub : MonoBehaviour
{
    public static ShipNetworkHub Active { get; private set; }

    /// <summary>Raised after the networks were rebuilt (a crossfeed switch, a dock, a part change).</summary>
    public static event Action Rebuilt;

    static readonly List<ShipNet> NoNets = new List<ShipNet>();
    static readonly DockGraph NoLinks = new DockGraph();

    readonly List<ShipNet> nets = new List<ShipNet>();
    readonly Dictionary<int, ShipNet> byKey = new Dictionary<int, ShipNet>();
    readonly List<int> idScratch = new List<int>();
    readonly List<Ship> liveScratch = new List<Ship>(), memberScratch = new List<Ship>();
    readonly HashSet<int> assigned = new HashSet<int>();
    readonly Dictionary<int, DockPose> poses = new Dictionary<int, DockPose>();
    readonly ShipNetworks.StatesOf statesOf;
    bool dirty = true;
    int graphRevision = -1;
    float batteryTimer;
    readonly ReserveRefill refill = new ReserveRefill();
    readonly Func<int, Matter, float> reserveOf;

    public ShipNetworkHub() { statesOf = StatesOf; reserveOf = ReserveOf; }

    public static IReadOnlyList<ShipNet> Nets { get { Flush(); return Active != null ? Active.nets : NoNets; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = null; Rebuilt = null; }

    /// <summary>The hub of the scene (made when the first ship wakes).</summary>
    public static ShipNetworkHub Ensure()
    {
        if (Active != null) return Active;
        ShipNetworkHub found = FindAnyObjectByType<ShipNetworkHub>();
        if (found != null) return Active = found;
        var go = new GameObject("Ship networks");
        return go.AddComponent<ShipNetworkHub>();
    }

    /// <summary>Something that decides the networks changed: they are rebuilt before anyone reads them next.</summary>
    public static void MarkDirty() { if (Active != null) Active.dirty = true; }

    /// <summary>Rebuilds the networks now if something changed.</summary>
    public static void Flush() { if (Active != null) Active.Refresh(); }

    void OnEnable() { Active = this; dirty = true; }

    void OnDisable()
    {
        if (Active == this) Active = null;
        foreach (Ship s in Ship.All) if (s != null) s.NetRef = null;
    }

    static DockGraph Graph => DockGroups.Active != null ? DockGroups.Active.Graph : NoLinks;

    PartStates StatesOf(int shipId)
    {
        Ship s = Ship.Find(shipId);
        if (s != null && s.Record != null) return s.Record.Parts;
        FleetManager fleet = FleetManager.Active;
        return fleet != null ? fleet.Roster.Find(fleet.Roster.Resolve(shipId))?.Parts : null;
    }

    static float ReserveOf(int shipId, Matter matter)
    {
        Ship s = Ship.Find(shipId);
        return s != null && s.Record != null ? s.Record.ReserveOf(matter) : 0f;
    }

    /// <summary>
    /// Ships that share storage fill their reserves from each other, as fast as a manual transfer. Not while a manual transfer runs: it could take the
    /// same matter back out for ever.
    /// </summary>
    void FillReserves(ShipNet net, float seconds)
    {
        if (!net.Shared || (TransferRunner.Active != null && TransferRunner.Active.Book.Count > 0)) return;
        if (refill.Step(net.Bays, reserveOf, Transfer.MatterRate * seconds) > 0f) FleetManager.Active?.NoteChanged();
    }

    void Refresh()
    {
        DockGraph g = Graph;
        if (!dirty && g.Revision == graphRevision) return;
        Rebuild(g);
    }

    static bool Usable(Ship s) => s != null && s.isActiveAndEnabled && s.Record != null && s.Assembly != null && s.Assembly.Design != null;

    void Rebuild(DockGraph g)
    {
        dirty = false;
        graphRevision = g.Revision;
        liveScratch.Clear();
        foreach (Ship s in Ship.All) if (Usable(s)) { liveScratch.Add(s); s.NetRef = null; }
        liveScratch.Sort((a, b) => a.Id.CompareTo(b.Id));
        assigned.Clear();
        nets.Clear();
        var previous = byKey;
        var kept = new Dictionary<int, ShipNet>();
        foreach (Ship start in liveScratch)
        {
            if (assigned.Contains(start.Id)) continue;
            ShipNetworks.NetworkOf(g, start.Id, statesOf, idScratch);
            idScratch.Sort();
            memberScratch.Clear();
            foreach (int id in idScratch) { assigned.Add(id); Ship m = Live(id); if (m != null) memberScratch.Add(m); }
            if (memberScratch.Count == 0) continue;
            int key = memberScratch[0].Id;
            if (!previous.TryGetValue(key, out ShipNet net)) net = new ShipNet { Key = key };
            kept[key] = net;
            net.Key = key;
            net.Ships.Clear();
            net.Ships.AddRange(memberScratch);
            nets.Add(net);
        }
        byKey.Clear();
        foreach (var kv in kept) byKey[kv.Key] = kv.Value;
        foreach (ShipNet net in nets)
        {
            Ship root = net.Root;
            if (net.Ships.Count > 1) g.Poses(root.Id, poses); else { poses.Clear(); poses[root.Id] = DockPose.Identity; }
            net.Bays.Clear();
            foreach (Ship m in net.Ships)
            {
                DockPose pose = poses.TryGetValue(m.Id, out DockPose p) ? p : DockPose.Identity;
                m.Hold.Pose = pose;
                m.NetRef = net;
                NetworkBuild.AddBays(net.Bays, m.Id, m.Assembly.Design, m.Record.Parts, pose);
            }
            RefreshBatteries(net);
        }
        Rebuilt?.Invoke();
    }

    Ship Live(int id)
    {
        foreach (Ship s in liveScratch) if (s.Id == id) return s;
        return null;
    }

    static void RefreshBatteries(ShipNet net)
    {
        net.Power.ClearBatteries();
        foreach (Ship m in net.Ships)
        {
            IShipHeat heat = m.Assembly.Heat;
            NetworkBuild.AddBatteries(net.Power, m.Assembly.Design, m.Record.Parts, heat != null ? (Func<ShipPart, bool>)heat.IsShutdown : null);
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Networks.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        Refresh();
        float dt = Time.fixedDeltaTime;
        batteryTimer -= dt;
        bool listBatteries = batteryTimer <= 0f;
        if (listBatteries) batteryTimer = 0.1f;
        foreach (ShipNet net in nets)
        {
            if (listBatteries) { RefreshBatteries(net); FillReserves(net, 0.1f); }
            float generation = 0f;
            foreach (Ship m in net.Ships) if (m.Power != null) generation += m.Power.OwnGeneration;
            net.GenerationKW = generation;
            net.Power.Generation = generation;
            net.Power.Step(dt);
        }
    }
}
