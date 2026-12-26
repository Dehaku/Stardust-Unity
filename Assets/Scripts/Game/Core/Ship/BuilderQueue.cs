using System;
using System.Collections.Generic;

/// <summary>Where a build job is: waiting for a free drone, the drone flying out, working, or flying home.</summary>
public enum BuildJobPhase
{
    Waiting,
    Outbound,
    Working,
    Returning,
    Done,
}

/// <summary>
/// One piece of work for a Builder drone: build a scaffold, or take a built part off the ship. The drone flies a cubic Bezier arc from its
/// bay (Launch, leaving along Outward) to hover beside the part (Hover, arriving along HoverOut); PathPoint gives the point on it, in the
/// ship's local frame in metres, so the visuals can follow the moving ship.
/// </summary>
public sealed class BuildJob
{
    public ShipPart Part { get; internal set; }
    /// <summary>Takes a built part off the ship (and brings it home) instead of building a scaffold.</summary>
    public bool IsRemoval { get; internal set; }
    public BuildJobPhase Phase { get; internal set; }
    /// <summary>The part's id of the bay whose drone has this job; 0 while waiting.</summary>
    public int BayId { get; internal set; }
    /// <summary>The ship the drone came from: this queue's own ship (its SelfId, or 0), or a ship docked to it that lent the drone (DronePool).</summary>
    public int BayShipId { get; internal set; }
    /// <summary>Seconds into the current phase, and how long the phase takes (flights depend on the distance).</summary>
    public float Elapsed { get; internal set; }
    public float Duration { get; internal set; }
    /// <summary>The tier of the drone doing the job (its bay's tier), fixed when it launches; 0 while waiting.</summary>
    public int DroneTier { get; internal set; }
    /// <summary>How long a flight out (or home) takes, fixed when the drone launches.</summary>
    public float FlightSeconds { get; internal set; }
    public Vec3 Launch { get; internal set; }
    public Vec3 Outward { get; internal set; }
    public Vec3 Hover { get; internal set; }
    public Vec3 HoverOut { get; internal set; }
    /// <summary>The job was dropped (scaffold cancelled, part destroyed): the drone is flying home empty-handed.</summary>
    public bool Cancelled { get; internal set; }
    /// <summary>A removal's part is off the ship and the drone is carrying it home.</summary>
    public bool Carrying { get; internal set; }
    /// <summary>Removal only: the part has been waiting at the end of its work for an earlier removal to clear the way.</summary>
    public bool Blocked { get; internal set; }

    public bool HasDrone => Phase != BuildJobPhase.Waiting && Phase != BuildJobPhase.Done;
    /// <summary>How far through the whole drone's work on the part: 0 before it arrives, 1 when done.</summary>
    public float WorkFraction => Phase == BuildJobPhase.Working ? Clamp01(Elapsed / Duration) : Phase == BuildJobPhase.Returning || Phase == BuildJobPhase.Done ? 1f : 0f;
    /// <summary>How far along its flight the drone is, 0 at its bay and 1 at the part (Outbound and Returning).</summary>
    public float FlightFraction => Phase == BuildJobPhase.Outbound ? Clamp01(Elapsed / Duration) : Phase == BuildJobPhase.Returning ? 1f - Clamp01(Elapsed / Duration) : Phase == BuildJobPhase.Working ? 1f : 0f;

    /// <summary>The point at t (0 at the bay, 1 at the hover point) on the flight path.</summary>
    public Vec3 PathPoint(float t)
    {
        float Reach = 2.5f * PartDef.DroneScaleAt(DroneTier); // how far the arc leaves the bay and arrives, in metres (a big drone swings wider)
        Vec3 p0 = Launch, p1 = Launch + Outward * Reach, p2 = Hover + HoverOut * Reach, p3 = Hover;
        float u = 1f - t;
        return p0 * (u * u * u) + p1 * (3f * u * u * t) + p2 * (3f * u * t * t) + p3 * (t * t * t);
    }

    static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}

