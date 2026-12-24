using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>What a BodyRaycast hit.</summary>
public struct BodyHit
{
    public Vector3 point, normal;
    public float distance;
    /// <summary>The voxel body hit, or null for anything else.</summary>
    public AsteroidBody body;
    /// <summary>The body's chunk the point is in (null for anything else).</summary>
    public VoxelGenerator chunk;
    /// <summary>The collider hit, when the hit came from one (anything that isn't a body, or a body chunk mid-update).</summary>
    public Collider collider;
    public Rigidbody rigidbody;
}

/// <summary>
/// Raycasts that find voxel bodies by their voxels instead of their colliders. ColliderBaker only switches a body's
/// collider pieces on near things that could touch them, so most of a body has no colliders to hit; and the voxels
/// are the surface you see anyway, where the colliders are an approximation of it.
///
/// A body is found by stepping along the ray through each chunk it crosses, half a voxel at a time, and reading the
/// density the way Voxelica's hull does: each voxel's value sits at its lower corner, blended between the eight around
/// the point (across chunk borders too). The hit is where the density crosses the surface level, and the normal comes
/// from the density gradient. Everything that isn't a body (the grinder, projectiles) is found with Physics.Raycast as
/// usual. A chunk whose voxel trees are being updated (a Voxelica job is writing them) can't be read safely that
/// frame, so for it the ray uses whichever of its collider pieces are on.
/// </summary>
public static class BodyRaycast
{
    const float Surface = AsteroidBody.SurfaceLevel;
    static readonly RaycastHit[] physicsHits = new RaycastHit[256];

    // The chunk being marched, so Density doesn't pass it around.
    static AsteroidBody body;
    static VoxelGenerator chunk;
    static int depth, width;
    static float voxelSize;
    static float coarseSize;
    static int levels;
    static int coarseWidth, fineAcross; // fine voxels along a split one's side (LocalDetail), 1 when the chunk has none

    /// <summary>The nearest hit along the ray within range, looking through Ignore (and triggers).</summary>
    public static bool Raycast(Ray ray, float range, Rigidbody ignore, out BodyHit hit)
    {
        hit = default;
        hit.distance = float.MaxValue;
        bool found = false;
        ray.direction = ray.direction.normalized;

        int count = Physics.RaycastNonAlloc(ray, physicsHits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = physicsHits[i];
            if (h.distance >= hit.distance || (ignore != null && h.rigidbody == ignore)) continue;
            VoxelGenerator g = AsteroidCutter.FindGenerator(h.collider);
            if (g != null && Readable(g)) continue; // the voxels answer for this chunk
            hit = new BodyHit
            {
                point = h.point, normal = h.normal, distance = h.distance, collider = h.collider, rigidbody = h.rigidbody,
                chunk = g, body = g != null ? g.GetComponentInParent<AsteroidBody>() : null,
            };
            found = true;
        }

        // Index loops: foreach over these IReadOnlyLists boxed an enumerator per body, every ray, every frame.
        IReadOnlyList<AsteroidBody> bodies = AsteroidBody.All;
        for (int bi = 0; bi < bodies.Count; bi++)
        {
            AsteroidBody b = bodies[bi];
            if (b == null || !b.isActiveAndEnabled) continue;
            Rigidbody rb = b.GetComponent<Rigidbody>();
            if (ignore != null && rb == ignore) continue;
            IReadOnlyList<VoxelGenerator> chunks = b.Chunks;
            for (int ci = 0; ci < chunks.Count; ci++)
            {
                VoxelGenerator g = chunks[ci];
                if (g == null || !Readable(g)) continue;
                if (!March(b, g, ray, Mathf.Min(range, hit.distance), out float t, out Vector3 normal)) continue;
                hit = new BodyHit { point = ray.GetPoint(t), normal = normal, distance = t, body = b, chunk = g, rigidbody = rb };
                found = true;
            }
        }
        return found;
    }

    /// <summary>The nearest surface of one body along the ray (only it, whatever else is in the way), entered from outside. Chunks being rewritten are skipped.</summary>
    public static bool RaycastBody(AsteroidBody b, Ray ray, float range, out float distance)
    {
        distance = range;
        if (b == null) return false;
        bool found = false;
        ray.direction = ray.direction.normalized;
        IReadOnlyList<VoxelGenerator> chunks = b.Chunks;
        for (int i = 0; i < chunks.Count; i++)
        {
            VoxelGenerator g = chunks[i];
            if (g == null || !Readable(g) || !March(b, g, ray, distance, out float t, out _)) continue;
            distance = t;
            found = true;
        }
        return found;
    }

    /// <summary>Whether this chunk's voxels can be read now (generated, and no Voxelica job writing them).</summary>
    public static bool Readable(VoxelGenerator g) => g != null && g.IsInitialized && g.Data != null && !g.IsUpdatingVoxelTree;

