using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The Ooze beam tool (key 4). Every built Ooze beam on the ship works at once, each along its own +Z facing (the ship aims). Click and each beam
/// that points at a body locks on to the voxel it hit: it follows the vein of that voxel's element (its dominant palette slot, joined face to
/// face, OozeRules.ReachFor its blocks from the hit) and caches those voxels, then melts them out one by one, nearest the hit first, putting just
/// that element's share of each into the cargo, OozeRules.RateFor its blocks a second. The lock holds wherever the ship turns, as long as the
/// point stays within OozeRules.Range; it ends when the vein is used up, the cargo is full, the body is gone, the beam is clicked at nothing, or
/// the tool is put away. While melting a beam draws 500 kW per block (PowerUser.OozeBeam) and makes the High heat of an Electronics part.
///
/// Floating origin: the lock is kept in its body's own space (the point, and the voxels as whole-body grid indices), and the beam is drawn
/// each frame from the transforms, so a shift needs nothing.
/// </summary>
[DefaultExecutionOrder(10)] // after ShipTools, which reads the fire button
public class OozeBeam : MonoBehaviour, IPartPanelSource
{
    [Tooltip("The beam's glow, mixed with the colour of the element it is melting.")]
    [SerializeField] Color glow = new Color(0.45f, 1f, 0.55f, 1f);
    [Tooltip("The beam's width at its start, in metres (a bigger beam is wider by the cube root of its blocks).")]
    [SerializeField, Range(0.02f, 1f)] float width = 0.26f;

    enum Stage { Idle, Melting, Scanning, NoPower, NoGoo, Hot, Full, Done }

    struct Cell
    {
        public Vector3Int At;
        public float Mass;
    }

    sealed class Unit
    {
        public ShipPart Part;
        public PartView View;
        public int Blocks;
        // The lock.
        public AsteroidBody Body;
        public Vector3 LockLocal;
        public Matter Element;
        public readonly List<Cell> Cells = new List<Cell>();
        public int Next;
        public float Budget, Taken, Left;
        /// <summary>How far the lock holds, in metres (OozeRules.LockRange).</summary>
        public float Reach = OozeRules.Range;
        /// <summary>What has been paid out of the voxel it is on, when that is too big to go at once (OozeRules.PaidInParts).</summary>
        public float PartPaid;
        public Stage State;
        public string Why;
        // The beam as drawn.
        public LineRenderer Line;
        public Light Light;
        /// <summary>Where the beam's far end is drawn, in the body's own space: it eases toward LockLocal (drawing only; the melting never reads it).</summary>
        public Vector3 DrawLocal;
        public AsteroidBody DrawBody;
        public float PuffAt;
        /// <summary>When it last melted (a body being rebuilt between melts is a moment's wait, not worth showing).</summary>
        public float MeltedAt;
    }

    ShipTools tools;
    ShipAssembly assembly;
    ShipBuildMode build;
    Ship ship;
    Rigidbody body;
    readonly Dictionary<int, Unit> units = new Dictionary<int, Unit>();
    readonly List<Unit> list = new List<Unit>();
    readonly List<int> gone = new List<int>();
    readonly List<Vector3Int> carve = new List<Vector3Int>();
    readonly StringBuilder text = new StringBuilder(160);
    bool dirty = true;
    string notice;
    float noticeUntil;
    static Material beamMaterial;

    /// <summary>How many beams are built.</summary>
    public int BeamCount => list.Count;
    /// <summary>Beams locked on a vein now (for tests and readouts).</summary>
    public int Locked { get { int n = 0; foreach (Unit u in list) if (u.Body != null) n++; return n; } }
    /// <summary>Mass melted into the cargo since play started (for tests).</summary>
    public float TotalTaken { get; private set; }

    void Awake()
    {
        tools = GetComponent<ShipTools>();
        assembly = GetComponent<ShipAssembly>();
        build = GetComponent<ShipBuildMode>();
        ship = GetComponent<Ship>();
        body = GetComponent<Rigidbody>();
    }

    void OnEnable()
    {
        if (assembly != null) { assembly.Changed += MarkDirty; assembly.WasReset += MarkDirty; }
        if (tools != null) tools.SelectionChanged += OnSelection;
        dirty = true;
    }