/// <summary>
/// The ships of one docked group, whose Builder bays and cockpits lend their drones to each other's work: a ship with no bay of its own (a
/// new one started on a docking arm) is built by the drones of the ships it is docked to. Each member's pose is its place in the group's
/// root frame (DockGraph.Poses), so a lent drone flies from its own bay, mapped into the frame of the ship it works on, and a new
/// part is kept off the other ships' parts (DockedRoom). The game fills it
/// every frame (DockGroups); Plain C#, tested in EditMode.
/// </summary>
public sealed class DronePool
{
    public sealed class Member
    {
        public int ShipId;
        public BuilderQueue Queue;
        public DockPose Pose;
        /// <summary>What the ship is called, for messages ("Overlaps Clamp 1's battery").</summary>
        public string Name;
    }

    readonly List<Member> members = new List<Member>();
    int count;

    public int Count => count;
    public Member this[int i] => members[i];

    /// <summary>Starts filling the pool again (the members of the last fill are forgotten; their queues are left as they are).</summary>
    public void Begin() => count = 0;

    /// <summary>Adds a ship of the group: its queue joins the pool (Pool, SelfId) at its pose in the root's frame.</summary>
    public void Add(int shipId, BuilderQueue queue, DockPose pose, string name = null)
    {
        if (count == members.Count) members.Add(new Member());
        Member m = members[count++];
        m.ShipId = shipId; m.Queue = queue; m.Pose = pose; m.Name = name;
        queue.SelfId = shipId;
        queue.Pool = this;
    }

    public Member Find(int shipId)
    {
        for (int i = 0; i < count; i++) if (members[i].ShipId == shipId) return members[i];
        return null;
    }

    /// <summary>The pose of ship From in ship To's frame (identity when either is not in the pool).</summary>
    public DockPose Between(int from, int to)
    {
        Member a = Find(from), b = Find(to);
        return a == null || b == null ? DockPose.Identity : b.Pose.Inverse.Then(a.Pose);
    }

    /// <summary>How many drones of this ship's bay are out, on any ship of the group.</summary>
    public int OutFrom(int shipId, int bayId)
    {
        int n = 0;
        for (int i = 0; i < count; i++)
        {
            BuilderQueue q = members[i].Queue;
            n += q.CountOut(shipId, bayId);
            if (members[i].ShipId == shipId) n += q.CountOut(0, bayId); // sent before the ship had a name
        }
        return n;
    }

    /// <summary>The middle of the whole group, in this ship's frame (drones leave and hover on the side away from it).</summary>
    public Vec3 Centre(int shipId)
    {
        Vec3 sum = Vec3.Zero;
        int n = 0;
        for (int i = 0; i < count; i++) { sum = sum + Between(members[i].ShipId, shipId).Apply(members[i].Queue.DesignCentre()); n++; }
        return n > 0 ? sum * (1f / n) : Vec3.Zero;
    }
}

/// <summary>
/// The Builder bays' work (IDEAS.md): jobs wait in first in, first out order; each takes one drone of a built Builder bay or cockpit (Drones
/// each, nearest one with a drone at home; a Builder bay holds its blocks plus its tier). The drone flies out, works for the part's Build Seconds by its bay's drone tier (1 second when the drone out-tiers the part; half that to take a part off), and flies
/// home. A built scaffold starts working when the drone is done; a removed part leaves the design when the drone has taken it off and
/// is handed over (Delivered) when the drone docks. With no bay, jobs just wait. Plain C#, so the rules are tested in EditMode; the
/// caller feeds it time and says whether the ship has power (unpowered drones hold still).
/// </summary>
public sealed class BuilderQueue
{
    /// <summary>How fast a drone flies, in metres per second.</summary>
    public const float DroneSpeed = 8f;
    /// <summary>The shortest flight, in seconds.</summary>
    public const float MinFlightSeconds = 0.8f;
    /// <summary>The arc is longer than the straight line by about this much.</summary>
    const float PathFactor = 1.35f;
    /// <summary>A removal takes this share of the part's Build Seconds.</summary>
    public const float RemovalShare = 0.5f;
    /// <summary>How far outside the part's face the drone hovers, in metres.</summary>
    const float HoverGap = 1.2f;