    static bool March(AsteroidBody b, VoxelGenerator g, Ray ray, float maxDistance, out float hitT, out Vector3 normal)
    {
        hitT = 0f;
        normal = Vector3.zero;
        Transform t = g.transform;
        Vector3 o = t.InverseTransformPoint(ray.origin);
        Vector3 d = t.InverseTransformPoint(ray.origin + ray.direction) - o; // local units per metre along the ray
        float size = g.RootSize;

        // The chunk's box, [0, Root Size] on each axis.
        float t0 = 0f, t1 = maxDistance;
        for (int a = 0; a < 3; a++)
        {
            if (Mathf.Abs(d[a]) < 1e-9f)
            {
                if (o[a] < 0f || o[a] > size) return false;
                continue;
            }
            float ta = -o[a] / d[a], tb = (size - o[a]) / d[a];
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = Mathf.Max(t0, ta);
            t1 = Mathf.Min(t1, tb);
            if (t0 > t1) return false;
        }
        if (!(t0 <= t1)) return false; // not a number: the walk below would never end

        body = b;
        chunk = g;
        depth = AsteroidCutter.EditDepth(g);
        width = g.GetBlockWidth(depth);
        voxelSize = g.GetVoxelSize(depth);
        coarseSize = voxelSize;
        coarseWidth = width;
        levels = LocalDetail.Any(g) ? LocalDetail.LevelsOf(g) : 0;
        fineAcross = 1 << levels;
        float coarseStep = 0.5f * voxelSize / Mathf.Max(1e-9f, d.magnitude), step = coarseStep;

        // Start half a step before the box, so rock right at the box's face is still entered from outside (the
        // density there comes from the neighbouring chunk, or is empty when there isn't one).
        float tPrev = Mathf.Max(0f, t0 - step);
        float prev = Density(o + d * tPrev);
        bool outside = prev < Surface;
        for (float tCur = tPrev + step; ; tCur += step)
        {
            bool last = tCur >= t1;
            if (last) tCur = t1;
            float cur = Density(o + d * tCur);
            if (cur >= Surface && outside)
            {
                // Between the two samples: interpolate, then tighten with a few halvings.
                float lo = tPrev, hi = tCur, dLo = prev, dHi = cur;
                for (int i = 0; i < 4; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    float dm = Density(o + d * mid);
                    if (dm >= Surface) { hi = mid; dHi = dm; } else { lo = mid; dLo = dm; }
                }
                hitT = lo + (hi - lo) * Mathf.Clamp01((Surface - dLo) / Mathf.Max(1e-3f, dHi - dLo));
                Vector3 p = o + d * hitT;
                float e = voxelSize * 0.5f;
                Vector3 gradient = new Vector3(
                    Density(p + new Vector3(e, 0, 0)) - Density(p - new Vector3(e, 0, 0)),
                    Density(p + new Vector3(0, e, 0)) - Density(p - new Vector3(0, e, 0)),
                    Density(p + new Vector3(0, 0, e)) - Density(p - new Vector3(0, 0, e)));
                normal = gradient.sqrMagnitude > 1e-6f ? -t.TransformDirection(gradient).normalized : -ray.direction;
                return true;
            }
            if (cur < Surface) outside = true;
            if (last) return false;
            prev = cur;
            tPrev = tCur;
            // Half a voxel at a time. Among split voxels, and for the step that comes to them, that is a fine one: a wide step would jump over a hole.
            step = fineAcross > 1 && (LocalDetail.FineAt(g, o + d * tCur) || LocalDetail.FineAt(g, o + d * (tCur + coarseStep))) ? coarseStep / fineAcross : coarseStep;
        }
    }

    /// <summary>The density at a point in the current chunk's local space, blended from the eight voxel corners around it.</summary>
    static float Density(Vector3 local)
    {
        if (fineAcross > 1)
        {
            bool fine = LocalDetail.FineAt(chunk, local);
            voxelSize = fine ? coarseSize / fineAcross : coarseSize;
            width = fine ? coarseWidth * fineAcross : coarseWidth;
        }
        Vector3 f = local / voxelSize;
        int x = Mathf.FloorToInt(f.x), y = Mathf.FloorToInt(f.y), z = Mathf.FloorToInt(f.z);
        float u = f.x - x, v = f.y - y, w = f.z - z;
        float c00 = Mathf.Lerp(Voxel(x, y, z), Voxel(x + 1, y, z), u);
        float c10 = Mathf.Lerp(Voxel(x, y + 1, z), Voxel(x + 1, y + 1, z), u);
        float c01 = Mathf.Lerp(Voxel(x, y, z + 1), Voxel(x + 1, y, z + 1), u);
        float c11 = Mathf.Lerp(Voxel(x, y + 1, z + 1), Voxel(x + 1, y + 1, z + 1), u);
        return Mathf.Lerp(Mathf.Lerp(c00, c10, v), Mathf.Lerp(c01, c11, v), w);
    }

    /// <summary>One voxel's density by its index in the current chunk; indices past the edge read the neighbouring chunk.</summary>
    static float Voxel(int x, int y, int z)
    {
        Vector3Int h = Vector3Int.zero;
        if (x < 0) { h.x = -1; x += width; } else if (x >= width) { h.x = 1; x -= width; }
        if (y < 0) { h.y = -1; y += width; } else if (y >= width) { h.y = 1; y -= width; }
        if (z < 0) { h.z = -1; z += width; } else if (z >= width) { h.z = 1; z -= width; }
        VoxelGenerator g = h == Vector3Int.zero ? chunk : body.ChunkAt(chunk.ChunkHash + h);
        if (g == null || !Readable(g)) return 0f;
        // At the voxel's lower corner, where the hull draws its value: a split voxel's first child is there, not at its centre.
        int size = Fraktalia.VoxelGen.NativeVoxelTree.INNERWIDTH / width;
        if (width != coarseWidth) // among fine voxels; past the last of them, what a fine one would have
            return LocalDetail.FineDensity(g, x * size, y * size, z * size, size * fineAcross, levels);
        return g.Data[0]._PeekVoxelId_InnerCoordinate(x * size, y * size, z * size, (byte)depth);
    }
}
