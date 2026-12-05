using System.Collections.Generic;
using System.Text;
using Fraktalia.VoxelGen;
using TMPro;
using UnityEngine;

/// <summary>
/// Prototype grinder (IDEAS.md / PARTS.md). Every voxel whose centre is inside the harvest zone
/// melts over time: each cubic metre of visible rock in the zone gives up Mass per second equal
/// to the tier, so a full voxel lasts 10 / tier seconds whatever its size. The harvested Mass is
/// split between the kinds of matter in the body's palette by the voxel's shares and added to the totals.
///
/// Only density above the surface level counts as Mass: that's what the mesh and the collider are built
/// from. Density below it keeps melting at the same pace (so the hull shrinks smoothly) but gives nothing.
///
/// Size follows the tier rule in IDEAS.md: 5 blocks wide at tier 1, 2 more per tier (23 at tier 10).
/// The harvest zone is as wide as the grinder and Zone Depth blocks deep.
/// </summary>
public class Grinder : MonoBehaviour
{
    [Header("Grinder")]
    [Tooltip("Sets the size (5 wide at tier 1, +2 per tier) and the speed: each cubic metre of rock in the zone gives up this much Mass per second.")]
    [SerializeField, Range(1, 10)] int tier = 1;
    [Tooltip("Seconds between harvest steps. Each step removes whatever the elapsed time allows, so this only changes how smooth it looks.")]
    [SerializeField, Range(0.05f, 1f)] float stepInterval = 0.2f;
    [Tooltip("Depth of the harvest zone in front of the grinder, in blocks (metres).")]
    [SerializeField, Range(1f, 4f)] float zoneDepth = 2f;

    [Header("Parts (resized by tier)")]
    [Tooltip("The harvest zone: a unit cube scaled to the zone size. Its blue +Z axis points away from the grinder.")]
    [SerializeField] Transform harvestZone;
    [SerializeField] Transform body;
    [SerializeField] Transform trimTop, trimBottom, trimLeft, trimRight;

    [Header("Feed (stand-in for the funnel)")]
    [Tooltip("Strongest push the feed can give, in m/s². It steers asteroids near the zone onto the zone's centre line and holds them at the feed speed, the way the funnel guides bodies in. 0 = off.")]
    [SerializeField, Range(0f, 2f)] float feedStrength = 0.5f;
    [Tooltip("Whether the feed (tractor pull) is on. Toggled with F while piloting.")]
    [SerializeField] bool feedOn = true;
    [Tooltip("When a body touches the zone but none of its rock voxels reach into it (wide voxel spacing), melt its nearest rock voxels instead. Toggled with N while piloting.")]
    [SerializeField] bool nearestFallback = true;
    [Tooltip("How far in front of the zone the feed reaches, in metres.")]
    [SerializeField, Range(0f, 10f)] float feedReach = 3f;
    [Tooltip("Approach speed per tier, in m/s. 0.1 matches the melt rate: a 1 m layer melts in 10 s at tier 1.")]
    [SerializeField, Range(0f, 1f)] float feedSpeedPerTier = 0.1f;

    [Header("Readout")]
    [SerializeField] TMP_Text readout;
    [SerializeField] Renderer zoneRenderer;
    [SerializeField] Color zoneIdleColor = new Color(1f, 0.45f, 0.1f, 0.08f);
    [SerializeField] Color zoneGrindingColor = new Color(1f, 0.55f, 0.1f, 0.35f);

    [Header("Composition readout")]
    [Tooltip("Text beside the grinder listing what the body being ground is made of.")]
    [SerializeField] TMP_Text compositionReadout;
    [Tooltip("Composition readout updates per second. Lower is cheaper; the numbers come from the body's ledger, so even 30 is light.")]
    [SerializeField, Range(0.5f, 30f)] float compositionTickRate = 4f;
    [Tooltip("Seconds the composition stays up after grinding stops.")]
    [SerializeField, Range(0f, 10f)] float compositionLinger = 3f;