    static readonly Int3[] Directions =
    {
        new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };

    readonly ShipDesign design;
    readonly List<BuildJob> jobs = new List<BuildJob>();

    /// <summary>The roster id of this queue's ship (0 until a DronePool names it).</summary>
    public int SelfId { get; internal set; }
    /// <summary>
    /// The docked group this ship is in, whose Builder bays and cockpits all lend their drones to every ship of the group (null: undocked,
    /// only its own). Set every frame by the game (DockGroups).
    /// </summary>
    public DronePool Pool { get; internal set; }

    /// <summary>Takes the ship out of its pool (it undocked); a lent drone still out goes back where it came from.</summary>
    public void LeavePool() => Pool = null;

    bool IsOwn(int shipId) => shipId == 0 || shipId == SelfId;

    public BuilderQueue(ShipDesign design) { this.design = design; }

    public ShipDesign Design => design;
    /// <summary>Every job that isn't finished, oldest first.</summary>
    public IReadOnlyList<BuildJob> Jobs => jobs;

    /// <summary>A scaffold finished building.</summary>
    public event Action<ShipPart> Built;
    /// <summary>A drone took a part off the ship (it is out of the design now); the drone carries it home.</summary>
    public event Action<BuildJob> TakenOff;
    /// <summary>A drone carrying a removed part docked: the part goes to the Supply now.</summary>
    public event Action<BuildJob> Delivered;
    /// <summary>A removal couldn't go ahead after all (it would split the ship now); the reason.</summary>
    public event Action<BuildJob, string> Refused;

    // ------------------------------------------------------------------ bays and counts

    /// <summary>Whether any Builder bay or cockpit is built (anything that holds drones).</summary>
    public bool HasBay { get { foreach (ShipDesign d in Designs()) foreach (ShipPart p in d.Parts) if (p.Def.HoldsDrones && p.Built) return true; return false; } }

    /// <summary>The drones the built bays and the cockpit hold (docked: of every ship in the group).</summary>
    public int DroneCount { get { int n = 0; foreach (ShipDesign d in Designs()) foreach (ShipPart p in d.Parts) if (p.Def.HoldsDrones && p.Built) n += p.Drones; return n; } }

    /// <summary>Drones that are out (flying, working or coming home): on this ship's work, or docked, on the whole group's.</summary>
    public int DronesBusy
    {
        get
        {
            if (Pool == null) return OwnBusy;
            int n = 0;
            for (int i = 0; i < Pool.Count; i++) n += Pool[i].Queue.OwnBusy;
            return n;
        }
    }

    /// <summary>Drones out on this ship's own work, wherever they came from.</summary>
    public int OwnBusy { get { int n = 0; foreach (BuildJob j in jobs) if (j.HasDrone) n++; return n; } }

    /// <summary>How many of this ship's own bay's drones are out (on its work, or lent to a ship docked to it).</summary>
    public int OutFrom(ShipPart bay) => Pool != null ? Pool.OutFrom(SelfId, bay.Id) : CountOut(0, bay.Id) + (SelfId != 0 ? CountOut(SelfId, bay.Id) : 0);

    internal int CountOut(int shipId, int bayId)
    {
        int n = 0;
        foreach (BuildJob j in jobs) if (j.HasDrone && j.BayId == bayId && j.BayShipId == shipId) n++;
        return n;
    }

    /// <summary>Unfinished jobs on this ship and, docked, on every ship of the group.</summary>
    public int GroupJobs
    {
        get
        {
            if (Pool == null) return jobs.Count;
            int n = 0;
            for (int i = 0; i < Pool.Count; i++) n += Pool[i].Queue.jobs.Count;
            return n;
        }
    }

