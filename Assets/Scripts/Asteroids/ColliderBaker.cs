using System.Collections.Generic;
using Fraktalia.VoxelGen.Visualisation;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Builds the colliders of voxel bodies off the main thread, in small convex pieces. In edit mode bodies get no
/// colliders at all (nothing simulates there, and cooking them only slows the editor down).
///
/// Voxelica normally hands each hull piece's render mesh straight to its MeshCollider, and PhysX cooks it on
/// the main thread right there (the long frames after a big rebuild). Here (through VoxelPiece.ColliderOverride,
/// a Stardust edit) the piece's mesh is instead cut into convex pieces about Collider Cell Voxels wide (see
/// AsteroidPoly), each its own small mesh; those are cooked in a job with Physics.BakeMesh, and only assigned
/// to MeshColliders once the job is done, a frame or two later. Assigning a baked mesh with matching cooking
/// options reuses the cooked data, so the main thread does no cooking.
///
/// The cutting is what lets every body move: a moving Rigidbody needs convex colliders, and one convex shape
/// over a whole hull cell would fill in any hole dug inside it. With pieces smaller than the grinder's face,
/// a hole is never inside one piece.
/// </summary>
public class ColliderBaker : MonoBehaviour
{
    static ColliderBaker instance;
    /// <summary>True while the baker is running (in Play): every collider piece then comes through CollidersAssigned.</summary>
    public static bool Running => instance != null;
    static readonly Unity.Profiling.ProfilerMarker CutMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderCut");
    static readonly List<Rigidbody> sleepers = new List<Rigidbody>();

    // PhysX can still refuse a shape now and then (MakeCookable filters what it can foresee). It says so only in an
    // error logged on the thread that was cooking, so each worker notes which mesh it's on, and an error logged
    // meanwhile marks that mesh. Marked meshes are left out rather than put on a collider, which would try (and fail)
    // to cook them again on the main thread.
    [System.ThreadStatic] static bool baking;
    [System.ThreadStatic] static EntityId bakingId;
    static readonly HashSet<EntityId> failedBakes = new HashSet<EntityId>();
    /// <summary>Collider pieces PhysX couldn't cook and that were left out (since play started).</summary>
    public static int FailedBakes { get; private set; }
    /// <summary>The vertices of the last few pieces PhysX couldn't cook, to work out why.</summary>
    public static readonly List<Vector3[]> FailedSamples = new List<Vector3[]>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void InstallBakeWatch()
    {
        lock (failedBakes) failedBakes.Clear();
        FailedBakes = 0;
        FailedSamples.Clear();
        Application.logMessageReceivedThreaded -= NoteFailedBake;
        Application.logMessageReceivedThreaded += NoteFailedBake;
    }

    static void NoteFailedBake(string message, string stackTrace, LogType type)
    {
        if (!baking || (type != LogType.Error && type != LogType.Exception)) return;
        lock (failedBakes) failedBakes.Add(bakingId);
    }

    /// <summary>Takes the meshes PhysX couldn't cook out of the list (and destroys them).</summary>
    static void DropFailed(List<Mesh> meshes)
    {
        lock (failedBakes)
        {
            if (failedBakes.Count == 0 || meshes == null) return;
            for (int i = meshes.Count - 1; i >= 0; i--)
            {
                Mesh m = meshes[i];
                if (m == null || !failedBakes.Remove(m.GetEntityId())) continue;
                FailedBakes++;
                if (FailedSamples.Count >= 16) FailedSamples.RemoveAt(0);
                FailedSamples.Add(m.vertices);
                Destroy(m);
                meshes.RemoveAt(i);
            }
        }
    }
    static readonly Unity.Profiling.ProfilerMarker AssignMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderAssign");

    sealed class PieceState
    {
        public int version;
        public double bakedChange = -1;
        public readonly List<Mesh> meshes = new List<Mesh>();
        public readonly List<MeshCollider> colliders = new List<MeshCollider>();
    }

