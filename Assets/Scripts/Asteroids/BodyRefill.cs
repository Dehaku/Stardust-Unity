using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using UnityEngine;

/// <summary>What happened to a blast asked of a body (see BodyRefill.Detonate).</summary>
public enum RefillOutcome
{
    /// <summary>The crater was cut (and a chunk thrown out, if there was enough rock for one).</summary>
    Done,
    /// <summary>The body can't be cut this frame (still generating, or edits being applied): try again soon.</summary>
    Busy,
    /// <summary>The blast was in the air, or took no rock: nothing happened.</summary>
    Nothing,
    /// <summary>The body can't be blasted (its voxels can't be read, it is scaled, or the blast is too big to read).</summary>
    Unsupported,
}

/// <summary>What a blast did to a body.</summary>
public sealed class RefillResult
{
    public RefillOutcome Outcome;
    /// <summary>The Mass the crater took out of the body.</summary>
    public float RemovedMass;
    /// <summary>The Mass of the chunk thrown out (0: none), and of the chips sprayed.</summary>
    public float ChunkMass, ChipMass;
    public int Chips;
    /// <summary>The chunk's body, when there is one (it is filled on its first frame).</summary>
    public AsteroidBody Chunk;
    /// <summary>What the rock that came out is made of.</summary>
    public CannonMakeup Makeup;
    /// <summary>How fast the chunk was thrown, in m/s.</summary>
    public float ChunkSpeed;
}

/// <summary>The layout of a body's voxel grid, in the body's own space (unscaled units), read from its chunks.</summary>
public readonly struct BodyGrid
{
    /// <summary>The depth edits and the hull use, the voxels along one side of a chunk, and chunks along one side of the body.</summary>
    public readonly int Depth, Width, PerAxis;
    /// <summary>Palette slots with their own layer (the layers after the density).</summary>
    public readonly int Slots;
    /// <summary>The distance between voxels, a chunk's size, and half the body's size.</summary>
    public readonly float Voxel, Root, Half;

    public BodyGrid(int depth, int width, int perAxis, int slots, float voxel, float root, float half)
    {
        Depth = depth; Width = width; PerAxis = perAxis; Slots = slots; Voxel = voxel; Root = root; Half = half;
    }

    /// <summary>Voxels along one side of the whole body.</summary>
    public int Total => PerAxis * Width;
}

/// <summary>A block of a body's voxels read out for a blast, and where it sits in the body's grid.</summary>
public sealed class BodyRead
{
    public VoxelBlock Block;
    /// <summary>The grid index (across the whole body) of the block's voxel (0, 0, 0).</summary>
    public int X0, Y0, Z0;
}

/// <summary>
/// What the Charge launcher does to a body: reads the rock round a blast into plain arrays, cuts the crater out of the body, and throws the
/// rock that was cut out as a body of its own, at the finer spacing its smaller Mass calls for (BodyResolution): its voxels are sampled from the
/// parent's (shape, and the share of each ore) with fine noise added, and its Mass matches what the crater lost (ChunkFill). The rest of the
/// crater's Mass is sprayed as chips (ChipSpray).
///
/// The crater is cut voxel by voxel, not with a Voxelica sphere: a sphere edit takes whatever the voxels it touches hold, so it can't be made to
/// remove a known Mass, and a chunk made from the same voxels would not match it. All of it is in the body's own space, so a floating-origin
/// shift or a moving, spinning body changes nothing (CLAUDE.md, rules 2 and 6): the only world positions here are the ones the caller hands in
/// for this frame's chips and push.
/// </summary>
public static partial class BodyRefill
{
    /// <summary>The most voxels a blast reads at once (a block this size reads in a few hundred milliseconds).</summary>
    public const int MaxReadVoxels = 12000000;

    /// <summary>The grid of a body that can be read now (its first chunk is generated), else false.</summary>
    public static bool GridOf(AsteroidBody body, out BodyGrid grid)
    {
        grid = default;
        if (body == null) return false;
        VoxelGenerator first = body.Generator;
        if (first == null || !first.IsInitialized || first.Data == null) return false;
        int depth = AsteroidCutter.EditDepth(first);
        int width = first.GetBlockWidth(depth);
        float root = first.RootSize;
        int perAxis = body.ChunksPerAxis;
        grid = new BodyGrid(depth, width, perAxis, BodyFresh.SlotCount(first), root / width, root, root * perAxis * 0.5f);
        return width > 0;
    }