    const int SurfaceLevel = AsteroidBody.SurfaceLevel;
    const float FullVoxelSecondsAtTier1 = 10f; // 10 Mass per m³ melting at 1 Mass per m³ per second
    const float RateWindow = 2f;               // seconds the Mass/s readout averages over
    const float BlockMass = 10f;               // Mass of one 1 m block of grinder, for the Rigidbody
    const float BehindFace = 0.5f;             // metres behind the zone (into the grinder's face) that still get ground
    const float TouchMargin = 0.25f;          // metres around the zone a collider may be and still count as touching it
    const float FallbackDepth = 0.25f;        // metres of rock across the zone's face the fallback melts as, per the normal rate

    readonly float[] harvested = new float[AsteroidOres.MatterCount];
    readonly float[] shareScratch = new float[AsteroidOres.MaxSlots];
    readonly float[] takenPerSlot = new float[AsteroidOres.MaxSlots];
    readonly List<int> compositionOrder = new List<int>();
    readonly StringBuilder compositionText = new StringBuilder(512);
    readonly Queue<(float time, float mass)> recent = new Queue<(float, float)>();
    readonly Dictionary<VoxelGenerator, float> pendingTime = new Dictionary<VoxelGenerator, float>();
    readonly List<VoxelGenerator> generators = new List<VoxelGenerator>();
    readonly List<Vector3> zoneVoxels = new List<Vector3>();
    readonly List<float> zoneShares = new List<float>();
    readonly List<(float distance, Vector3 centre)> nearest = new List<(float, Vector3)>();
    readonly Collider[] touchOverlaps = new Collider[64];
    bool meltChanged;
    Vector3 meltMin, meltMax;
    float lastFallbackTime = -100f;
    /// <summary>Grinding steps that used the nearest-voxel fallback (since play started).</summary>
    public int FallbackSteps { get; private set; }
    readonly HashSet<Rigidbody> pulled = new HashSet<Rigidbody>();
    readonly Collider[] overlaps = new Collider[64];
    readonly StringBuilder text = new StringBuilder(256);

    float stepTimer, generatorRefreshTimer, glow, compositionTimer, lastGrindTime = -100f;
    int voxelsInZone, appliedTier = -1;
    string currentTarget;
    AsteroidBody compositionBody;
    MaterialPropertyBlock zoneBlock;
    Rigidbody ownBody;

    public int Tier { get => tier; set { tier = Mathf.Clamp(value, 1, 10); ApplyTierSize(); } }
    /// <summary>Width in blocks (metres): 5 at tier 1, +2 per tier.</summary>
    public int Width => WidthForTier(tier);
    public static int WidthForTier(int t) => 5 + 2 * (Mathf.Clamp(t, 1, 10) - 1);
    public float Harvested(Matter matter) => harvested[(int)matter];
    public float TotalHarvested { get { float t = 0f; foreach (float h in harvested) t += h; return t; } }
    public float Rate { get; private set; }

    [ContextMenu("Reset Totals")]
    public void ResetTotals()
    {
        System.Array.Clear(harvested, 0, harvested.Length);
        recent.Clear();
    }