    struct Request
    {
        public VoxelPiece piece;
        public int version;
        public double change;
        public List<Mesh> meshes;
    }

    sealed class Batch
    {
        public JobHandle handle;
        public NativeArray<EntityId> ids;
        public readonly List<Request> requests = new List<Request>();
    }

    readonly Dictionary<VoxelPiece, PieceState> states = new Dictionary<VoxelPiece, PieceState>();
    readonly List<Request> queued = new List<Request>();
    readonly List<Batch> inFlight = new List<Batch>();
    readonly List<Request> ready = new List<Request>(); // baked, waiting to be assigned

    // Scratch, reused.
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<int> triangles = new List<int>();
    readonly Dictionary<Vector3Int, List<int>> buckets = new Dictionary<Vector3Int, List<int>>();
    readonly Stack<List<int>> freeLists = new Stack<List<int>>();
    readonly Dictionary<int, int> remap = new Dictionary<int, int>();
    readonly List<Vector3> subVertices = new List<Vector3>();
    readonly List<int> subTriangles = new List<int>();

    [Tooltip("Main-thread milliseconds per frame for putting baked pieces on colliders.")]
    [SerializeField, Range(0.5f, 20f)] float assignBudgetMs = 3f;

    [Header("Readout")]
    [SerializeField] int waitingToAssign;
    [SerializeField] int piecesBaked;
    [SerializeField] int collidersLive;
    [SerializeField] int batchesInFlight;
    [SerializeField] float lastQueueMs;

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    static void InstallHooks()
    {
        VoxelPiece.ColliderOverride = Override;
        VoxelPiece.PieceDestroyed = piece => { if (instance != null) instance.Release(piece); };
    }

    static bool Override(VoxelPiece piece, bool enable)
    {
        if (instance != null) return instance.Handle(piece, enable);
        if (Application.isPlaying) return false; // no baker (shouldn't happen): Voxelica's own colliders
        if (piece != null && piece.meshcollider != null) { piece.meshcollider.sharedMesh = null; piece.meshcollider.enabled = false; }
        return true; // edit mode: no colliders
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        InstallHooks();
        if (instance != null) return;
        var go = new GameObject("Collider Baker");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ColliderBaker>();
    }

    void OnDestroy()
    {
        if (instance != this) return;
        foreach (Batch batch in inFlight) { batch.handle.Complete(); batch.ids.Dispose(); foreach (Request r in batch.requests) DestroyAll(r.meshes); }
        inFlight.Clear();
        foreach (Request r in ready) DestroyAll(r.meshes);
        ready.Clear();
        instance = null; // the hooks stay; with no baker they fall back to edit-mode behaviour
    }

    bool Handle(VoxelPiece piece, bool enable)
    {
        if (piece == null || piece.meshcollider == null) return false;
        if (!states.TryGetValue(piece, out PieceState state)) states[piece] = state = new PieceState();

        Mesh mesh = piece.voxelMesh;
        bool wanted = enable && mesh != null && mesh.vertexCount > 0;
        if (wanted && state.bakedChange == piece.timeOfLastChange && state.meshes.Count > 0) return true; // same mesh as last time (e.g. an LOD switch re-asking)
        state.version++; // anything still baking for this piece is now out of date
        if (!wanted) { Assign(piece, state, null); state.bakedChange = -1; return true; }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<Mesh> meshes;
        float voxel = AsteroidPoly.VoxelSize(piece.GetComponentInParent<Fraktalia.VoxelGen.VoxelGenerator>());
        using (CutMarker.Auto()) meshes = Cut(mesh, voxel);
        lastQueueMs = (float)clock.Elapsed.TotalMilliseconds;
        if (meshes.Count == 0) { Assign(piece, state, null); state.bakedChange = piece.timeOfLastChange; return true; }
        queued.Add(new Request { piece = piece, version = state.version, change = piece.timeOfLastChange, meshes = meshes });
        return true;
    }