    /// <summary>The body's grid at its fine voxels (LocalDetail): reading it anywhere is right, coarse voxels just read the same several times over.</summary>
    public static BodyGrid FineGrid(in BodyGrid grid, int levels) =>
        new BodyGrid(grid.Depth + levels, grid.Width << levels, grid.PerAxis, grid.Slots, grid.Voxel / (1 << levels), grid.Root, grid.Half);

    /// <summary>The body's voxel spacing in metres (the world scale applied), or 0 when it can't be read yet.</summary>
    public static float SpacingOf(AsteroidBody body) => GridOf(body, out BodyGrid grid) ? grid.Voxel * body.transform.lossyScale.x : 0f;

    /// <summary>
    /// The element of the rock at (or just under) WorldPoint on the body: the nearest rock voxel's main element. False when the body can't be read
    /// now or there's no rock within a couple of voxels. Reads a tiny box, so it's cheap enough to call several times a second.
    /// </summary>
    public static bool MatterAt(AsteroidBody body, Vector3 worldPoint, out Matter matter)
    {
        matter = default;
        if (!GridOf(body, out BodyGrid grid)) return false;
        Vector3 local = body.transform.InverseTransformPoint(worldPoint);
        float reach = 2f * grid.Voxel;
        BodyRead read = Read(body, grid, local - Vector3.one * reach, local + Vector3.one * reach, out bool busy);
        if (busy || read == null) return false;
        int i = VoxelVeins.NearestRock(read.Block, local.ToVec3(), reach * 1.5f);
        if (i < 0) return false;
        matter = body.SlotMatter(VoxelVeins.DominantSlot(read.Block, i));
        return true;
    }

    /// <summary>True when the body can be edited this frame.</summary>
    public static bool Ready(AsteroidBody body) => body != null && body.Settled && !AsteroidPoly.Regenerating;

    /// <summary>
    /// Reads the voxels of the box (body space) and one voxel round it. Null when the box misses the body, or is too big to read; Busy is set
    /// when a chunk it needs can't be read this frame.
    /// </summary>
    public static BodyRead Read(AsteroidBody body, in BodyGrid grid, Vector3 lo, Vector3 hi, out bool busy)
    {
        busy = false;
        int total = grid.Total;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((lo.x + grid.Half) / grid.Voxel) - 1), x1 = Mathf.Min(total - 1, Mathf.CeilToInt((hi.x + grid.Half) / grid.Voxel) + 1);
        int y0 = Mathf.Max(0, Mathf.FloorToInt((lo.y + grid.Half) / grid.Voxel) - 1), y1 = Mathf.Min(total - 1, Mathf.CeilToInt((hi.y + grid.Half) / grid.Voxel) + 1);
        int z0 = Mathf.Max(0, Mathf.FloorToInt((lo.z + grid.Half) / grid.Voxel) - 1), z1 = Mathf.Min(total - 1, Mathf.CeilToInt((hi.z + grid.Half) / grid.Voxel) + 1);
        if (x1 < x0 || y1 < y0 || z1 < z0) return null;
        int nx = x1 - x0 + 1, ny = y1 - y0 + 1, nz = z1 - z0 + 1;
        if ((long)nx * ny * nz > MaxReadVoxels) return null;

        var origin = new Vec3(-grid.Half + x0 * grid.Voxel, -grid.Half + y0 * grid.Voxel, -grid.Half + z0 * grid.Voxel);
        var block = new VoxelBlock(origin, grid.Voxel, nx, ny, nz, grid.Slots);
        var read = new BodyRead { Block = block, X0 = x0, Y0 = y0, Z0 = z0 };

        // Where each voxel of a chunk is in Voxelica's tree, along one axis.
        var inner = new int[grid.Width];
        for (int i = 0; i < inner.Length; i++) inner[i] = Fraktalia.VoxelGen.NativeVoxelTree.ConvertLocalToInner((i + 0.5f) * grid.Voxel, grid.Root);
        byte depth = (byte)grid.Depth;