    /// <summary>Jobs still waiting for a drone, on this ship and, docked, on every ship of the group.</summary>
    public int GroupWaiting
    {
        get
        {
            if (Pool == null) return Waiting;
            int n = 0;
            for (int i = 0; i < Pool.Count; i++) n += Pool[i].Queue.Waiting;
            return n;
        }
    }

    /// <summary>The lowest and highest tier of the drones out on this ship's work (docked: on the whole group's); 0 and 0 when none is.</summary>
    public void TiersOut(out int lowest, out int highest)
    {
        lowest = int.MaxValue; highest = 0;
        if (Pool == null) AddTiers(ref lowest, ref highest);
        else for (int i = 0; i < Pool.Count; i++) Pool[i].Queue.AddTiers(ref lowest, ref highest);
        if (highest == 0) lowest = 0;
    }

    void AddTiers(ref int lowest, ref int highest)
    {
        foreach (BuildJob j in jobs)
            if (j.HasDrone) { lowest = Math.Min(lowest, j.DroneTier); highest = Math.Max(highest, j.DroneTier); }
    }

    IEnumerable<ShipDesign> Designs()
    {
        if (Pool == null) { yield return design; yield break; }
        for (int i = 0; i < Pool.Count; i++) yield return Pool[i].Queue.design;
    }

    /// <summary>Jobs still waiting for a drone.</summary>
    public int Waiting { get { int n = 0; foreach (BuildJob j in jobs) if (j.Phase == BuildJobPhase.Waiting) n++; return n; } }

    /// <summary>How many bays (or the cockpit) have a drone out.</summary>
    public int BaysWithDronesOut
    {
        get
        {
            var seen = new HashSet<int>();
            foreach (BuildJob j in jobs) if (j.HasDrone) seen.Add(j.BayId);
            return seen.Count;
        }
    }

    /// <summary>The ship's heat: a dock that is shut down by heat launches no drone, draws nothing, and its drones out hold still. Null: never.</summary>
    public IShipHeat Heat { get; set; }

    /// <summary>Says a bay is switched Off (PartState.On): its drones hold still and it launches none.</summary>
    public Func<ShipPart, bool> Off { get; set; }

    bool Paused(ShipPart dock) => dock != null && ((Heat != null && Heat.IsShutdown(dock)) || (Off != null && Off(dock)));

    /// <summary>The bay a job's drone came from is paused (too hot, or Off), on whichever ship it is.</summary>
    bool JobPaused(BuildJob j)
    {
        if (IsOwn(j.BayShipId)) return Paused(DockById(j.BayId));
        BuilderQueue lender = Pool?.Find(j.BayShipId)?.Queue;
        return lender != null && lender.Paused(lender.DockById(j.BayId));
    }

    /// <summary>What the drones out draw together, in kW: PartDef.PowerPerDrone (50) for each, whichever bay or the cockpit they came from (a dock too hot to work draws nothing).</summary>
    public float PowerDraw
    {
        get
        {
            float kW = 0f;
            foreach (BuildJob j in jobs)
                if (j.HasDrone && !JobPaused(j)) kW += PartDef.PowerPerDrone; // a lent drone draws from the ship it works on
            return kW;
        }
    }

    // A live job still has its work to do: waiting, flying out or working (not coming home, not dropped).
    static bool IsLive(BuildJob j) => !j.Cancelled && (j.Phase == BuildJobPhase.Waiting || j.Phase == BuildJobPhase.Outbound || j.Phase == BuildJobPhase.Working);

    /// <summary>The job that is still to build or remove this part, or null.</summary>
    public BuildJob JobFor(ShipPart part)
    {
        foreach (BuildJob j in jobs) if (j.Part == part && IsLive(j)) return j;
        return null;
    }

    /// <summary>Whether a drone is going to take this part off the ship.</summary>
    public bool IsRemovalQueued(ShipPart part)
    {
        BuildJob j = JobFor(part);
        return j != null && j.IsRemoval;
    }

