using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// Added by AsteroidSplitter to the new half: after a split, the two halves ignore each other's colliders near
/// the cut until they've moved Clear Distance apart. Their hulls rebuild at different times, so for a while one half
/// can still have its old collider pieces across the cut while the other already has its new ones, and PhysX would
/// shove them apart hard. And two freshly cut faces a kerf apart, each made of thousands of small convex pieces,
/// catch on each other at the slightest nudge. Pushed back into each other near the cut, they pass through.
///
/// Cost: a planet half has thousands of collider pieces, and the hulls hand out new ones every frame while they
/// rebuild. Checking every piece against every other each frame (and ignoring the same pairs again) took over
/// 60 ms a frame. So the guard looks at all the pieces near the cut once, when the split happens, and after that
/// only at pieces the ColliderBaker has just given new colliders (CollidersAssigned), each against the other half's
/// pieces near the cut, sorted into a grid. Pairs already ignored aren't ignored again unless one side is new.
///
/// Drift: the splitter pushes the halves apart. Big halves (several chunks) would otherwise drift forever, and an
/// awake body costs PhysX time for every one of its collider pieces each step; so once they're Drift Fraction of
/// their size apart, the guard takes the push back off over Drift Ease Seconds and they can come to rest.
/// </summary>
public class SplitCollisionGuard : MonoBehaviour
{
    AsteroidBody other, self;
    float until;
    float startGap; // the half's root along the normal from the other's, at the split

    /// <summary>How far apart (world units, along the cut's normal) the halves must move before they collide again.</summary>
    public const float ClearDistance = 3f;
    /// <summary>Big halves stop drifting apart once their gap has grown by this fraction of the body's size.</summary>
    public const float DriftFraction = 0.125f;
    /// <summary>Seconds the push is taken off over, once a big pair has drifted far enough.</summary>
    const float DriftEaseSeconds = 3f;

    // The cut plane, in the original body's space (it moves with it), and how far from it a piece can matter.
    Vector3 planePoint, planeNormal;
    float reach;
    int lastFrame = -1;

    // Pieces near the cut on each side, and the ones that got new colliders since the last check.
    readonly List<Collider> nearMine = new List<Collider>(), nearTheirs = new List<Collider>();
    readonly HashSet<Collider> nearMineSet = new HashSet<Collider>(), nearTheirsSet = new HashSet<Collider>();
    readonly HashSet<Collider> newMine = new HashSet<Collider>(), newTheirs = new HashSet<Collider>();
    readonly HashSet<(Collider, Collider)> ignored = new HashSet<(Collider, Collider)>();
    readonly List<Collider> scratch = new List<Collider>();
    readonly Dictionary<Vector3Int, List<Collider>> grid = new Dictionary<Vector3Int, List<Collider>>();
    readonly Stack<List<Collider>> spareLists = new Stack<List<Collider>>();
    readonly List<Collider> large = new List<Collider>();
    bool needFullPass = true;
    const int MaxCellsPerCollider = 4096; // a bigger collider is checked against every piece instead

    // The push apart, and taking it back off: each body's added velocity (world). A body split again while drifting
    // passes its push on to its new half (InheritDrift), so that half is stopped too.
    readonly List<(Rigidbody body, Vector3 push)> drifts = new List<(Rigidbody, Vector3)>();
    float driftGap, easeLeft = -1f;
    bool drifting;
    static readonly List<SplitCollisionGuard> all = new List<SplitCollisionGuard>();

    /// <summary>Number of guards alive (for tests).</summary>
    public static int Live { get; private set; }

    /// <summary>
    /// True while a guard keeps these two bodies (the halves of one split) apart along their cut. ColliderBaker's
    /// proximity skips such a pair: along the cut their pieces ignore each other anyway, and switching on the pieces
    /// of two freshly cut faces (a planet's: thousands, a kilometre across) cost ~80 ms a frame in proximity and
    /// ~30 ms in physics.
    /// </summary>
    public static bool Guarding(AsteroidBody a, AsteroidBody b)
    {
        if (a == null || b == null) return false;
        foreach (SplitCollisionGuard guard in all)
            if (guard != null && ((guard.self == a && guard.other == b) || (guard.self == b && guard.other == a))) return true;
        return false;
    }

    /// <summary>
    /// Body B ignores body A near the plane (world space, at the time of the split) for at least Seconds, and until
    /// they're Clear Distance apart. Push A and Push B are the velocities the split added to each; for bodies of
    /// several chunks they're taken back off once the halves have drifted Drift Fraction of their size apart.
    /// </summary>
    public static void Watch(AsteroidBody a, AsteroidBody b, float seconds, Vector3 worldPoint, Vector3 worldNormal, float kerf,
                             Vector3 pushA = default, Vector3 pushB = default, float bodySize = 0f)
    {
        var guard = b.gameObject.AddComponent<SplitCollisionGuard>();
        guard.other = a;
        guard.self = b;
        guard.until = Time.time + seconds;
        guard.planePoint = a.transform.InverseTransformPoint(worldPoint);
        guard.planeNormal = a.transform.InverseTransformDirection(worldNormal.normalized);
        // Only pieces whose box comes within this of the plane can touch the other half: the old pieces of a cut
        // chunk reach at most one collider cell past it.
        guard.reach = kerf + AsteroidPoly.ColliderCellSize * 2f * b.transform.lossyScale.x + 1f;
        guard.startGap = guard.Gap();
        guard.drifts.Add((b.GetComponent<Rigidbody>(), pushB));
        guard.drifts.Add((a.GetComponent<Rigidbody>(), pushA));
        guard.drifting = a.ChunksPerAxis > 1 && (pushA.sqrMagnitude > 0f || pushB.sqrMagnitude > 0f);
        guard.driftGap = Mathf.Max(ClearDistance, bodySize * DriftFraction);
    }

