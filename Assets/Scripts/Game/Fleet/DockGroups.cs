using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Docking arms (milestone 17): two ships are held together, each keeping its own design, record, bays and batteries. The links are data (DockGraph, saved in
/// fleet.json); this component turns them into physics and runs the arms.
/// - Y (the Ship map's Dock action) engages the arms of the ship the player flies: they look for a free arm on another ship within its reach, line up (a gentle
///   force and torque on the lighter group, to the nearest of the four rolls that puts the arm faces together) and lock within DockRules.LockPosition /
///   LockAngleDeg / LockSpeed, then snap exactly. Y again, with the ship linked, undocks it. A Dock order engages a vessel's arms (Ship).
/// - A group is held rigidly: its root (the ship the player flies when it is in the group, else the lowest id) is the one dynamic body; every other ship's body is
///   kinematic and parented under the root at its exact pose (as BodyWeld holds a rock), its Mass and centre counted in the root's through SetCarried. Only the
///   root's thrusters and gyroscopes fly the group (the others' flight is off); every other system runs on every ship, and ships linked through arms that
///   both allow crossfeed share one power network and one storage network (ShipNetworkHub), each arm's switch being SetCrossfeed.
/// - Everything is rebuilt (Unform, then Form) when the links, the root or a ship object changes. The pose of a member comes from the link poses, never from
///   world positions kept across frames, so a floating-origin shift changes nothing here.
/// </summary>
[DefaultExecutionOrder(110)]
public class DockGroups : MonoBehaviour
{
    public static DockGroups Active { get; private set; }

    sealed class Member
    {
        public int Id;
        public Rigidbody Body, RootBody;
        public ShipAssembly RootAssembly;
        public Transform OldParent;
        /// <summary>Its pose on the root, exact.</summary>
        public Vector3 At;
        public Quaternion Turn;
        public RigidbodyInterpolation OldInterpolation;
        /// <summary>The member's own colliders are switched off while it is held; copies on the root's body (children of Proxies) stand in, so a hit anywhere pushes the whole group.</summary>
        public GameObject Proxies;
        public ShipAssembly Assembly;
        public System.Action Changed, MassChanged;
        public readonly List<Collider> Switched = new List<Collider>();
    }

    public DockGraph Graph { get; } = new DockGraph();
    /// <summary>Ids whose arms are engaged (the piloted ship by the key, a vessel by its Dock order).</summary>
    readonly HashSet<int> engaged = new HashSet<int>();
    /// <summary>Ships (not the piloted one) whose arms the panel engaged: like a Dock order, they look for a free arm, but without an order.</summary>
    readonly HashSet<int> manual = new HashSet<int>();
    readonly HashSet<int> pulling = new HashSet<int>();

    /// <summary>Arms are pulling this ship toward another this step (ShipFlight holds its flight assist off meanwhile).</summary>
    public bool IsPulling(int id) => pulling.Contains(id);
    readonly Dictionary<int, Member> members = new Dictionary<int, Member>();
    readonly HashSet<(Collider a, Collider b)> ignored = new HashSet<(Collider, Collider)>();
    readonly HashSet<int> changed = new HashSet<int>(), massChanged = new HashSet<int>();
    readonly List<int> scratchIds = new List<int>(), scratchGroup = new List<int>();
    readonly Dictionary<int, DockPose> poses = new Dictionary<int, DockPose>();
    readonly List<DockLink> scratchLinks = new List<DockLink>();
    readonly List<DockLink> broken = new List<DockLink>();
    FleetManager fleet;
    InputAction aDock;
    int lastSignature;
    bool formedOnce;
    int mergeShip = -1;
    Vector3 mergeVelocity, mergeSpin;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    public void Init(FleetManager manager, IEnumerable<DockLinkData> saved)
    {
        fleet = manager;
        Graph.Load(saved);
        aDock = Pilot.Controls != null ? Pilot.Controls.FindAction("Dock") : null; // the pilot layer's shared Ship map
    }

    void OnEnable() => Active = this;

    void OnDisable()
    {
        if (!BodyWeld.Quitting) UnformAll();
        if (Active == this) Active = null;
    }

    // ------------------------------------------------------------------ who is where

    Rigidbody BodyOf(int id) => fleet != null ? fleet.LiveBody(id) : null;

    public ShipAssembly AssemblyOf(int id)
    {
        Ship v = fleet.LiveShip(id);
        return v != null ? v.Assembly : null;
    }

    ShipPower PowerOf(int id)
    {
        Ship v = fleet.LiveShip(id);
        return v != null ? v.Power : null;
    }

    static Vector3 Vector(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    static Vector3 Vector(Int3 v) => new Vector3(v.X, v.Y, v.Z);
    static Quaternion QuatOf(Rot24 r) => Quaternion.LookRotation(Vector(r.ColumnZ), Vector(r.ColumnY));

    public bool IsDocked(int id) => Graph.IsDocked(fleet.Roster.Resolve(id));

    /// <summary>Every ship held with this one (itself included).</summary>
    public void GroupOf(int id, List<int> into) => Graph.Group(fleet.Roster.Resolve(id), into);

    /// <summary>The root of the group this ship is in (itself when it isn't docked): the ship whose body carries the others.</summary>
    public int GroupRoot(int id) => RootOf(fleet.Roster.Resolve(id));

    /// <summary>The group's root: the ship the player flies when it is in the group, else the lowest id.</summary>
    int RootOf(int id)
    {
        Graph.Group(id, scratchGroup);
        return DockGraph.ChooseRoot(scratchGroup, fleet.Roster.PilotedId);
    }

    /// <summary>Whether the ship is a docked member (not the root) of a group right now (its flight is off).</summary>
    public bool IsMember(int id) => members.ContainsKey(fleet.Roster.Resolve(id));

    /// <summary>A short line for the Fleet menu: "Docked with Grinder 1, Tug 1" (null when it is not docked).</summary>
    public string Label(int id)
    {
        id = fleet.Roster.Resolve(id);
        if (!Graph.IsDocked(id)) return null;
        var group = new List<int>();
        Graph.Group(id, group);
        var names = new List<string>();
        foreach (int g in group) if (g != id) names.Add(fleet.NameOf(g));
        return "Docked with " + string.Join(", ", names);
    }

    // ------------------------------------------------------------------ the frame

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.DockGroups.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (poolsDirty || Time.unscaledTime >= poolsAt) ShareDrones();
        if (fleet == null || aDock == null || !aDock.WasPressedThisFrame()) return;
        Ship player = Pilot.Ship;
        if (player == null) return;
        int me = fleet.Roster.PilotedId;
        if (Graph.IsDocked(me)) { Undock(me); return; }
        if (!HasFreeArm(me)) { player.Assembly.Announce("No free docking arm"); return; }
        if (engaged.Remove(me)) player.Assembly.Announce("Docking arms off");
        else { engaged.Add(me); player.Assembly.Announce("Docking arms engaged: fly an arm toward another ship's arm"); }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.DockGroups.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (fleet == null) return;
        int signature = Signature();
        if (signature != lastSignature || !formedOnce)
        {
            UnformAll();
            FormAll();
            lastSignature = Signature();
            formedOnce = true;
            poolsDirty = true; // the groups changed: their drones are shared again at once
        }
        HoldPoses();
        if (changed.Count > 0) RefreshChanged();
        if (massChanged.Count > 0) RefreshMass();
        UpdateEngaged();
        DrawPower();
    }

    /// <summary>
    /// Puts held ships back at their exact pose when rounding has moved them off it. Physics reads and writes a held body's pose every step, and each round trip
    /// takes in a little of the root's rounding error, so after hours docked a rotation is no longer of length 1: Unity then draws the whole ship squashed
    /// (the user's half-height grinder, 2026-12-25), and a ship at rest keeps that after undocking.
    /// </summary>
    void HoldPoses()
    {
        foreach (Member m in members.Values)
        {
            if (m.Body == null || m.RootBody == null) continue;
            if (!UnitLength(m.RootBody.rotation)) Straighten(m.RootBody);
            Transform t = m.Body.transform;
            if (UnitLength(t.localRotation) && Mathf.Abs(Quaternion.Dot(t.localRotation, m.Turn)) > 0.99999f && (t.localPosition - m.At).sqrMagnitude < 1e-6f) continue;
            t.SetLocalPositionAndRotation(m.At, m.Turn);
        }
    }

    static bool UnitLength(Quaternion q) => Mathf.Abs(Quaternion.Dot(q, q) - 1f) < 1e-5f;

    /// <summary>A body's rotation back to length 1.</summary>
    static void Straighten(Rigidbody body)
    {
        Quaternion q = body.rotation.normalized;
        body.transform.rotation = q;
        body.rotation = q;
    }

    /// <summary>A held ship's cargo changed: only the mass the root carries does. (A filling hold does this four times a second; its colliders stay as they are.)</summary>
    void RefreshMass()
    {
        foreach (int id in massChanged) if (members.TryGetValue(id, out Member m) && m.Body != null) Carry(m, true);
        massChanged.Clear();
    }

    static void Carry(Member m, bool massOnly = false)
    {
        ShipAssembly a = m.Assembly;
        if (a == null || a.Stats == null || m.RootAssembly == null) return;
        Transform t = m.Body.transform;
        Vector3 centre = t.localPosition + t.localRotation * Vector(a.Stats.Com);
        if (massOnly) m.RootAssembly.UpdateCarried(m, a.Stats.Mass, centre, a.Extent * 0.5f); // up to four times a second: no part has changed
        else m.RootAssembly.SetCarried(m, a.Stats.Mass, centre, a.Extent * 0.5f);
    }

    /// <summary>A held ship's parts changed (one was built or destroyed): its stand-in colliders and the mass the root carries are made again.</summary>
    void RefreshChanged()
    {
        scratchIds.Clear();
        scratchIds.AddRange(changed);
        changed.Clear();
        foreach (int id in scratchIds)
        {
            if (!members.TryGetValue(id, out Member m) || m.Body == null || m.RootBody == null) continue;
            foreach (Collider c in m.Switched) if (c != null) c.enabled = true;
            m.Switched.Clear();
            if (m.Proxies != null) DestroyImmediate(m.Proxies);
            MakeProxies(m, m.RootBody);
            Carry(m);
            Graph.Group(id, scratchGroup);
            IgnoreRocksOfGroup(scratchGroup, m.RootBody);
        }
        ignored.RemoveWhere(p => p.a == null || p.b == null); // the pairs of the stand-ins just replaced
        Physics.SyncTransforms();
    }

    int Signature()
    {
        int h = Graph.Revision * 31 + fleet.Roster.PilotedId;
        foreach (DockLink l in Graph.Links)
        {
            Rigidbody a = BodyOf(l.ShipA), b = BodyOf(l.ShipB);
            h = h * 31 + (a != null ? a.GetEntityId().GetHashCode() : 0);
            h = h * 31 + (b != null ? b.GetEntityId().GetHashCode() : 0);
        }
        return h;
    }

    // ------------------------------------------------------------------ forming and unforming

    /// <summary>Lets go of every docked body: each becomes an independent body with the speed the group has at its point.</summary>
    public void UnformAll()
    {
        formedOnce = false; // whoever lets go, the groups that still stand are held again at the next step
        foreach ((Collider a, Collider b) in ignored) if (a != null && b != null) Physics.IgnoreCollision(a, b, false);
        ignored.Clear();
        foreach (Member m in members.Values)
        {
            if (m.RootAssembly != null) m.RootAssembly.ClearCarried(m);
            if (m.Proxies != null) DestroyImmediate(m.Proxies);
            if (m.Assembly != null && m.Changed != null) m.Assembly.Changed -= m.Changed;
            if (m.Assembly != null && m.MassChanged != null) m.Assembly.MassChanged -= m.MassChanged;
            foreach (Collider c in m.Switched) if (c != null) c.enabled = true;
            if (m.Body == null) continue;
            Vector3 point = m.Body.worldCenterOfMass;
            Vector3 velocity = m.RootBody != null ? m.RootBody.GetPointVelocity(point) : Vector3.zero;
            Vector3 spin = m.RootBody != null ? m.RootBody.angularVelocity : Vector3.zero;
            m.Body.transform.SetParent(m.OldParent, true);
            m.Body.transform.localScale = Vector3.one;
            Straighten(m.Body);
            m.Body.isKinematic = false;
            m.Body.interpolation = m.OldInterpolation;
            m.Body.linearVelocity = velocity;
            m.Body.angularVelocity = spin;
            m.Body.WakeUp();
            if (m.Body.TryGetComponent(out Ship v)) v.SetDocked(false);
        }
        members.Clear();
    }

    readonly List<DronePool> pools = new List<DronePool>();
    bool poolsDirty = true;
    float poolsAt;
    readonly List<int> poolGroup = new List<int>();
    readonly HashSet<int> pooled = new HashSet<int>();
    readonly Dictionary<int, DockPose> poolPoses = new Dictionary<int, DockPose>();

    /// <summary>
    /// The ships of each docked group whose ships are all live share their Builder drones (DronePool), so a ship with no bay of its own is
    /// built by the drones of the ships docked to it. A ship that isn't docked (or whose group isn't all live) has only its own. Done when
    /// the groups change (a dock, an undock, a ship going live or frozen, a new pilot), and once a second in case a ship's queue was remade.
    /// </summary>
    void ShareDrones()
    {
        poolsDirty = false;
        poolsAt = Time.unscaledTime + 1f;
        foreach (Ship s in Ship.All) if (s != null && s.Assembly != null && s.Assembly.Queue != null) s.Assembly.Queue.LeavePool();
        if (fleet == null) return;
        pooled.Clear();
        int used = 0;
        foreach (DockLink link in Graph.Links)
        {
            if (pooled.Contains(link.ShipA)) continue;
            Graph.Group(link.ShipA, poolGroup);
            foreach (int id in poolGroup) pooled.Add(id);
            bool live = true;
            foreach (int id in poolGroup) if (AssemblyOf(id) == null || AssemblyOf(id).Queue == null) { live = false; break; }
            if (!live) continue;
            int root = DockGraph.ChooseRoot(poolGroup, fleet.Roster.PilotedId);
            Graph.Poses(root, poolPoses);
            if (used == pools.Count) pools.Add(new DronePool());
            DronePool pool = pools[used++];
            pool.Begin();
            foreach (int id in poolGroup) pool.Add(id, AssemblyOf(id).Queue, poolPoses.TryGetValue(id, out DockPose pose) ? pose : DockPose.Identity, fleet.NameOf(id));
        }
    }

    /// <summary>Holds each group whose ships are all live: the root keeps its body, every other ship is parented under it at its exact pose.</summary>
    void FormAll()
    {
        var done = new HashSet<int>();
        var group = new List<int>();
        foreach (DockLink link in Graph.Links)
        {
            if (done.Contains(link.ShipA)) continue;
            Graph.Group(link.ShipA, group);
            foreach (int id in group) done.Add(id);
            bool live = true;
            foreach (int id in group) if (BodyOf(id) == null || AssemblyOf(id) == null || AssemblyOf(id).Stats == null) live = false;
            if (!live) continue;
            int root = DockGraph.ChooseRoot(group, fleet.Roster.PilotedId);
            Rigidbody rootBody = BodyOf(root);
            ShipAssembly rootAssembly = AssemblyOf(root);
            Graph.Poses(root, poses);

            // The colliders first, before anything is parented: ships in a group never collide with each other.
            var colliders = new List<Collider[]>();
            // A held ship's own boxes are left out: MakeProxies switches them off below. (Every box of one ship against every box of another is a million pairs for two big ones.)
            foreach (int id in group)
            {
                Rigidbody own = BodyOf(id);
                Collider[] all = own.GetComponentsInChildren<Collider>(false);
                colliders.Add(id == root ? all : System.Array.FindAll(all, c => !StoodIn(c, own)));
            }
            for (int i = 0; i < colliders.Count; i++)
                for (int j = i + 1; j < colliders.Count; j++)
                    foreach (Collider a in colliders[i])
                        foreach (Collider b in colliders[j])
                            if (a != null && b != null && a.enabled && b.enabled) { Physics.IgnoreCollision(a, b, true); ignored.Add((a, b)); }

            foreach (int id in group)
            {
                if (id == root) continue;
                Rigidbody body = BodyOf(id);
                ShipAssembly assembly = AssemblyOf(id);
                DockPose pose = poses[id];
                Quaternion q = QuatOf(pose.Rotation);
                Vector3 t = Vector(pose.Translation);
                var m = new Member { Id = id, Body = body, RootBody = rootBody, RootAssembly = rootAssembly, OldParent = body.transform.parent, OldInterpolation = body.interpolation, At = t, Turn = q };
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                body.transform.SetParent(rootBody.transform, false);
                body.transform.localPosition = t;
                body.transform.localRotation = q;
                body.transform.localScale = Vector3.one;
                members[id] = m;
                m.Assembly = assembly;
                int memberId = id;
                m.Changed = () => changed.Add(memberId);
                assembly.Changed += m.Changed;
                m.MassChanged = () => massChanged.Add(memberId);
                assembly.MassChanged += m.MassChanged;
                MakeProxies(m, rootBody);
                if (body.TryGetComponent(out Ship v)) v.SetDocked(true);
                Vector3 centre = t + q * Vector(assembly.Stats.Com);
                rootAssembly.SetCarried(m, assembly.Stats.Mass, centre, assembly.Extent * 0.5f);
            }
            IgnoreRocksOfGroup(group, rootBody);
            if (mergeShip >= 0 && group.Contains(mergeShip))
            {
                rootBody.linearVelocity = mergeVelocity;
                rootBody.angularVelocity = mergeSpin;
                mergeShip = -1;
            }
        }
        Physics.SyncTransforms();
    }

    /// <summary>A held ship's collider that a copy on the root stands in for (MakeProxies).</summary>
    static bool StoodIn(Collider c, Rigidbody own) => c is BoxCollider && c.enabled && !c.isTrigger && c.attachedRigidbody == own;

    /// <summary>Copies each solid box collider of a held ship onto the root's body (same world pose) and switches the original off.</summary>
    void MakeProxies(Member m, Rigidbody rootBody)
    {
        m.Proxies = new GameObject("Dock proxies of " + m.Body.name);
        m.Proxies.transform.SetParent(rootBody.transform, false);
        foreach (Collider c in m.Body.GetComponentsInChildren<Collider>(false))
        {
            if (!StoodIn(c, m.Body)) continue;
            var box = (BoxCollider)c;
            var go = new GameObject("proxy");
            go.layer = c.gameObject.layer;
            go.transform.SetPositionAndRotation(c.transform.position, c.transform.rotation);
            go.transform.SetParent(m.Proxies.transform, true);
            go.transform.localScale = c.transform.lossyScale;
            BoxCollider copy = go.AddComponent<BoxCollider>();
            copy.center = box.center;
            copy.size = box.size;
            copy.sharedMaterial = box.sharedMaterial;
            copy.contactOffset = box.contactOffset;
            DockStandIn mark = go.AddComponent<DockStandIn>();
            mark.Owner = m.Assembly;
            mark.View = c.GetComponentInParent<PartView>();
            c.enabled = false;
            m.Switched.Add(c);
        }
    }

    /// <summary>Rocks welded or clamped to any ship of the group are not to collide with the stand-in colliders (they never did with the ship).</summary>
    void IgnoreRocksOfGroup(List<int> group, Rigidbody rootBody)
    {
        var rocks = new List<Collider>();
        var proxies = new List<Collider>();
        foreach (int id in group)
        {
            Rigidbody body = BodyOf(id);
            foreach (Collider c in body.GetComponentsInChildren<Collider>(false))
                if (c.attachedRigidbody != null && c.attachedRigidbody != body && c.attachedRigidbody != rootBody) rocks.Add(c);
            if (members.TryGetValue(id, out Member m) && m.Proxies != null) proxies.AddRange(m.Proxies.GetComponentsInChildren<Collider>());
        }
        foreach (Collider r in rocks)
            foreach (Collider p in proxies) { Physics.IgnoreCollision(r, p, true); ignored.Add((r, p)); }
    }

    // ------------------------------------------------------------------ crossfeed

    /// <summary>The docking arm at this part lets power and storage flow through its link (the default). A link flows only when BOTH its arms do.</summary>
    public bool GetCrossfeed(Ship ship, ShipPart arm)
    {
        return ship == null || arm == null || ship.Record == null || !ship.Record.Parts.TryGet(PartKey.Of(arm), out PartState s) || s.Crossfeed;
    }

    /// <summary>
    /// Switches an arm's crossfeed (it is saved with the arm's part state) and rebuilds the networks: with either end of a link off, the two ships are
    /// separate networks for power and storage (a manual transfer still works between docked ships). False when the part is not a docking arm.
    /// </summary>
    public bool SetCrossfeed(Ship ship, ShipPart arm, bool on)
    {
        if (ship == null || arm == null || ship.Record == null || arm.Kind != PartKind.DockingArm) return false;
        PartState s = ship.Record.Parts.Get(arm);
        if (s.Crossfeed == on) return true;
        s.Crossfeed = on;
        ShipNetworkHub.MarkDirty();
        fleet?.MarkDirty();
        return true;
    }

    // ------------------------------------------------------------------ arms

    /// <summary>This ship's arms are engaged (the key, a Dock order, or the panel's Engage): they look for a free arm of another ship in reach.</summary>
    public bool IsEngaged(int id) => fleet != null && engaged.Contains(fleet.Roster.Resolve(id));

    /// <summary>Why the ship's arms can't be engaged now (it has no free arm), or null.</summary>
    public string EngageRefusal(int id)
    {
        if (fleet == null) return "No fleet";
        id = fleet.Roster.Resolve(id);
        return HasFreeArm(id) ? null : "No free docking arm";
    }

    /// <summary>
    /// The panel's Engage / Disengage for a ship, flown or not: engaged arms look for a free arm in reach and dock (what Y does for the flown ship and a
    /// Dock order does for the others). False, with the reason, when it can't be engaged.
    /// </summary>
    public bool SetEngaged(int id, bool on, out string why)
    {
        why = null;
        if (fleet == null) { why = "No fleet"; return false; }
        id = fleet.Roster.Resolve(id);
        if (!on) { engaged.Remove(id); manual.Remove(id); return true; }
        why = EngageRefusal(id);
        if (why != null) return false;
        engaged.Add(id);
        if (id != fleet.Roster.PilotedId) manual.Add(id);
        return true;
    }

    List<ShipPart> FreeArms(int id)
    {
        var list = new List<ShipPart>();
        ShipAssembly asm = AssemblyOf(id);
        ShipDesign design = asm != null ? asm.Design : fleet.Roster.Find(id)?.Design;
        if (design == null) return list;
        foreach (ShipPart p in design.Parts) if (p.Kind == PartKind.DockingArm && p.Built && !Graph.IsPartLinked(id, p.Origin)) list.Add(p);
        return list;
    }

    bool HasFreeArm(int id) => FreeArms(id).Count > 0;

    /// <summary>Why this ship can't dock with that one (null when both have a free arm).</summary>
    public string CanDock(int selfId, int targetId)
    {
        selfId = fleet.Roster.Resolve(selfId); targetId = fleet.Roster.Resolve(targetId);
        if (selfId == targetId) return "It can't dock with itself";
        if (Graph.SameGroup(selfId, targetId)) return "Already docked together";
        if (!HasFreeArm(selfId)) return fleet.NameOf(selfId) + " has no free docking arm";
        if (!HasFreeArm(targetId)) return fleet.NameOf(targetId) + " has no free docking arm";
        return null;
    }

    /// <summary>The key, or the Fleet menu's Undock button: this ship lets go of everything it is docked to.</summary>
    public bool Undock(int id) => Undock(id, null);

    /// <summary>The panel's Undock at one arm: only that link is cut (null: every link of the ship, as the key does).</summary>
    public bool UndockLink(Ship ship, ShipPart arm)
    {
        DockLink link = LinkAt(ship, arm);
        return link != null && Undock(ship.Id, link);
    }

    /// <summary>The link at a docking arm of a ship, or null when the arm is free.</summary>
    public DockLink LinkAt(Ship ship, ShipPart arm)
    {
        if (ship == null || arm == null) return null;
        foreach (DockLink l in Graph.Links) if (l.Involves(ship.Id) && l.CellOf(ship.Id) == arm.Origin) return l;
        return null;
    }

    bool Undock(int id, DockLink only)
    {
        id = fleet.Roster.Resolve(id);
        if (!Graph.IsDocked(id)) return false;
        var group = new List<int>();
        Graph.Group(id, group);
        UnformAll(); // everyone keeps the speed the group has at its point
        scratchLinks.Clear();
        if (only != null) { if (Graph.Remove(only)) scratchLinks.Add(only); }
        else Graph.RemoveAllOf(id, scratchLinks);
        engaged.Remove(id); manual.Remove(id);
        foreach (DockLink l in scratchLinks)
        {
            Rigidbody a = BodyOf(id), b = BodyOf(l.Other(id));
            if (a == null || b == null) continue;
            GameSounds.At(GameSounds.Undock, (a.worldCenterOfMass + b.worldCenterOfMass) * 0.5f, 1f, 1f, 50f);
            Vector3 apart = a.worldCenterOfMass - b.worldCenterOfMass;
            apart = apart.sqrMagnitude > 1e-4f ? apart.normalized : a.transform.forward;
            float total = a.mass + b.mass;
            a.linearVelocity += apart * (DockRules.SeparateSpeed * b.mass / total);
            b.linearVelocity -= apart * (DockRules.SeparateSpeed * a.mass / total);
        }
        // A ship that holds where it is must hold where it is now, not where it was put long ago.
        foreach (int g in group)
        {
            VesselRecord r = fleet.Roster.Find(g);
            if (r != null && g != fleet.Roster.PilotedId && r.Order.Kind == OrderKind.MaintainPosition) fleet.OrderMaintain(r);
            Ship v = fleet.LiveShip(g);
            if (v != null) v.Autopilot.Reset();
        }
        lastSignature = Signature() + 1; // force a rebuild of the groups that remain
        fleet.MarkDirty();
        Ship player = Pilot.Ship;
        if (player != null) player.Assembly.Announce($"{fleet.NameOf(id)} undocked");
        return true;
    }

    /// <summary>The flown ship's arms are engaged by its Dock order (its Autopilot is on), not by the key.</summary>
    int engagedByOrder = -1;

    void UpdateEngaged()
    {
        pulling.Clear();
        // Vessels engage by order; the piloted ship by the key, or by its order while its Autopilot flies it (it isn't among the Vessels).
        VesselRecord flown = fleet.Roster.Piloted;
        int byOrder = flown != null && flown.Autopilot && flown.Order.Kind == OrderKind.DockWith ? flown.Id : -1;
        if (engagedByOrder >= 0 && engagedByOrder != byOrder) engaged.Remove(engagedByOrder);
        if (byOrder >= 0) engaged.Add(byOrder);
        engagedByOrder = byOrder;
        foreach (VesselRecord r in fleet.Roster.Vessels)
        {
            if (r.Order.Kind == OrderKind.DockWith || manual.Contains(r.Id)) engaged.Add(r.Id); else engaged.Remove(r.Id);
        }
        scratchIds.Clear();
        scratchIds.AddRange(engaged);
        foreach (int id in scratchIds) EngageStep(id);
    }

    /// <summary>Facing arms nearer than this (metres) are about to dock: what one ship holds no longer bumps the other.</summary>
    const float NearlyDocked = 15f;

    void EngageStep(int id)
    {
        Rigidbody bodyE = BodyOf(id);
        ShipAssembly asmE = AssemblyOf(id);
        if (bodyE == null || asmE == null) return;
        List<ShipPart> arms = FreeArms(id);
        if (arms.Count == 0) { if (id == fleet.Roster.PilotedId || manual.Contains(id)) { engaged.Remove(id); manual.Remove(id); } return; }
        ShipPower power = PowerOf(id);
        bool powered = true;
        foreach (ShipPart arm in arms) if (power != null && !power.Draw(PowerUser.Clamps, arm.Id, arm.PowerUse)) powered = false; // each arm asks for itself
        if (runs.TryGetValue(id, out DockRun run) && run.Current)
        {
            // It is flying to a pair of arms already picked: those, and no others, even if some are nearer.
            run.Unpowered = !powered;
            if (powered && run.Flight.Ready) EngagePlanned(id, bodyE, run, arms);
            return;
        }
        if (!powered) return;

        // The nearest pair of free arms: one of this ship, one of another ship that is not already held with it.
        Transform te = bodyE.transform;
        ShipPart bestE = null, bestO = null;
        int bestId = -1;
        VesselRecord self = fleet.Roster.Find(id);
        int only = self != null && self.Order.Kind == OrderKind.DockWith ? fleet.Roster.Resolve(self.Order.FollowTargetId) : -1; // a Dock order locks onto its target (or that ship's group), not whatever arm is nearer
        float best = float.MaxValue, near = NearlyDocked;
        Rigidbody nearBody = null;
        foreach (int other in OtherShips())
        {
            if (other == id || Graph.SameGroup(id, other)) continue;
            if (only >= 0 && other != only && !Graph.SameGroup(only, other)) continue;
            Rigidbody bodyO = BodyOf(other);
            if (bodyO == null) continue;
            Transform to = bodyO.transform;
            foreach (ShipPart armE in arms)
            {
                Vector3 faceE = te.TransformPoint(Vector(DockRules.FaceCentre(armE)));
                Vector3 dirE = te.TransformDirection(Vector(armE.Facing));
                foreach (ShipPart armO in FreeArms(other))
                {
                    Vector3 faceO = to.TransformPoint(Vector(DockRules.FaceCentre(armO)));
                    Vector3 dirO = to.TransformDirection(Vector(armO.Facing));
                    float d = (faceE - faceO).magnitude;
                    if (Vector3.Dot(dirE, dirO) > DockRules.MaxFacingDot) continue;
                    if (d < near) { near = d; nearBody = bodyO; }
                    if (d > Mathf.Max(DockRules.Reach(armE.Tier), DockRules.Reach(armO.Tier))) continue;
                    if (d < best) { best = d; bestE = armE; bestO = armO; bestId = other; }
                }
            }
        }
        if (nearBody != null) HeldLayers.Docking(bodyE.GetComponent<Ship>(), nearBody.GetComponent<Ship>()); // a held rock may already overlap the other ship
        if (bestE != null) PullAndLock(id, bestE, bestId, bestO, null);
    }

    void EngagePlanned(int id, Rigidbody bodyE, DockRun run, List<ShipPart> arms)
    {
        DockChoice c = run.Flight.Choice;
        Rigidbody bodyO = BodyOf(run.Target);
        if (bodyO == null) return;
        if (!arms.Contains(c.Mine) || Graph.IsPartLinked(run.Target, c.Theirs.Origin)) { run.NextChoice = run.NextLook = 0f; run.Signature = 0; return; }
        float d = (bodyE.transform.TransformPoint(Vector(DockRules.FaceCentre(c.Mine))) - bodyO.transform.TransformPoint(Vector(DockRules.FaceCentre(c.Theirs)))).magnitude;
        if (run.Flight.Stage == DockStage.GoingRound) return;
        if (d < NearlyDocked) HeldLayers.Docking(run.Self, run.TargetShip); // a held rock may already overlap the other ship
        if (run.Flight.Stage == DockStage.GoingIn && d <= run.Reach) PullAndLock(id, c.Mine, run.Target, c.Theirs, c.Pose);
    }

    List<int> OtherShips()
    {
        var ids = new List<int> { fleet.Roster.PilotedId };
        foreach (VesselRecord r in fleet.Roster.Vessels) ids.Add(r.Id);
        return ids;
    }

    /// <summary>The pose ship E should have to dock arm armE to armO of ship O: the nearest of the four rolls, and where it puts E's origin.</summary>
    public static void TargetPose(Transform te, ShipPart armE, Transform to, ShipPart armO, out Rot24 r, out Vec3 t, out Quaternion rotationE, out Vector3 originE)
    {
        Quaternion rel = Quaternion.Inverse(to.rotation) * te.rotation;
        Vector3 x = rel * Vector3.right, y = rel * Vector3.up, z = rel * Vector3.forward;
        r = DockRules.Nearest(armO.Facing, armE.Facing, new Vec3(x.x, x.y, x.z), new Vec3(y.x, y.y, y.z), new Vec3(z.x, z.y, z.z));
        t = DockRules.Offset(armO, armE, r);
        rotationE = to.rotation * QuatOf(r);
        originE = to.position + to.rotation * Vector(t);
    }

    /// <summary>
    /// The arms' pull for one step, and the lock when they are in place. Planned: the docked pose a Dock order chose; that ship flies itself in, so it alone is
    /// moved, not the ship it comes to (which may be anchored, or holding its place). Null: the nearest roll, and the lighter group is pulled.
    /// </summary>
    void PullAndLock(int idE, ShipPart armE, int idO, ShipPart armO, DockPose? planned)
    {
        Rigidbody bodyE = BodyOf(idE), bodyO = BodyOf(idO);
        Transform te = bodyE.transform, to = bodyO.transform;
        TargetPose(te, armE, to, armO, out Rot24 r, out Vec3 t, out Quaternion qDesE, out Vector3 pDesE);
        if (planned.HasValue)
        {
            r = planned.Value.Rotation; t = planned.Value.Translation;
            qDesE = to.rotation * QuatOf(r); pDesE = to.position + to.rotation * Vector(t);
        }
        pulling.Add(idE);
        if (!planned.HasValue) pulling.Add(idO);

        Rigidbody rootE = BodyOf(RootOf(idE)), rootO = BodyOf(RootOf(idO));
        if (rootE == null || rootO == null) return;
        bool moveE = planned.HasValue || rootE.mass <= rootO.mass;
        // The ship that moves, the pose it should reach, and the arm face it is judged by.
        Transform tm = moveE ? te : to;
        ShipPart armM = moveE ? armE : armO;
        Rigidbody mover = moveE ? rootE : rootO, other = moveE ? rootO : rootE;
        Quaternion qDes; Vector3 pDes;
        if (moveE) { qDes = qDesE; pDes = pDesE; }
        else
        {
            Quaternion qOinE = Quaternion.Inverse(QuatOf(r));
            Vector3 pOinE = -(qOinE * Vector(t));
            qDes = te.rotation * qOinE;
            pDes = te.position + te.rotation * pOinE;
        }
        Vector3 faceLocal = Vector(DockRules.FaceCentre(armM));
        Vector3 faceNow = tm.TransformPoint(faceLocal);
        Vector3 faceDes = pDes + qDes * faceLocal;
        Vector3 error = faceDes - faceNow;

        Quaternion dq = qDes * Quaternion.Inverse(tm.rotation);
        dq.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        if (float.IsNaN(axis.x) || axis.sqrMagnitude < 1e-8f) { axis = Vector3.up; angle = 0f; }

        Vector3 vRef = other.GetPointVelocity(faceNow), vNow = mover.GetPointVelocity(faceNow);
        mover.AddForce(DockRules.Pull(error.ToVec3(), (vNow - vRef).ToVec3()).ToVector3(), ForceMode.Acceleration);
        mover.AddTorque(DockRules.Twist((axis.normalized * (angle * Mathf.Deg2Rad)).ToVec3(), (mover.angularVelocity - other.angularVelocity).ToVec3()).ToVector3(), ForceMode.Acceleration);

        float relSpeed = (vNow - vRef).magnitude, relSpin = (mover.angularVelocity - other.angularVelocity).magnitude;
        if (DockRules.CanLock(error.magnitude, Mathf.Abs(angle), relSpeed) && relSpin < DockRules.LockSpin)
            Lock(idE, armE, idO, armO, r, t, rootE, rootO);
    }

    void Lock(int idE, ShipPart armE, int idO, ShipPart armO, Rot24 r, Vec3 t, Rigidbody rootE, Rigidbody rootO)
    {
        // Momentum is kept: the merged group moves with the mass-weighted speed of the two.
        float mE = rootE.mass, mO = rootO.mass, total = mE + mO;
        Vector3 v = (rootE.linearVelocity * mE + rootO.linearVelocity * mO) / total;
        Vector3 w = (rootE.angularVelocity * mE + rootO.angularVelocity * mO) / total;
        if (Graph.Add(idO, armO.Origin, idE, armE.Origin, new DockPose(r, t)) == null) return;
        mergeVelocity = v; mergeSpin = w; mergeShip = idE;
        runs.Remove(idE);
        engaged.Remove(idE); engaged.Remove(idO); manual.Remove(idE); manual.Remove(idO);
        foreach (int id in new[] { idE, idO })
        {
            VesselRecord rec = fleet.Roster.Find(id);
            Rigidbody b = BodyOf(id);
            if (rec != null && b != null && rec.Order.Kind == OrderKind.DockWith) // the flown ship's too: its Dock With is done (with Autopilot or by hand)
                rec.Order.SetMaintain(WorldOrigin.ToGalactic(b.worldCenterOfMass), new Quat4(b.rotation.x, b.rotation.y, b.rotation.z, b.rotation.w));
        }
        fleet.MarkDirty();
        Rigidbody dockBody = BodyOf(idE);
        if (dockBody != null)
        {
            Vector3 face = dockBody.transform.TransformPoint(Vector(DockRules.FaceCentre(armE)));
            WorldSound.Play(SoundBank.Get(GameSounds.Dock, () => ProceduralSounds.DockThunk), face, 1f, 1f, 50f, 600f);
            GameSounds.At(GameSounds.DockHiss, face, 1f, 1f, 50f);
            Juice.Docked(face, idE == fleet.Roster.PilotedId || idO == fleet.Roster.PilotedId || Graph.SameGroup(idE, fleet.Roster.PilotedId));
        }
        Ship player = Pilot.Ship;
        if (player != null) player.Assembly.Announce($"Docked: {fleet.NameOf(idE)} with {fleet.NameOf(idO)}");
    }

    /// <summary>Linked arms keep drawing their power from their own ship.</summary>
    void DrawPower()
    {
        broken.Clear();
        foreach (DockLink l in Graph.Links)
        {
            if (!DrawArm(l.ShipA, l.CellA) || !DrawArm(l.ShipB, l.CellB)) broken.Add(l);
        }
        // A link whose arm is gone (taken off, destroyed) lets the ships go.
        if (broken.Count > 0)
        {
            foreach (DockLink l in broken) Graph.Remove(l);
            UnformAll();
            fleet.MarkDirty();
        }
    }

    /// <summary>The arm at this cell draws its power from its ship; false when the ship is live and has no built arm there any more.</summary>
    bool DrawArm(int ship, Int3 cell)
    {
        ShipAssembly asm = AssemblyOf(ship);
        if (asm == null || asm.Design == null) return true; // not live: nothing to check
        ShipPart p = asm.Design.PartAt(cell);
        if (p == null || p.Kind != PartKind.DockingArm || !p.Built) return false;
        ShipPower power = PowerOf(ship);
        if (power != null) power.Draw(PowerUser.Clamps, p.Id, p.PowerUse);
        return true;
    }

    // ------------------------------------------------------------------ the Dock order

    /// <summary>One ship's way to a dock: the arms picked, the flight to them, and what it last looked round for. Kept between steps; lists are reused.</summary>
    sealed class DockRun
    {
        public int Target;
        public Ship Self, TargetShip;
        public readonly DockPlanner Planner = new DockPlanner();
        public readonly DockFlight Flight = new DockFlight();
        public readonly List<HullBox> Mine = new List<HullBox>(), Theirs = new List<HullBox>();
        public readonly List<ShipPart> TheirArms = new List<ShipPart>();
        public readonly List<DockObstacle> Others = new List<DockObstacle>();
        public readonly AutopilotGoal Goal = new AutopilotGoal { Kind = GoalKind.Dock }, Far = AutopilotGoal.FlyTo(GalacticPosition.Zero);
        /// <summary>Names a rock at a point near the target (its frame), for the planner.</summary>
        public System.Func<Vec3, string> Blocked;
        public float NextLook, NextChoice, SteppedAt = -100f, Reach;
        public int Signature;
        public string Refused, Why;
        public bool Unpowered, Turning;
        /// <summary>The status line, made again only when what it says changes.</summary>
        public string Line; public int LineKey;

        /// <summary>Its order flew this step.</summary>
        public bool Current => Time.time - SteppedAt < 0.1f;
    }

    readonly Dictionary<int, DockRun> runs = new Dictionary<int, DockRun>();
    readonly Dictionary<int, DockPose> hullPoses = new Dictionary<int, DockPose>();
    readonly List<int> hullGroup = new List<int>(), targetGroup = new List<int>(), reachGroup = new List<int>();
    readonly List<BodyWeld> hullWelds = new List<BodyWeld>();
    /// <summary>Other ships nearer the target than this (metres) are flown round, and their way in is checked.</summary>
    const float ShipsNear = 100f;
    static readonly Collider[] clearance = new Collider[32];

    /// <summary>
    /// What a ship with a Dock order (or a Fetch ship going to recharge) flies this step: DockPlanner picks its arm, the target's arm and the roll, DockFlight
    /// flies it round to the arm's axis and straight in, and EngageStep pulls and locks that pair. False, with the reason, when it can't dock; while it only
    /// has to wait the goal keeps it beside the target. Status fits the Fleet menu.
    /// </summary>
    public bool PlanDock(Ship v, int targetId, out AutopilotGoal goal, out string status)
    {
        goal = null;
        int self = v.Record.Id;
        targetId = fleet.Roster.Resolve(targetId);
        float now = Time.time;
        if (!runs.TryGetValue(self, out DockRun run))
        {
            run = NewRun();
            runs[self] = run;
        }
        if (run.Target != targetId || run.Self != v || now - run.SteppedAt > 1f) // another target, or the order was given afresh
        {
            run.Target = targetId; run.Self = v;
            run.Flight.Reset();
            run.NextLook = run.NextChoice = 0f; run.Signature = 0;
            run.Unpowered = run.Turning = false; run.Why = null; run.Line = null;
        }
        run.SteppedAt = now;
        Rigidbody bodyO = BodyOf(targetId);
        bool look = now >= run.NextLook;
        if (look)
        {
            run.NextLook = now + 0.25f;
            run.Refused = Graph.SameGroup(self, targetId) ? "Docked with " + fleet.NameOf(targetId) : CanDock(self, targetId);
        }
        if (run.Refused != null) { run.Flight.Reset(); status = run.Refused; return false; }
        if (bodyO == null)
        {
            run.Flight.Reset();
            VesselRecord far = fleet.Roster.Find(targetId);
            if (far == null) { status = "It is gone"; return false; }
            run.Far.Point = far.Position;
            goal = run.Far;
            status = Say(run, 1, Mathf.RoundToInt(v.Autopilot.Distance / 10f) * 10, null);
            return true;
        }
        Rigidbody mover = BodyHolds.Mover(bodyO.transform);
        if (mover == null) mover = bodyO;
        float spin = mover.angularVelocity.magnitude;
        run.Turning = run.Flight.Stage != DockStage.GoingIn && spin > (run.Turning ? DockFlight.TurningTarget * 0.5f : DockFlight.TurningTarget);
        if (look) LookRound(run, v, bodyO.transform);

        string thrust = run.Flight.Stage == DockStage.GoingIn ? null : NoSteering(v.Flight);
        goal = run.Goal;
        goal.Body = mover; goal.Frame = bodyO.transform; goal.Docking = run.Flight; goal.ArmsReach = run.Reach;
        goal.Settle = !run.Flight.Ready || run.Turning || thrust != null;
        if (thrust != null) status = thrust;
        else if (!run.Flight.Ready) status = run.Why ?? Say(run, 2, 0, null);
        else if (run.Turning) status = Say(run, 3, 0, null);
        else if (LowPower(v) is string low) status = low;
        else if (run.Unpowered && run.Flight.Stage == DockStage.GoingIn) status = "Docking arm has no power";
        else status = run.Flight.Stage == DockStage.GoingRound ? Say(run, 4, Mathf.CeilToInt(run.Flight.Left), null) : Say(run, run.Flight.Stage == DockStage.LiningUp ? 5 : 6, 0, null);
        return true;
    }

    /// <summary>Apart, so that only a new run (not every step) makes the delegate.</summary>
    DockRun NewRun()
    {
        var run = new DockRun { Target = -1 };
        run.Blocked = p => RockAt(run, p);
        return run;
    }

    /// <summary>The status line of a docking ship, in about 40 characters; the string is kept until it says something else.</summary>
    string Say(DockRun run, int what, int metres, string who)
    {
        int key = what * 1000003 + metres * 31 + (who != null ? who.GetHashCode() : 0);
        if (run.Line != null && run.LineKey == key) return run.Line;
        run.LineKey = key;
        string target = fleet.NameOf(run.Target);
        switch (what)
        {
            case 1: run.Line = $"Flying to {target}, {metres:N0} m"; break;
            case 2: run.Line = "Docking with " + target; break;
            case 3: run.Line = $"Waiting: {target} is turning"; break;
            case 4: run.Line = $"Docking with {target}, {metres:N0} m"; break;
            case 5: run.Line = $"Docking with {target}: lining up"; break;
            case 6: run.Line = $"Docking with {target}: going in"; break;
            case 7: run.Line = $"No room at {target}'s free arms"; break;
            case 8: run.Line = $"Waiting for a free arm on {target}"; break;
            default: run.Line = $"Waiting: {who} is in the way"; break;
        }
        return run.Line;
    }

    /// <summary>A few times a second: the ships near the target, and until it is on the last metres whether another pair of arms is better (or this one is blocked now).</summary>
    void LookRound(DockRun run, Ship v, Transform frame)
    {
        int self = v.Record.Id;
        Graph.Group(self, hullGroup);
        Graph.Group(run.Target, targetGroup);
        run.TargetShip = fleet.LiveShip(run.Target);
        run.Others.Clear();
        foreach (Ship s in Ship.All)
        {
            if (s == null || s.Body == null || s.Record == null || hullGroup.Contains(s.Record.Id) || targetGroup.Contains(s.Record.Id)) continue;
            Vector3 at = s.Body.worldCenterOfMass;
            if ((at - frame.position).sqrMagnitude > ShipsNear * ShipsNear) continue;
            run.Others.Add(new DockObstacle(frame.InverseTransformPoint(at).ToVec3(), s.Radius, s.Record.Name));
        }

        int signature = Graph.Revision * 397 + 1;
        foreach (int id in hullGroup) signature = signature * 31 + PartsOf(id);
        foreach (int id in targetGroup) signature = signature * 31 + PartsOf(id);
        bool changedShape = signature != run.Signature;
        if (!changedShape && (run.Flight.Stage == DockStage.GoingIn && run.Flight.Ready || Time.time < run.NextChoice))
        {
            if (run.Flight.Ready) { run.Planner.Surround(run.Others); run.Flight.SetAround(run.Planner.Around); }
            return;
        }
        run.NextChoice = Time.time + (run.Flight.Ready ? 2f : 1f);
        if (changedShape)
        {
            run.Signature = signature;
            Boxes(self, hullGroup, run.Mine);
            Boxes(run.Target, targetGroup, run.Theirs);
        }

        // The target's free arms, less the ones other ships are already flying to.
        List<ShipPart> own = FreeArms(self);
        run.TheirArms.Clear();
        run.TheirArms.AddRange(FreeArms(run.Target));
        int free = run.TheirArms.Count;
        foreach (KeyValuePair<int, DockRun> other in runs)
            if (other.Key != self && other.Value.Target == run.Target && other.Value.Current && other.Value.Flight.Ready) run.TheirArms.Remove(other.Value.Flight.Choice.Theirs);

        Vec3 centre = v.Body.centerOfMass.ToVec3();
        DockChoice? keep = run.Flight.Ready ? run.Flight.Choice : (DockChoice?)null;
        if (run.Planner.Choose(run.Mine, centre, own, frame.InverseTransformPoint(v.Body.worldCenterOfMass).ToVec3(), run.Theirs, run.TheirArms, run.Others, run.Blocked,
                               out DockChoice choice, out string why, HeldReach(v, centre), keep))
        {
            run.Flight.Take(choice, run.Theirs, run.Planner.Around);
            run.Reach = Mathf.Max(DockRules.Reach(choice.Mine.Tier), DockRules.Reach(choice.Theirs.Tier));
            run.Why = null;
            return;
        }
        run.Flight.Reset();
        run.Line = null;
        run.Why = why != null ? Say(run, 9, 0, why) : Say(run, run.TheirArms.Count < free ? 8 : 7, 0, null);
    }

    ShipDesign DesignOf(int id)
    {
        ShipAssembly a = AssemblyOf(id);
        return a != null ? a.Design : fleet.Roster.Find(id)?.Design;
    }

    int PartsOf(int id) { ShipDesign d = DesignOf(id); return d != null ? d.Parts.Count * 16 + id : id; }

    /// <summary>The boxes of every ship of a group, in one of its ships' frame.</summary>
    void Boxes(int frame, List<int> group, List<HullBox> into)
    {
        into.Clear();
        Graph.Poses(frame, hullPoses);
        foreach (int id in group) if (hullPoses.TryGetValue(id, out DockPose pose)) DockHull.Add(DesignOf(id), pose, into);
    }

    /// <summary>How far a rock in the ship's clamps reaches from its centre of mass: the way round must clear the target with it. (0 with none.)</summary>
    float HeldReach(Ship v, Vec3 centre)
    {
        if (v.Clamps == null) return 0f;
        hullWelds.Clear();
        v.Clamps.CollectWelds(hullWelds);
        float most = 0f;
        foreach (BodyWeld w in hullWelds) if (w.Alive) most = Mathf.Max(most, (w.LocalCentre.ToVec3() - centre).Magnitude + w.Radius);
        return most;
    }

    /// <summary>What isn't a ship (those are the planner's own business) at a point near the target: "an asteroid", or null when it is clear.</summary>
    string RockAt(DockRun run, Vec3 point)
    {
        Rigidbody target = BodyOf(run.Target);
        if (target == null || run.Self == null) return null;
        float radius = Mathf.Clamp(run.Self.Radius * 0.5f, 1f, 3f);
        int n = Physics.OverlapSphereNonAlloc(target.transform.TransformPoint(point.ToVector3()), radius, clearance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Rigidbody rb = clearance[i].attachedRigidbody;
            if (rb == null) { if (clearance[i].GetComponentInParent<AsteroidBody>() != null) return "an asteroid"; continue; }
            if (rb.mass < 5f && !rb.isKinematic) continue; // chips and slugs
            Rigidbody mover = BodyHolds.Mover(rb.transform); // a rock held by a ship goes with it
            if (mover != null && mover.TryGetComponent(out Ship _)) continue;
            return "an asteroid";
        }
        return null;
    }

    /// <summary>Why the ship can't be lined up with an arm (it needs some thrust all six ways, or it can't get onto the arm's axis and stop on it), or null.</summary>
    static string NoSteering(ShipFlight flight)
    {
        float all = 0f;
        bool dead = false;
        for (int i = 0; i < ShipDirs.Count; i++) { float a = flight.UsableAcceleration(i); all += a; dead |= a < AutopilotMath.NoThrust; }
        if (!dead) return null;
        if (flight.PropellantOut) return "Out of propellant: can't line up";
        if (flight.PhotonsUnpowered) return "Thrusters have no power";
        if (flight.ThrustersShutDown > 0) return "Thrusters too hot: waiting";
        return all > 0f ? "Needs thrusters all six ways to dock" : null; // none at all: it hasn't flown a step yet
    }

    /// <summary>Why a ship is slow to its docking partner (an empty battery), or null.</summary>
    static string LowPower(Ship v)
    {
        ShipPower power = v.Power;
        return power != null && power.Capacity > 0f && power.Stored < power.Capacity * 0.02f ? "Battery empty: waiting for power" : null;
    }

    /// <summary>How far a ship and every ship docked with it reach from the centre of mass they move about.</summary>
    public float RadiusOf(Ship v)
    {
        if (v.Record == null || fleet == null || !Graph.IsDocked(v.Record.Id)) return v.Radius;
        Vector3 from = v.Body.worldCenterOfMass; // what a follower measures its distance from
        Graph.Group(v.Record.Id, reachGroup);
        float most = v.Radius;
        foreach (int id in reachGroup)
        {
            Ship s = fleet.LiveShip(id);
            if (s != null && s.Assembly != null && s.Assembly.Stats != null) most = Mathf.Max(most, (s.transform.TransformPoint(s.Assembly.Stats.BoundsMiddle.ToVector3()) - from).magnitude + s.Radius);
        }
        return most;
    }
}