    /// <summary>The parts waiting to be taken off (what a new removal must also leave out of the ship's connectivity).</summary>
    public List<ShipPart> QueuedRemovals()
    {
        var list = new List<ShipPart>();
        foreach (BuildJob j in jobs) if (j.IsRemoval && IsLive(j)) list.Add(j.Part);
        return list;
    }

    // ------------------------------------------------------------------ queueing

    /// <summary>Queues the building of a scaffold that is in the design.</summary>
    public BuildJob QueueBuild(ShipPart scaffold)
    {
        var job = new BuildJob { Part = scaffold };
        jobs.Add(job);
        return job;
    }

    /// <summary>
    /// Queues taking a built part off the ship. The caller checks the grid rules first (ShipDesign.CanRemove with QueuedRemovals). Null if
    /// a drone is already on that part.
    /// </summary>
    public BuildJob QueueRemoval(ShipPart part)
    {
        if (JobFor(part) != null) return null;
        var job = new BuildJob { Part = part, IsRemoval = true };
        jobs.Add(job);
        return job;
    }

    /// <summary>
    /// Drops the job on a part (a scaffold cancelled, a part destroyed): a waiting job just goes; a drone already out flies home empty-handed.
    /// </summary>
    public void Drop(ShipPart part)
    {
        for (int i = jobs.Count - 1; i >= 0; i--)
        {
            BuildJob j = jobs[i];
            if (j.Part != part || !IsLive(j)) continue;
            if (j.Phase == BuildJobPhase.Waiting) { jobs.RemoveAt(i); continue; }
            float flown = j.Phase == BuildJobPhase.Outbound ? j.Elapsed : j.FlightSeconds; // the way back starts where it is now
            j.Cancelled = true;
            j.Phase = BuildJobPhase.Returning;
            j.Duration = j.FlightSeconds;
            j.Elapsed = j.FlightSeconds - flown;
        }
    }

    /// <summary>
    /// Takes back a queued removal: a waiting job just goes, a drone already out turns round and flies home empty-handed, and the part
    /// stays. False if no removal was queued on it (or the drone has already taken it off the ship).
    /// </summary>
    public bool CancelRemoval(ShipPart part)
    {
        if (!IsRemovalQueued(part)) return false;
        Drop(part);
        return true;
    }

    /// <summary>
    /// The ship is being swapped for another one (the player flies a different ship): no drone is out any more. A part a drone is carrying home is
    /// handed over now (Delivered); every other job is dropped, so a scaffold stays a scaffold and a part waiting to be taken off stays on the ship.
    /// </summary>
    public void Settle()
    {
        foreach (BuildJob j in jobs.ToArray())
            if (j.Carrying) { j.Carrying = false; Delivered?.Invoke(j); }
        jobs.Clear();
    }

    /// <summary>Whether a drone is carrying a removed part of this kind and tier home (it joins the Supply when the drone docks).</summary>
    public bool IsCarrying(PartKind kind, int tier = 1)
    {
        foreach (BuildJob j in jobs) if (j.Carrying && j.Part.Kind == kind && j.Part.Tier == tier) return true;
        return false;
    }

    // ------------------------------------------------------------------ running

    /// <summary>Advances the drones by dt seconds. Unpowered, they launch (if a drone is free) but hold still.</summary>
    public void Update(float dt, bool powered)
    {
        // A bay that is gone (or the docked ship that lent it undocked) takes its drone's unfinished work back to the queue; a lent drone
        // already flying home is simply back.
        foreach (BuildJob j in jobs)
        {
            if (!j.HasDrone || BayOf(j.BayShipId, j.BayId) != null) continue;
            if (j.Phase == BuildJobPhase.Returning)
            {
                if (IsOwn(j.BayShipId)) continue;
                j.Phase = BuildJobPhase.Done;
                if (j.Carrying) { j.Carrying = false; Delivered?.Invoke(j); }
                continue;
            }
            j.Phase = BuildJobPhase.Waiting; j.BayId = 0; j.BayShipId = 0; j.Elapsed = 0f;
        }
        jobs.RemoveAll(j => j.Phase == BuildJobPhase.Done);

        for (int i = 0; i < jobs.Count; i++)
        {
            BuildJob j = jobs[i];
            if (j.Phase != BuildJobPhase.Waiting) continue;
            if (!PickBay(j.Part, out int shipId, out ShipPart bay)) break; // none free: first in, first out, so none behind it can go either
            Launch(j, shipId, bay);
        }

        if (powered && dt > 0f)
        {
            for (int i = 0; i < jobs.Count; i++)
                if (!JobPaused(jobs[i])) Advance(jobs[i], dt);
            jobs.RemoveAll(j => j.Phase == BuildJobPhase.Done);
        }
    }

