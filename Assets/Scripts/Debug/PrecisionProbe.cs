using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Floating-point precision test (not part of the game). Plays only in the PrecisionTest scene, where it builds itself.
///
/// For each distance from the Unity origin, and for several directions, it builds a small test rig and runs physics for Measure Seconds:
///  - Slow drifter: a body coasting at Slow Speed (a ship easing into a dock). Does it move at all, and how evenly?
///  - Fast drifter: a body coasting at Fast Speed (a ship cruising). How far off is the distance it covers?
///  - Rest stack: a 1 m box resting on a floor under gravity (contact, like the grinder on a body). How much does it jitter?
///  - Raycast: straight down onto the floor. How far off is the hit point?
///  - Looks: a 1 m sphere and a 10 cm cube for screenshots (View), since rendering snaps vertices the same way.
///
/// "Float" rigs sit at their true position in Unity coordinates. "Double" rigs keep their true position in doubles and sit near the Unity
/// origin, adding each physics step's local movement to the double position: what a double-precision galactic position with a local
/// physics origin gives.
/// </summary>
public class PrecisionProbe : MonoBehaviour
{
    public const string SceneName = "PrecisionTest";

    [Tooltip("Distances from the Unity origin to test, in metres.")]
    [SerializeField] double[] distances = { 0, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10 };
    [SerializeField] float measureSeconds = 5f;
    [Tooltip("Seconds the rest stack settles before its jitter is measured.")]
    [SerializeField] float settleSeconds = 1f;
    [SerializeField] float slowSpeed = 0.05f;
    [SerializeField] float fastSpeed = 100f;

    public static PrecisionProbe Active { get; private set; }
    public bool Done { get; private set; }
    public string Report { get; private set; } = "";
    public string ReportPath { get; private set; }
    public int RigCount => rigs.Count;
    /// <summary>Draw the progress or report text over the view (View turns it off for screenshots).</summary>
    public bool ShowText = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Spawn()
    {
        if (SceneManager.GetActiveScene().name != SceneName || FindAnyObjectByType<PrecisionProbe>() != null) return;
        new GameObject("Precision Probe").AddComponent<PrecisionProbe>();
    }