    /// <summary>The mesh's triangles, sorted into cubes Collider Cell Size wide by their centre, one small mesh per cube.</summary>
    List<Mesh> Cut(Mesh mesh, float voxel)
    {
        var result = new List<Mesh>();
        mesh.GetVertices(vertices);
        mesh.GetTriangles(triangles, 0);
        float cell = Mathf.Max(0.01f, AsteroidPoly.ColliderCellSize, voxel); // no smaller than a voxel

        foreach (List<int> list in buckets.Values) { list.Clear(); freeLists.Push(list); }
        buckets.Clear();
        for (int t = 0; t + 2 < triangles.Count; t += 3)
        {
            Vector3 c = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f;
            var key = new Vector3Int(Mathf.FloorToInt(c.x / cell), Mathf.FloorToInt(c.y / cell), Mathf.FloorToInt(c.z / cell));
            if (!buckets.TryGetValue(key, out List<int> list)) buckets[key] = list = freeLists.Count > 0 ? freeLists.Pop() : new List<int>();
            list.Add(t);
        }

        foreach (List<int> list in buckets.Values)
        {
            remap.Clear();
            subVertices.Clear();
            subTriangles.Clear();
            foreach (int t in list)
                for (int k = 0; k < 3; k++)
                {
                    int index = triangles[t + k];
                    if (!remap.TryGetValue(index, out int to)) { to = subVertices.Count; remap[index] = to; subVertices.Add(vertices[index]); }
                    subTriangles.Add(to);
                }
            if (!MakeCookable(subVertices, subTriangles, cell, voxel)) continue;
            var sub = new Mesh { name = "Baked collider piece" };
            sub.SetVertices(subVertices);
            sub.SetTriangles(subTriangles, 0, false);
            result.Add(sub);
        }
        return result;
    }

    // Scratch for MakeCookable (main thread only).
    static readonly Dictionary<Vector3Int, int> welded = new Dictionary<Vector3Int, int>();
    static readonly List<Vector3> weldedPoints = new List<Vector3>();
    static readonly List<int> weldedTriangles = new List<int>();
    static readonly int[] remapped = new int[3];

    /// <summary>
    /// Makes a piece's points safe for PhysX's convex hull builder, or returns false if there's nothing worth a collider.
    ///
    /// PhysX's QuickHull rejects (and on some inputs crashes on) point sets that are nearly flat, nearly a line, or have
    /// points almost on top of each other. Cutting makes plenty of those: a cell holding only part of a flat cut face,
    /// a thin sliver left between two cuts. So points closer than 1% of a cell are merged; specks smaller than a fifth
    /// of a voxel are dropped; and a piece thinner than half a voxel in some direction is thickened to that: inward
    /// (against its triangles' facing) when it's a patch of surface, both ways across a needle. A flat cut face then
    /// still gets a collider half a voxel deep instead of none.
    /// </summary>
    public static bool MakeCookable(List<Vector3> points, List<int> triangles, float cell, float voxel)
    {
        voxel = Mathf.Max(1e-3f, voxel);
        float minSpan = voxel * 0.2f, minThickness = voxel * 0.5f;

        // 1. Merge near-duplicates.
        float inv = 1f / Mathf.Max(1e-4f, cell * 0.01f);
        welded.Clear(); weldedPoints.Clear(); weldedTriangles.Clear();
        for (int t = 0; t + 2 < triangles.Count; t += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = points[triangles[t + k]];
                var key = new Vector3Int(Mathf.RoundToInt(p.x * inv), Mathf.RoundToInt(p.y * inv), Mathf.RoundToInt(p.z * inv));
                if (!welded.TryGetValue(key, out int index)) { index = weldedPoints.Count; welded[key] = index; weldedPoints.Add(p); }
                remapped[k] = index;
            }
            if (remapped[0] == remapped[1] || remapped[1] == remapped[2] || remapped[2] == remapped[0]) continue;
            weldedTriangles.Add(remapped[0]); weldedTriangles.Add(remapped[1]); weldedTriangles.Add(remapped[2]);
        }
        if (weldedPoints.Count < 2) return false;

