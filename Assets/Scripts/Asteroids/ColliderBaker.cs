using System.Collections.Generic;
using Fraktalia.VoxelGen;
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
///
/// Proximity (FixedUpdate): a body only has the pieces near something that could touch them switched on (other
/// bodies, the grinder's work space, projectiles, anything else with a Rigidbody), since every collider change on an
/// awake body costs PhysX time in proportion to how many pieces it has on. Tools find bodies with BodyRaycast.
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
        public double pendingChange = -1;                           // the mesh being cut or baked for it (see Handle)
        public bool again;                                          // its mesh changed since: the newest one goes next (patches, see Handle)
        public readonly List<Mesh> meshes = new List<Mesh>();
        public readonly List<MeshCollider> colliders = new List<MeshCollider>(); // one slot per mesh; a slot stays empty until its piece is first switched on
        public Transform holder;                                    // the child the colliders sit on
        public Vector3 origin;                                      // where that child is, in the piece's space (see Request)

        // Proximity (see FixedUpdate).
        public VoxelPiece piece;
        public ChunkInfo chunk;
        public VoxelGenerator generator;
        public Transform parentSeen;
        public AsteroidBody body;
        public Rigidbody rigidbody;
        public bool hasBounds;
        public Bounds union;                                        // all the piece's colliders, generator-local
        public readonly List<Bounds> bounds = new List<Bounds>();   // per collider, generator-local
        public readonly List<float> keepUntil = new List<float>();  // per collider: on until then
        public readonly List<bool> isOn = new List<bool>();         // per collider, mirrors enabled (cheaper to read)
        public int baked;                                           // colliders 0..baked-1 have meshes
        public int onCount;
        public float nextExpiry;                                    // soonest keepUntil among those on
        public bool inLive;                                         // in its chunk's live list
        public bool active;                                         // in the baker's active list (near something, or some on)
        public readonly List<Bounds> localRegions = new List<Bounds>(); // what's near, last step, generator-local
    }

    /// <summary>
    /// A hull piece's mesh on its way to colliders: its triangles are sorted into cubes and each cube is cut out as a small mesh, a little
    /// every frame (a big planet piece is thousands of them); the new meshes go to bake jobs as they are made; once all are baked, the
    /// request waits to be assigned.
    /// </summary>
    sealed class Request
    {
        public VoxelPiece piece;
        public int version;
        public double change;
        public readonly List<Mesh> meshes = new List<Mesh>(); // cut so far
        public int scheduled;      // meshes 0..scheduled-1 went to bake jobs
        public int baked;          // of those, how many have finished
        public int partsInFlight;  // bake jobs still holding some of its meshes
        public bool cutDone, cancelled, queued;
        public float cell, voxel;  // the cube width, and the body's voxel (no cube is smaller)
        /// <summary>
        /// What the pieces' points are measured from. A patch of fine voxels (LocalDetail) has its own middle: its pieces are a metre wide and up to 1,600 m
        /// from the chunk's corner, where a float is a tenth of a millimetre coarse, and on points that rough PhysX's hull builder fails, or crashes.
        /// </summary>
        public Vector3 origin;
        public List<Vector3> vertices;   // the hull mesh as it was when asked
        public List<int> triangles;
        public Dictionary<Vector3Int, List<int>> buckets;
        public List<List<int>> groups;   // the cubes' triangles, once sorted
        public int nextTriangle, nextGroup;
    }

    sealed class Batch
    {
        public JobHandle handle;
        public NativeArray<EntityId> ids;
        public readonly List<(Request request, int first, int count)> parts = new List<(Request, int, int)>();
    }

    readonly Dictionary<VoxelPiece, PieceState> states = new Dictionary<VoxelPiece, PieceState>();
    readonly List<Request> cutting = new List<Request>();  // being cut, or cut and waiting for their meshes to go to a bake job
    readonly List<Batch> inFlight = new List<Batch>();
    readonly List<Request> ready = new List<Request>(); // baked, waiting to be assigned
    readonly List<Mesh> graveyard = new List<Mesh>();   // meshes nobody needs any more, destroyed a few at a time (a planet's are thousands)

    // Scratch, reused.
    readonly Stack<List<Vector3>> freeVertexLists = new Stack<List<Vector3>>();
    readonly Stack<List<int>> freeTriangleLists = new Stack<List<int>>();
    readonly Stack<Dictionary<Vector3Int, List<int>>> freeBuckets = new Stack<Dictionary<Vector3Int, List<int>>>();
    readonly Stack<List<int>> freeLists = new Stack<List<int>>();
    readonly Dictionary<int, int> remap = new Dictionary<int, int>();
    readonly List<Vector3> subVertices = new List<Vector3>();
    readonly List<int> subTriangles = new List<int>();

    [Tooltip("Main-thread milliseconds per frame for putting baked pieces on colliders.")]
    [SerializeField, Range(0.5f, 20f)] float assignBudgetMs = 3f;

    [Tooltip("Main-thread milliseconds per frame for cutting hull meshes into collider pieces. A big planet piece is thousands of pieces, cut over several frames.")]
    [SerializeField, Range(0.5f, 20f)] float cutBudgetMs = 2f;

    [Header("Readout")]
    [SerializeField] int waitingToCut;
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

    /// <summary>A hull piece got a mesh with something in it (edit mode too). AsteroidPalette colours new pieces from here.</summary>
    public static event System.Action<VoxelPiece> MeshChanged;

    static bool Override(VoxelPiece piece, bool enable)
    {
        // Every mesh change comes through here, so an empty piece's renderer is switched off here too. A hull makes
        // every cell's piece whether or not the surface passes through it (on a big planet ~9 in 10 are empty), and
        // Unity updates each enabled renderer's bounds whenever the body moves (11 ms a frame on the 10x planet).
        if (piece != null && piece.meshrenderer != null)
        {
            bool drawn = piece.voxelMesh != null && piece.voxelMesh.vertexCount > 0;
            if (piece.meshrenderer.enabled != drawn) piece.meshrenderer.enabled = drawn;
            if (drawn) MeshChanged?.Invoke(piece);
        }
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
        LoadingStage.Say("Setting up rocks and collisions");
        var go = new GameObject("Collider Baker");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ColliderBaker>();
    }

    void OnDestroy()
    {
        if (instance != this) return;
        foreach (Batch batch in inFlight)
        {
            batch.handle.Complete();
            batch.ids.Dispose();
            foreach ((Request request, int first, int count) part in batch.parts) DestroyAll(part.request.meshes);
        }
        inFlight.Clear();
        foreach (Request r in cutting) DestroyAll(r.meshes);
        cutting.Clear();
        foreach (Request r in ready) DestroyAll(r.meshes);
        ready.Clear();
        foreach (Mesh m in graveyard) if (m != null) Destroy(m);
        graveyard.Clear();
        instance = null; // the hooks stay; with no baker they fall back to edit-mode behaviour
    }

    bool Handle(VoxelPiece piece, bool enable)
    {
        if (piece == null || piece.meshcollider == null) return false;
        if (!states.TryGetValue(piece, out PieceState state)) { states[piece] = state = new PieceState(); AddToChunk(state, piece); }

        Mesh mesh = piece.voxelMesh;
        bool wanted = enable && mesh != null && mesh.vertexCount > 0;
        double change = piece.timeOfLastChange;
        // The same mesh as last time: an LOD switch re-asking, or Voxelica asking twice for one rebuild (the second would cut it all again).
        if (wanted && ((state.bakedChange == change && state.meshes.Count > 0) || state.pendingChange == change)) return true;
        // A drill changes its patch (LocalDetail) many times a second, sooner than one is cut and baked. Starting over each time, the hole would get no
        // collider until the drill stopped: the one under way is finished first, and the newest mesh goes after it.
        if (wanted && piece.Detail > 0 && state.pendingChange >= 0) { state.again = true; return true; }
        state.again = false;
        state.version++; // anything still being cut or baked for this piece is now out of date
        state.pendingChange = wanted ? change : -1;
        if (!wanted) { Assign(piece, state, null, state.origin); state.bakedChange = -1; return true; }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var request = new Request { piece = piece, version = state.version, change = change };
        request.voxel = AsteroidPoly.VoxelSize(piece.GetComponentInParent<Fraktalia.VoxelGen.VoxelGenerator>()) / (1 << piece.Detail);
        // No smaller than a voxel. In a patch of fine voxels (LocalDetail) two of them whatever the setting: each cell becomes one convex piece, and one as
        // wide as a drill's hole would lie over it like a lid.
        request.cell = piece.Detail > 0 ? request.voxel * 2f : Mathf.Max(0.01f, AsteroidPoly.ColliderCellSize, request.voxel);
        request.vertices = freeVertexLists.Count > 0 ? freeVertexLists.Pop() : new List<Vector3>();
        request.triangles = freeTriangleLists.Count > 0 ? freeTriangleLists.Pop() : new List<int>();
        mesh.GetVertices(request.vertices); // a copy: the hull may build the next mesh before the cutting is done
        mesh.GetTriangles(request.triangles, 0);
        // Round the piece's own middle: far from zero a float is coarse beside a small piece, and PhysX's hull builder fails (or crashes) on that.
        Vector3 middle = mesh.bounds.center;
        request.origin = new Vector3(Mathf.Round(middle.x), Mathf.Round(middle.y), Mathf.Round(middle.z));
        if (request.origin != Vector3.zero) for (int i = 0; i < request.vertices.Count; i++) request.vertices[i] -= request.origin;
        cutting.Add(request);
        lastQueueMs = (float)clock.Elapsed.TotalMilliseconds;
        return true;
    }

    /// <summary>True when a request's piece has been given a newer mesh, dropped or destroyed since: nothing more should be done for it.</summary>
    bool Stale(Request r) => r.cancelled || r.piece == null || !states.TryGetValue(r.piece, out PieceState s) || s.version != r.version;

    /// <summary>
    /// Drops a request that is no longer wanted. Meshes still in a bake job go when the last of its jobs finishes (DropBaked); all the others
    /// now, those from jobs that already finished included (a planet piece's meshes go in several jobs, and dropping only the last job's
    /// leaked the rest: thousands of meshes each time a planet being ground changed).
    /// </summary>
    void Cancel(Request r)
    {
        r.cancelled = true;
        for (int i = r.scheduled; i < r.meshes.Count; i++) if (r.meshes[i] != null) Destroy(r.meshes[i]);
        r.meshes.RemoveRange(r.scheduled, r.meshes.Count - r.scheduled);
        if (r.partsInFlight == 0) DestroyMeshes(r);
        Recycle(r);
    }

    /// <summary>A stale request's bake job came back: once none of its jobs is out, every mesh it made is destroyed.</summary>
    void DropBaked(Request r)
    {
        r.cancelled = true;
        if (r.partsInFlight == 0) DestroyMeshes(r);
    }

    /// <summary>Destroys every mesh a request made (it may still be in the cutting list, so its counts start again from none).</summary>
    static void DestroyMeshes(Request r)
    {
        DestroyAll(r.meshes);
        r.scheduled = 0;
        r.baked = 0;
    }

    /// <summary>Gives a request's cutting scratch back (once it is cut or dropped).</summary>
    void Recycle(Request r)
    {
        if (r.vertices != null) { r.vertices.Clear(); freeVertexLists.Push(r.vertices); r.vertices = null; }
        if (r.triangles != null) { r.triangles.Clear(); freeTriangleLists.Push(r.triangles); r.triangles = null; }
        if (r.buckets != null)
        {
            foreach (List<int> list in r.buckets.Values) { list.Clear(); freeLists.Push(list); }
            r.buckets.Clear();
            freeBuckets.Push(r.buckets);
            r.buckets = null;
        }
        r.groups = null;
    }

    /// <summary>
    /// Cuts for about Cut Budget Ms (always one step). The smallest request goes first, so a small edit isn't held up behind a planet.
    /// </summary>
    void CutSome()
    {
        waitingToCut = 0;
        if (cutting.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using (CutMarker.Auto())
        {
            bool first = true;
            while (first || clock.Elapsed.TotalMilliseconds < cutBudgetMs)
            {
                first = false;
                Request best = null;
                for (int i = cutting.Count - 1; i >= 0; i--)
                {
                    Request r = cutting[i];
                    if (Stale(r)) { Cancel(r); cutting.RemoveAt(i); continue; }
                    if (!r.cutDone && (best == null || r.triangles.Count < best.triangles.Count)) best = r;
                }
                if (best == null) break;
                if (!StepCut(best, clock)) continue;
                best.cutDone = true;
                Recycle(best);
                HitchLog.Tag("collider cut");
                if (PerfTrace.On) PerfTrace.Note($"cut {PieceName(best.piece)} -> {best.meshes.Count} pieces");
                TryFinish(best);
            }
        }
        foreach (Request r in cutting) if (!r.cutDone) waitingToCut++;
    }

    const int TrianglesPerClockCheck = 1024;

    /// <summary>Does some of a request's cutting. Returns true when all of it is done.</summary>
    bool StepCut(Request r, System.Diagnostics.Stopwatch clock)
    {
        List<Vector3> vertices = r.vertices;
        List<int> triangles = r.triangles;
        float cell = r.cell;
        if (r.groups == null)
        {
            // The triangles, sorted into cubes by their centre.
            r.buckets ??= freeBuckets.Count > 0 ? freeBuckets.Pop() : new Dictionary<Vector3Int, List<int>>();
            while (r.nextTriangle + 2 < triangles.Count)
            {
                int stop = Mathf.Min(triangles.Count - 2, r.nextTriangle + TrianglesPerClockCheck * 3);
                for (int t = r.nextTriangle; t < stop; t += 3)
                {
                    Vector3 c = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f;
                    var key = new Vector3Int(Mathf.FloorToInt(c.x / cell), Mathf.FloorToInt(c.y / cell), Mathf.FloorToInt(c.z / cell));
                    if (!r.buckets.TryGetValue(key, out List<int> list)) r.buckets[key] = list = freeLists.Count > 0 ? freeLists.Pop() : new List<int>();
                    list.Add(t);
                }
                r.nextTriangle = stop;
                if (clock.Elapsed.TotalMilliseconds >= cutBudgetMs && r.nextTriangle + 2 < triangles.Count) return false;
            }
            r.groups = new List<List<int>>(r.buckets.Values);
        }

        // One small mesh per cube.
        while (r.nextGroup < r.groups.Count)
        {
            List<int> list = r.groups[r.nextGroup++];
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
            if (MakeCookable(subVertices, subTriangles, cell, r.voxel))
            {
                var sub = new Mesh { name = "Baked collider piece" };
                sub.SetVertices(subVertices);
                sub.SetTriangles(subTriangles, 0, false);
                r.meshes.Add(sub);
            }
            if (clock.Elapsed.TotalMilliseconds >= cutBudgetMs) break;
        }
        return r.nextGroup >= r.groups.Count;
    }

    /// <summary>A request that is cut and has had all its meshes baked goes on to be assigned.</summary>
    void TryFinish(Request r)
    {
        if (!r.cutDone || r.queued || r.baked < r.meshes.Count || r.scheduled < r.meshes.Count) return;
        DropFailed(r.meshes);
        r.queued = true;
        ready.Add(r);
    }

    // Scratch for MakeCookable (main thread only).
    static readonly Dictionary<Vector3Int, int> welded = new Dictionary<Vector3Int, int>();
    static readonly List<Vector3> weldedPoints = new List<Vector3>();
    static readonly List<int> weldedTriangles = new List<int>();
    static readonly List<int> moved = new List<int>();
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
                if (!(p.sqrMagnitude < 1e12f)) return false; // not a number, or nowhere near the body
                var key = new Vector3Int(Mathf.RoundToInt(p.x * inv), Mathf.RoundToInt(p.y * inv), Mathf.RoundToInt(p.z * inv));
                if (!welded.TryGetValue(key, out int index)) { index = weldedPoints.Count; welded[key] = index; weldedPoints.Add(p); }
                remapped[k] = index;
            }
            if (remapped[0] == remapped[1] || remapped[1] == remapped[2] || remapped[2] == remapped[0]) continue;
            weldedTriangles.Add(remapped[0]); weldedTriangles.Add(remapped[1]); weldedTriangles.Add(remapped[2]);
        }
        WeldNear(cell * 0.01f); // the rounding above misses a pair either side of a step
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
        WeldNear(cell * 0.01f); // a slab nearly half a voxel thick has its copy land almost on its own back
        if (weldedPoints.Count < 4) return false;

        points.Clear(); points.AddRange(weldedPoints);
        triangles.Clear(); triangles.AddRange(weldedTriangles);
        if (triangles.Count == 0) { triangles.Add(0); triangles.Add(1); triangles.Add(2); }
        return true;
    }

    /// <summary>
    /// Merges any two welded points closer than this, and drops the triangles that leaves without an area. Point against point: a collider cell holds a few dozen.
    /// </summary>
    static void WeldNear(float distance)
    {
        int count = weldedPoints.Count, kept = 0;
        float near = distance * distance;
        moved.Clear();
        for (int i = 0; i < count; i++)
        {
            Vector3 p = weldedPoints[i];
            int to = -1;
            for (int j = 0; j < kept; j++)
            {
                Vector3 q = weldedPoints[j];
                float x = p.x - q.x, y = p.y - q.y, z = p.z - q.z;
                if (x * x + y * y + z * z < near) { to = j; break; }
            }
            if (to < 0) { to = kept++; weldedPoints[to] = p; }
            moved.Add(to);
        }
        if (kept == count) return;
        weldedPoints.RemoveRange(kept, count - kept);
        int w = 0;
        for (int t = 0; t + 2 < weldedTriangles.Count; t += 3)
        {
            int a = moved[weldedTriangles[t]], b = moved[weldedTriangles[t + 1]], c = moved[weldedTriangles[t + 2]];
            if (a == b || b == c || c == a) continue;
            weldedTriangles[w++] = a; weldedTriangles[w++] = b; weldedTriangles[w++] = c;
        }
        weldedTriangles.RemoveRange(w, weldedTriangles.Count - w);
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
        // The meshes cut this frame go to one bake job (a request's pieces may go in several, a frame apart).
        int count = 0;
        foreach (Request r in cutting) if (!r.cancelled) count += r.meshes.Count - r.scheduled;
        if (count > 0)
        {
            var batch = new Batch { ids = new NativeArray<EntityId>(count, Allocator.Persistent) };
            int i = 0;
            // Must match the colliders' options, or assigning re-cooks on the main thread. All pieces share Voxelica's default.
            MeshColliderCookingOptions options = MeshColliderCookingOptions.None;
            foreach (Request r in cutting)
            {
                int n = r.meshes.Count - r.scheduled;
                if (r.cancelled || n == 0) continue;
                for (int k = r.scheduled; k < r.meshes.Count; k++) batch.ids[i++] = r.meshes[k].GetEntityId();
                batch.parts.Add((r, r.scheduled, n));
                r.partsInFlight++;
                r.scheduled = r.meshes.Count;
                if (r.piece != null) options = r.piece.meshcollider.cookingOptions;
            }
            batch.handle = new BakeJob { ids = batch.ids, options = options }.Schedule(count, 1);
            JobHandle.ScheduleBatchedJobs();
            inFlight.Add(batch);
        }
        for (int k = cutting.Count - 1; k >= 0; k--) if (cutting[k].cutDone && cutting[k].scheduled == cutting[k].meshes.Count) cutting.RemoveAt(k);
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
            foreach ((Request request, int first, int count) part in batch.parts)
            {
                Request r = part.request;
                r.partsInFlight--;
                if (Stale(r)) { DropBaked(r); continue; }
                r.baked += part.count;
                TryFinish(r);
            }
            inFlight.RemoveAt(b--);
        }
        batchesInFlight = inFlight.Count;

        CutSome();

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
                var assignClock = PerfTrace.On ? System.Diagnostics.Stopwatch.StartNew() : null;
                Rigidbody body = r.piece.GetComponentInParent<Rigidbody>();
                if (body != null && !body.isKinematic && !sleepers.Contains(body) && (body.IsSleeping() || BelowSleepEnergy(body))) sleepers.Add(body);
                int assigning = r.meshes.Count;
                using (AssignMarker.Auto()) Assign(r.piece, state, r.meshes, r.origin);
                if (assignClock != null) PerfTrace.Note($"assign {PieceName(r.piece)} {assigning} pieces, {state.onCount} on, {assignClock.Elapsed.TotalMilliseconds:0.0} ms");
                state.bakedChange = r.change;
                state.pendingChange = -1;
                piecesBaked++;
                if (state.again) { state.again = false; Handle(r.piece, true); }
            }
            else Bury(r.meshes); // superseded, or the piece is gone
        }
        ready.RemoveRange(0, done);
        // Changing a body's colliders wakes it and restarts PhysX's countdown to sleep. A body rebuilding after a cut
        // or a split changes some every frame, so it would never get to sleep, and an awake body costs PhysX time for
        // each of its (thousands of) collider pieces every step. So a body that was asleep, or slow enough that PhysX
        // would put it to sleep anyway, is put (back) to sleep. Anything awake that touches it still wakes it.
        foreach (Rigidbody body in sleepers) if (body != null) body.Sleep();
        waitingToAssign = ready.Count;

        // Meshes nobody needs: destroyed within a millisecond a frame.
        if (graveyard.Count > 0)
        {
            var bury = System.Diagnostics.Stopwatch.StartNew();
            for (int n = 0; graveyard.Count > 0; n++)
            {
                Mesh m = graveyard[graveyard.Count - 1];
                graveyard.RemoveAt(graveyard.Count - 1);
                if (m != null) Destroy(m);
                if ((n & 31) == 31 && bury.Elapsed.TotalMilliseconds >= 1.0) break;
            }
        }
    }

    /// <summary>
    /// Takes over a piece's new collider meshes (and frees the ones they replace). MeshColliders (on a child of the piece, added as needed;
    /// one added next to the piece's MeshFilter would pick up and cook the render mesh) are only made, and switched on, for the pieces that
    /// have something near them. The rest stay meshes in a list: a planet is thousands of pieces, and making a collider for each took
    /// a tenth of a second and left PhysX with as many shapes to add and remove. Proximity (Apply) makes the others when something comes
    /// near. The piece's own collider is switched off.
    /// </summary>
    void Assign(VoxelPiece piece, PieceState state, List<Mesh> meshes, Vector3 origin)
    {
        int count = meshes != null ? meshes.Count : 0;
        MeshCollider own = piece.meshcollider;
        if (own.sharedMesh != null || own.enabled) { own.sharedMesh = null; own.enabled = false; }
        collidersLive -= CountLive(state);
        // Where each collider is, in the generator's space, for proximity; a new collider is only switched on if
        // something is near it (from the last physics step's regions), or if the piece isn't on a body.
        Resolve(state, piece);
        onTotal -= state.onCount;
        state.bounds.Clear();
        state.keepUntil.Clear();
        state.isOn.Clear();
        state.hasBounds = false;
        // The colliders sit on a child of the piece, at its own place or a patch's middle.
        if (state.origin != origin) { state.origin = origin; if (state.holder != null) state.holder.localPosition = origin; }
        Matrix4x4 toGenerator = state.generator != null && count > 0
            ? state.generator.transform.worldToLocalMatrix * piece.transform.localToWorldMatrix * Matrix4x4.Translate(origin)
            : Matrix4x4.identity;
        float now = Time.time;
        state.baked = count;
        state.onCount = 0;
        state.nextExpiry = float.MaxValue;
        bool all = !proximity || state.body == null;
        while (state.colliders.Count < count) state.colliders.Add(null);
        for (int i = 0; i < state.colliders.Count; i++)
        {
            MeshCollider collider = state.colliders[i];
            bool on = false;
            if (i < count)
            {
                Bounds b = TransformBounds(toGenerator, meshes[i].bounds);
                state.bounds.Add(b);
                if (state.hasBounds) state.union.Encapsulate(b); else { state.union = b; state.hasBounds = true; }
                on = all || Near(state, i);
                if (on)
                {
                    collider = state.colliders[i] = collider != null ? collider : NewCollider(state, piece);
                    collider.sharedMesh = meshes[i];
                    collider.enabled = true;
                }
            }
            if (!on && collider != null && (collider.enabled || collider.sharedMesh != null)) { collider.enabled = false; collider.sharedMesh = null; }
            if (i >= count) continue;
            state.isOn.Add(on);
            state.keepUntil.Add(on ? now + proximityLinger : 0f);
            if (on) { state.onCount++; state.nextExpiry = Mathf.Min(state.nextExpiry, state.keepUntil[i]); }
        }
        Bury(state.meshes);
        if (meshes != null) state.meshes.AddRange(meshes);
        collidersLive += CountLive(state);
        onTotal += state.onCount;
        if (state.onCount > 0 && state.body != null) MarkActive(state);
        // The chunk's box only grows here (a piece that empties leaves it a little big until the next regroup).
        ChunkInfo chunk = state.chunk;
        if (chunk != null && chunk.boxesValid && state.hasBounds)
        {
            if (chunk.hasBox) chunk.localBox.Encapsulate(state.union); else { chunk.localBox = state.union; chunk.hasBox = true; }
            if (!state.inLive) { chunk.live.Add(state); state.inLive = true; }
        }
        if (count > 0 && CollidersAssigned != null)
        {
            assigned.Clear();
            for (int i = 0; i < count && i < state.colliders.Count; i++) if (state.colliders[i] != null && state.colliders[i].enabled) assigned.Add(state.colliders[i]);
            if (assigned.Count > 0) CollidersAssigned(piece, assigned);
        }
    }

    /// <summary>A collider for a piece's next small mesh, on its child "Collider pieces" (made as needed), switched off with no mesh yet.</summary>
    MeshCollider NewCollider(PieceState state, VoxelPiece piece)
    {
        if (state.holder == null)
        {
            state.holder = piece.transform.Find("Collider pieces");
            if (state.holder == null)
            {
                state.holder = new GameObject("Collider pieces").transform;
                state.holder.gameObject.layer = piece.gameObject.layer;
                state.holder.gameObject.hideFlags = piece.gameObject.hideFlags;
                state.holder.SetParent(piece.transform, false);
            }
            state.holder.localPosition = state.origin;
        }
        MeshCollider own = piece.meshcollider;
        MeshCollider extra = state.holder.gameObject.AddComponent<MeshCollider>();
        extra.enabled = false; // before it has a mesh: set the other way round, PhysX builds a shape and drops it again
        extra.convex = true;
        extra.cookingOptions = own.cookingOptions;
        extra.sharedMaterial = own.sharedMaterial;
        return extra;
    }

    /// <summary>
    /// A piece got new collider meshes, or proximity switched some of its colliders back on: those colliders are passed, valid only during the call. For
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

    /// <summary>Collider pieces a piece has baked, whether proximity has made colliders for them or not.</summary>
    static int CountLive(PieceState state) => state.meshes.Count;

    /// <summary>
    /// Takes a piece's colliders away until its hull cell is next rebuilt (which bakes new ones as usual). For a
    /// piece the splitter is about to cut through: its old colliders would reach into the other half.
    /// </summary>
    public static void DropColliders(VoxelPiece piece)
    {
        if (instance == null || piece == null || !instance.states.TryGetValue(piece, out PieceState state)) return;
        state.version++; // anything still baking for it is out of date too
        instance.Assign(piece, state, null, state.origin);
        state.bakedChange = -1;
        state.pendingChange = -1;
        state.again = false;
    }

    void Release(VoxelPiece piece)
    {
        if (!states.TryGetValue(piece, out PieceState state)) return;
        collidersLive -= CountLive(state);
        onTotal -= state.onCount;
        Bury(state.meshes);
        states.Remove(piece);
        if (state.chunk != null) { state.chunk.pieces.Remove(state); if (state.inLive) state.chunk.live.Remove(state); state.inLive = false; }
        state.piece = null; // the active list drops it
    }

    static void DestroyAll(List<Mesh> meshes)
    {
        if (meshes == null) return;
        foreach (Mesh m in meshes) if (m != null) Destroy(m);
        meshes.Clear();
    }

    /// <summary>Hands meshes over to be destroyed a few at a time (Update), so a big body going doesn't cost a frame.</summary>
    void Bury(List<Mesh> meshes)
    {
        if (meshes == null) return;
        graveyard.AddRange(meshes);
        meshes.Clear();
    }

    // ---- Proximity: a body's collider pieces are only on where something could touch them ----

    [Header("Proximity")]
    [Tooltip("Only switch a body's collider pieces on near something that could touch them: another body (where their rock comes close), the grinder and the space it works in, projectiles, anything else with a Rigidbody. Every collider change on an awake body costs PhysX time in proportion to how many pieces it has on (a planet with all 14,000 on cost ~50 ms a frame while being ground), so a body far from everything has none on. Tools find bodies by their voxels (BodyRaycast), not their colliders.")]
    [SerializeField] bool proximity = true;
    [Tooltip("How far around things the pieces come on, in metres.")]
    [SerializeField, Range(0f, 20f)] float proximityMargin = 3f;
    [Tooltip("Seconds ahead along things' relative velocity that pieces come on, so fast things (projectiles) find colliders waiting.")]
    [SerializeField, Range(0f, 2f)] float proximityLookahead = 0.5f;
    [Tooltip("Seconds a piece stays on once nothing is near it any more, so pieces at the edge don't flicker on and off.")]
    [SerializeField, Range(0f, 5f)] float proximityLinger = 1f;
    [SerializeField] int collidersOn;
    [SerializeField] int collidersAll;
    [SerializeField] float proximityMs;

    /// <summary>Whether proximity switching is on (off: every piece is on, as before).</summary>
    public static bool Proximity { get => instance != null && instance.proximity; set { if (instance != null) instance.proximity = value; } }
    /// <summary>Collider pieces on bodies that are switched on, and how many there are in all.</summary>
    public static int CollidersOn => instance != null ? instance.collidersOn : 0;
    public static int CollidersAll => instance != null ? instance.collidersAll : 0;

    /// <summary>Makes a new Rigidbody count for proximity at once (it would otherwise be found within half a second).</summary>
    public static void Track(Rigidbody body)
    {
        if (instance != null && body != null && !instance.tracked.Contains(body)) instance.tracked.Add(body);
    }

    static readonly Unity.Profiling.ProfilerMarker ProximityMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderProximity");
    static readonly Unity.Profiling.ProfilerMarker GatherBodiesMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderProximity.Bodies");
    static readonly Unity.Profiling.ProfilerMarker GatherSourcesMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderProximity.Sources");
    static readonly Unity.Profiling.ProfilerMarker RegionsMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderProximity.Regions");
    static readonly Unity.Profiling.ProfilerMarker ApplyMarker = new Unity.Profiling.ProfilerMarker("Stardust.ColliderProximity.Apply");

    struct Source { public Rigidbody body; public Bounds box; public Vector3 velocity; }

    /// <summary>
    /// A chunk's pieces. Piece boxes stay in the chunk's own space (they only change when the chunk is rebuilt);
    /// each step only the chunk's box is put into world space, and whatever is near is brought into the chunk's space.
    /// </summary>
    sealed class ChunkInfo
    {
        public VoxelGenerator generator;
        public Transform transform, parentSeen;
        public bool resolved;
        public AsteroidBody body;
        public Rigidbody rigidbody;
        public Matrix4x4 toWorld, toLocal;
        public bool boxesValid, hasBox;
        public Bounds localBox, worldBox;
        public readonly List<PieceState> pieces = new List<PieceState>();
        public readonly List<PieceState> live = new List<PieceState>(); // pieces with colliders
    }

    sealed class BodyInfo
    {
        public AsteroidBody body;
        public Rigidbody rigidbody;
        public Vector3 velocity;
        public Bounds box;
        public bool hasBox, seen;
        public readonly List<ChunkInfo> chunks = new List<ChunkInfo>();
    }

    readonly List<Rigidbody> tracked = new List<Rigidbody>(); // things that aren't bodies
    readonly List<Source> sources = new List<Source>();
    readonly Dictionary<VoxelGenerator, ChunkInfo> chunkInfos = new Dictionary<VoxelGenerator, ChunkInfo>();
    readonly List<ChunkInfo> chunkList = new List<ChunkInfo>();
    bool groupsDirty = true;
    int lastDeadScan;
    readonly Dictionary<AsteroidBody, BodyInfo> bodyInfos = new Dictionary<AsteroidBody, BodyInfo>();
    readonly List<BodyInfo> activeInfos = new List<BodyInfo>();
    readonly List<AsteroidBody> goneBodies = new List<AsteroidBody>();
    readonly List<Collider> sourceColliders = new List<Collider>();
    readonly List<MeshCollider> switchedOn = new List<MeshCollider>();
    readonly List<PieceState> nearA = new List<PieceState>(), nearB = new List<PieceState>();
    readonly List<PieceState> withRegions = new List<PieceState>(); // pieces given regions last step
    readonly List<PieceState> activePieces = new List<PieceState>(); // pieces Apply looks at: near something, or some on
    bool proximityWas = true;
    int onTotal;                                                       // colliders switched on, all pieces

    void MarkActive(PieceState p)
    {
        if (p.active) return;
        p.active = true;
        activePieces.Add(p);
    }
    const int MaxRegions = 12; // past this, a piece's regions are merged into one box
    readonly HashSet<Rigidbody> proximitySleepers = new HashSet<Rigidbody>();
    float nextSourceScan;

    void FixedUpdate()
    {
        using var marker = ProximityMarker.Auto();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        float now = Time.time;
        using (GatherBodiesMarker.Auto()) GatherBodies();
        if (proximity)
        {
            using (GatherSourcesMarker.Auto()) GatherSources(now);
            using (RegionsMarker.Auto()) FindRegions();
        }
        else if (withRegions.Count > 0) { foreach (PieceState p in withRegions) p.localRegions.Clear(); withRegions.Clear(); }
        using (ApplyMarker.Auto())
        {
            // Proximity just switched (either way): every piece needs a look once.
            if (proximity != proximityWas)
            {
                proximityWas = proximity;
                foreach (BodyInfo info in activeInfos)
                    foreach (ChunkInfo chunk in info.chunks)
                        foreach (PieceState piece in chunk.live) MarkActive(piece);
            }
            int kept = 0;
            for (int i = 0; i < activePieces.Count; i++)
            {
                PieceState piece = activePieces[i];
                if (piece.piece != null && piece.body != null)
                {
                    Apply(piece, now);
                    if (piece.onCount > 0 || piece.localRegions.Count > 0 || (!proximity && piece.onCount < piece.baked)) { activePieces[kept++] = piece; continue; }
                }
                piece.active = false;
            }
            activePieces.RemoveRange(kept, activePieces.Count - kept);
        }
        collidersAll = collidersLive;
        collidersOn = onTotal;
        foreach (Rigidbody body in proximitySleepers) if (body != null) body.Sleep(); // switching pieces wakes a body
        proximitySleepers.Clear();
        proximityMs = (float)clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>Sorts the chunks by body, and puts each chunk's and each body's box into world space.</summary>
    void GatherBodies()
    {
        if (!groupsDirty && Time.frameCount - lastDeadScan > 600)
        {
            // Pieces normally report their own destruction (PieceDestroyed); this catches any that didn't, so their state, meshes and
            // references to the body don't stay in states for good.
            lastDeadScan = Time.frameCount;
            foreach (VoxelPiece key in states.Keys) if (key == null) { groupsDirty = true; break; }
        }
        if (groupsDirty) Regroup();
        foreach (BodyInfo info in bodyInfos.Values) { info.chunks.Clear(); info.hasBox = false; info.seen = false; }
        activeInfos.Clear();
        foreach (ChunkInfo chunk in chunkList)
        {
            if (chunk.generator == null) { groupsDirty = true; continue; }
            // A split moves chunks to a new body: look the body up again when the chunk's parent changes.
            Transform parent = chunk.transform.parent;
            if (!chunk.resolved || parent != chunk.parentSeen)
            {
                chunk.resolved = true;
                chunk.parentSeen = parent;
                chunk.body = chunk.generator.GetComponentInParent<AsteroidBody>();
                chunk.rigidbody = chunk.generator.GetComponentInParent<Rigidbody>();
                foreach (PieceState p in chunk.pieces) { p.body = chunk.body; p.rigidbody = chunk.rigidbody; p.parentSeen = parent; }
            }
            if (chunk.body == null || !chunk.body.isActiveAndEnabled) continue; // a body switched off (parked far away, see HomeParking) takes no part in proximity
            if (!chunk.boxesValid)
            {
                chunk.boxesValid = true;
                chunk.hasBox = false;
                foreach (PieceState p in chunk.live) p.inLive = false;
                chunk.live.Clear();
                foreach (PieceState p in chunk.pieces)
                {
                    if (!p.hasBounds || p.piece == null) continue;
                    p.inLive = true;
                    if (chunk.hasBox) chunk.localBox.Encapsulate(p.union); else { chunk.localBox = p.union; chunk.hasBox = true; }
                    chunk.live.Add(p);
                }
            }
            if (!chunk.hasBox) continue;
            chunk.toWorld = chunk.transform.localToWorldMatrix;
            chunk.toLocal = chunk.toWorld.inverse;
            chunk.worldBox = TransformBounds(chunk.toWorld, chunk.localBox);
            if (!bodyInfos.TryGetValue(chunk.body, out BodyInfo info)) bodyInfos[chunk.body] = info = new BodyInfo();
            if (!info.seen)
            {
                info.seen = true;
                info.body = chunk.body;
                info.rigidbody = chunk.rigidbody;
                info.velocity = chunk.rigidbody != null && !chunk.rigidbody.isKinematic ? chunk.rigidbody.linearVelocity : Vector3.zero;
                activeInfos.Add(info);
            }
            if (info.hasBox) info.box.Encapsulate(chunk.worldBox); else { info.box = chunk.worldBox; info.hasBox = true; }
            info.chunks.Add(chunk);
        }
        goneBodies.Clear();
        foreach (KeyValuePair<AsteroidBody, BodyInfo> kv in bodyInfos) if (kv.Key == null || !kv.Value.seen) goneBodies.Add(kv.Key);
        foreach (AsteroidBody gone in goneBodies) bodyInfos.Remove(gone);
    }

    /// <summary>A new piece joins its chunk's list (pieces come and go one at a time; Regroup is for when chunks go).</summary>
    void AddToChunk(PieceState p, VoxelPiece piece)
    {
        p.piece = piece;
        if (p.generator == null) p.generator = piece.GetComponentInParent<VoxelGenerator>();
        if (p.generator == null) { groupsDirty = true; return; } // not under a generator yet: sorted out by the next Regroup
        if (!chunkInfos.TryGetValue(p.generator, out ChunkInfo chunk))
        {
            chunkInfos[p.generator] = chunk = new ChunkInfo { generator = p.generator, transform = p.generator.transform };
            chunkList.Add(chunk);
        }
        p.chunk = chunk;
        chunk.pieces.Add(p);
        chunk.boxesValid = false;
        p.body = chunk.body;
        p.rigidbody = chunk.rigidbody;
    }

    /// <summary>Sorts all the pieces into their chunks again (a chunk went), and forgets pieces destroyed without word.</summary>
    void Regroup()
    {
        groupsDirty = false;
        foreach (ChunkInfo chunk in chunkList) chunk.pieces.Clear();
        deadPieces.Clear();
        foreach (KeyValuePair<VoxelPiece, PieceState> kv in states)
        {
            if (kv.Key == null) { deadPieces.Add(kv.Key); continue; }
            PieceState p = kv.Value;
            if (p.piece == null) p.piece = kv.Key;
            if (p.generator == null) p.generator = kv.Key.GetComponentInParent<VoxelGenerator>();
            if (p.generator == null) { p.chunk = null; continue; }
            if (!chunkInfos.TryGetValue(p.generator, out ChunkInfo chunk))
                chunkInfos[p.generator] = chunk = new ChunkInfo { generator = p.generator, transform = p.generator.transform };
            p.chunk = chunk;
            chunk.pieces.Add(p);
            chunk.boxesValid = false;
            chunk.resolved = false;
        }
        foreach (VoxelPiece dead in deadPieces)
        {
            PieceState p = states[dead];
            collidersLive -= CountLive(p);
            onTotal -= p.onCount;
            p.piece = null;
            Bury(p.meshes);
            states.Remove(dead);
        }
        chunkList.Clear();
        foreach (KeyValuePair<VoxelGenerator, ChunkInfo> kv in chunkInfos) if (kv.Key != null && kv.Value.pieces.Count > 0) chunkList.Add(kv.Value);
        if (chunkList.Count < chunkInfos.Count)
        {
            goneChunks.Clear();
            foreach (KeyValuePair<VoxelGenerator, ChunkInfo> kv in chunkInfos) if (kv.Key == null || kv.Value.pieces.Count == 0) goneChunks.Add(kv.Key);
            foreach (VoxelGenerator g in goneChunks) chunkInfos.Remove(g);
        }
    }
    readonly List<VoxelGenerator> goneChunks = new List<VoxelGenerator>();
    readonly List<VoxelPiece> deadPieces = new List<VoxelPiece>();

    /// <summary>Everything with a Rigidbody that isn't a body (found every half second, plus Track), as world boxes.</summary>
    void GatherSources(float now)
    {
        if (now >= nextSourceScan)
        {
            nextSourceScan = now + 0.5f;
            foreach (Rigidbody rb in FindObjectsByType<Rigidbody>())
                if (rb.GetComponent<AsteroidBody>() == null && !tracked.Contains(rb)) tracked.Add(rb);
        }
        sources.Clear();
        for (int i = tracked.Count - 1; i >= 0; i--)
        {
            Rigidbody rb = tracked[i];
            if (rb == null) { tracked.RemoveAt(i); continue; }
            if (!rb.gameObject.activeInHierarchy) continue;
            bool any = false;
            Bounds box = default;
            rb.GetComponentsInChildren(false, sourceColliders);
            foreach (Collider c in sourceColliders)
            {
                if (!c.enabled || c.isTrigger || c.attachedRigidbody != rb) continue;
                if (any) box.Encapsulate(c.bounds); else { box = c.bounds; any = true; }
            }
            if (rb.TryGetComponent(out Grinder grinder))
            {
                Bounds work = grinder.WorkBounds;
                if (any) box.Encapsulate(work); else { box = work; any = true; }
            }
            if (any) sources.Add(new Source { body = rb, box = box, velocity = rb.isKinematic ? Vector3.zero : rb.linearVelocity });
        }
    }

    /// <summary>
    /// Gives each piece the boxes (in its chunk's space) of whatever is near it this step: bodies first by their
    /// boxes, then chunk against chunk, and only then piece against piece.
    /// </summary>
    void FindRegions()
    {
        foreach (PieceState p in withRegions) p.localRegions.Clear();
        withRegions.Clear();
        float grow = proximityMargin * 2f;
        for (int a = 0; a < activeInfos.Count; a++)
        {
            BodyInfo A = activeInfos[a];
            if (!A.hasBox) continue;

            foreach (Source s in sources)
            {
                Bounds box = Sweep(s.box, (s.velocity - A.velocity) * proximityLookahead);
                box.Expand(grow);
                if (!box.Intersects(A.box)) continue;
                foreach (ChunkInfo c in A.chunks)
                {
                    if (!c.worldBox.Intersects(box)) continue;
                    Bounds local = TransformBounds(c.toLocal, box);
                    foreach (PieceState p in c.live) if (p.union.Intersects(local)) AddRegion(p, local);
                }
            }

            // Another body: chunk against chunk where the bodies come close, then piece against piece.
            for (int b = a + 1; b < activeInfos.Count; b++)
            {
                BodyInfo B = activeInfos[b];
                if (!B.hasBox) continue;
                if (SplitCollisionGuard.Live > 0 && SplitCollisionGuard.Guarding(A.body, B.body)) continue; // halves of a split: the guard has their cut
                Vector3 rel = (B.velocity - A.velocity) * proximityLookahead; // B's movement as seen from A
                Bounds boxA = A.box; boxA.Expand(grow);
                Bounds boxB = Sweep(B.box, rel); boxB.Expand(grow);
                if (!boxA.Intersects(boxB)) continue;
                foreach (ChunkInfo ca in A.chunks)
                {
                    Bounds ea = ca.worldBox; ea.Expand(grow);
                    if (!ea.Intersects(boxB)) continue;
                    foreach (ChunkInfo cb in B.chunks)
                    {
                        Bounds eb = Sweep(cb.worldBox, rel); eb.Expand(grow);
                        if (!ea.Intersects(eb)) continue;
                        PiecesNear(ca, cb, rel, grow);
                    }
                }
            }
        }
    }

    /// <summary>Two chunks of different bodies are close: each piece of one near a piece of the other gets that piece's box.</summary>
    void PiecesNear(ChunkInfo ca, ChunkInfo cb, Vector3 rel, float grow)
    {
        // Each chunk's pieces within reach of the other chunk's box.
        Bounds bInA = TransformBounds(ca.toLocal, Sweep(cb.worldBox, rel)); bInA.Expand(grow);
        Bounds aInB = TransformBounds(cb.toLocal, Sweep(ca.worldBox, -rel)); aInB.Expand(grow);
        nearA.Clear(); nearB.Clear();
        foreach (PieceState p in ca.live) if (p.union.Intersects(bInA)) nearA.Add(p);
        if (nearA.Count == 0) return;
        foreach (PieceState p in cb.live) if (p.union.Intersects(aInB)) nearB.Add(p);
        if (nearB.Count == 0) return;
        Matrix4x4 bToA = ca.toLocal * cb.toWorld, aToB = cb.toLocal * ca.toWorld;
        Vector3 relInA = ca.toLocal.MultiplyVector(rel), relInB = cb.toLocal.MultiplyVector(-rel);
        foreach (PieceState pb in nearB)
        {
            Bounds pbInA = Sweep(TransformBounds(bToA, pb.union), relInA); pbInA.Expand(grow);
            foreach (PieceState pa in nearA)
            {
                if (!pa.union.Intersects(pbInA)) continue;
                AddRegion(pa, pbInA);
                Bounds paInB = Sweep(TransformBounds(aToB, pa.union), relInB); paInB.Expand(grow);
                AddRegion(pb, paInB);
            }
        }
    }

    void AddRegion(PieceState p, Bounds local)
    {
        if (p.localRegions.Count == 0) { withRegions.Add(p); MarkActive(p); }
        if (p.localRegions.Count < MaxRegions) { p.localRegions.Add(local); return; }
        Bounds merged = p.localRegions[MaxRegions - 1];
        merged.Encapsulate(local);
        p.localRegions[MaxRegions - 1] = merged;
    }

    /// <summary>Switches the piece's colliders on where a region reaches them, off once nothing has for Linger seconds.</summary>
    void Apply(PieceState piece, float now)
    {
        // Nothing near and nothing to switch off yet: leave the piece be.
        bool switchAllOn = !proximity || piece.body == null;
        if (switchAllOn ? piece.onCount == piece.baked : piece.localRegions.Count == 0 && now < piece.nextExpiry) return;
        switchedOn.Clear();
        piece.nextExpiry = float.MaxValue;
        for (int i = 0; i < piece.baked && i < piece.colliders.Count; i++)
        {
            if (switchAllOn || (piece.localRegions.Count > 0 && Near(piece, i))) piece.keepUntil[i] = now + proximityLinger;
            bool on = now < piece.keepUntil[i];
            if (on != piece.isOn[i])
            {
                MeshCollider c = piece.colliders[i];
                if (c == null)
                {
                    if (!on || piece.piece == null) continue;
                    c = piece.colliders[i] = NewCollider(piece, piece.piece); // first time something is near it
                }
                if (piece.rigidbody != null && !piece.rigidbody.isKinematic && piece.rigidbody.IsSleeping()) proximitySleepers.Add(piece.rigidbody);
                if (on && c.sharedMesh == null) c.sharedMesh = piece.meshes[i];
                c.enabled = on;
                piece.isOn[i] = on;
                piece.onCount += on ? 1 : -1;
                onTotal += on ? 1 : -1;
                if (on) switchedOn.Add(c);
            }
            if (on) piece.nextExpiry = Mathf.Min(piece.nextExpiry, piece.keepUntil[i]);
        }
        if (switchedOn.Count > 0 && CollidersAssigned != null) CollidersAssigned(piece.piece, switchedOn);
        if (PerfTrace.On && switchedOn.Count > 0) PerfTrace.Note($"proximity {PieceName(piece.piece)} on now {piece.onCount} of {piece.baked}, {switchedOn.Count} switched on");
    }

    static string PieceName(VoxelPiece piece)
    {
        VoxelGenerator g = piece != null ? piece.GetComponentInParent<VoxelGenerator>() : null;
        AsteroidBody body = g != null ? g.GetComponentInParent<AsteroidBody>() : null;
        return g == null ? "?" : $"{(body != null ? body.name : "-")} chunk {g.ChunkHash} lod {g.LODDistance}";
    }

    static bool Near(PieceState piece, int index)
    {
        Bounds b = piece.bounds[index];
        foreach (Bounds r in piece.localRegions) if (r.Intersects(b)) return true;
        return false;
    }

    /// <summary>Finds the piece's generator, and its body when the generator has moved (a split reparents chunks).</summary>
    static void Resolve(PieceState state, VoxelPiece piece)
    {
        if (state.piece == null) state.piece = piece;
        if (state.generator == null) state.generator = piece.GetComponentInParent<VoxelGenerator>();
        if (state.generator == null) return;
        Transform parent = state.generator.transform.parent;
        if (parent == state.parentSeen && (state.body != null || parent == null)) return;
        state.parentSeen = parent;
        state.body = state.generator.GetComponentInParent<AsteroidBody>();
        state.rigidbody = state.generator.GetComponentInParent<Rigidbody>();
    }

    static Bounds TransformBounds(Matrix4x4 m, Bounds b)
    {
        Vector3 c = m.MultiplyPoint3x4(b.center), e = b.extents;
        Vector3 x = m.MultiplyVector(new Vector3(e.x, 0, 0)), y = m.MultiplyVector(new Vector3(0, e.y, 0)), z = m.MultiplyVector(new Vector3(0, 0, e.z));
        Vector3 extent = new Vector3(
            Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        return new Bounds(c, extent * 2f);
    }

    static Bounds Sweep(Bounds b, Vector3 offset)
    {
        if (offset.sqrMagnitude < 1e-8f) return b;
        Bounds moved = b;
        moved.center += offset;
        b.Encapsulate(moved);
        return b;
    }

    static Bounds Intersection(Bounds a, Bounds b)
    {
        Vector3 min = Vector3.Max(a.min, b.min), max = Vector3.Min(a.max, b.max);
        var r = new Bounds();
        r.SetMinMax(min, Vector3.Max(min, max));
        return r;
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
