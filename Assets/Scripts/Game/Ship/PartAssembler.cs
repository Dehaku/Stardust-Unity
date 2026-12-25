using System.Collections.Generic;
using Artifice;
using UnityEngine;

/// <summary>
/// Puts a part together (or takes it apart) piece by piece while a Builder drone works on it. The Artificer asset runs the order and the drawing of the
/// pieces; this gives it the part's pieces (the sub-meshes PartPieces cuts at import, or the original look's boxes), the flight of each from the drone to its place
/// (PartAssemblyPath, PartDismantlePath), and the see-through outline of what is still to come. ShipAssembly makes one per working drone and calls Tick each
/// frame. It is only a look: the part is built when its BuildJob says so, whatever is shown.
/// </summary>
[DefaultExecutionOrder(-50)] // its bounds must be set before Artificer draws in the same frame
public class PartAssembler : MonoBehaviour
{
    /// <summary>The most parts shown this way at once; the others fill in as a see-through shape. Each costs a draw call per loose piece.</summary>
    const int MostLive = 8;
    /// <summary>Only this near the camera, in metres.</summary>
    const float ShownWithin = 300f;
    /// <summary>Pieces stand still while the drone does (no power, too hot): Artificer's times are set to this.</summary>
    const float Never = 1e9f;

    static int live;
    static Material ghostMaterial;
    static readonly int BaseColour = Shader.PropertyToID("_BaseColor");
    static readonly Color BuildGhost = new Color(0.35f, 0.9f, 1f, 0.34f), RemovalGhost = new Color(1f, 0.5f, 0.25f, 0.34f);
    /// <summary>Artificer's list of the pieces still on a part being taken apart: their bounds have to follow the moving ship, and it has no public way to them.</summary>
    static readonly System.Reflection.FieldInfo StandingField = typeof(Artificer).GetField("dismantle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live = 0; ghostMaterial = null; }

    PartView view;
    Artificer tool;
    PartAssemblyPath path;
    PartDismantlePath backPath;
    BuildData data;
    BuildJob job;
    bool removal, begun, running = true, ended;
    float jobSeconds, flySeconds, seen = -1f, reach;
    readonly List<Renderer> sources = new List<Renderer>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<(Renderer renderer, bool on)> before = new List<(Renderer, bool)>();
    readonly List<ObjectID> ids = new List<ObjectID>();
    MaterialPropertyBlock ghostBlock;

    public BuildJob Job => job;
    /// <summary>How many pieces the part is made of here (0: it couldn't be shown).</summary>
    public int Pieces => data != null ? data.meshes.Count : 0;
    /// <summary>How many are flying now.</summary>
    public int Flying => tool != null ? tool.GetBuildQueue().Count : 0;

    /// <summary>Starts showing the job on this part, or null when it should keep the plain look: too far off, too many already, or nothing to show.</summary>
    public static PartAssembler Begin(PartView view, BuildJob job, Transform ship)
    {
        if (live >= MostLive || view == null || !view.CanAssemble) return null;
        Camera camera = Camera.main;
        if (camera == null || (camera.transform.position - view.transform.position).sqrMagnitude > ShownWithin * ShownWithin) return null;
        if (job.Duration - job.Elapsed < 0.4f) return null;
        if (ghostMaterial == null) ghostMaterial = Resources.Load<Material>("AssemblyGhost");
        var a = view.gameObject.AddComponent<PartAssembler>();
        live++;
        if (a.SetUp(view, job, ship)) return a;
        a.End();
        return null;
    }

    bool SetUp(PartView shown, BuildJob work, Transform ship)
    {
        view = shown;
        job = work;
        removal = job.IsRemoval;
        jobSeconds = Mathf.Max(0.4f, job.Duration);
        flySeconds = PieceSplit.FlySeconds(jobSeconds);
        ghostBlock = new MaterialPropertyBlock();

        view.AssemblySources(sources);
        if (sources.Count == 0) return false;
        Transform root = view.transform;
        Vector3 scale = root.localScale; // a bigger tier is the model scaled up: the flight is worked out in metres
        Vector3 hover = Vector3.Scale(root.InverseTransformPoint(ship.TransformPoint(job.Hover.ToVector3())), scale);
        reach = hover.magnitude + view.ApproxRadius * 2f + 1f;

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            before.Add((r, r.enabled));
            ObjectID id = r.gameObject.AddComponent<ObjectID>();
            id.id = sources.IndexOf(r) is int k && k >= 0 ? k : 1000 + ids.Count;
            id.rend = r;
            ids.Add(id);
        }

        data = ScriptableObject.CreateInstance<BuildData>();
        data.hideFlags = HideFlags.DontSave;
        var order = new List<(float key, int index)>();
        var flights = new List<PieceFlight>();
        float half = view.ApproxRadius;
        for (int s = 0; s < sources.Count; s++)
        {
            Renderer r = sources[s];
            Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
            meshes.Add(mesh);
            Material[] materials = view.MaterialsOf(r);
            Matrix4x4 toRoot = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
            bool cut = materials.Length == 1 && mesh.subMeshCount > 1; // PartPieces cut it: 0 is the whole, the rest are its pieces
            int pieces = cut ? mesh.subMeshCount - 1 : 1;
            for (int p = 0; p < pieces; p++)
            {
                Bounds b = cut ? mesh.GetSubMesh(p + 1).bounds : mesh.bounds;
                Vector3 centre = Vector3.Scale(toRoot.MultiplyPoint3x4(b.center), scale);
                Vector3 size = Vector3.Scale(toRoot.MultiplyVector(b.size), scale);
                int count = cut ? 1 : mesh.subMeshCount;
                var draw = new List<int>(count);
                var rp = new RenderParams[count];
                for (int m = 0; m < count; m++)
                {
                    draw.Add(cut ? p + 1 : m);
                    rp[m] = new RenderParams(materials[Mathf.Min(m, materials.Length - 1)])
                    {
                        layer = r.gameObject.layer, renderingLayerMask = r.renderingLayerMask, rendererPriority = r.rendererPriority,
                        shadowCastingMode = r.shadowCastingMode, receiveShadows = r.receiveShadows,
                        lightProbeUsage = r.lightProbeUsage, reflectionProbeUsage = r.reflectionProbeUsage,
                    };
                }
                int index = data.meshes.Count;
                data.meshes.Add(new MeshElement
                {
                    mesh = mesh, id = s, renderer = r, draw = draw, rp = rp, mats = materials, subMeshCount = mesh.subMeshCount, tm = toRoot, tm1 = Matrix4x4.identity,
                    center = centre, scale = Vector3.one, buildStyle = BuildStyle.Transform, dismantleStyle = DismantleStyle.Transform, placeMode = PlaceMode.Time,
                    placeTime = flySeconds, removeTime = flySeconds, matSortID = index,
                });
                flights.Add(new PieceFlight(toRoot, scale, centre, hover, half, index));
                // The frame first, then the works inside it, the lights last; within each, the far side of the part before the near one.
                order.Add((Rank(r.name, size.magnitude, half) * 100f - (centre - hover).magnitude, index));
            }
        }
        order.Sort((x, y) => x.key.CompareTo(y.key));
        var last = new Dictionary<int, MeshElement>();
        foreach ((float key, int index) in order)
        {
            data.sorted.Add(index);
            last[data.meshes[index].id] = data.meshes[index];
        }
        foreach (MeshElement e in last.Values) e.lastElement = LastElement.Last; // when it lands, Artificer gives the mesh back to its own renderer

        view.Assembling = true;
        path = gameObject.AddComponent<PartAssemblyPath>();
        path.Flights = flights;
        backPath = gameObject.AddComponent<PartDismantlePath>();
        backPath.Flights = flights;
        tool = gameObject.AddComponent<Artificer>();
        tool.target = gameObject;
        tool.buildData = data;
        tool.customBuild = path;
        tool.customDismantle = backPath;
        tool.buildStyle = BuildStyle.Transform;
        tool.startMode = StartMode.AsIs;
        tool.buildMode = removal ? BuildMode.Finished : BuildMode.Build;
        tool.handleAudio = tool.handleLights = tool.handleLines = tool.handleParticles = false;
        tool.boundsMode = BoundsMode.Calc;
        SetRunning(true);
        if (!removal) foreach ((Renderer r, bool _) in before) r.enabled = false; // Artificer hides them itself, but only when it starts, next frame
        return true;
    }