    void OnDisable()
    {
        if (assembly != null) { assembly.Changed -= MarkDirty; assembly.WasReset -= MarkDirty; }
        if (tools != null) tools.SelectionChanged -= OnSelection;
        foreach (Unit u in list) Release(u, null);
        Draw();
    }

    void OnDestroy()
    {
        foreach (Unit u in units.Values) if (u.Line != null) Destroy(u.Line.gameObject);
    }

    void MarkDirty() => dirty = true;

    /// <summary>Putting the tool away (or picking another) lets go of every lock.</summary>
    void OnSelection(ToolKind from, ToolKind to)
    {
        if (to == ToolKind.OozeBeam) return;
        foreach (Unit u in list) Release(u, null);
    }

    void Refresh()
    {
        dirty = false;
        gone.Clear();
        foreach (int id in units.Keys) gone.Add(id);
        list.Clear();
        if (assembly != null && assembly.Design != null)
        {
            foreach (ShipPart part in assembly.Design.Parts)
            {
                if (!part.Built || part.Kind != PartKind.OozeBeam) continue;
                gone.Remove(part.Id);
                if (!units.TryGetValue(part.Id, out Unit unit)) units[part.Id] = unit = new Unit();
                unit.Part = part;
                unit.Blocks = Mathf.Max(1, part.Footprint.Volume);
                unit.View = assembly.ViewOf(part);
                list.Add(unit);
            }
        }
        foreach (int id in gone)
        {
            if (units[id].Line != null) Destroy(units[id].Line.gameObject);
            units.Remove(id);
        }
    }

    void Update()
    {
        if (dirty) Refresh();
        bool selected = tools != null && tools.Selected == ToolKind.OozeBeam;
        if (selected && tools.FirePressed && (build == null || !build.Active)) Click();
        if (selected) tools.Status = Describe();
    }

    // ------------------------------------------------------------------ locking on

    /// <summary>Each beam casts along its facing: on a body it locks on to the vein there; on nothing it lets go.</summary>
    void Click()
    {
        foreach (Unit u in list)
        {
            if (u.View == null || body == null) continue;
            if (!HasGoo(u)) { Say("<color=#FF6B5B>Needs Organic Goo</color>"); continue; }
            Origin(u, out Vector3 origin, out Vector3 direction);
            if (!BodyRaycast.Raycast(new Ray(origin, direction), OozeRules.Range, body, out BodyHit hit) || hit.body == null)
            {
                if (u.Body != null) Release(u, "Let go");
                else Say("<color=#FF6B5B>No body in reach</color>");
                continue;
            }
            Lock(u, hit.body, hit.point, direction);
        }
    }

    /// <summary>Where a beam starts and which way it points, from the ship's physics pose.</summary>
    void Origin(Unit u, out Vector3 origin, out Vector3 direction)
    {
        Transform part = u.View.transform;
        Transform emitter = u.View.Emitter;
        Vector3 emitterLocal = emitter != null && emitter != part ? Vector3.Scale(emitter.localPosition, part.localScale) : Vector3.zero;
        origin = body.position + body.rotation * (part.localPosition + part.localRotation * emitterLocal);
        direction = body.rotation * (part.localRotation * Vector3.forward);
    }