    void OnEnable() { Live++; all.Add(this); ColliderBaker.CollidersAssigned += OnCollidersAssigned; }
    void OnDisable() { Live--; all.Remove(this); ColliderBaker.CollidersAssigned -= OnCollidersAssigned; }

    /// <summary>
    /// Source is being split while drifting from an earlier split: Half starts with Source's velocity, push included,
    /// so it gets the same push taken off when that earlier drift ends. Call before the new split adds its own push.
    /// </summary>
    public static void InheritDrift(AsteroidBody source, AsteroidBody half)
    {
        Rigidbody from = source != null ? source.GetComponent<Rigidbody>() : null;
        Rigidbody to = half != null ? half.GetComponent<Rigidbody>() : null;
        if (from == null || to == null) return;
        foreach (SplitCollisionGuard guard in all)
        {
            if (!guard.drifting) continue;
            Vector3 left = Vector3.zero;
            foreach ((Rigidbody body, Vector3 push) in guard.drifts) if (body == from) left += push * guard.Remaining;
            if (left != Vector3.zero) guard.drifts.Add((to, left / Mathf.Max(guard.Remaining, 1e-4f)));
        }
    }

    // The fraction of the push not yet taken off.
    float Remaining => easeLeft < 0f ? 1f : Mathf.Clamp01(easeLeft / DriftEaseSeconds);

    void OnCollidersAssigned(VoxelPiece piece, List<MeshCollider> colliders)
    {
        if (piece == null || other == null) return;
        Transform t = piece.transform;
        HashSet<Collider> into = t.IsChildOf(transform) ? newMine : t.IsChildOf(other.transform) ? newTheirs : null;
        if (into == null) return;
        foreach (MeshCollider c in colliders) into.Add(c);
    }

    /// <summary>
    /// Where this half's root is along the cut's normal, in the other half's space, in world units. Roots, not
    /// centres of mass: each half's centre of mass moves to its own middle when it's counted, without either moving.
    /// </summary>
    float Gap() => Vector3.Dot(other.transform.InverseTransformPoint(transform.position), planeNormal) * other.transform.lossyScale.x;

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.SplitGuard.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (other == null) { Destroy(this); return; }
        float separation = Gap() - startGap;
        bool driftDone = !drifting || Drift(separation);
        if (driftDone && Time.time > until && separation >= ClearDistance) { Destroy(this); return; }

        // Colliders only change in Update (hull rebuilds, ColliderBaker), so once a frame is enough; a slow frame
        // can run many physics steps.
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        if (!ColliderBaker.Running) needFullPass = true; // nothing reports new colliders: look at them all
        if (!needFullPass && newMine.Count == 0 && newTheirs.Count == 0) return;

        Vector3 point = other.transform.TransformPoint(planePoint);
        Vector3 normal = other.transform.TransformDirection(planeNormal);
        // The halves may have moved apart (or turned); allow for it.
        float margin = reach + Mathf.Abs(separation) + 1f;
        float cell = Mathf.Max(0.5f, AsteroidPoly.ColliderCellSize * 2f * transform.lossyScale.x);

        if (needFullPass)
        {
            needFullPass = false;
            newMine.Clear(); newTheirs.Clear();
            Collect(self, point, normal, margin, newMine);
            Collect(other, point, normal, margin, newTheirs);
        }
        // Keep the new ones near the cut; drop pieces gone or switched off from the near lists.
        Admit(newMine, nearMine, nearMineSet, point, normal, margin);
        Admit(newTheirs, nearTheirs, nearTheirsSet, point, normal, margin);