    void Launch(BuildJob job, int shipId, ShipPart bay)
    {
        Vec3 middle = Pool != null ? Pool.Centre(SelfId) : DesignCentre();
        Int3 out1 = FreeDirection(job.Part, middle);
        job.BayId = bay.Id;
        job.BayShipId = shipId;
        job.DroneTier = bay.DroneTier;
        if (IsOwn(shipId))
        {
            job.Launch = bay.Center;
            job.Outward = new Vec3(FreeDirection(bay, middle));
        }
        else
        {
            // A lent drone leaves its own ship's bay: where that is, and the way out of it, in this ship's frame.
            BuilderQueue lender = Pool.Find(shipId).Queue;
            DockPose toHere = Pool.Between(shipId, SelfId);
            job.Launch = toHere.Apply(bay.Center);
            job.Outward = toHere.Rotation.Rotate(new Vec3(lender.FreeDirection(bay, lender.DesignCentre())));
        }
        job.HoverOut = new Vec3(out1);
        job.Hover = job.Part.Center + job.HoverOut * (Extent(job.Part, out1) * 0.5f + HoverGap * PartDef.DroneScaleAt(job.DroneTier));
        job.FlightSeconds = Math.Max(MinFlightSeconds, (job.Hover - job.Launch).Magnitude * PathFactor / DroneSpeed);
        job.Phase = BuildJobPhase.Outbound;
        job.Elapsed = 0f;
        job.Duration = job.FlightSeconds;
    }

    void Advance(BuildJob job, float dt)
    {
        if (!job.HasDrone) return;
        job.Elapsed += dt;
        while (job.Elapsed >= job.Duration && job.Phase != BuildJobPhase.Done)
        {
            float left = job.Elapsed - job.Duration;
            switch (job.Phase)
            {
                case BuildJobPhase.Outbound:
                    job.Phase = BuildJobPhase.Working;
                    job.Duration = WorkSeconds(job);
                    job.Elapsed = left;
                    break;
                case BuildJobPhase.Working:
                    if (!FinishWork(job)) { job.Elapsed = job.Duration; return; }
                    job.Phase = BuildJobPhase.Returning;
                    job.Duration = job.FlightSeconds;
                    job.Elapsed = left;
                    break;
                case BuildJobPhase.Returning:
                    job.Phase = BuildJobPhase.Done;
                    if (job.Carrying) { job.Carrying = false; Delivered?.Invoke(job); }
                    break;
            }
        }
    }

    float WorkSeconds(BuildJob job) => job.Part.BuildSecondsBy(Math.Max(1, job.DroneTier)) * (job.IsRemoval ? RemovalShare : 1f);

    /// <summary>The drone has finished its work. False: a removal has to wait for an earlier one to clear the way.</summary>
    bool FinishWork(BuildJob job)
    {
        if (!job.IsRemoval)
        {
            job.Part.Built = true;
            Built?.Invoke(job.Part);
            return true;
        }
        if (!design.Remove(job.Part, out string why))
        {
            // Another removal queued before this one may have to go first; with none ahead of it, it can never go.
            foreach (BuildJob other in jobs)
            {
                if (other == job) break;
                if (other.IsRemoval && IsLive(other)) { job.Blocked = true; return false; }
            }
            job.Cancelled = true;
            Refused?.Invoke(job, why);
            return true;
        }
        job.Blocked = false;
        job.Carrying = true;
        TakenOff?.Invoke(job);
        return true;
    }

