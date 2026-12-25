using System.Collections.Generic;
using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// The Mining Drill, on any ship that has a drill part: the player's
/// ship and fleet vessels alike. Every built drill works on its own. While its box touches a voxel body (a streamed asteroid, a chip's parent
/// piece, a moon, a planet) it takes Mass at the spot it touches: the body's surface nearest the bit's tip (Contact), and the solid voxels nearest
/// that spot, one after another, found again every step so it bores where it presses (not around the edges of its box). It removes them from the
/// body and puts the Mass into the ship's cargo (Sink). A touching chip is swallowed whole. With a full cargo, no power or a shut-down part it does nothing.
///
/// The work is DrillRules (Core): a budget of Mass that fills at the part's rate (1 Mass a second per block times the size bonus), whole
/// density units taken from the voxel, a voxel with no visible rock cleared right down. The voxel edit, the ore shares and the ledger follow
/// Grinder.Melt: Generator._SetVoxelAdditive, SetRegionsDirty, AsteroidBody.RemoveMass (which marks the body Edited, so the streamer saves it
/// when it unloads, and removes it when it is used up, exactly as for a ground body).
///
/// Floating origin (CLAUDE.md): nothing here keeps a Unity world position across frames. The current voxel is the chunk and its centre in the
/// chunk's own space; the part's box and the contact are rebuilt from the ship's physics pose each step; the search and the edit happen in one
/// FixedUpdate, so a shift (which happens first in a physics step) cannot fall in between.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class DrillWork : MonoBehaviour, IPartPanelSource
{
    [Header("Drill")]
    [Tooltip("Seconds between drilling steps. Each step takes what the time since the last one allows, so this only changes how smooth it looks.")]
    [SerializeField, Range(0.05f, 0.5f)] float stepInterval = DrillRules.StepSeconds;

    [Header("Sound")]
    [Tooltip("Looped while any drill works: a jackhammer loop, quiet. The pitch rises with the number of drills working.")]
    [SerializeField] AudioClip loop;
    [Tooltip("Played when a drill starts biting after being idle.")]
    [SerializeField] AudioClip bite;
    [SerializeField, Range(0f, 1f)] float loopVolume = 0.25f;
    [SerializeField, Range(0f, 1f)] float biteVolume = 0.2f;
    [Tooltip("How far a vessel's drill can be heard, in metres (the player's own ship is not spatial).")]
    [SerializeField, Min(5f)] float hearingRange = 80f;

    /// <summary>Where the Mass goes: the ship's cargo. The player's ship and each fleet vessel set it.</summary>
    public IHarvestSink Sink { get; set; }

    /// <summary>True while any drill took Mass in the last moment.</summary>
    public bool Working { get; private set; }
    /// <summary>True while any drill touches a body (or a chip), whether or not it is taking anything.</summary>
    public bool Touching { get; private set; }
    /// <summary>Why a touching drill isn't drilling (switched off, too hot, no power), or None: the Harvest order waits on it instead of giving the rock up.</summary>
    public DrillStall Stall { get; private set; }
    /// <summary>Mass a second the drills took over the last two seconds.</summary>
    public float Rate { get; private set; }
    /// <summary>The body the last Mass came from (for the order's "Harvesting (name...)" and the Fleet menu), or null.</summary>
    public AsteroidBody LastBody { get; private set; }
    /// <summary>Total Mass drilled since play started.</summary>
    public float TotalDrilled { get; private set; }
    public int DrillCount => units.Count;

    /// <summary>A drill part's panel: whether the ship's drills are working and their Mass a second (all of a ship's drills together).</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.Drill) return;
        panel.Section("Drill");
        panel.Readout("Status", () => !part.Built ? "Not built yet" : player != null && player.IsOff(part) ? "Off" : Working ? "Drilling" : Touching ? "Touching, not drilling" : "Idle");
        panel.Readout(DrillCount > 1 ? "Rate (all drills)" : "Rate", () => Rate.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass/s");
    }

    /// <summary>The first built drill's centre in the ship's own space (what the autopilot points at the body), or false when there is none.</summary>
    public bool TryGetAim(out Vector3 local)
    {
        local = default;
        if (units.Count == 0) return false;
        ShipPart part = units[0].Part;
        ShipAssembly.PoseOf(part.Kind, part.Tier, part.Rotation, part.Origin, out local, out _);
        return true;
    }

    sealed class Unit
    {
        public ShipPart Part;
        public readonly DrillBudget Budget = new DrillBudget();
        public readonly DrillAdvance Advance = new DrillAdvance(); // big voxels only (DrillRules.PaidInParts)
        public VoxelGenerator Chunk;
        public Vector3 Centre;            // the current voxel's centre, in the chunk's own space
        public bool HasVoxel;
        public readonly List<(VoxelGenerator chunk, Vector3 centre, float distance)> Queue = new List<(VoxelGenerator, Vector3, float)>();
        public float WorkUntil, Timer, Glow, SmokeOwed;
        public Color Dust;                // of the matter it last took most of
        // The extra Mass waiting to be thrown as chips (by Matter), and where from.
        public float ChipCarry, ChipPoolMass;
        public readonly float[] ChipPool = new float[ShipStorage.MatterCount];
        public AsteroidBody ChipSource;
        public Vector3 ChipAt, ChipNormal;
        public DrillView View;
        public bool TouchingNow;
    }

    struct Candidate { public VoxelGenerator Chunk; public Vector3 Centre; }

    readonly List<Unit> units = new List<Unit>();
    readonly List<Candidate> candidates = new List<Candidate>();
    readonly NearestSet nearest = new NearestSet(DrillRules.NearestKept);
    readonly Collider[] overlaps = new Collider[48];
    readonly HashSet<VoxelGenerator> touchedChunks = new HashSet<VoxelGenerator>();
    Vector3 contact; // this step: the point of the touched bodies' surface nearest the bit's tip (world space, used in the same step only)
    Vector3 tipPoint, bitAxis; // this step: the bit's tip and the way it points (world space)
    float bitRadius;            // half the drill's width: voxels within this of its axis are in front of the bit
    /// <summary>How much a metre off the bit's width counts against a voxel, on top of its distance: the drill bores ahead, the width of its bit, before it widens the hole.</summary>
    const float OffBitPenalty = 2f;
    readonly float[] shares = new float[AsteroidOres.MaxSlots];
    readonly float[] takenPerSlot = new float[AsteroidOres.MaxSlots];
    readonly Queue<(float time, float mass)> recent = new Queue<(float, float)>();
    ShipAssembly assembly;
    Rigidbody shipBody;
    Ship player;
    AudioSource loopSource, oneShot;
    float soundLevel, lastBite = -10f;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        shipBody = GetComponent<Rigidbody>();
        player = GetComponent<Ship>();
        loopSource = MakeSource("Drill loop", true);
        oneShot = MakeSource("Drill bite", false);
    }

    AudioSource MakeSource(string name, bool looped)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = looped;
        s.volume = 0f;
        ShipSound.Make3D(s); // every ship's sound is 3D and fades with distance
        return s;
    }

    void OnEnable()
    {
        assembly.Changed += RebuildUnits;
        RebuildUnits();
    }

    void OnDisable() => assembly.Changed -= RebuildUnits;

    void RebuildUnits()
    {
        var keep = new List<Unit>();
        if (assembly.Design == null) { units.Clear(); return; }
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.Drill) continue;
            Unit u = units.Find(x => x.Part == part) ?? new Unit { Part = part };
            u.View = null;
            keep.Add(u);
        }
        units.Clear();
        units.AddRange(keep);
    }

    // ------------------------------------------------------------------ per physics step

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.DrillWork.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        bool anyTouch = false, anyWork = false;
        DrillStall stall = DrillStall.None;
        foreach (Unit u in units)
        {
            float dt = Time.fixedDeltaTime;
            u.Timer += dt;
            u.TouchingNow = Overlaps(u, out bool chipTouched);
            anyTouch |= u.TouchingNow;
            bool hot = assembly.Heat != null && assembly.Heat.IsShutdown(u.Part);
            bool room = Sink != null && !Sink.IsFull;

            // It asks for power while it is (or would be) drilling; no power, a hot part or a full cargo: nothing, and no banked time.
            bool on = player == null || player.IsOn(u.Part); // an Off drill does nothing
            bool wants = on && u.TouchingNow && room && !hot;
            bool powered = wants && assembly.DrawPower(PowerUser.Drill, u.Part.Id, u.Part.PowerUse); // each drill asks under its own id
            if (!powered) { u.Budget.Clear(); u.Timer = 0f; }
            if (u.TouchingNow && room && !powered && stall == DrillStall.None) stall = !on ? DrillStall.Off : hot ? DrillStall.Hot : DrillStall.NoPower;
            else
            {
                assembly.Heat?.Produce(u.Part, PartHeat.WorkKW(u.Part) * (Time.time < u.WorkUntil ? 1f : 0.25f));
                if (u.Timer >= stepInterval)
                {
                    float seconds = u.Timer;
                    u.Timer = 0f;
                    Drill(u, seconds, chipTouched);
                }
            }
            anyWork |= Time.time < u.WorkUntil;
        }
        Touching = anyTouch;
        Working = anyWork;
        Stall = anyWork ? DrillStall.None : stall;
    }

    /// <summary>
    /// How much further round its box a drill works in a moon's or planet's fine rock (LocalDetail), in metres, once it touches nothing: parts beside the
    /// bit rest on the rim of its hole there, and without this the ship could never go in. A cell, so a hole gets as wide as what is next to the drill.
    /// </summary>
    const float RimMargin = 1f;

    /// <summary>The part's box (turned with the ship, from the physics pose, a little bigger) overlaps something. Fills TouchedChunks with the voxel chunks it touches.</summary>
    bool Overlaps(Unit u, out bool chip) => Overlaps(u, DrillRules.TouchMargin, false, out chip) || Overlaps(u, DrillRules.TouchMargin + RimMargin, true, out _);

    bool Overlaps(Unit u, float margin, bool fineOnly, out bool chip)
    {
        chip = false;
        touchedChunks.Clear();
        Matrix4x4 shipToPhysics = Matrix4x4.TRS(shipBody.position, shipBody.rotation, transform.lossyScale);
        ShipAssembly.PoseOf(u.Part.Kind, u.Part.Tier, u.Part.Rotation, u.Part.Origin, out Vector3 local, out _);
        Vector3 centre = shipToPhysics.MultiplyPoint3x4(local);
        Vector3 half = u.Part.Footprint.ToVector3() * 0.5f + Vector3.one * margin;
        int n = Physics.OverlapBoxNonAlloc(centre, half, overlaps, shipBody.rotation, ~0, QueryTriggerInteraction.Ignore);
        Vector3 tip = Tip(u, centre);
        contact = tip;
        tipPoint = tip;
        float nearest = float.MaxValue;
        for (int k = 0; k < n; k++)
        {
            Collider c = overlaps[k];
            if (c.attachedRigidbody == shipBody) continue;
            VoxelGenerator g = AsteroidCutter.FindGenerator(c);
            if (g != null)
            {
                AsteroidBody b = g.GetComponentInParent<AsteroidBody>();
                if (fineOnly && !LocalDetail.Any(g)) continue;
                if (b != null && BodyWeld.IsHeld(b)) continue;      // a body in somebody's cargo bay or clamp is not a target
                touchedChunks.Add(g);
                // Where it touches: the surface point nearest the tip (ClosestPoint works on boxes, spheres, capsules and convex meshes, which every
                // moving body's pieces are; a static body's whole-hull mesh isn't convex, and there the tip itself stands for the spot).
                bool closestWorks = !(c is MeshCollider mesh) || mesh.convex;
                Vector3 p = closestWorks ? c.ClosestPoint(tip) : tip;
                float d = (p - tip).sqrMagnitude;
                if (d < nearest) { nearest = d; contact = p; }
            }
            else if (!fineOnly && c.GetComponentInParent<ChipBody>() != null) chip = true;
        }
        return touchedChunks.Count > 0 || chip;
    }

    /// <summary>The middle of the drill's front face (the bit points along the part's +Z), in world space, for the part's box centre given.</summary>
    Vector3 Tip(Unit u, Vector3 boxCentre)
    {
        ShipAssembly.PoseOf(u.Part.Kind, u.Part.Tier, u.Part.Rotation, u.Part.Origin, out _, out Quaternion orientation);
        Int3 size = PartDef.Of(u.Part.Kind).SizeAt(u.Part.Tier);
        bitAxis = shipBody.rotation * orientation * Vector3.forward;
        bitRadius = 0.5f * Mathf.Min(size.X, size.Y);
        return boxCentre + bitAxis * (size.Z * 0.5f);
    }

    void Drill(Unit u, float seconds, bool chipTouched)
    {
        float rate = DrillRules.Rate(u.Part);
        float room = Sink.IsFull ? 0f : Sink.FreeCapacity;
        if (touchedChunks.Count == 0)
        {
            if (chipTouched) SwallowChips(u);
            return;
        }

        // A chunk Voxelica is still editing can't be read: wait, the time stays in the budget (up to its limit).
        foreach (VoxelGenerator g in touchedChunks)
            if (g == null || !g.IsInitialized || g.Locked || g.VoxelTreeDirty || g.Data == null) { u.Budget.Add(seconds, rate, DrillRules.BankLimit(rate, 0f)); return; }

        // On a moon or planet the rock round the bit gets finer voxels first (LocalDetail); until they are in, the time stays in the budget too.
        bool fineReady = true;
        foreach (VoxelGenerator g in touchedChunks)
            fineReady &= LocalDetail.Prepare(g.GetComponentInParent<AsteroidBody>(), contact, bitRadius + DrillRules.TouchMargin);
        if (!fineReady) { u.Budget.Add(seconds, rate, DrillRules.BankLimit(rate, 0f)); return; }

        Matrix4x4 shipToPhysics = Matrix4x4.TRS(shipBody.position, shipBody.rotation, transform.lossyScale);
        ShipAssembly.PoseOf(u.Part.Kind, u.Part.Tier, u.Part.Rotation, u.Part.Origin, out Vector3 local, out _);
        Vector3 partCentre = shipToPhysics.MultiplyPoint3x4(local);

        // Found again every step around where it touches now: the ship, the body and the hole all move, so an old list would dig where it was.
        u.Queue.Clear();
        u.HasVoxel = false;

        int guard = 0;
        bool tookAny = false;
        float bankMass = u.Budget.Mass;
        while (guard++ < DrillRules.MaxVoxelsPerStep)
        {
            if (!NextVoxel(u, out VoxelGenerator g, out Vector3 centre, out int depth, out int density, out float voxelMetres)) break;
            float unit = DrillRules.UnitMass(voxelMetres);
            if (DrillRules.PaidInParts(unit, rate)) { tookAny = DrillInParts(u, g, centre, depth, density, unit, seconds, rate, room, partCentre); break; }
            u.Budget.Add(guard == 1 ? seconds : 0f, rate, DrillRules.BankLimit(rate, unit));
            int units = DrillRules.Take(u.Budget.Mass, unit, density - DrillRules.SurfaceLevel, room, out float mass);
            if (units <= 0) break;                       // the budget (or the cargo) can't cover another unit: the rest waits for the next step
            // The spray: a quarter more than the hit takes comes off the body as chips, from the same voxel (never more than it has left).
            int extra = 0;
            if (DrillRules.ChipsAllowed(ChipBody.All.Count))
            {
                int wanted = DrillRules.ExtraUnits(units, ref u.ChipCarry);
                extra = DrillRules.ExtraWithin(units, wanted, density - DrillRules.SurfaceLevel);
                u.ChipCarry += wanted - extra; // what didn't fit comes out of the next voxel
            }
            int removeDensity = DrillRules.RemoveFor(units + extra, density);
            Remove(g, centre, depth, removeDensity, mass, extra * unit, partCentre, u);
            u.Budget.Spend(mass);
            room -= mass;
            tookAny = true;
            if (removeDensity >= density) u.HasVoxel = false; // that voxel is finished: on to the next nearest
        }
        if (!tookAny && bankMass == u.Budget.Mass) u.Budget.Add(seconds, rate, DrillRules.BankLimit(rate, 0f));
    }

    /// <summary>
    /// A step on rock whose voxels are too big to take a density unit at a time (a moon's or planet's): the cargo gets what the time allows now, and the
    /// voxel loses a unit whenever that much has been paid. The spray of chips is paid the same way, so the body still loses all that comes off it.
    /// </summary>
    bool DrillInParts(Unit u, VoxelGenerator g, Vector3 centre, int depth, int density, float unit, float seconds, float rate, float room, Vector3 partCentre)
    {
        u.Budget.Add(seconds, rate, rate * DrillRules.BankSeconds);
        float mass = Mathf.Min(u.Budget.Mass, room);
        if (!(mass > 0f)) return false;
        u.Budget.Spend(mass);
        float chips = DrillRules.ChipsAllowed(ChipBody.All.Count) ? mass * DrillRules.ChipRatio : 0f;
        u.Advance.Pay(mass + chips);
        Pay(g, centre, depth, mass, chips, partCentre, u);
        int units = u.Advance.Settle(unit, density - DrillRules.SurfaceLevel);
        if (units <= 0) return true;
        AsteroidBody owner = g.GetComponentInParent<AsteroidBody>();
        int slots = Shares(g, centre, depth, out _, out float sum);
        System.Array.Clear(takenPerSlot, 0, takenPerSlot.Length);
        if (sum <= 0f) takenPerSlot[0] = units * unit;
        else for (int s = 0; s < slots; s++) takenPerSlot[s] = units * unit * shares[s] / sum;
        int remove = DrillRules.RemoveFor(units, density);
        Cut(g, centre, depth, remove);
        if (owner != null) owner.RemoveMass(takenPerSlot, slots);
        if (remove >= density) u.HasVoxel = false;
        return true;
    }

    /// <summary>
    /// The nearest solid voxel to where the drill touches (Contact): the one it is working on, or, when that is used up or gone, the next of the
    /// nearest list, or a new search of the voxels within reach of the contact in the touched chunks. The density is read now, so a voxel somebody
    /// else took is dropped.
    /// </summary>
    bool NextVoxel(Unit u, out VoxelGenerator chunk, out Vector3 centre, out int depth, out int density, out float voxelMetres)
    {
        chunk = null; centre = default; depth = 0; density = 0; voxelMetres = 0f;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            while (true)
            {
                if (!u.HasVoxel)
                {
                    if (u.Queue.Count == 0) break;
                    var next = u.Queue[0];
                    u.Queue.RemoveAt(0);
                    u.Chunk = next.chunk; u.Centre = next.centre; u.HasVoxel = u.Chunk != null;
                    if (!u.HasVoxel) continue;
                }
                VoxelGenerator g = u.Chunk;
                if (g == null || !g.IsInitialized || g.Data == null) { u.HasVoxel = false; continue; }
                depth = LocalDetail.DepthAt(g, u.Centre);
                Vector3Int inner = VoxelGenerator.ConvertLocalToInner(u.Centre, g.RootSize);
                density = g.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
                if (!DrillRules.IsSolid(density)) { u.HasVoxel = false; continue; }
                chunk = g; centre = u.Centre;
                voxelMetres = g.GetVoxelSize(depth) * g.transform.lossyScale.x;
                return true;
            }
            if (attempt == 0)
            {
                Search(u, 1f);
                if (u.Queue.Count == 0) Search(u, FarReach);
            }
            if (u.Queue.Count == 0) return false;
        }
        return false;
    }

    /// <summary>
    /// How many times its usual reach a drill looks in fine rock (LocalDetail) when there is nothing within it. A collider piece there spans two voxels, and
    /// being convex it can lie flat across a hole well above the rock that is left: the bit rested on it with nothing to drill, and stopped for good.
    /// </summary>
    const float FarReach = 2.5f;

    /// <summary>
    /// Finds the nearest solid voxels to the contact point in every touched chunk and queues them, nearest first. Within reach of the contact, a voxel
    /// beside the bit (farther from its axis than half its width) counts as farther by OffBitPenalty times how far out it is, so the drill bores a hole
    /// its own width ahead of the bit rather than a wide shallow dish; with nothing left in front of the bit it takes what is beside it.
    /// </summary>
    void Search(Unit u, float reachTimes)
    {
        candidates.Clear();
        nearest.Clear();
        int reads = 0;
        foreach (VoxelGenerator g in touchedChunks)
        {
            Transform t = g.transform;
            Vector3 at = t.InverseTransformPoint(contact);
            // In the voxels there are at the contact (fine ones have colliders as fine).
            int depth = LocalDetail.DepthAt(g, Vector3.Max(Vector3.zero, Vector3.Min(at, Vector3.one * (g.RootSize * 0.9999f))));
            if (reachTimes > 1f && !LocalDetail.FineAt(g, at)) continue;
            float reach = DrillRules.Reach(g.GetVoxelSize(depth) * t.lossyScale.x) * reachTimes;
            int width = g.GetBlockWidth(depth);
            float voxelSize = g.GetVoxelSize(depth);

            // A cube round the contact (its half side the reach), in the chunk's space.
            float r = reach / Mathf.Max(1e-6f, t.lossyScale.x);
            Vector3Int from = VoxelIndex(at - Vector3.one * r, voxelSize, width, true), to = VoxelIndex(at + Vector3.one * r, voxelSize, width, false);
            for (int x = from.x; x <= to.x; x++)
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            {
                if (++reads > DrillRules.MaxSearchReads) goto done;
                Vector3 centre = new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize);
                Vector3 world = t.TransformPoint(centre);
                float d = Vector3.Distance(world, contact);
                if (d > reach) continue;
                Vector3 fromTip = world - tipPoint;
                float off = (fromTip - bitAxis * Vector3.Dot(fromTip, bitAxis)).magnitude - bitRadius;
                if (off > 0f) d += OffBitPenalty * off;
                if (d >= nearest.Worst) continue;
                Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, g.RootSize);
                if (!DrillRules.IsSolid(g.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth))) continue;
                candidates.Add(new Candidate { Chunk = g, Centre = centre });
                nearest.Offer(d, candidates.Count - 1);
            }
        }
    done:
        u.Queue.Clear();
        for (int k = 0; k < nearest.Count; k++)
        {
            Candidate c = candidates[nearest.IdAt(k)];
            u.Queue.Add((c.Chunk, c.Centre, nearest.DistanceAt(k)));
        }
    }

    static Vector3Int VoxelIndex(Vector3 local, float voxelSize, int width, bool roundUp)
    {
        Vector3 f = local / voxelSize - Vector3.one * 0.5f;
        Vector3Int i = roundUp
            ? new Vector3Int(Mathf.CeilToInt(f.x), Mathf.CeilToInt(f.y), Mathf.CeilToInt(f.z))
            : new Vector3Int(Mathf.FloorToInt(f.x), Mathf.FloorToInt(f.y), Mathf.FloorToInt(f.z));
        return Vector3Int.Max(Vector3Int.zero, Vector3Int.Min(i, Vector3Int.one * (width - 1)));
    }

    /// <summary>Stores matter in the ship's hold, in the bay nearest this drill that has room.</summary>
    void Put(Matter matter, float amount, Unit u)
    {
        float taken = Sink is IMatterStore store ? store.Deposit(matter, amount, u.Part.Center) : Sink.Deposit(matter, amount);
        HarvestLog.Record(player, matter, taken); // the HUD's harvest strip
    }

    /// <summary>Reads the voxel's ore shares into Shares (as they are in it, not normalised). Returns how many palette slots there are.</summary>
    int Shares(VoxelGenerator g, Vector3 centre, int depth, out Matter[] palette, out float sum)
    {
        Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, g.RootSize);
        palette = AsteroidPalette.For(g);
        int slots = Mathf.Min(palette.Length, g.Data.Length - 1);
        sum = 0f;
        for (int s = 0; s < slots; s++)
        {
            shares[s] = g.Data[AsteroidOres.Dimension(s)]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
            sum += shares[s];
        }
        return slots;
    }

    /// <summary>The edit: takes density off a voxel and freshens the hole's wall.</summary>
    static void Cut(VoxelGenerator g, Vector3 centre, int depth, int removeDensity)
    {
        g._SetVoxelAdditive(centre, (byte)depth, -removeDensity, 0);
        float voxelSize = g.GetVoxelSize(depth);
        BodyFresh.MarkVoxel(g, centre, depth, voxelSize); // the hole's wall is freshly cut (same edit, set mode)
        if (LocalDetail.FineAt(g, centre)) g.SupressPostProcess = true; // the second pass comes out the same (VOXELICA.md)
        g.SetRegionsDirty(centre, Vector3.one * voxelSize, Vector3.one * voxelSize, 0);
    }

    /// <summary>Takes density off the voxel (the edit), gives its Mass to the cargo by the voxel's ore shares, and takes it off the body's ledger.</summary>
    void Remove(VoxelGenerator g, Vector3 centre, int depth, int removeDensity, float mass, float extraMass, Vector3 partCentre, Unit u)
    {
        Pay(g, centre, depth, mass, extraMass, partCentre, u);
        Cut(g, centre, depth, removeDensity);
        AsteroidBody owner = LastBody;
        if (owner != null) owner.RemoveMass(takenPerSlot, paidSlots);
    }

    int paidSlots; // how many of takenPerSlot the last Pay filled

    /// <summary>
    /// Gives Mass to the cargo by the voxel's ore shares, and the extra Mass to the drill's pool, which leaves as a spray of chips once there is enough.
    /// TakenPerSlot is left holding all of it.
    /// </summary>
    void Pay(VoxelGenerator g, Vector3 centre, int depth, float mass, float extraMass, Vector3 partCentre, Unit u)
    {
        int slots = paidSlots = Shares(g, centre, depth, out Matter[] palette, out float sum);
        System.Array.Clear(takenPerSlot, 0, takenPerSlot.Length);
        if (sum <= 0f) takenPerSlot[0] = mass;
        else for (int s = 0; s < slots; s++) takenPerSlot[s] = mass * shares[s] / sum;
        for (int s = 0; s < slots; s++) if (takenPerSlot[s] > 0f) Put(palette[s], takenPerSlot[s], u);

        int most = 0;
        for (int s = 1; s < slots; s++) if (takenPerSlot[s] > takenPerSlot[most]) most = s;
        if (slots > 0) u.Dust = DigSmoke.Of(palette[most]);

        AsteroidBody owner = g.GetComponentInParent<AsteroidBody>();
        if (extraMass > 0f)
        {
            for (int s = 0; s < slots; s++)
            {
                float share = sum <= 0f ? (s == 0 ? 1f : 0f) : shares[s] / sum;
                float part = extraMass * share;
                if (part <= 0f) continue;
                takenPerSlot[s] += part;
                u.ChipPool[(int)palette[s]] += part;
            }
            u.ChipPoolMass += extraMass;
            u.ChipSource = owner;
            u.ChipAt = g.transform.TransformPoint(centre);
            u.ChipNormal = (partCentre - u.ChipAt).sqrMagnitude > 1e-6f ? (partCentre - u.ChipAt).normalized : Vector3.up;
            if (u.ChipPoolMass >= DrillRules.ChipReleaseMass) ThrowChips(u);
        }
        LastBody = owner;
        TotalDrilled += mass;
        recent.Enqueue((Time.time, mass));
        u.WorkUntil = Time.time + DrillRules.WorkHold;
    }

    /// <summary>Throws the pooled extra Mass off as chips of the ore it came from, spraying away from the surface (the Mass cannon's chips).</summary>
    void ThrowChips(Unit u)
    {
        var kinds = new List<Matter>();
        var amounts = new List<float>();
        for (int m = 0; m < u.ChipPool.Length; m++) if (u.ChipPool[m] > 0f) { kinds.Add((Matter)m); amounts.Add(u.ChipPool[m]); }
        System.Array.Clear(u.ChipPool, 0, u.ChipPool.Length);
        float total = u.ChipPoolMass;
        u.ChipPoolMass = 0f;
        if (kinds.Count == 0 || total <= 0f) return;
        // Made now, from the position the voxel has this very step: nothing here waits across a frame, so a shift of the origin can't move it.
        var made = new List<ChipBody>();
        ChipSpray.Burst(u.ChipSource, u.ChipAt, u.ChipNormal, total, DrillRules.ChipSpeed, CannonMakeup.FromAmounts(kinds, amounts), made);
        foreach (ChipBody chip in made) IgnoreShip(chip);
    }

    /// <summary>The chips pass through the ship that threw them (so a spray can't push a drill ship away from the rock).</summary>
    void IgnoreShip(ChipBody chip)
    {
        if (chip == null) return;
        Collider[] mine = shipColliders ??= GetComponentsInChildren<Collider>();
        foreach (Collider c in chip.GetComponentsInChildren<Collider>())
            foreach (Collider s in mine) if (s != null && !s.isTrigger) Physics.IgnoreCollision(c, s, true);
    }

    Collider[] shipColliders;

    /// <summary>A chip the box touches is taken whole, if the cargo has room for all of it (ChipCollector's rule).</summary>
    void SwallowChips(Unit u)
    {
        for (int k = 0; k < overlaps.Length; k++)
        {
            Collider c = overlaps[k];
            if (c == null) continue;
            ChipBody chip = c.GetComponentInParent<ChipBody>();
            if (chip == null || chip.Collected || chip.Age < DrillRules.ChipLeaveSeconds || Sink.FreeCapacity < chip.Mass) continue;
            CannonMakeup makeup = chip.Makeup;
            for (int m = 0; m < makeup.Count; m++) Put(makeup.Kind(m), chip.Mass * makeup.Share(m), u);
            TotalDrilled += chip.Mass;
            recent.Enqueue((Time.time, chip.Mass));
            chip.Swallow(u.View != null ? u.View.transform : transform);
            u.WorkUntil = Time.time + DrillRules.WorkHold;
        }
    }

    // ------------------------------------------------------------------ per frame: look and sound

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.DrillWork.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        while (recent.Count > 0 && Time.time - recent.Peek().time > 2f) recent.Dequeue();
        float sumMass = 0f;
        foreach (var e in recent) sumMass += e.mass;
        Rate = sumMass / 2f;

        int working = 0;
        foreach (Unit u in units)
        {
            bool on = Time.time < u.WorkUntil;
            if (on) working++;
            u.Glow = Mathf.MoveTowards(u.Glow, on ? 1f : 0f, Time.deltaTime * 3f);
            if (u.View == null) { PartView pv = assembly.ViewOf(u.Part); if (pv != null) u.View = pv.GetComponent<DrillView>(); }
            if (u.View == null) continue;
            u.View.SetWorking(u.Glow, on);
            if (!on) continue;
            // Dust thrown out sideways round the bit, along the rock: straight back it would only drift through the ship.
            float wide = Mathf.Pow(Mathf.Max(1, u.Part.Footprint.Volume), 1f / 3f);
            Vector3 facing = u.View.Facing, outward = Vector3.ProjectOnPlane(Random.onUnitSphere, facing).normalized;
            DigSmoke.Puff(DigSmoke.Due(ref u.SmokeOwed, 22f, Time.deltaTime), u.View.Tip + outward * (wide * 0.35f), outward - facing * 0.35f, wide * 0.2f,
                          1.8f + wide * 0.6f, 0.75f * wide, u.Dust, 0.9f, shipBody != null ? shipBody.linearVelocity : Vector3.zero);
        }
        soundLevel = Mathf.MoveTowards(soundLevel, working > 0 ? 1f : 0f, Time.deltaTime * 4f);
        if (loopSource.clip != loop) loopSource.clip = loop;
        if (loop != null)
        {
            if (soundLevel > 0.001f && !loopSource.isPlaying) loopSource.Play();
            else if (soundLevel <= 0.001f && loopSource.isPlaying) loopSource.Stop();
            loopSource.volume = soundLevel * loopVolume;
            loopSource.pitch = 0.9f + 0.15f * Mathf.Min(working, 4);
        }
        if (working > 0 && bite != null && Time.time - lastBite > 2.5f && soundLevel < 0.5f)
        {
            lastBite = Time.time;
            oneShot.PlayOneShot(bite, biteVolume);
        }
    }
}
