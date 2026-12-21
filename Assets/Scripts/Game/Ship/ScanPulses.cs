using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the scan pulses (SensorArray.StartScan, ScanRules): the soft green wave spreading from the ship (a faint sphere and a ring in the
/// ship's plane, growing at ScanRules.WaveSpeed) and the answering pulses of each body that holds what was scanned for, each starting as the
/// wave reaches it. A pulse keeps its centre as a GalacticPosition, or local to the body it follows, and works out its Unity place every frame,
/// so a floating-origin shift moves nothing. They are drawn instanced (a draw per mesh and 511 pulses), not as objects. The material is
/// Resources/ScanPulse (shader Stardust/ScanPulse).
/// </summary>
public class ScanPulses : MonoBehaviour
{
    public static readonly Color Green = new Color(0.3f, 1f, 0.4f);

    struct Pulse
    {
        public GalacticPosition At;
        public Transform Follow;   // when set, the centre is Local in its frame
        public bool Following;
        public Vector3 Local;
        public Quaternion Rotation;
        public bool Ring;
        public bool Linear;        // grows at a steady speed (the ship's wave); otherwise eases out
        public bool Body;          // a body's answer: never drawn smaller on screen than MinAngle, so a far stand-in's shows
        public float Start, Duration, From, To, Strength;
    }

    const int Batch = 511;
    static ScanPulses instance;
    static readonly int TintId = Shader.PropertyToID("_Tint");
    static readonly int RingId = Shader.PropertyToID("_Ring");

    readonly List<Pulse> pulses = new List<Pulse>();
    readonly List<Matrix4x4[]> matrixPool = new List<Matrix4x4[]>();
    readonly List<Vector4[]> tintPool = new List<Vector4[]>();
    readonly List<MaterialPropertyBlock> blockPool = new List<MaterialPropertyBlock>();
    Material shell, ring;
    Mesh sphere, ringMesh;

    /// <summary>Pulses showing or waiting to start (for checks).</summary>
    public static int Count => instance != null ? instance.pulses.Count : 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    static ScanPulses Instance
    {
        get
        {
            if (instance == null) instance = new GameObject("Scan pulses").AddComponent<ScanPulses>();
            return instance;
        }
    }

    /// <summary>A body's pulse is drawn at least this big for its distance from the camera (radius over distance).</summary>
    const float MinAngle = 0.02f;

    /// <summary>
    /// The ship's pulse: a soft bubble that swells around the ship (Size, its radius) over a second, and the wave itself: from a point (its
    /// centre), a faint sphere and a ring in the plane of Rotation's up, out to ScanRules.Range at ScanRules.WaveSpeed.
    /// </summary>
    public static void ShipPulse(GalacticPosition at, Quaternion rotation, float size)
    {
        float duration = (float)ScanRules.SweepSeconds, to = (float)ScanRules.Range;
        size = Mathf.Max(4f, size);
        ScanSounds.Ping(at);
        Instance.Add(new Pulse { At = at, Rotation = rotation, Start = Time.time, Duration = 1.2f, From = size, To = size * 2.5f + 15f, Strength = 0.7f });
        Instance.Add(new Pulse { At = at, Rotation = rotation, Linear = true, Start = Time.time, Duration = duration, From = 1f, To = to, Strength = 0.22f });
        Instance.Add(new Pulse { At = at, Rotation = rotation, Linear = true, Ring = true, Start = Time.time, Duration = duration, From = 1f, To = to, Strength = 0.8f });
    }

    /// <summary>
    /// A body's answer: three soft pulses from its surface, Delay seconds from now, each growing to well over twice its size. Follow (with Local, the centre in its frame) keeps them on a
    /// live body; without it they stay at At.
    /// </summary>
    public static void BodyPulse(GalacticPosition at, Transform follow, Vector3 local, float radius, float delay)
    {
        radius = Mathf.Max(1f, radius);
        ScanSounds.Echoed(at, follow, local, radius, delay);
        for (int i = 0; i < 3; i++)
            Instance.Add(new Pulse
            {
                At = at, Follow = follow, Following = follow != null, Local = local, Rotation = Quaternion.identity,
                Body = true, Start = Time.time + delay + i * 0.7f, Duration = 6f, From = radius, To = radius * 2.6f + 30f, Strength = 1.1f,
            });
    }

    void Add(Pulse p) => pulses.Add(p);

    Vector3 eye;

    void LateUpdate()
    {
        float now = Time.time;
        Camera cam = Camera.main;
        eye = cam != null ? cam.transform.position : Vector3.zero;
        pulses.RemoveAll(p => now >= p.Start + p.Duration || (p.Following && p.Follow == null));
        if (pulses.Count == 0) return;
        if (!Ready()) return;
        Draw(false, now);
        Draw(true, now);
    }

    void Draw(bool rings, float now)
    {
        int batch = 0, n = 0;
        Matrix4x4[] matrices = null;
        Vector4[] tints = null;
        foreach (Pulse p in pulses)
        {
            if (p.Ring != rings || now < p.Start) continue;
            if (matrices == null) { matrices = Matrices(Slot(rings, batch)); tints = Tints(Slot(rings, batch)); }
            float t = Mathf.Clamp01((now - p.Start) / p.Duration);
            float grow = p.Linear ? t : 1f - (1f - t) * (1f - t);
            float radius = Mathf.Lerp(p.From, p.To, grow);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f)) * (p.Linear ? Mathf.Pow(1f - t, 0.8f) : (1f - t) * (1f - t));
            Vector3 centre = p.Following ? p.Follow.TransformPoint(p.Local) : WorldOrigin.ToUnity(p.At);
            if (p.Body) radius = Mathf.Max(radius, Vector3.Distance(eye, centre) * MinAngle * (0.5f + grow));
            matrices[n] = Matrix4x4.TRS(centre, p.Rotation, Vector3.one * radius);
            tints[n] = new Vector4(Green.r, Green.g, Green.b, p.Strength * fade);
            if (++n == Batch) { Submit(rings, batch, n); batch++; n = 0; matrices = null; }
        }
        if (n > 0) Submit(rings, batch, n);
    }

    void Submit(bool rings, int batch, int count)
    {
        int slot = Slot(rings, batch);
        MaterialPropertyBlock block = Block(slot);
        block.SetVectorArray(TintId, Tints(slot));
        var rp = new RenderParams(rings ? ring : shell)
        {
            matProps = block,
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e7f),
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            layer = 0,
        };
        Graphics.RenderMeshInstanced(rp, rings ? ringMesh : sphere, 0, Matrices(slot), count);
    }

    /// <summary>Each kind's batches keep arrays and blocks of their own, so nothing drawn this frame is overwritten before it is used.</summary>
    static int Slot(bool rings, int batch) => batch * 2 + (rings ? 1 : 0);

    Matrix4x4[] Matrices(int batch) { while (matrixPool.Count <= batch) matrixPool.Add(new Matrix4x4[Batch]); return matrixPool[batch]; }
    Vector4[] Tints(int batch) { while (tintPool.Count <= batch) tintPool.Add(new Vector4[Batch]); return tintPool[batch]; }
    MaterialPropertyBlock Block(int i) { while (blockPool.Count <= i) blockPool.Add(new MaterialPropertyBlock()); return blockPool[i]; }

    bool Ready()
    {
        if (shell != null) return true;
        Material template = Resources.Load<Material>("ScanPulse");
        if (template == null)
        {
            Shader shader = Shader.Find("Stardust/ScanPulse");
            if (shader == null) return false;
            template = new Material(shader);
        }
        shell = new Material(template) { name = "Scan pulse", enableInstancing = true };
        shell.SetFloat(RingId, 0f);
        ring = new Material(template) { name = "Scan ring", enableInstancing = true };
        ring.SetFloat(RingId, 1f);
        GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere = probe.GetComponent<MeshFilter>().sharedMesh;
        Destroy(probe);
        ringMesh = MakeRing(128);
        return true;
    }

    /// <summary>A flat ring of radius 1 in the XZ plane: bright (uv.x 1) just inside its edge, fading to nothing inward and at the edge.</summary>
    static Mesh MakeRing(int segments)
    {
        float[] radii = { 0.88f, 0.985f, 1f };
        float[] glow = { 0f, 1f, 0f };
        var vertices = new Vector3[segments * 3];
        var normals = new Vector3[segments * 3];
        var uv = new Vector2[segments * 3];
        var triangles = new int[segments * 12];
        for (int s = 0; s < segments; s++)
        {
            float a = s * Mathf.PI * 2f / segments;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int k = 0; k < 3; k++)
            {
                vertices[s * 3 + k] = d * radii[k];
                normals[s * 3 + k] = Vector3.up;
                uv[s * 3 + k] = new Vector2(glow[k], 0f);
            }
            int next = (s + 1) % segments, t = s * 12;
            for (int k = 0; k < 2; k++)
            {
                int a0 = s * 3 + k, a1 = s * 3 + k + 1, b0 = next * 3 + k, b1 = next * 3 + k + 1;
                triangles[t++] = a0; triangles[t++] = b0; triangles[t++] = a1;
                triangles[t++] = a1; triangles[t++] = b0; triangles[t++] = b1;
            }
        }
        var mesh = new Mesh { name = "Scan ring" };
        mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv; mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 0.01f, 2f));
        return mesh;
    }

    void OnDestroy()
    {
        if (shell != null) Destroy(shell);
        if (ring != null) Destroy(ring);
        if (ringMesh != null) Destroy(ringMesh);
    }
}