        // 2. The piece's main axis (its two farthest-apart points, roughly) and the two across it.
        Vector3 a = weldedPoints[0], b = a;
        float best = -1f;
        foreach (Vector3 p in weldedPoints) { float d = (p - a).sqrMagnitude; if (d > best) { best = d; b = p; } }
        a = b; best = -1f;
        foreach (Vector3 p in weldedPoints) { float d = (p - a).sqrMagnitude; if (d > best) { best = d; b = p; } }
        float span = Mathf.Sqrt(best);
        if (span < minSpan) return false;
        Vector3 axis = (b - a) / span;
        Vector3 across = Vector3.zero;
        best = 0f;
        foreach (Vector3 p in weldedPoints) { Vector3 off = Vector3.ProjectOnPlane(p - a, axis); float d = off.sqrMagnitude; if (d > best) { best = d; across = off; } }
        Vector3 e1 = best > 1e-12f ? across / Mathf.Sqrt(best) : Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 e2 = Vector3.Cross(axis, e1);
        float min1 = float.MaxValue, max1 = float.MinValue, min2 = float.MaxValue, max2 = float.MinValue;
        foreach (Vector3 p in weldedPoints)
        {
            float d1 = Vector3.Dot(p - a, e1), d2 = Vector3.Dot(p - a, e2);
            min1 = Mathf.Min(min1, d1); max1 = Mathf.Max(max1, d1); min2 = Mathf.Min(min2, d2); max2 = Mathf.Max(max2, d2);
        }

        // 3. Thicken where thin. The rock is behind the surface's facing (Unity's normal: Cross(b - a, c - a)).
        Vector3 facing = Vector3.zero;
        for (int t = 0; t + 2 < weldedTriangles.Count; t += 3)
        {
            Vector3 p0 = weldedPoints[weldedTriangles[t]];
            facing += Vector3.Cross(weldedPoints[weldedTriangles[t + 1]] - p0, weldedPoints[weldedTriangles[t + 2]] - p0);
        }
        int original = weldedPoints.Count, originalTriangles = weldedTriangles.Count;
        if (max2 - min2 < minThickness) Extrude(e2, facing, minThickness, original, originalTriangles);
        if (max1 - min1 < minThickness) Extrude(e1, facing, minThickness, weldedPoints.Count, weldedTriangles.Count);
        if (weldedPoints.Count < 4) return false;