    static int Rank(string name, float size, float half)
    {
        if (name.EndsWith("Frame") || name.EndsWith("Housing") || size > half * 1.6f) return 0;
        if (name.EndsWith("Dark")) return 1;
        if (name.EndsWith("Steel") || name.EndsWith("Pipes")) return 2;
        if (name.EndsWith("Copper") || name.EndsWith("Coils")) return 3;
        if (name.EndsWith("Lit") || name.EndsWith("Glow")) return 5;
        return 4;
    }

    /// <summary>Artificer keeps its own clock; the job's is the true one. The two run together, and both stop when the drone does.</summary>
    void SetRunning(bool on)
    {
        running = on;
        float sending = on ? Mathf.Max(0.1f, jobSeconds - flySeconds - 0.05f) : Never;
        tool.buildTime = sending;
        tool.dismantleTime = sending;
        foreach (MeshElement e in data.meshes) e.placeTime = e.removeTime = on ? flySeconds : Never;
    }

    /// <summary>Once a frame while the drone works.</summary>
    public void Tick()
    {
        if (ended || tool == null) return;
        if (!begun && tool.random != null) // Artificer has started
        {
            begun = true;
            float done = job.WorkFraction;
            if (removal)
            {
                tool.StartDismantle();
                if (done > 0.05f) SkipTo(done);
            }
            else if (done > 0.05f) { tool.SetBuiltLevel(done); tool.ContinueBuild(); }
        }
        bool moving = job.Elapsed > seen;
        seen = job.Elapsed;
        if (moving != running) SetRunning(moving);
    }