        Vector3Int lastHash = new Vector3Int(int.MinValue, 0, 0);
        VoxelGenerator chunk = null;
        for (int z = 0; z < nz; z++)
        {
            int gz = z0 + z, hz = gz / grid.Width, lz = gz - hz * grid.Width;
            for (int y = 0; y < ny; y++)
            {
                int gy = y0 + y, hy = gy / grid.Width, ly = gy - hy * grid.Width;
                for (int x = 0; x < nx; x++)
                {
                    int gx = x0 + x, hx = gx / grid.Width, lx = gx - hx * grid.Width;
                    var hash = new Vector3Int(hx, hy, hz);
                    if (hash != lastHash)
                    {
                        lastHash = hash;
                        chunk = body.ChunkAt(hash);
                        if (chunk != null && !BodyRaycast.Readable(chunk)) { busy = true; return null; }
                    }
                    if (chunk == null) continue;
                    int d = chunk.Data[0]._PeekVoxelId_InnerCoordinate(inner[lx], inner[ly], inner[lz], depth);
                    if (d <= 0) continue;
                    int i = block.Index(x, y, z);
                    block.Density[i] = (byte)d;
                    for (int s = 0; s < grid.Slots && s + 1 < chunk.Data.Length; s++)
                        block.Shares[s][i] = (byte)chunk.Data[s + 1]._PeekVoxelId_InnerCoordinate(inner[lx], inner[ly], inner[lz], depth);
                }
            }
        }
        return read;
    }

    /// <summary>What a set of removed voxels is made of: each palette slot's share of their Mass, as the makeup of the chips and the dust.</summary>
    public static CannonMakeup MakeupOf(AsteroidBody body, VoxelBlock block, List<int> indices)
    {
        int slots = block.SlotCount;
        if (slots == 0) return CannonMakeup.Regolith;
        var amounts = new float[slots];
        var kinds = new Matter[slots];
        for (int s = 0; s < slots; s++) kinds[s] = body.SlotMatter(s);
        foreach (int i in indices)
        {
            float visible = VoxelBlock.Visible(block.Density[i]);
            if (visible <= 0f) continue;
            float total = 0f;
            for (int s = 0; s < slots; s++) total += block.Shares[s][i];
            if (total <= 0f) { amounts[0] += visible; continue; }
            float k = visible / total;
            for (int s = 0; s < slots; s++) amounts[s] += block.Shares[s][i] * k;
        }
        return CannonMakeup.FromAmounts(kinds, amounts);
    }

    /// <summary>Whether rock that stays touches this voxel of the block.</summary>
    static bool BesideRock(VoxelBlock block, bool[] removed, int x, int y, int z)
    {
        for (int c = Mathf.Max(0, z - 1); c <= Mathf.Min(block.Nz - 1, z + 1); c++)
        for (int b = Mathf.Max(0, y - 1); b <= Mathf.Min(block.Ny - 1, y + 1); b++)
        for (int a = Mathf.Max(0, x - 1); a <= Mathf.Min(block.Nx - 1, x + 1); a++)
        {
            int i = block.Index(a, b, c);
            if (!removed[i] && block.Density[i] > 0) return true;
        }
        return false;
    }

    /// <summary>
    /// Cuts a set of the block's voxels out of the body (every layer set to zero there), marks the cells round them for a rebuild, and asks
    /// for a recount. The caller has checked the body can be edited (Ready).
    /// </summary>
    public static void Carve(AsteroidBody body, in BodyGrid grid, BodyRead read, List<int> indices)
    {
        VoxelBlock block = read.Block;
        var touched = new Dictionary<VoxelGenerator, (Vector3 min, Vector3 max)>();
        var removed = new bool[block.Nx * block.Ny * block.Nz];
        foreach (int i in indices) if ((uint)i < (uint)removed.Length) removed[i] = true;
        foreach (int i in indices)
        {
            int x = i % block.Nx, y = i / block.Nx % block.Ny, z = i / (block.Nx * block.Ny);
            int gx = read.X0 + x, gy = read.Y0 + y, gz = read.Z0 + z;
            int hx = gx / grid.Width, hy = gy / grid.Width, hz = gz / grid.Width;
            VoxelGenerator chunk = body.ChunkAt(new Vector3Int(hx, hy, hz));
            if (chunk == null) continue;
            var local = new Vector3(gx - hx * grid.Width, gy - hy * grid.Width, gz - hz * grid.Width) * grid.Voxel;
            var centre = local + Vector3.one * (grid.Voxel * 0.5f);
            int freshDimension = BodyFresh.Dimension(chunk);
            chunk._SetVoxel(centre, (byte)grid.Depth, 0, 0);
            // The ore layers are cleared too, except where the crater's wall still reads them (it would show patches of bare rock), and except in fine voxels:
            // their ore is still the wide voxel's one value, and clearing a part of it would split it for nothing.
            bool keepOres = grid.Depth > AsteroidCutter.EditDepth(chunk) || BesideRock(block, removed, x, y, z);
            if (!keepOres) for (int layer = 1; layer < chunk.DimensionCount; layer++) if (layer != freshDimension) chunk._SetVoxel(centre, (byte)grid.Depth, 0, layer);
            if (touched.TryGetValue(chunk, out var box)) touched[chunk] = (Vector3.Min(box.min, local), Vector3.Max(box.max, local));
            else touched[chunk] = (local, local);
        }
        MarkFreshShell(body, grid, read, indices, removed);
        foreach (var pair in touched)
            pair.Key.SetRegionsDirty(pair.Value.min - Vector3.one * grid.Voxel, pair.Value.max + Vector3.one * (2f * grid.Voxel), 0);
        body.NoteEdited();
        body.MarkForRecount();
    }

    /// <summary>
    /// The surface a carve leaves is freshly cut (BodyFresh): every removed voxel that touches a voxel that stays is marked fresh, and so is
    /// that neighbour, in the same edit (freshness is set, never added). Voxels deep inside the crater are not touched. All in grid indices.
    /// </summary>
    static void MarkFreshShell(AsteroidBody body, in BodyGrid grid, BodyRead read, List<int> indices, bool[] removed)
    {
        VoxelBlock block = read.Block;
        int nx = block.Nx, ny = block.Ny, nz = block.Nz, total = grid.Total;
        foreach (int i in indices)
        {
            if ((uint)i >= (uint)removed.Length) continue;
            int x = i % nx, y = i / nx % ny, z = i / (nx * ny);
            bool edge = false;
            for (int axis = 0; axis < 3 && !edge; axis++)
            for (int sign = -1; sign <= 1 && !edge; sign += 2)
            {
                int ax = x + (axis == 0 ? sign : 0), ay = y + (axis == 1 ? sign : 0), az = z + (axis == 2 ? sign : 0);
                bool inside = ax >= 0 && ay >= 0 && az >= 0 && ax < nx && ay < ny && az < nz;
                if (inside && removed[(az * ny + ay) * nx + ax]) continue; // another removed voxel
                edge = true;
                MarkGridVoxel(body, grid, read.X0 + ax, read.Y0 + ay, read.Z0 + az, total);
            }
            if (edge) MarkGridVoxel(body, grid, read.X0 + x, read.Y0 + y, read.Z0 + z, total);
        }
    }

    static void MarkGridVoxel(AsteroidBody body, in BodyGrid grid, int gx, int gy, int gz, int total)
    {
        if (gx < 0 || gy < 0 || gz < 0 || gx >= total || gy >= total || gz >= total) return;
        int hx = gx / grid.Width, hy = gy / grid.Width, hz = gz / grid.Width;
        VoxelGenerator chunk = body.ChunkAt(new Vector3Int(hx, hy, hz));
        if (chunk == null) return;
        BodyFresh.MarkIndex(chunk, gx - hx * grid.Width, gy - hy * grid.Width, gz - hz * grid.Width, grid.Width, grid.Depth, grid.Voxel);
    }

    /// <summary>
    /// Blasts the body: cuts the crater the blasts (in the body's space) make, makes a chunk body of the rock that came out and throws it along
    /// Normal, sprays chips, and gives the body the push back. The point and normal are in the world, this frame. Returns Busy when the body
    /// can't be edited yet; nothing has been changed then.
    ///
    /// Nominal is null when the blasts are the charges' own. On a body so coarse that the crater is bigger than the charges' own blasts, it is
    /// those own blasts (same poses, own radii): the chunk is made from them, with the Mass they would take from solid rock (never more than
    /// the crater removed), and the rest of the crater's Mass is simply gone.
    /// </summary>
    public static RefillResult Detonate(AsteroidBody parent, IReadOnlyList<PlacedBlast> blasts, Vector3 worldPoint, Vector3 worldNormal,
                                        ulong seed, float chipSpeed, IReadOnlyList<PlacedBlast> nominal = null)
    {
        var result = new RefillResult { Outcome = RefillOutcome.Unsupported };
        if (parent == null || blasts == null || blasts.Count == 0 || AsteroidPoly.Active == null) return result;
        if (Mathf.Abs(parent.transform.lossyScale.x - 1f) > 0.01f || !GridOf(parent, out BodyGrid grid)) return result;
        if (!Ready(parent)) { result.Outcome = RefillOutcome.Busy; return result; }

        var field = new BlastField(blasts);
        field.Bounds(out Vec3 lo, out Vec3 hi);
        // Finer voxels where the blast digs, on a body with wide ones; it goes off once they are in.
        Vector3 middle = (lo.ToVector3() + hi.ToVector3()) * 0.5f;
        if (!LocalDetail.Prepare(parent, parent.transform.TransformPoint(middle), (hi.ToVector3() - lo.ToVector3()).magnitude * 0.5f, out bool fine)) { result.Outcome = RefillOutcome.Busy; return result; }
        if (fine) grid = FineGrid(grid, LocalDetail.LevelsOf(parent.Generator));
        BodyRead read = Read(parent, grid, lo.ToVector3(), hi.ToVector3(), out bool busy);
        if (busy) { result.Outcome = RefillOutcome.Busy; return result; }
        if (read == null) { result.Outcome = RefillOutcome.Nothing; return result; }

        CarveResult carve = BlastCarve.Removed(read.Block, field);
        if (carve.Mass <= 0.0 || carve.Indices.Count == 0) { result.Outcome = RefillOutcome.Nothing; return result; }

        Vector3 normal = worldNormal.sqrMagnitude > 1e-6f ? worldNormal.normalized : Vector3.up;
        float removed = (float)carve.Mass;
        float nominalMass = 0f;
        if (nominal != null) foreach (PlacedBlast blast in nominal) nominalMass += ChargeRules.NominalMass(blast.Shape);
        ChargeRules.Split(removed, nominalMass, nominal != null, out float chunkMass, out float chipMass);
        bool chunky = chunkMass > 0f;
        BlastField chunkField = nominal != null ? new BlastField(nominal) : field;
        CannonMakeup makeup = MakeupOf(parent, read.Block, carve.Indices); // before the cut: it is this rock that comes out

        // The chunk is built from the voxels as they are now, so it is made before they are cut.
        ChunkFill fill = null;
        if (chunky)
        {
            float spacing = Mathf.Min(grid.Voxel, (float)BodyResolution.SpacingFor(chunkMass));
            fill = ChunkFill.Build(read.Block, chunkField, chunkMass, spacing, seed);
            if (fill.Mass <= 0.0) fill = null;
        }

        Carve(parent, grid, read, carve.Indices);

        Rigidbody parentBody = parent.GetComponent<Rigidbody>();
        result.RemovedMass = removed;
        result.Makeup = makeup;
        if (fill != null)
        {
            chipMass += chunkMass - (float)fill.Mass;
            chunkMass = (float)fill.Mass;
            Vector3 comWorld = parent.transform.TransformPoint(fill.CentreOfMass.ToVector3());
            float speed = ChargeRules.EjectSpeed(chunkMass);
            Vector3 velocity = (parentBody != null ? parentBody.GetPointVelocity(comWorld) : Vector3.zero) + normal * speed;
            Vector3 spin = parentBody != null ? parentBody.angularVelocity * Mathf.Rad2Deg : Vector3.zero;
            result.Chunk = MakeChunkBody(parent, fill, chunkMass, velocity, spin, seed, normal, worldPoint, chunkField);
            result.ChunkMass = chunkMass;
            result.ChunkSpeed = speed;
            // The push back: the chunk's momentum, at the chunk, against the way it went.
            if (parentBody != null && !parentBody.isKinematic) parentBody.AddForceAtPosition(-normal * (chunkMass * speed), comWorld, ForceMode.Impulse);
        }
        result.ChipMass = Mathf.Max(0f, chipMass);
        if (result.ChipMass > 0.01f) result.Chips = ChipSpray.Burst(parent, worldPoint, normal, result.ChipMass, chipSpeed, makeup);
        result.Outcome = RefillOutcome.Done;
        return result;
    }

    // ------------------------------------------------------------------ the chunk's body

    static int made;
    static Transform holder;

    /// <summary>
    /// A new body of the chunk: a copy of the parent's root (its Rigidbody settings and scripts) and of one of its chunks as the template, laid
    /// out for the chunk's size and spacing, and filled on its first frame (ChunkFiller). Under a streamed parent it is an unregistered
    /// StreamedBody, which the asteroid streamer adopts as a new piece: it is saved and loaded back like a split-off piece.
    /// </summary>
    static AsteroidBody MakeChunkBody(AsteroidBody parent, ChunkFill fill, float chunkMass, Vector3 velocity, Vector3 spinDegrees, ulong seed,
                                      Vector3 worldNormal, Vector3 worldPoint, BlastField field)
    {
        float spacing = fill.Spacing;
        float bodySize = fill.Across * spacing;
        GameObject root = CloneRoot(parent.gameObject, $"{BaseName(parent.name)} (chunk {++made})");
        root.transform.SetPositionAndRotation(parent.transform.TransformPoint(fill.Centre.ToVector3()), parent.transform.rotation);
        root.transform.localScale = Vector3.one;

        if (root.TryGetComponent(out Rigidbody rb))
        {
            // Placeholder mass properties until the body is counted: a solid ball the size of the cube.
            float radius = bodySize * 0.35f;
            float inertia = 0.4f * chunkMass * radius * radius;
            rb.mass = Mathf.Max(0.01f, chunkMass);
            rb.automaticCenterOfMass = false;
            rb.automaticInertiaTensor = false;
            rb.centerOfMass = (fill.CentreOfMass - fill.Centre).ToVector3();
            rb.inertiaTensor = new Vector3(inertia, inertia, inertia);
            rb.inertiaTensorRotation = Quaternion.identity;
        }

        var body = root.GetComponent<AsteroidBody>();
        body.NoStandIn = true;
        body.ChunksPerAxis = 1;
        body.SetStartMotion(velocity, spinDegrees);

        BodyShape shape = root.GetComponent<BodyShape>();
        if (shape == null) shape = root.AddComponent<BodyShape>();
        shape.Configure(0.4f, 0f, 1f, 1, spacing);

        VoxelGenerator template = CopyChunk(TemplateOf(parent), root.transform);
        string worldSeed = "chunk-" + seed.ToString("x16");
        foreach (WorldGenerator world in root.GetComponentsInChildren<WorldGenerator>(true)) world.WorldSeed = worldSeed;
        body.RefreshChunks();
        template.RootSize = bodySize;
        AsteroidPoly.Active.Prepare(body);

        var filler = root.AddComponent<ChunkFiller>();
        filler.Set(fill);

        if (parent.TryGetComponent(out StreamedBody parentStreamed))
        {
            BodySpec spec = JsonUtility.FromJson<BodySpec>(JsonUtility.ToJson(parentStreamed.Spec));
            spec.mass = chunkMass;
            spec.spacing = spacing;
            spec.bodySize = bodySize;
            spec.radiusFraction = 0.4f;
            spec.lumpiness = 0f;
            spec.lumpFrequency = 1f;
            spec.detailLayers = 1;
            spec.worldSeed = worldSeed;
            var streamed = root.AddComponent<StreamedBody>();
            streamed.Set(parentStreamed.Id, spec, parentStreamed.GeneratedAt, true);
            streamed.Registered = false; // a new piece: the streamer gives it an id of its own and saves it
        }

        // Off a body a ship holds, the chunk flies free of the ship: its push on top of the ship's speed there, not of the held body's own (it is kinematic).
        if (BodyWeld.FreePiece(parent, root, out Vector3 along, out Vector3 turning, out Transform home))
        {
            Vector3 heldSpeed = parent.TryGetComponent(out Rigidbody frozen) ? frozen.GetPointVelocity(root.transform.position) : Vector3.zero;
            body.SetStartMotion(velocity - heldSpeed + along, turning * Mathf.Rad2Deg);
        }
        root.transform.SetParent(home, true);
        root.SetActive(true);

        // The chunk is born inside the crater's edge, touching the parent: they ignore each other until clear.
        float reach = Mathf.Max(fill.Size, 2f);
        SplitCollisionGuard.Watch(parent, body, 1.5f, worldPoint, worldNormal, 2f * reach);
        return body;
    }

    /// <summary>The parent's chunk the template is copied from: the one at the grid's corner if it still exists, else any.</summary>
    static VoxelGenerator TemplateOf(AsteroidBody parent)
    {
        VoxelGenerator corner = parent.ChunkAt(Vector3Int.zero);
        return corner != null ? corner : parent.Generator;
    }

    static string BaseName(string name)
    {
        int at = name.IndexOf(" (chunk ", System.StringComparison.Ordinal);
        if (at > 0) name = name.Substring(0, at);
        at = name.IndexOf(" (split ", System.StringComparison.Ordinal);
        return at > 0 ? name.Substring(0, at) : name;
    }

    /// <summary>A new, inactive body root with copies of the original's Rigidbody settings and scripts (see AsteroidSplitter.CloneRoot).</summary>
    static GameObject CloneRoot(GameObject source, string name)
    {
        var root = new GameObject(name);
        root.SetActive(false); // nothing wakes until it is set up
        root.layer = source.layer;
        root.tag = source.tag;
        root.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        root.transform.localScale = source.transform.lossyScale;

        if (source.TryGetComponent(out Rigidbody from))
        {
            Rigidbody to = root.AddComponent<Rigidbody>();
            to.mass = from.mass;
            to.linearDamping = from.linearDamping;
            to.angularDamping = from.angularDamping;
            to.useGravity = from.useGravity;
            to.isKinematic = from.isKinematic;
            to.interpolation = from.interpolation;
            to.collisionDetectionMode = from.collisionDetectionMode;
            to.constraints = from.constraints;
            to.maxAngularVelocity = from.maxAngularVelocity;
        }
        foreach (MonoBehaviour script in source.GetComponents<MonoBehaviour>())
        {
            if (script == null || script is SplitCollisionGuard || script is BodyStandIn || script is StreamedBody || script is ChunkFiller) continue;
            System.Type type = script.GetType();
            Component copy = root.GetComponent(type);
            if (copy == null) copy = root.AddComponent(type);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(script), copy);
            ((MonoBehaviour)copy).enabled = script.enabled;
        }
        return root;
    }

    /// <summary>A copy of one chunk under the new body, without its hull pieces and with nothing set to generate or load on start.</summary>
    static VoxelGenerator CopyChunk(VoxelGenerator chunk, Transform parent)
    {
        if (holder == null)
        {
            holder = new GameObject("Body Refill (inactive)").transform;
            holder.gameObject.SetActive(false);
        }
        GameObject copy = Object.Instantiate(chunk.gameObject, holder);
        copy.name = chunk.name;
        foreach (VoxelPiece piece in copy.GetComponentsInChildren<VoxelPiece>(true))
        {
            // The pieces' meshes belong to the original; the copy's hull builds its own.
            if (piece.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            if (piece.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = null;
            piece.voxelMesh = null;
            Object.DestroyImmediate(piece.gameObject);
        }
        foreach (WorldGenerator world in copy.GetComponentsInChildren<WorldGenerator>(true)) world.GenerateOnStart = false;
        foreach (VoxelSaveSystem save in copy.GetComponentsInChildren<VoxelSaveSystem>(true)) save.LoadOnStart = false;
        VoxelGenerator generator = copy.GetComponent<VoxelGenerator>();
        generator.Neighbours = new VoxelGenerator[27]; // the copied links point at the original's neighbours
        generator.ChunkHash = Vector3Int.zero;
        copy.transform.SetParent(parent, false); // the new root is inactive, so it stays asleep
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        return generator;
    }
}