    /// <summary>A position in doubles.</summary>
    readonly struct D3
    {
        public readonly double X, Y, Z;
        public D3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public D3(Vector3 v) { X = v.x; Y = v.y; Z = v.z; }
        public static D3 operator +(D3 a, D3 b) => new D3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static D3 operator -(D3 a, D3 b) => new D3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static D3 operator *(D3 a, double s) => new D3(a.X * s, a.Y * s, a.Z * s);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public double Dot(D3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public D3 Normalized => this * (1.0 / Length);
        public Vector3 ToFloat() => new Vector3((float)X, (float)Y, (float)Z);
        public override string ToString() => $"({X:F4}, {Y:F4}, {Z:F4})";
    }

    static readonly D3[] Directions = { new D3(1, 0, 0), new D3(1, 1, 1).Normalized, new D3(-0.37, 0.81, -0.46).Normalized };
    static readonly string[] DirectionNames = { "+X", "diagonal", "odd angle" };
    /// <summary>The direction the drifters coast in (world axes), and the rest stack's floor and box offsets.</summary>
    static readonly D3 DriftDir = new D3(0.6, 0, 0.8);
    static readonly Vector3 FloorOffset = Vector3.zero, BoxOffset = new Vector3(0, 0.75f, 0);
    static readonly Vector3 SlowOffset = new Vector3(0, 5, 0), FastOffset = new Vector3(0, 10, 0);
    static readonly Vector3 SphereOffset = new Vector3(-3, 1, 0), CubeOffset = new Vector3(-3, 1.75f, 0);
    static readonly Vector3 RayOffset = new Vector3(1.234f, 3f, 0.567f);
    const double RestGap = 0.75; // floor half height 0.25 + box half size 0.5

    sealed class Drifter
    {
        public Rigidbody Body;
        public double Speed;
        public Vector3 Start, Prev;
        public D3 Galactic, GalacticStart; // double rigs
        public int Steps, Stuck;
        public double MaxStep, MinStep = double.MaxValue;

        public void Begin(D3 galactic)
        {
            Start = Prev = Body.position;
            Galactic = GalacticStart = galactic;
        }

        public void Step()
        {
            Vector3 now = Body.position;
            D3 delta = new D3(now) - new D3(Prev);
            Galactic = Galactic + delta;
            double along = delta.Dot(DriftDir);
            if (Math.Abs(along) < 1e-12) Stuck++;
            MaxStep = Math.Max(MaxStep, along);
            MinStep = Math.Min(MinStep, along);
            Steps++;
            Prev = now;
        }

        /// <summary>How far off the distance covered is, as a share of what it should be.</summary>
        public double Error(bool useGalactic, float dt)
        {
            D3 moved = useGalactic ? Galactic - GalacticStart : new D3(Prev) - new D3(Start);
            D3 expected = DriftDir * (Speed * Steps * dt);
            return (moved - expected).Length / expected.Length;
        }

        public D3 Moved(bool useGalactic) => useGalactic ? Galactic - GalacticStart : new D3(Prev) - new D3(Start);
    }

    sealed class Rig
    {
        public string Label;
        public double Distance;
        public bool DoubleMode;
        public D3 True;        // the rig's true (galactic) position
        public Vector3 Unity;  // where it sits in Unity coordinates
        public double PlaceError, Ulp;
        public Drifter Slow, Fast;
        public Rigidbody Box;
        public Transform Floor;
        public Vector3 BoxStartLocal;
        public int RestSamples;
        public double GapSum, GapSq, GapMaxAbs, Wander;
        public bool RestBroken;
        public double RayError = double.NaN;
        public bool RayMissed;
    }

    readonly List<Rig> rigs = new List<Rig>();
    int fixedSteps;
    GUIStyle style;
    Vector2 scroll;

    void OnEnable() => Active = this;
    void OnDisable() { if (Active == this) Active = null; }

    void Start()
    {
        WorldOrigin.AutoShift = false; // this test needs fixed coordinates: it measures what happens without a floating origin
        Physics.gravity = new Vector3(0, -9.81f, 0);
        int slot = 0;
        foreach (double d in distances)
        {
            int dirs = d == 0 ? 1 : Directions.Length;
            for (int i = 0; i < dirs; i++)
                rigs.Add(Build(d, i, false, Vector3.zero));
        }
        // Double rigs: true position far out, Unity position on a small grid below the origin.
        foreach (double d in distances)
        {
            if (d == 0) continue;
            Vector3 local = new Vector3((slot % 4) * 40f - 60f, -300f, (slot / 4) * 40f - 20f);
            rigs.Add(Build(d, 2, true, local));
            slot++;
        }
    }

    Rig Build(double distance, int dir, bool doubleMode, Vector3 local)
    {
        var rig = new Rig
        {
            Distance = distance,
            DoubleMode = doubleMode,
            True = Directions[dir] * distance,
            Label = (doubleMode ? "double " : "float  ") + Dist(distance) + (distance == 0 ? "" : " " + DirectionNames[dir]),
        };
        rig.Unity = doubleMode ? local : rig.True.ToFloat();
        rig.PlaceError = doubleMode ? 0 : (new D3(rig.Unity) - rig.True).Length;
        rig.Ulp = Ulp(Mathf.Max(Mathf.Abs(rig.Unity.x), Mathf.Abs(rig.Unity.y), Mathf.Abs(rig.Unity.z)));

        string n = rig.Label.Trim();
        rig.Floor = Prim(PrimitiveType.Cube, n + " floor", rig.Unity + FloorOffset, new Vector3(4, 0.5f, 4), true).transform;
        GameObject box = Prim(PrimitiveType.Cube, n + " box", rig.Unity + BoxOffset, Vector3.one, true);
        rig.Box = box.AddComponent<Rigidbody>();
        rig.Box.mass = 1f;
        rig.Box.sleepThreshold = 0f; // keep it simulated, so the jitter is measured rather than frozen by sleep
        rig.BoxStartLocal = new Vector3((float)(new D3(rig.Box.position).X - new D3(rig.Floor.position).X), 0, (float)(new D3(rig.Box.position).Z - new D3(rig.Floor.position).Z));

        rig.Slow = MakeDrifter(n + " slow", rig.Unity + SlowOffset, slowSpeed);
        rig.Fast = MakeDrifter(n + " fast", rig.Unity + FastOffset, fastSpeed);
        Prim(PrimitiveType.Sphere, n + " sphere", rig.Unity + SphereOffset, Vector3.one, false);
        GameObject cube = Prim(PrimitiveType.Cube, n + " small cube", rig.Unity + CubeOffset, Vector3.one * 0.1f, false);
        cube.transform.rotation = Quaternion.Euler(30, 45, 0);

        rig.Slow.Begin(rig.True + new D3(SlowOffset));
        rig.Fast.Begin(rig.True + new D3(FastOffset));
        return rig;
    }

    Drifter MakeDrifter(string name, Vector3 at, double speed)
    {
        GameObject go = Prim(PrimitiveType.Sphere, name, at, Vector3.one * 0.5f, false);
        var body = go.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
        body.mass = 1f;
        body.inertiaTensor = Vector3.one * 0.1f;
        body.linearVelocity = (DriftDir * speed).ToFloat();
        return new Drifter { Body = body, Speed = speed };
    }

    static GameObject Prim(PrimitiveType type, string name, Vector3 at, Vector3 scale, bool collider)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.position = at;
        go.transform.localScale = scale;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }

    void FixedUpdate()
    {
        if (Done) return;
        if (fixedSteps > 0) // the first call comes before any physics step
            foreach (Rig rig in rigs)
            {
                rig.Slow.Step();
                rig.Fast.Step();
                if (fixedSteps * Time.fixedDeltaTime >= settleSeconds) SampleRest(rig);
            }
        fixedSteps++;
        if (fixedSteps * Time.fixedDeltaTime >= measureSeconds) Finish();
    }

    void SampleRest(Rig rig)
    {
        D3 box = new D3(rig.Box.position), floor = new D3(rig.Floor.position);
        double gap = box.Y - floor.Y - RestGap;
        if (double.IsNaN(gap) || Math.Abs(gap) > 0.5) rig.RestBroken = true;
        rig.RestSamples++;
        rig.GapSum += gap;
        rig.GapSq += gap * gap;
        rig.GapMaxAbs = Math.Max(rig.GapMaxAbs, Math.Abs(gap));
        double dx = box.X - floor.X - rig.BoxStartLocal.x, dz = box.Z - floor.Z - rig.BoxStartLocal.z;
        rig.Wander = Math.Max(rig.Wander, Math.Sqrt(dx * dx + dz * dz));
    }

    void Finish()
    {
        Done = true;
        foreach (Rig rig in rigs)
        {
            Vector3 from = rig.Unity + RayOffset;
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 10f) && hit.transform == rig.Floor)
            {
                // Where the ray should hit the floor this rig actually has: straight below the ray's start, on the floor's top face.
                D3 floor = new D3(rig.Floor.position), start = new D3(from);
                D3 expected = new D3(start.X, floor.Y + 0.25, start.Z);
                rig.RayError = (new D3(hit.point) - expected).Length;
            }
            else rig.RayMissed = true;
        }
        Report = BuildReport();
        ReportPath = Path.Combine(Application.persistentDataPath, "precision_results.txt");
        File.WriteAllText(ReportPath, Report);
        Debug.Log("Precision test done: " + ReportPath + "\n" + Report);
    }

    string BuildReport()
    {
        float dt = Time.fixedDeltaTime;
        var sb = new StringBuilder();
        sb.AppendLine($"Precision test: {measureSeconds} s of physics at {1f / dt:F0} Hz, slow drift {slowSpeed} m/s, fast drift {fastSpeed} m/s, rest stack measured after {settleSeconds} s.");
        sb.AppendLine("float rigs sit at their true position in Unity; double rigs keep it in doubles and sit near the Unity origin.");
        sb.AppendLine();
        sb.AppendLine(string.Format("{0,-27} {1,10} {2,10} | {3,10} {4,7} {5,13} | {6,10} | {7,11} {8,10} | {9,10}",
            "rig", "float step", "place err", "slow err", "stuck", "step min/max", "fast err", "rest jitter", "wander", "ray err"));
        foreach (Rig r in rigs)
        {
            bool g = r.DoubleMode;
            double expectedStep = r.Slow.Speed * dt;
            string slowSteps = r.Slow.Steps == 0 ? "-" : $"{r.Slow.MinStep / expectedStep:0.##}x/{r.Slow.MaxStep / expectedStep:0.##}x";
            double mean = r.RestSamples > 0 ? r.GapSum / r.RestSamples : 0;
            double std = r.RestSamples > 0 ? Math.Sqrt(Math.Max(0, r.GapSq / r.RestSamples - mean * mean)) : 0;
            string rest = r.RestBroken ? "BROKE" : M(std);
            sb.AppendLine(string.Format("{0,-27} {1,10} {2,10} | {3,10} {4,7} {5,13} | {6,10} | {7,11} {8,10} | {9,10}",
                r.Label, g ? "-" : M(r.Ulp), M(r.PlaceError),
                Pct(r.Slow.Error(g, dt)), $"{100.0 * r.Slow.Stuck / Math.Max(1, r.Slow.Steps):0}%", slowSteps,
                Pct(r.Fast.Error(g, dt)), rest, M(r.Wander), r.RayMissed ? "MISS" : M(r.RayError)));
        }
        sb.AppendLine();
        sb.AppendLine("Double rigs, final galactic position of the slow drifter (true start + distance covered):");
        foreach (Rig r in rigs)
            if (r.DoubleMode)
            {
                D3 moved = r.Slow.Moved(true);
                sb.AppendLine($"  {r.Label,-27} start {r.Slow.GalacticStart}  moved {moved.Length:F6} m  (expected {r.Slow.Speed * r.Slow.Steps * dt:F6} m)");
            }
        sb.AppendLine();
        sb.AppendLine("float step: the gap between neighbouring float values at that distance (positions snap to it). slow/fast err: how far off the");
        sb.AppendLine("distance covered is. stuck: physics steps where the slow drifter did not move. step min/max: its smallest and largest step against");
        sb.AppendLine("the right one. rest jitter: standard deviation of the resting box's height. wander: how far it slid sideways. ray err: hit point error.");
        return sb.ToString();
    }

    /// <summary>Moves the main camera to look at a rig's sphere and small cube. Returns the rig's label.</summary>
    public string View(int index)
    {
        if (index < 0 || index >= rigs.Count) return null;
        Rig rig = rigs[index];
        ShowText = false;
        Camera cam = Camera.main;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 100f;
        cam.transform.position = rig.Unity + new Vector3(-3, 1.35f, -2.2f);
        cam.transform.LookAt(rig.Unity + new Vector3(-3, 1.3f, 0));
        return rig.Label;
    }

    public string Label(int index) => index >= 0 && index < rigs.Count ? rigs[index].Label : null;

    static double Ulp(float f)
    {
        f = Mathf.Abs(f);
        int bits = BitConverter.SingleToInt32Bits(f);
        return BitConverter.Int32BitsToSingle(bits + 1) - (double)f;
    }

    static string Dist(double d) => d == 0 ? "0 m" : d >= 1e3 ? $"{d / 1e3:#,0} km" : $"{d:0} m";

    static string M(double m)
    {
        if (double.IsNaN(m)) return "-";
        if (m == 0) return "0";
        if (m < 1e-6) return $"{m * 1e9:0.#} nm";
        if (m < 1e-3) return $"{m * 1e6:0.#} um";
        if (m < 1) return $"{m * 1e3:0.##} mm";
        if (m < 1e3) return $"{m:0.##} m";
        return $"{m / 1e3:0.#} km";
    }

    static string Pct(double share) => double.IsNaN(share) ? "-" : share < 1e-6 ? "<0.0001%" : $"{share * 100:0.####}%";

    void OnGUI()
    {
        if (!ShowText) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { font = Font.CreateDynamicFontFromOSFont("Consolas", 12), fontSize = 12, wordWrap = false };
        string text = Done ? Report : $"Measuring... {fixedSteps * Time.fixedDeltaTime:0.0} / {measureSeconds} s, {rigs.Count} rigs";
        GUILayout.BeginArea(new Rect(10, 10, Screen.width - 20, Screen.height - 20));
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label(text, style);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