    void Lock(Unit u, AsteroidBody target, Vector3 worldPoint, Vector3 direction)
    {
        Release(u, null);
        if (!BodyRefill.GridOf(target, out BodyGrid grid) || Mathf.Abs(target.transform.lossyScale.x - 1f) > 0.01f)
        {
            Say("<color=#FF6B5B>Can't read that body yet</color>");
            return;
        }
        float reach = OozeRules.ReachFor(u.Blocks);
        Vector3 local = target.transform.InverseTransformPoint(worldPoint + direction * (0.5f * grid.Voxel)); // just inside the surface
        float half = reach + 2f * grid.Voxel;
        BodyRead read = BodyRefill.Read(target, grid, local - Vector3.one * half, local + Vector3.one * half, out bool busy);
        if (busy || read == null) { Say(busy ? "<color=#FF6B5B>The body is busy: click again</color>" : "<color=#FF6B5B>Nothing to melt there</color>"); return; }
        VoxelBlock block = read.Block;
        int start = VoxelVeins.NearestRock(block, local.ToVec3(), Mathf.Max(1f, 2.5f * grid.Voxel));
        if (start < 0) { Say("<color=#FF6B5B>Nothing to melt there</color>"); return; }
        int slot = VoxelVeins.DominantSlot(block, start);
        List<int> vein = VoxelVeins.FloodFill(block, start, local.ToVec3(), reach, OozeRules.MaxVoxels);
        Vec3 from = VoxelVeins.CentreOf(block, start);
        vein.Sort((a, b) => (VoxelVeins.CentreOf(block, a) - from).SqrMagnitude.CompareTo((VoxelVeins.CentreOf(block, b) - from).SqrMagnitude));

        u.Body = target;
        u.LockLocal = target.transform.InverseTransformPoint(worldPoint); // the spot it hit; it moves on to the voxels' middles as they go
        u.Reach = OozeRules.LockRange(grid.Voxel);
        u.Element = target.SlotMatter(slot);
        u.Next = 0;
        u.PartPaid = 0f;
        u.Budget = 0f;
        u.Taken = 0f;
        u.Left = 0f;
        u.State = Stage.Melting;
        u.Why = null;
        foreach (int i in vein)
        {
            float mass = (float)(VoxelVeins.MassOf(block, i) * VoxelVeins.ShareOf(block, i, slot));
            int x = i % block.Nx, y = i / block.Nx % block.Ny, z = i / (block.Nx * block.Ny);
            u.Cells.Add(new Cell { At = new Vector3Int(read.X0 + x, read.Y0 + y, read.Z0 + z), Mass = mass });
            u.Left += mass;
        }
    }

    void Release(Unit u, string why)
    {
        if (u.Body == null && u.Cells.Count == 0) return;
        u.Body = null;
        u.Cells.Clear();
        u.Next = 0;
        u.Left = 0f;
        u.State = Stage.Idle;
        if (why != null) Say(why);
    }

    void Say(string line)
    {
        notice = line;
        noticeUntil = Time.time + 2f;
    }

    // ------------------------------------------------------------------ melting

    void FixedUpdate()
    {
        if (dirty) Refresh();
        float dt = Time.fixedDeltaTime;
        foreach (Unit u in list)
        {
            if (u.Body == null) continue;
            if (u.View == null || body == null) { Release(u, null); continue; }
            Origin(u, out Vector3 origin, out _);
            Vector3 point = u.Body.transform.TransformPoint(u.LockLocal);
            if ((point - origin).sqrMagnitude > u.Reach * u.Reach) { Release(u, "<color=#FF6B5B>Out of reach: the lock is lost</color>"); continue; }
            if (u.Next >= u.Cells.Count) { Finish(u, "Vein used up"); continue; }

            bool hot = assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(u.Part);
            if (hot) { u.State = Stage.Hot; u.Budget = 0f; continue; }
            if (!HasGoo(u)) { u.State = Stage.NoGoo; u.Budget = 0f; continue; }
            if (assembly != null && !assembly.DrawPower(PowerUser.OozeBeam, u.Part.Id, u.Part.PowerUse)) { u.State = Stage.NoPower; u.Budget = 0f; continue; }
            assembly?.Heat?.Produce(u.Part, PartHeat.WorkKW(PartKind.OozeBeam) * u.Blocks);
            if (!BodyRefill.Ready(u.Body) || !BodyRefill.GridOf(u.Body, out BodyGrid grid)) { u.State = Stage.Scanning; continue; }
            if (!TakeGoo(u, dt)) { u.State = Stage.NoGoo; u.Budget = 0f; continue; }

            u.State = Stage.Melting;
            u.MeltedAt = Time.time;
            u.Budget = Mathf.Min(u.Budget + OozeRules.RateFor(u.Blocks) * dt, OozeRules.RateFor(u.Blocks)); // at most a second banked
            Melt(u, grid, point);
        }
    }