        if (newMine.Count > 0) { BuildGrid(nearTheirs, cell); CheckAgainstGrid(newMine, cell, mineFirst: true); }
        if (newTheirs.Count > 0) { BuildGrid(nearMine, cell); CheckAgainstGrid(newTheirs, cell, mineFirst: false); }
        newMine.Clear();
        newTheirs.Clear();
    }

    /// <summary>Carries the drift until the gap is reached, then eases the push off. True once it's all off.</summary>
    bool Drift(float separation)
    {
        if (easeLeft < 0f)
        {
            // Wait for every body involved to be counted: until then a body holds its start motion (see AsteroidBody).
            if (separation < driftGap) return false;
            foreach ((Rigidbody body, Vector3 _) in drifts)
                if (body != null && body.TryGetComponent(out AsteroidBody b) && !b.HasComposition) return false;
            easeLeft = DriftEaseSeconds;
        }
        float step = Mathf.Min(Time.fixedDeltaTime, easeLeft) / DriftEaseSeconds;
        easeLeft -= Time.fixedDeltaTime;
        foreach ((Rigidbody body, Vector3 push) in drifts)
            if (body != null && !body.isKinematic) body.linearVelocity -= push * step;
        if (easeLeft > 0f) return false;
        drifting = false;
        return true;
    }

    // The enabled colliders of a body's chunks that come near the plane (chunk boxes first, so far chunks are skipped whole).
    readonly Vector3[] corners = new Vector3[8];
    void Collect(AsteroidBody body, Vector3 point, Vector3 normal, float margin, HashSet<Collider> into)
    {
        foreach (VoxelGenerator chunk in body.Chunks)
        {
            if (chunk == null) continue;
            BodyChunks.WorldCorners(chunk, corners);
            float min = float.MaxValue, max = float.MinValue;
            foreach (Vector3 c in corners) { float d = Vector3.Dot(c - point, normal); min = Mathf.Min(min, d); max = Mathf.Max(max, d); }
            if (min > margin || max < -margin) continue;
            chunk.GetComponentsInChildren(false, scratch);
            foreach (Collider c in scratch) into.Add(c);
        }
    }

    static void Admit(HashSet<Collider> fresh, List<Collider> near, HashSet<Collider> nearSet, Vector3 point, Vector3 normal, float margin)
    {
        if (fresh.Count == 0) return;
        fresh.RemoveWhere(c => c == null || !c.enabled || !NearPlane(c.bounds, point, normal, margin));
        near.RemoveAll(c => { bool gone = c == null || !c.enabled; if (gone) nearSet.Remove(c); return gone; });
        foreach (Collider c in fresh) if (nearSet.Add(c)) near.Add(c);
    }

    static bool NearPlane(Bounds b, Vector3 point, Vector3 normal, float margin)
    {
        float centre = Vector3.Dot(b.center - point, normal);
        float extent = Mathf.Abs(normal.x) * b.extents.x + Mathf.Abs(normal.y) * b.extents.y + Mathf.Abs(normal.z) * b.extents.z;
        return Mathf.Abs(centre) - extent <= margin;
    }

    void BuildGrid(List<Collider> colliders, float cell)
    {
        foreach (List<Collider> list in grid.Values) { list.Clear(); spareLists.Push(list); }
        grid.Clear();
        large.Clear();
        foreach (Collider b in colliders)
        {
            if (b == null || !b.enabled) continue;
            if (!Cells(b.bounds, cell, out Vector3Int lo, out Vector3Int hi)) { large.Add(b); continue; }
            for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                    for (int z = lo.z; z <= hi.z; z++)
                    {
                        var key = new Vector3Int(x, y, z);
                        if (!grid.TryGetValue(key, out List<Collider> list)) grid[key] = list = spareLists.Count > 0 ? spareLists.Pop() : new List<Collider>();
                        list.Add(b);
                    }
        }
    }

    // Each fresh collider against the grid. A pair with a fresh side is ignored again even if it was before: the
    // collider was handed a new mesh (or switched back on), which may have reset it.
    void CheckAgainstGrid(HashSet<Collider> fresh, float cell, bool mineFirst)
    {
        foreach (Collider a in fresh)
        {
            Bounds bounds = a.bounds;
            bounds.Expand(1f);
            foreach (Collider b in large) Check(a, b, bounds, mineFirst);
            if (!Cells(bounds, cell, out Vector3Int lo, out Vector3Int hi))
            {
                foreach (List<Collider> list in grid.Values) foreach (Collider b in list) Check(a, b, bounds, mineFirst);
                continue;
            }
            for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                    for (int z = lo.z; z <= hi.z; z++)
                        if (grid.TryGetValue(new Vector3Int(x, y, z), out List<Collider> list))
                            foreach (Collider b in list) Check(a, b, bounds, mineFirst);
        }
    }

    void Check(Collider a, Collider b, Bounds aBounds, bool mineFirst)
    {
        if (b == null || !aBounds.Intersects(b.bounds)) return;
        Physics.IgnoreCollision(a, b, true);
        ignored.Add(mineFirst ? (a, b) : (b, a));
    }

    /// <summary>The grid cells a box covers; false if that's more than MaxCellsPerCollider.</summary>
    static bool Cells(Bounds bounds, float cell, out Vector3Int lo, out Vector3Int hi)
    {
        lo = Vector3Int.FloorToInt(bounds.min / cell);
        hi = Vector3Int.FloorToInt(bounds.max / cell);
        Vector3Int size = hi - lo + Vector3Int.one;
        return (long)size.x * size.y * size.z <= MaxCellsPerCollider;
    }

    void OnDestroy()
    {
        foreach ((Collider a, Collider b) in ignored)
            if (a != null && b != null && a.enabled && b.enabled) Physics.IgnoreCollision(a, b, false);
    }
}