    ShipPart BayById(int id)
    {
        ShipPart p = DockById(id);
        return p != null && p.Built ? p : null;
    }

    /// <summary>A built bay of this ship, or of the docked ship that lent it (null when it is gone or that ship isn't docked any more).</summary>
    ShipPart BayOf(int shipId, int id)
    {
        if (IsOwn(shipId)) return BayById(id);
        return Pool?.Find(shipId)?.Queue.BayById(id);
    }

    ShipPart DockById(int id)
    {
        foreach (ShipPart p in design.Parts) if (p.Id == id && p.Def.HoldsDrones) return p;
        return null;
    }

    /// <summary>
    /// The built bay with a drone at home that holds the highest tier of drone (the nearest the part among equals): this ship's, or docked,
    /// any ship's in the group (a drone lent out is out for its own ship too). False when there is none.
    /// </summary>
    bool PickBay(ShipPart part, out int bestShip, out ShipPart best)
    {
        best = null; bestShip = 0;
        float bestDistance = float.MaxValue;
        if (Pool == null)
        {
            foreach (ShipPart bay in design.Parts)
            {
                if (!bay.Def.HoldsDrones || !bay.Built || Paused(bay) || OutFrom(bay) >= bay.Drones) continue;
                Consider(bay, bay.Center, SelfId, ref best, ref bestShip, ref bestDistance);
            }
            return best != null;
        }
        for (int i = 0; i < Pool.Count; i++)
        {
            DronePool.Member m = Pool[i];
            DockPose toHere = Pool.Between(m.ShipId, SelfId);
            foreach (ShipPart bay in m.Queue.design.Parts)
            {
                if (!bay.Def.HoldsDrones || !bay.Built || m.Queue.Paused(bay) || Pool.OutFrom(m.ShipId, bay.Id) >= bay.Drones) continue;
                Consider(bay, toHere.Apply(bay.Center), m.ShipId, ref best, ref bestShip, ref bestDistance);
            }
        }
        return best != null;

        void Consider(ShipPart bay, Vec3 at, int shipId, ref ShipPart b, ref int bShip, ref float bDistance)
        {
            float d = (at - part.Center).SqrMagnitude;
            if (b == null || bay.DroneTier > b.DroneTier || (bay.DroneTier == b.DroneTier && d < bDistance)) { bDistance = d; b = bay; bShip = shipId; }
        }
    }

    // ------------------------------------------------------------------ where drones go

    internal Vec3 DesignCentre()
    {
        Vec3 sum = Vec3.Zero;
        int cells = 0;
        foreach (ShipPart p in design.Parts) { sum = sum + p.Center * p.CellCount; cells += p.CellCount; }
        return cells > 0 ? sum * (1f / cells) : Vec3.Zero;
    }

    static float Extent(ShipPart part, Int3 direction) => part.Footprint[direction.X != 0 ? 0 : direction.Y != 0 ? 1 : 2];

    /// <summary>
    /// Which way out of a part is open and nearest to pointing away from the middle of the ship: the way a drone leaves a bay, and the
    /// side of a part it hovers on. A direction whose face is covered is skipped (unless all are).
    /// </summary>
    public Int3 FreeDirection(ShipPart part, Vec3 middle)
    {
        Vec3 away = part.Center - middle;
        var order = new List<Int3>(Directions);
        order.Sort((a, b) => new Vec3(b).Dot(away).CompareTo(new Vec3(a).Dot(away)));
        foreach (Int3 d in order)
        {
            var probe = new int[3];
            for (int axis = 0; axis < 3; axis++)
                probe[axis] = d[axis] > 0 ? part.End[axis] : d[axis] < 0 ? part.Origin[axis] - 1 : part.Origin[axis] + (part.Footprint[axis] - 1) / 2;
            if (!design.IsOccupied(new Int3(probe[0], probe[1], probe[2]))) return d;
        }
        return order[0];
    }
}