    /// <summary>The ship holds Organic Goo for at least this beam's use for a moment (creative mode: always).</summary>
    bool HasGoo(Unit u)
    {
        if (ship != null && ship.Creative) return true;
        IMatterStore storage = ship != null ? ship.Storage : null;
        return storage != null && storage.Amount(Matter.OrganicGoo) >= OozeRules.GooUse(u.Blocks, Time.fixedDeltaTime) - 1e-6f;
    }

    /// <summary>Burns this step's Organic Goo (0.1 a second per block) from the bays nearest the beam; false (nothing taken) when there isn't enough.</summary>
    bool TakeGoo(Unit u, float dt)
    {
        if (ship != null && ship.Creative) return true;
        IMatterStore storage = ship != null ? ship.Storage : null;
        float need = OozeRules.GooUse(u.Blocks, dt);
        if (storage == null || storage.Amount(Matter.OrganicGoo) < need - 1e-6f) return false;
        storage.Take(Matter.OrganicGoo, need, u.Part.Center);
        return true;
    }

    /// <summary>Melts the next voxels the budget covers: each one's element goes to the cargo, then the voxels are cut out together.</summary>
    void Melt(Unit u, in BodyGrid grid, Vector3 point)
    {
        carve.Clear();
        AsteroidBody target = u.Body; // a full cargo lets go of it half way
        IMatterStore storage = ship != null ? ship.Storage : null;
        float melted = 0f;
        while (u.Next < u.Cells.Count && carve.Count < 64)
        {
            Cell cell = u.Cells[u.Next];
            int density = BodyRefill.PeekDensity(u.Body, grid, cell.At);
            if (density < 0) break; // its chunk is being rebuilt: next step
            if (density <= VoxelBlock.SurfaceLevel) { u.Next++; u.Left -= cell.Mass; continue; } // gone already (another tool)
            if (OozeRules.PaidInParts(cell.Mass, u.Blocks))
            {
                if (!MeltPart(u, storage, ref melted)) break;
                carve.Add(cell.At); // all of it has been paid out
                u.Next++;
                continue;
            }
            if (u.Budget < cell.Mass) break;
            if (cell.Mass > 0f)
            {
                float took = storage != null ? storage.Deposit(u.Element, cell.Mass, u.Part.Center) : cell.Mass;
                if (took < cell.Mass * 0.5f)
                {
                    if (took > 0f) { HarvestLog.Record(ship, u.Element, took); u.Taken += took; TotalTaken += took; }
                    Finish(u, "<color=#FF6B5B>Cargo full</color>");
                    break;
                }
                HarvestLog.Record(ship, u.Element, took); // the HUD's harvest strip
                u.Taken += took;
                TotalTaken += took;
                melted += took;
            }
            u.Budget -= cell.Mass;
            u.Left -= cell.Mass;
            carve.Add(cell.At);
            u.Next++;
        }
        if (carve.Count == 0 && melted <= 0f) return;
        Vector3 at = target.transform.TransformPoint(u.LockLocal);
        if (carve.Count > 0)
        {
            BodyRefill.CarveCells(target, grid, carve);
            // The melt point moves on with the vein: the beam follows the voxel it is on.
            u.LockLocal = CellLocal(grid, carve[carve.Count - 1]);
        }
        if (Time.time >= u.PuffAt && melted > 0f)
        {
            u.PuffAt = Time.time + 0.12f;
            Color c = AsteroidOres.UiColor(u.Element);
            ChargeFx.Puff(at, Random.onUnitSphere * 0.6f, 0.35f + 0.1f * Mathf.Pow(u.Blocks, 1f / 3f), 1.2f, new Color(c.r, c.g, c.b, 0.55f));
        }
    }

    /// <summary>Pays what the budget covers of a voxel too big to melt in one go, straight into the cargo. True when that was the last of it.</summary>
    bool MeltPart(Unit u, IMatterStore storage, ref float melted)
    {
        Cell cell = u.Cells[u.Next];
        float left = cell.Mass - u.PartPaid, want = Mathf.Min(u.Budget, left);
        if (want <= 0f) return left <= 0f;
        float took = storage != null ? storage.Deposit(u.Element, want, u.Part.Center) : want;
        if (took > 0f)
        {
            HarvestLog.Record(ship, u.Element, took);
            u.Taken += took;
            TotalTaken += took;
            melted += took;
            u.PartPaid += took;
            u.Budget -= took;
            u.Left -= took;
        }
        if (took < want * 0.5f) { Finish(u, "<color=#FF6B5B>Cargo full</color>"); return false; }
        if (cell.Mass - u.PartPaid > cell.Mass * 1e-5f) return false;
        u.PartPaid = 0f;
        return true;
    }