    void Awake()
    {
        ownBody = GetComponent<Rigidbody>();
        ApplyTierSize();
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        // Resizing transforms from OnValidate directly upsets Unity; do it right after.
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) ApplyTierSize(); };
#endif
    }

    /// <summary>Scales the body, zone and trim to the tier's width and sets the Rigidbody's mass.</summary>
    public void ApplyTierSize()
    {
        float w = Width;
        appliedTier = tier;
        if (body != null) body.localScale = Vector3.one * w;
        if (harvestZone != null)
        {
            harvestZone.localScale = new Vector3(w, w, zoneDepth);
            harvestZone.localPosition = new Vector3(0f, 0f, (w + zoneDepth) * 0.5f);
        }
        float half = w * 0.5f, front = w * 0.5f - 0.05f;
        SetTrim(trimTop, new Vector3(0f, half, front), new Vector3(w + 0.3f, 0.3f, 0.3f));
        SetTrim(trimBottom, new Vector3(0f, -half, front), new Vector3(w + 0.3f, 0.3f, 0.3f));
        SetTrim(trimLeft, new Vector3(-half, 0f, front), new Vector3(0.3f, w + 0.3f, 0.3f));
        SetTrim(trimRight, new Vector3(half, 0f, front), new Vector3(0.3f, w + 0.3f, 0.3f));
        if (readout != null)
        {
            readout.transform.localPosition = new Vector3(0f, half + 3f + w * 0.1f, 0f);
            readout.fontSize = 5f * Mathf.Max(1f, w / 5f * 0.6f + 0.4f);
            readout.rectTransform.sizeDelta = new Vector2(5.5f, 4f) * (readout.fontSize / 5f);
        }
        if (compositionReadout != null)
        {
            // Beside the grinder's right edge, a little forward so it isn't hidden by the body.
            float size = Mathf.Max(1f, w / 5f * 0.6f + 0.4f);
            compositionReadout.fontSize = 4f * size;
            compositionReadout.rectTransform.sizeDelta = new Vector2(7f, 8f) * size;
            compositionReadout.transform.localPosition = new Vector3(half + 1f + 3.5f * size, 0f, half);
        }
        Rigidbody rb = ownBody != null ? ownBody : GetComponent<Rigidbody>();
        if (rb != null) rb.mass = w * w * w * BlockMass;
    }

    static void SetTrim(Transform t, Vector3 position, Vector3 scale)
    {
        if (t == null) return;
        t.localPosition = position;
        t.localScale = scale;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Grinder.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (harvestZone == null) return;
        if (appliedTier != tier || !Mathf.Approximately(harvestZone.localScale.z, zoneDepth)) ApplyTierSize();

        generatorRefreshTimer -= Time.deltaTime;
        if (generatorRefreshTimer <= 0f)
        {
            generatorRefreshTimer = 1f;
            generators.Clear();
            generators.AddRange(FindObjectsByType<VoxelGenerator>());
        }

        stepTimer += Time.deltaTime;
        if (stepTimer >= stepInterval)
        {
            Step(stepTimer);
            stepTimer = 0f;
        }

        UpdateVisuals();
    }

    void Step(float elapsed)
    {
        float stepMass = 0f;
        int voxels = 0;
        string target = null;

        foreach (VoxelGenerator generator in generators)
        {
            if (generator == null) continue;
            if (!NearZone(generator)) { pendingTime.Remove(generator); continue; }

            pendingTime.TryGetValue(generator, out float time);
            time = Mathf.Min(time + elapsed, 1f);

            // Wait while Voxelica still has edits queued (ours included), so we never read a value
            // we've already taken from. The time carries over to the next step.
            if (!generator.IsInitialized || generator.Locked || generator.VoxelTreeDirty || generator.Data == null)
            {
                pendingTime[generator] = time;
                continue;
            }
            pendingTime[generator] = 0f;

            float mass = HarvestFrom(generator, time, out int count);
            voxels += count;
            if (count > 0 && target == null)
            {
                target = BodyName(generator);
                compositionBody = generator.GetComponentInParent<AsteroidBody>();
                lastGrindTime = Time.time;
            }
            stepMass += mass;
        }

        voxelsInZone = voxels;
        currentTarget = target;
        if (stepMass > 0f) recent.Enqueue((Time.time, stepMass));
    }

    bool NearZone(VoxelGenerator generator)
    {
        Transform t = generator.transform;
        float scale = t.lossyScale.x;
        Vector3 centre = t.TransformPoint(Vector3.one * (generator.RootSize * 0.5f));
        float reach = generator.RootSize * scale * 0.87f + harvestZone.lossyScale.magnitude * 0.5f;
        return (centre - harvestZone.position).sqrMagnitude < reach * reach;
    }

    /// <summary>
    /// Melts the rock in the zone. Returns the Mass taken and how many voxels held visible rock.
    ///
    /// Every voxel whose cell overlaps the zone melts, in proportion to how much of the cell is inside, so the rate per
    /// cubic metre (and the hole's shape) holds at any voxel spacing. Only counting voxels whose centre is inside
    /// missed bodies with wide spacing: the surface sits between voxel centres, so it could be in the zone with every
    /// centre that holds it outside. If the body's colliders touch the zone and still no rock overlaps it, the
    /// nearest rock voxels melt instead (the fallback), so a body pressed against the face is never left unmined.
    /// </summary>
    float HarvestFrom(VoxelGenerator generator, float seconds, out int voxelsWithRock)
    {
        voxelsWithRock = 0;
        int depth = AsteroidCutter.EditDepth(generator);
        int width = generator.GetBlockWidth(depth);
        float voxelSize = generator.GetVoxelSize(depth);
        float metres = voxelSize * generator.transform.lossyScale.x;
        float fullVoxelMass = AsteroidOres.MassPerCubicMetre * metres * metres * metres;

        Matrix4x4 zoneToLocal = generator.transform.worldToLocalMatrix * harvestZone.localToWorldMatrix;
        Matrix4x4 localToZone = zoneToLocal.inverse;

        // Rock pushed past the zone into the grinder's face is ground too. Without this, a voxel that slips
        // behind the zone (the feed outpacing the melt for a moment) is never eaten and wedges the body in place.
        float back = -0.5f - BehindFace / Mathf.Max(0.01f, harvestZone.lossyScale.z);

        // The zone's bounds in the generator's local space.
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 c = new Vector3((corner & 1) - 0.5f, ((corner >> 1) & 1) - 0.5f, ((corner >> 2) & 1) == 0 ? back : 0.5f);
            Vector3 p = zoneToLocal.MultiplyPoint3x4(c);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        // Half a voxel cell's reach along each zone axis, in zone units.
        float h = voxelSize * 0.5f;
        Vector3 reach = new Vector3(
            h * (Mathf.Abs(localToZone.m00) + Mathf.Abs(localToZone.m01) + Mathf.Abs(localToZone.m02)),
            h * (Mathf.Abs(localToZone.m10) + Mathf.Abs(localToZone.m11) + Mathf.Abs(localToZone.m12)),
            h * (Mathf.Abs(localToZone.m20) + Mathf.Abs(localToZone.m21) + Mathf.Abs(localToZone.m22)));

        // Where the voxels are. Voxelica's hull draws each voxel's value at the voxel's lower corner, not its centre
        // (marching cubes samples the grid at index x * voxel size), so that's where the visible surface puts the rock.
        // Measuring from centres put the rock half a voxel (+x, +y, +z) off what you see: at 2 m spacing the grinder
        // mined rock that looked out of reach on one side and missed rock inside the zone on the other. Edits still
        // address a voxel through its centre (Centre), which is inside its cell.
        Vector3 toSample = Vector3.one * h;

        // Voxels whose cells reach into the zone: the bounds grown by a voxel.
        Vector3 grow = Vector3.one * voxelSize;
        Vector3Int from = VoxelIndex(min - grow, voxelSize, width, true);
        Vector3Int to = VoxelIndex(max + grow, voxelSize, width, false);
        zoneVoxels.Clear();
        zoneShares.Clear();
        for (int x = from.x; x <= to.x; x++)
        for (int y = from.y; y <= to.y; y++)
        for (int z = from.z; z <= to.z; z++)
        {
            Vector3 centre = new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize);
            float share = CellShare(localToZone, centre - toSample, h, reach, back);
            if (share <= 0f) continue;
            zoneVoxels.Add(centre);
            zoneShares.Add(share);
        }

        float maxRemove = AsteroidBody.VisibleRange * tier * seconds / FullVoxelSecondsAtTier1;
        meltChanged = false;
        meltMin = Vector3.positiveInfinity; meltMax = Vector3.negativeInfinity;
        System.Array.Clear(takenPerSlot, 0, takenPerSlot.Length);
        Matter[] palette = AsteroidPalette.For(generator);
        int slots = Mathf.Min(palette.Length, generator.Data.Length - 1);

        float mass = Melt(generator, depth, maxRemove, fullVoxelMass, palette, slots, ref voxelsWithRock);

        // Fallback: touching, but no rock in any overlapping cell. Melt the rock voxels nearest the zone instead, as
        // many as cover the zone's face, at the rate a body just touching the zone would give: a layer Fallback Depth
        // deep across the face. (At full rate it melted as if the zone were packed with rock, 10x and more what the
        // same body gave once it was properly inside.)
        if (nearestFallback && voxelsWithRock == 0 && Touching(generator))
        {
            Vector3 zoneScale = harvestZone.lossyScale;
            Vector3 far = grow * 3f;
            from = VoxelIndex(min - far, voxelSize, width, true);
            to = VoxelIndex(max + far, voxelSize, width, false);
            nearest.Clear();
            for (int x = from.x; x <= to.x; x++)
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            {
                Vector3 centre = new Vector3((x + 0.5f) * voxelSize, (y + 0.5f) * voxelSize, (z + 0.5f) * voxelSize);
                Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, generator.RootSize);
                if (generator.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth) <= SurfaceLevel) continue;
                Vector3 p = localToZone.MultiplyPoint3x4(centre - toSample);
                Vector3 clamped = new Vector3(Mathf.Clamp(p.x, -0.5f, 0.5f), Mathf.Clamp(p.y, -0.5f, 0.5f), Mathf.Clamp(p.z, back, 0.5f));
                nearest.Add((Vector3.Scale(p - clamped, zoneScale).sqrMagnitude, centre));
            }
            if (nearest.Count > 0)
            {
                nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
                int take = Mathf.Clamp(Mathf.RoundToInt(zoneScale.x * zoneScale.y / Mathf.Max(0.01f, metres * metres)), 1, nearest.Count);
                zoneVoxels.Clear();
                zoneShares.Clear();
                float share = Mathf.Min(1f, zoneScale.x * zoneScale.y * FallbackDepth / (take * metres * metres * metres));
                for (int i = 0; i < take; i++) { zoneVoxels.Add(nearest[i].centre); zoneShares.Add(share); }
                mass += Melt(generator, depth, maxRemove, fullVoxelMass, palette, slots, ref voxelsWithRock);
                FallbackSteps++;
                lastFallbackTime = Time.time;
            }
        }

        if (meltChanged)
        {
            Vector3 half = (meltMax - meltMin) * 0.5f + Vector3.one * voxelSize;
            generator.SetRegionsDirty((meltMin + meltMax) * 0.5f, half, half, 0);
        }
        if (mass > 0f)
        {
            AsteroidBody owner = generator.GetComponentInParent<AsteroidBody>();
            if (owner != null) owner.RemoveMass(takenPerSlot, slots);
        }
        return mass;
    }

    /// <summary>
    /// How much of a voxel's cell is inside the zone, 0 to 1. Whole cells in or out are settled from the cell's reach;
    /// a cell on the zone's edge is sampled at 27 points.
    /// </summary>
    static float CellShare(Matrix4x4 localToZone, Vector3 centre, float h, Vector3 reach, float back)
    {
        Vector3 p = localToZone.MultiplyPoint3x4(centre);
        if (Mathf.Abs(p.x) - reach.x > 0.5f || Mathf.Abs(p.y) - reach.y > 0.5f || p.z + reach.z < back || p.z - reach.z > 0.5f) return 0f;
        if (Mathf.Abs(p.x) + reach.x <= 0.5f && Mathf.Abs(p.y) + reach.y <= 0.5f && p.z - reach.z >= back && p.z + reach.z <= 0.5f) return 1f;
        int inside = 0;
        float o = h * (2f / 3f);
        for (int i = -1; i <= 1; i++)
        for (int j = -1; j <= 1; j++)
        for (int k = -1; k <= 1; k++)
        {
            Vector3 q = localToZone.MultiplyPoint3x4(centre + new Vector3(i * o, j * o, k * o));
            if (Mathf.Abs(q.x) <= 0.5f && Mathf.Abs(q.y) <= 0.5f && q.z >= back && q.z <= 0.5f) inside++;
        }
        return inside / 27f;
    }

    /// <summary>Whether any of this generator's colliders reaches into the zone (or the strip behind it that's ground too).</summary>
    bool Touching(VoxelGenerator generator)
    {
        Vector3 scale = harvestZone.lossyScale;
        Vector3 centre = harvestZone.position - harvestZone.forward * (BehindFace * 0.5f);
        Vector3 half = scale * 0.5f + new Vector3(TouchMargin, TouchMargin, TouchMargin + BehindFace * 0.5f);
        int count = Physics.OverlapBoxNonAlloc(centre, half, touchOverlaps, harvestZone.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (AsteroidCutter.FindGenerator(touchOverlaps[i]) == generator) return true;
        return false;
    }

    /// <summary>Melts the voxels in Zone Voxels, each at its Zone Share of the full rate. Adds to the step's totals.</summary>
    float Melt(VoxelGenerator generator, int depth, float maxRemove, float fullVoxelMass, Matter[] palette, int slots, ref int voxelsWithRock)
    {
        const float visibleRange = AsteroidBody.VisibleRange;
        float mass = 0f;
        for (int v = 0; v < zoneVoxels.Count; v++)
        {
            Vector3 centre = zoneVoxels[v];
            Vector3Int inner = VoxelGenerator.ConvertLocalToInner(centre, generator.RootSize);
            int density = generator.Data[0]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
            if (density <= 0) continue;
            if (density > SurfaceLevel) voxelsWithRock++;

            // The visible part of a full voxel (127 density) melts in 10 / tier seconds, which gives tier Mass/s per
            // m³. Density below the surface keeps melting at the same pace so the hull shrinks smoothly, but holds no
            // Mass. Stochastic rounding keeps the average rate exact even when a step removes less than 1.
            float want = Mathf.Min(density, maxRemove * zoneShares[v]);
            int remove = Mathf.FloorToInt(want);
            if (Random.value < want - remove) remove++;
            remove = Mathf.Min(remove, density);
            if (remove <= 0) continue;

            generator._SetVoxelAdditive(centre, (byte)depth, -remove, 0);
            meltChanged = true;
            meltMin = Vector3.Min(meltMin, centre);
            meltMax = Vector3.Max(meltMax, centre);

            // Only the part above the surface level counts as Mass.
            int visibleRemoved = Mathf.Clamp(density - SurfaceLevel, 0, remove);
            if (visibleRemoved <= 0) continue;
            float taken = fullVoxelMass * visibleRemoved / visibleRange;
            mass += taken;

            float sum = 0f;
            for (int s = 0; s < slots; s++)
            {
                shareScratch[s] = generator.Data[AsteroidOres.Dimension(s)]._PeekVoxelId_InnerCoordinate(inner.x, inner.y, inner.z, (byte)depth);
                sum += shareScratch[s];
            }
            if (sum <= 0f) { harvested[(int)palette[0]] += taken; takenPerSlot[0] += taken; continue; }
            for (int s = 0; s < slots; s++)
            {
                float part = taken * shareScratch[s] / sum;
                harvested[(int)palette[s]] += part;
                takenPerSlot[s] += part;
            }
        }
        return mass;
    }

    static Vector3Int VoxelIndex(Vector3 local, float voxelSize, int width, bool roundUp)
    {
        Vector3 f = local / voxelSize - Vector3.one * 0.5f;
        Vector3Int i = roundUp
            ? new Vector3Int(Mathf.CeilToInt(f.x), Mathf.CeilToInt(f.y), Mathf.CeilToInt(f.z))
            : new Vector3Int(Mathf.FloorToInt(f.x), Mathf.FloorToInt(f.y), Mathf.FloorToInt(f.z));
        return Vector3Int.Max(Vector3Int.zero, Vector3Int.Min(i, Vector3Int.one * (width - 1)));
    }

    /// <summary>
    /// The space in front of the grinder where bodies get fed and ground (the zone, Feed Reach ahead of it and the strip
    /// behind it), as a world box. ColliderBaker keeps bodies' colliders on in here.
    /// </summary>
    public Bounds WorkBounds
    {
        get
        {
            if (harvestZone == null) return new Bounds(transform.position, Vector3.zero);
            Vector3 size = harvestZone.lossyScale;
            Vector3 half = new Vector3(size.x * 0.5f + 1f, size.y * 0.5f + 1f, size.z * 0.5f + (feedReach + BehindFace) * 0.5f);
            Vector3 centre = harvestZone.position + harvestZone.forward * ((feedReach - BehindFace) * 0.5f);
            Vector3 extent = new Vector3(
                Mathf.Abs(harvestZone.right.x) * half.x + Mathf.Abs(harvestZone.up.x) * half.y + Mathf.Abs(harvestZone.forward.x) * half.z,
                Mathf.Abs(harvestZone.right.y) * half.x + Mathf.Abs(harvestZone.up.y) * half.y + Mathf.Abs(harvestZone.forward.y) * half.z,
                Mathf.Abs(harvestZone.right.z) * half.x + Mathf.Abs(harvestZone.up.z) * half.y + Mathf.Abs(harvestZone.forward.z) * half.z);
            return new Bounds(centre, extent * 2f);
        }
    }

    /// <summary>The feed (tractor pull) that draws bodies into the harvest zone.</summary>
    public bool FeedOn { get => feedOn; set => feedOn = value; }
    /// <summary>The nearest-rock fallback for bodies that touch the zone without any rock voxel reaching into it.</summary>
    public bool NearestFallback { get => nearestFallback; set => nearestFallback = value; }

    static string BodyName(VoxelGenerator generator)
    {
        AsteroidBody body = generator.GetComponentInParent<AsteroidBody>();
        return body != null ? body.name : generator.name;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Grinder.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (!feedOn || feedStrength <= 0f || harvestZone == null) return;

        // Capture volume: the zone plus Feed Reach in front of it, and a little wider than the zone.
        Vector3 zoneSize = harvestZone.lossyScale;
        Vector3 half = new Vector3(zoneSize.x * 0.5f + 1f, zoneSize.y * 0.5f + 1f, zoneSize.z * 0.5f + feedReach * 0.5f);
        Vector3 centre = harvestZone.position + harvestZone.forward * (feedReach * 0.5f);
        int count = Physics.OverlapBoxNonAlloc(centre, half, overlaps, harvestZone.rotation, ~0, QueryTriggerInteraction.Ignore);

        Vector3 inward = -harvestZone.forward;
        Vector3 right = harvestZone.right, up = harvestZone.up;
        float feedSpeed = feedSpeedPerTier * tier;
        float halfWidth = Mathf.Min(zoneSize.x, zoneSize.y) * 0.5f;

        pulled.Clear();
        for (int i = 0; i < count; i++)
        {
            Rigidbody body = overlaps[i].attachedRigidbody;
            if (body == null || body == ownBody || body.isKinematic || !pulled.Add(body)) continue;
            if (body.GetComponent<AsteroidBody>() == null) continue;

            // Target, relative to the grinder (which may be flying): centred on the zone, drifting in at
            // the feed speed. The inward push fades out the further off-centre the body is, so it lines
            // up first instead of being pinned against the rim.
            Vector3 frame = ownBody != null ? ownBody.GetPointVelocity(body.worldCenterOfMass) : Vector3.zero;
            Vector3 offset = body.worldCenterOfMass - harvestZone.position;
            Vector3 lateralOffset = right * Vector3.Dot(offset, right) + up * Vector3.Dot(offset, up);
            float lined = 1f - Mathf.Clamp01((lateralOffset.magnitude - halfWidth * 0.3f) / (halfWidth * 0.5f));
            Vector3 target = frame + inward * (feedSpeed * lined) - lateralOffset * 0.5f;
            Vector3 accel = Vector3.ClampMagnitude((target - body.linearVelocity) * 0.8f, feedStrength);
            body.AddForce(accel, ForceMode.Acceleration);
        }
    }

    void UpdateVisuals()
    {
        while (recent.Count > 0 && Time.time - recent.Peek().time > RateWindow) recent.Dequeue();
        float windowMass = 0f;
        foreach (var entry in recent) windowMass += entry.mass;
        Rate = windowMass / RateWindow;

        glow = Mathf.MoveTowards(glow, voxelsInZone > 0 ? 1f : 0f, Time.deltaTime * 3f);
        if (zoneRenderer != null)
        {
            zoneBlock ??= new MaterialPropertyBlock();
            zoneRenderer.GetPropertyBlock(zoneBlock);
            Color c = Color.Lerp(zoneIdleColor, zoneGrindingColor, glow * (0.8f + 0.2f * Mathf.Sin(Time.time * 12f)));
            zoneBlock.SetColor("_BaseColor", c);
            zoneRenderer.SetPropertyBlock(zoneBlock);
        }

        if (readout == null) return;

        text.Clear();
        text.Append("<b>GRINDER</b>  <size=75%>tier ").Append(tier).Append(" · ").Append(Width).Append(" wide</size>\n");
        if (currentTarget != null) text.Append("<size=80%>Grinding ").Append(currentTarget).Append("</size>\n");
        else text.Append("<size=80%><color=#8A8F99>Idle</color></size>\n");
        text.Append(Rate.ToString("0.0")).Append(" Mass/s  <size=70%><color=#8A8F99>")
            .Append(voxelsInZone).Append(" voxels in zone").Append(Time.time - lastFallbackTime < 1f ? " · nearest" : "").Append("</color></size>\n");
        // One line per kind of matter collected so far.
        for (int i = 0; i < harvested.Length; i++)
        {
            if (harvested[i] <= 0f) continue;
            Matter m = (Matter)i;
            text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(m))).Append('>')
                .Append(AsteroidOres.Name(m)).Append("</color><pos=58%>")
                .Append(harvested[i].ToString("N1")).Append('\n');
        }
        text.Append("<b>Total</b><pos=58%><b>").Append(TotalHarvested.ToString("N1")).Append("</b> Mass");
        readout.SetText(text);

        Camera cam = Camera.main;
        if (cam != null)
            readout.transform.rotation = Quaternion.LookRotation(readout.transform.position - cam.transform.position, cam.transform.up);

        UpdateComposition(cam);
    }

    /// <summary>Lists what the body being ground is made of, at Composition Tick Rate.</summary>
    void UpdateComposition(Camera cam)
    {
        if (compositionReadout == null) return;
        bool show = compositionBody != null && Time.time - lastGrindTime <= compositionLinger;
        if (compositionReadout.gameObject.activeSelf != show) compositionReadout.gameObject.SetActive(show);
        if (!show) { compositionTimer = 0f; return; }

        if (cam != null)
            compositionReadout.transform.rotation = Quaternion.LookRotation(compositionReadout.transform.position - cam.transform.position, cam.transform.up);

        compositionTimer -= Time.deltaTime;
        if (compositionTimer > 0f) return;
        compositionTimer = 1f / compositionTickRate;

        AsteroidBody b = compositionBody;
        compositionText.Clear();
        compositionText.Append("<b>").Append(b.name).Append("</b>\n");
        if (!b.HasComposition)
        {
            compositionText.Append("<size=80%><color=#8A8F99>Counting…</color></size>");
            compositionReadout.SetText(compositionText);
            return;
        }

        float total = b.VisibleMass;
        compositionOrder.Clear();
        for (int s = 0; s < b.SlotCount; s++) if (b.SlotMass(s) > 0.0005f) compositionOrder.Add(s);
        compositionOrder.Sort((p, q) => b.SlotMass(q).CompareTo(b.SlotMass(p)));

        compositionText.Append("<size=70%><color=#8A8F99>Mass<pos=55%>share</color></size>\n");
        foreach (int s in compositionOrder)
        {
            Matter m = b.SlotMatter(s);
            float mass = b.SlotMass(s);
            compositionText.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(m))).Append('>')
                .Append(AsteroidOres.Name(m)).Append("</color>\n<size=85%>  ")
                .Append(FormatMass(mass)).Append("<pos=55%>")
                .Append((total > 0f ? mass / total * 100f : 0f).ToString(mass / Mathf.Max(total, 1e-6f) < 0.01f ? "0.00" : "0.0")).Append("%</size>\n");
        }
        compositionText.Append("<b>Total</b><pos=55%><b>").Append(FormatMass(total)).Append("</b>");
        if (b.Recounting) compositionText.Append("\n<size=70%><color=#8A8F99>recounting…</color></size>");
        compositionReadout.SetText(compositionText);
    }

    static string FormatMass(float mass) =>
        mass >= 1e6f ? (mass / 1e6f).ToString("0.00") + " M" :
        mass >= 1e4f ? (mass / 1e3f).ToString("0.0") + " k" :
        mass.ToString(mass < 10f ? "0.00" : "N1");

    void OnDrawGizmos()
    {
        if (harvestZone == null) return;
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.9f);
        Gizmos.matrix = harvestZone.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
    }
}