        points.Clear(); points.AddRange(weldedPoints);
        triangles.Clear(); triangles.AddRange(weldedTriangles);
        if (triangles.Count == 0) { triangles.Add(0); triangles.Add(1); triangles.Add(2); }
        return true;
    }

    /// <summary>Adds a copy of the first Count points moved Depth along -Direction (into the rock), or half of it each way if the facing doesn't say which side the rock is.</summary>
    static void Extrude(Vector3 direction, Vector3 facing, float depth, int count, int triangleCount)
    {
        float side = Vector3.Dot(facing, direction);
        bool oneWay = facing.sqrMagnitude > 1e-12f && Mathf.Abs(side) > 0.3f * facing.magnitude;
        Vector3 shift = oneWay ? -Mathf.Sign(side) * depth * direction : 0.5f * depth * direction;
        for (int i = 0; i < count; i++) weldedPoints.Add(weldedPoints[i] + shift);
        for (int t = 0; t + 2 < triangleCount; t += 3) // the copy's triangles, facing the other way
        {
            weldedTriangles.Add(weldedTriangles[t] + count); weldedTriangles.Add(weldedTriangles[t + 2] + count); weldedTriangles.Add(weldedTriangles[t + 1] + count);
        }
        if (oneWay) return;
        int start = weldedPoints.Count;
        for (int i = 0; i < count; i++) weldedPoints.Add(weldedPoints[i] - shift);
        for (int t = 0; t + 2 < triangleCount; t += 3)
        {
            weldedTriangles.Add(weldedTriangles[t] + start); weldedTriangles.Add(weldedTriangles[t + 2] + start); weldedTriangles.Add(weldedTriangles[t + 1] + start);
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ColliderBaker.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (queued.Count == 0) return;
        var batch = new Batch();
        int count = 0;
        foreach (Request r in queued) count += r.meshes.Count;
        batch.ids = new NativeArray<EntityId>(count, Allocator.Persistent);
        int i = 0;
        foreach (Request r in queued)
            foreach (Mesh m in r.meshes) batch.ids[i++] = m.GetEntityId();
        batch.requests.AddRange(queued);
        queued.Clear();
        // Must match the colliders' options, or assigning re-cooks on the main thread. All pieces share Voxelica's default.
        MeshColliderCookingOptions options = batch.requests[0].piece != null ? batch.requests[0].piece.meshcollider.cookingOptions : MeshColliderCookingOptions.None;
        batch.handle = new BakeJob { ids = batch.ids, options = options }.Schedule(count, 1);
        JobHandle.ScheduleBatchedJobs();
        inFlight.Add(batch);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ColliderBaker.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        for (int b = 0; b < inFlight.Count; b++)
        {
            Batch batch = inFlight[b];
            if (!batch.handle.IsCompleted) continue;
            batch.handle.Complete();
            batch.ids.Dispose();
            foreach (Request r in batch.requests) DropFailed(r.meshes);
            ready.AddRange(batch.requests);
            inFlight.RemoveAt(b--);
        }
        batchesInFlight = inFlight.Count;

        // Creating many colliders at once is slow even with the cooking done (PhysX shape creation), so baked
        // pieces are handed over within a time budget; the rest wait for the next frame.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int done = 0;
        sleepers.Clear();
        while (done < ready.Count && (done == 0 || clock.Elapsed.TotalMilliseconds < assignBudgetMs))
        {
            Request r = ready[done++];
            if (r.piece != null && states.TryGetValue(r.piece, out PieceState state) && state.version == r.version)
            {
                Rigidbody body = r.piece.GetComponentInParent<Rigidbody>();
                if (body != null && !body.isKinematic && !sleepers.Contains(body) && (body.IsSleeping() || BelowSleepEnergy(body))) sleepers.Add(body);
                using (AssignMarker.Auto()) Assign(r.piece, state, r.meshes);
                state.bakedChange = r.change;
                piecesBaked++;
            }
            else DestroyAll(r.meshes); // superseded, or the piece is gone
        }
        ready.RemoveRange(0, done);
        // Changing a body's colliders wakes it and restarts PhysX's countdown to sleep. A body rebuilding after a cut
        // or a split changes some every frame, so it would never get to sleep, and an awake body costs PhysX time for
        // each of its (thousands of) collider pieces every step. So a body that was asleep, or slow enough that PhysX
        // would put it to sleep anyway, is put (back) to sleep. Anything awake that touches it still wakes it.
        foreach (Rigidbody body in sleepers) if (body != null) body.Sleep();
        waitingToAssign = ready.Count;
    }

    /// <summary>
    /// Puts the meshes on MeshColliders on a child of the piece (added as needed; a MeshCollider added next to the
    /// piece's MeshFilter would pick up and cook the render mesh), and frees the meshes they replace. The piece's own
    /// collider is switched off.
    /// </summary>
    void Assign(VoxelPiece piece, PieceState state, List<Mesh> meshes)
    {
        int count = meshes != null ? meshes.Count : 0;
        MeshCollider own = piece.meshcollider;
        if (own.sharedMesh != null || own.enabled) { own.sharedMesh = null; own.enabled = false; }
        collidersLive -= CountLive(state);
        if (state.colliders.Count < count)
        {
            Transform holder = piece.transform.Find("Collider pieces");
            if (holder == null)
            {
                holder = new GameObject("Collider pieces").transform;
                holder.gameObject.layer = piece.gameObject.layer;
                holder.gameObject.hideFlags = piece.gameObject.hideFlags;
                holder.SetParent(piece.transform, false);
            }
            while (state.colliders.Count < count)
            {
                MeshCollider extra = holder.gameObject.AddComponent<MeshCollider>();
                extra.convex = true;
                extra.cookingOptions = own.cookingOptions;
                extra.sharedMaterial = own.sharedMaterial;
                state.colliders.Add(extra);
            }
        }
        for (int i = 0; i < state.colliders.Count; i++)
        {
            MeshCollider collider = state.colliders[i];
            if (collider == null) continue;
            if (i < count) { collider.sharedMesh = meshes[i]; collider.enabled = true; }
            else if (collider.enabled) { collider.sharedMesh = null; collider.enabled = false; }
        }
        DestroyAll(state.meshes);
        state.meshes.Clear();
        if (meshes != null) state.meshes.AddRange(meshes);
        collidersLive += CountLive(state);
        if (count > 0 && CollidersAssigned != null)
        {
            assigned.Clear();
            for (int i = 0; i < count && i < state.colliders.Count; i++) if (state.colliders[i] != null) assigned.Add(state.colliders[i]);
            CollidersAssigned(piece, assigned);
        }
    }

    /// <summary>
    /// A piece got new collider meshes: the colliders (switched on) are passed, valid only during the call. For
    /// SplitCollisionGuard, which only has to look at colliders that changed.
    /// </summary>
    public static event System.Action<VoxelPiece, List<MeshCollider>> CollidersAssigned;
    static readonly List<MeshCollider> assigned = new List<MeshCollider>();

    /// <summary>True when the body's kinetic energy per unit mass is under its sleep threshold (how PhysX decides).</summary>
    static bool BelowSleepEnergy(Rigidbody body)
    {
        float mass = Mathf.Max(1e-6f, body.mass);
        Vector3 w = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation) * body.angularVelocity;
        Vector3 inertia = body.inertiaTensor;
        float energy = 0.5f * (body.linearVelocity.sqrMagnitude + (inertia.x * w.x * w.x + inertia.y * w.y * w.y + inertia.z * w.z * w.z) / mass);
        return energy < body.sleepThreshold;
    }

    static int CountLive(PieceState state)
    {
        int n = 0;
        foreach (MeshCollider c in state.colliders) if (c != null && c.enabled && c.sharedMesh != null) n++;
        return n;
    }

    /// <summary>
    /// Takes a piece's colliders away until its hull cell is next rebuilt (which bakes new ones as usual). For a
    /// piece the splitter is about to cut through: its old colliders would reach into the other half.
    /// </summary>
    public static void DropColliders(VoxelPiece piece)
    {
        if (instance == null || piece == null || !instance.states.TryGetValue(piece, out PieceState state)) return;
        state.version++; // anything still baking for it is out of date too
        instance.Assign(piece, state, null);
        state.bakedChange = -1;
    }

    void Release(VoxelPiece piece)
    {
        if (!states.TryGetValue(piece, out PieceState state)) return;
        collidersLive -= CountLive(state);
        DestroyAll(state.meshes);
        states.Remove(piece);
    }

    static void DestroyAll(List<Mesh> meshes)
    {
        if (meshes == null) return;
        foreach (Mesh m in meshes) if (m != null) Destroy(m);
        meshes.Clear();
    }

    struct BakeJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<EntityId> ids;
        public MeshColliderCookingOptions options;
        public void Execute(int index)
        {
            bakingId = ids[index];
            baking = true;
            try { Physics.BakeMesh(ids[index], true, options); }
            finally { baking = false; }
        }
    }
}