    /// <summary>Where a whole-body voxel index sits in the body's frame.</summary>
    static Vector3 CellLocal(in BodyGrid grid, Vector3Int cell) => new Vector3(-grid.Half + cell.x * grid.Voxel, -grid.Half + cell.y * grid.Voxel, -grid.Half + cell.z * grid.Voxel);

    void Finish(Unit u, string why)
    {
        float taken = u.Taken;
        Matter element = u.Element;
        Release(u, null);
        u.State = Stage.Done;
        Say(why + (taken > 0f ? $"  <size=80%><color=#7B8794>{taken:0.#} {MatterInfo.DisplayName(element)} melted out</color></size>" : ""));
    }

    // ------------------------------------------------------------------ the beam

    void LateUpdate() => Draw();

    void Draw()
    {
        foreach (Unit u in list)
        {
            bool on = u.Body != null && u.View != null && isActiveAndEnabled;
            if (!on)
            {
                if (u.Line != null && u.Line.enabled) { u.Line.enabled = false; u.Light.enabled = false; }
                u.DrawBody = null;
                continue;
            }
            if (u.Line == null) MakeBeam(u);
            Transform emitter = u.View.Emitter;
            Vector3 from = emitter != null ? emitter.position : u.View.transform.TransformPoint(0f, 0f, 0.5f);
            // The drawn end glides along the vein (frame-rate independent easing, kept in the body's own space so a floating-origin shift needs
            // nothing); it only snaps on a new lock far from the last drawn spot.
            if (u.DrawBody != u.Body || (u.DrawLocal - u.LockLocal).sqrMagnitude > 100f) { u.DrawBody = u.Body; u.DrawLocal = u.LockLocal; }
            else u.DrawLocal = Vector3.Lerp(u.DrawLocal, u.LockLocal, 1f - Mathf.Exp(-9f * Time.deltaTime));
            Vector3 to = u.Body.transform.TransformPoint(u.DrawLocal);
            bool working = u.State == Stage.Melting || (u.State == Stage.Scanning && Time.time - u.MeltedAt < 0.6f);
            Color element = AsteroidOres.UiColor(u.Element);
            Color colour = Color.Lerp(glow, new Color(element.r, element.g, element.b, 1f), 0.45f);
            float flicker = 0.8f + 0.2f * Mathf.Sin(Time.time * 23f) * Mathf.Sin(Time.time * 7f);
            colour.a = working ? flicker : 0.25f;
            u.Line.enabled = true;
            const int points = 12;
            Vector3 side = Vector3.Cross(to - from, Vector3.up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(to - from, Vector3.right);
            side = side.normalized;
            Vector3 up = Vector3.Cross(side, (to - from).normalized);
            float scale = Mathf.Pow(u.Blocks, 1f / 3f);
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f);
                // A wavering, goo-like line: it sways most in the middle and is pinned at both ends.
                float sway = Mathf.Sin(t * Mathf.PI) * 0.12f * scale * (working ? 1f : 0.3f);
                Vector3 wobble = side * (Mathf.Sin(Time.time * 9f + t * 11f) * sway) + up * (Mathf.Cos(Time.time * 7f + t * 9f) * sway);
                u.Line.SetPosition(i, Vector3.Lerp(from, to, t) + wobble);
            }
            u.Line.startColor = colour;
            u.Line.endColor = new Color(colour.r, colour.g, colour.b, colour.a * 0.8f);
            u.Line.widthMultiplier = width * scale * (working ? flicker : 0.5f);
            u.Light.enabled = working;
            u.Light.transform.position = to - (to - from).normalized * 0.3f;
            u.Light.color = colour;
        }
    }

    /// <summary>A beam of this ship is melting something now, and where its emitter is in the ship's space (for its sound).</summary>
    public bool MeltingAt(out Vector3 emitter)
    {
        emitter = Vector3.zero;
        foreach (Unit u in list)
        {
            if (u.Body == null || u.View == null || u.State != Stage.Melting) continue;
            emitter = u.Part.Center.ToVector3();
            return true;
        }
        return false;
    }

    void MakeBeam(Unit u)
    {
        var go = new GameObject("Ooze beam");
        go.transform.SetParent(transform, false);
        u.Line = go.AddComponent<LineRenderer>();
        u.Line.useWorldSpace = true; // rebuilt every frame from the transforms (CLAUDE.md, Floating origin 5)
        u.Line.positionCount = 12;
        u.Line.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 0.7f), new Keyframe(1f, 1.4f));
        u.Line.numCapVertices = 4;
        u.Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        u.Line.receiveShadows = false;
        if (beamMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null) beamMaterial = new Material(shader) { name = "Ooze beam" };
        }
        u.Line.sharedMaterial = beamMaterial;
        var lightObject = new GameObject("Ooze glow");
        lightObject.transform.SetParent(go.transform, false);
        u.Light = lightObject.AddComponent<Light>();
        u.Light.type = LightType.Point;
        u.Light.range = 6f;
        u.Light.intensity = 3f;
        u.Light.shadows = LightShadows.None;
    }

    // ------------------------------------------------------------------ readouts

    string Describe()
    {
        text.Clear();
        if (list.Count == 0) return "<color=#FF6B5B>No Ooze beam built</color>";
        Unit locked = null;
        foreach (Unit u in list) if (u.Body != null) { locked = u; break; }
        if (locked != null)
        {
            string name = "<color=#" + ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(locked.Element)) + ">" + MatterInfo.DisplayName(locked.Element) + "</color>";
            text.Append("Melting ").Append(name).Append("  <size=80%><color=#7B8794>").Append(Mathf.Max(0f, locked.Left).ToString("0")).Append(" left, ")
                .Append(locked.Taken.ToString("0.#")).Append(" taken</color></size>");
            if (Locked > 1) text.Append("  <size=75%>x").Append(Locked).Append("</size>");
        }
        else text.Append("<size=80%><color=#7B8794>Aim at a body and click to lock on to the vein there</color></size>");
        text.Append('\n');
        if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice)) text.Append(notice);
        else if (locked != null)
        {
            switch (locked.State)
            {
                case Stage.Hot: text.Append("<color=#FF6B5B>Too hot: the beam has shut down</color>"); break;
                case Stage.NoPower: text.Append("<color=#FF6B5B>No power (500 kW a block)</color>"); break;
                case Stage.NoGoo: text.Append("<color=#FF6B5B>Needs Organic Goo</color>"); break;
                case Stage.Scanning when Time.time - locked.MeltedAt > 0.6f: text.Append("<size=80%><color=#7B8794>Waiting for the body</color></size>"); break;
                default: text.Append("<size=80%><color=#7B8794>Locked: turn freely. Click at nothing to let go</color></size>"); break;
            }
        }
        return text.ToString();
    }

    /// <summary>An Ooze beam's panel: what it is melting.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.OozeBeam) return;
        panel.Section("Ooze beam");
        panel.Readout("Melting", () =>
        {
            if (dirty) Refresh();
            if (!units.TryGetValue(part.Id, out Unit u) || u.Body == null) return "Nothing (select tool 4 and click a body)";
            return MatterInfo.DisplayName(u.Element) + ", " + Mathf.Max(0f, u.Left).ToString("0") + " Mass left";
        });
        panel.Readout("Organic Goo", () =>
        {
            IMatterStore storage = ship != null ? ship.Storage : null;
            float have = storage != null ? storage.Amount(Matter.OrganicGoo) : 0f;
            return have <= 0f && !(ship != null && ship.Creative) ? "Needs Organic Goo" : have.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " held, " + OozeRules.GooUse(Mathf.Max(1, part.Footprint.Volume), 1f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " a second";
        });
        panel.Readout("Reach", () => OozeRules.ReachFor(Mathf.Max(1, part.Footprint.Volume)).ToString("0") + " m along the vein, " + OozeRules.RateFor(Mathf.Max(1, part.Footprint.Volume)).ToString("0") + " Mass/s");
    }
}