    /// <summary>A removal picked up part of the way through: the pieces already gone are left out.</summary>
    void SkipTo(float done)
    {
        if (!(StandingField?.GetValue(tool) is List<BuildQueue> standing)) return;
        int left = Mathf.Clamp(Mathf.CeilToInt(standing.Count * (1f - done)), 0, standing.Count);
        standing.RemoveRange(left, standing.Count - left);
        tool.buildLevel = left;
    }

    /// <summary>Where the work is, for the drone's beam: the piece in the air nearest its place.</summary>
    public bool TryWorkPoint(out Vector3 point)
    {
        point = default;
        if (ended || tool == null) return false;
        PieceFlight now = removal ? backPath.Latest : path.Latest;
        if (now == null) return false;
        point = view.transform.TransformPoint(now.At);
        return true;
    }

    void Update()
    {
        if (ended || tool == null) return;
        // The part moves with its ship, so where its pieces are drawn is worked out again every frame.
        var bounds = new Bounds(view.transform.position, Vector3.one * (reach * 2f));
        foreach (MeshElement e in data.meshes) for (int i = 0; i < e.rp.Length; i++) e.rp[i].worldBounds = bounds;
        foreach (BuildQueue q in tool.GetBuildQueue()) q.bounds = bounds;
        if (removal && StandingField?.GetValue(tool) is List<BuildQueue> standing) foreach (BuildQueue q in standing) q.bounds = bounds;
        if (ghostMaterial == null || (removal && !begun)) return;

        Color colour = removal ? RemovalGhost : BuildGhost;
        ghostBlock.SetColor(BaseColour, colour);
        var ghost = new RenderParams(ghostMaterial) { worldBounds = bounds, matProps = ghostBlock, layer = gameObject.layer, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
        for (int s = 0; s < sources.Count; s++)
        {
            Renderer r = sources[s];
            if (r == null || r.enabled || meshes[s] == null) continue; // whole already
            Graphics.RenderMesh(ghost, meshes[s], 0, r.transform.localToWorldMatrix);
        }
    }

    /// <summary>Stops and puts the part's renderers back as they were. The caller then gives the part the look it should have.</summary>
    public void End()
    {
        if (ended) return;
        ended = true;
        live = Mathf.Max(0, live - 1);
        if (tool != null) { tool.enabled = false; Destroy(tool); }
        if (path != null) Destroy(path);
        if (backPath != null) Destroy(backPath);
        foreach (ObjectID id in ids) if (id != null) Destroy(id);
        foreach ((Renderer r, bool on) in before) if (r != null) r.enabled = on;
        if (data != null) Destroy(data);
        if (view != null) view.Assembling = false;
        Destroy(this);
    }

    void OnDestroy()
    {
        if (ended) return;
        ended = true;
        live = Mathf.Max(0, live - 1);
        if (data != null) Destroy(data);
    }
}
