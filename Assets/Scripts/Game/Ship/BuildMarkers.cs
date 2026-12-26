using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The build mode's markers, after Kerbal Space Program's editor: a half-transparent yellow/black checkered ball at the ship's centre of
/// mass, and for forward thrust a purple ball at the centre of thrust with a purple arrow pushing the way the ship goes and a faint purple
/// line along the thrust. If the line misses the centre of mass the thrust turns the ship, and "Thrust off-centre" says by how much (green
/// when it passes through). Both are drawn over the hull. Everything is placed from the ship's own frame each frame and drawn with
/// Graphics.RenderMesh, so nothing is kept in world space and a floating-origin shift changes nothing. They are for the ship being built on, which
/// may be one docked to this ship. Added by ShipBuildMode.
/// </summary>
[DefaultExecutionOrder(150)] // after ShipBuildMode and the camera, so the readout follows this frame's view
public class BuildMarkers : MonoBehaviour
{
    const string ResourceName = "Markers/BuildMarker", ShaderName = "Stardust/BuildMarker";
    static readonly int ColorId = Shader.PropertyToID("_Color"), Color2Id = Shader.PropertyToID("_Color2"), CheckerId = Shader.PropertyToID("_Checker");

    static readonly Color Yellow = new Color(1f, 0.85f, 0f, 0.5f), Black = new Color(0.05f, 0.05f, 0.05f, 0.5f);
    static readonly Color Purple = new Color(0.65f, 0.2f, 1f, 0.55f), PurpleLine = new Color(0.65f, 0.2f, 1f, 0.22f);

    /// <summary>Within this many metres the thrust is counted as straight through the centre of mass (green).</summary>
    const float CentredWithin = 0.05f;

    /// <summary>The ship being built on.</summary>
    ShipAssembly assembly;
    /// <summary>The ship the thrust was worked out for (Refresh).</summary>
    Transform thrustOn;
    ShipBuildMode build;
    ShipStats seenStats;

    Material comMaterial, thrustMaterial, lineMaterial;
    static Mesh sphere, cylinder, cone;

    bool hasThrust;
    ThrustCentre thrust;
    float offset;
    readonly List<Vec3> positions = new List<Vec3>(), forces = new List<Vec3>();
    TMPro.TMP_Text label;
    Camera cam;
    string shownText;
    bool shownCentred;

    void Awake()
    {
        build = GetComponent<ShipBuildMode>();
    }

    void OnDestroy()
    {
        if (comMaterial != null) Destroy(comMaterial);
        if (thrustMaterial != null) Destroy(thrustMaterial);
        if (lineMaterial != null) Destroy(lineMaterial);
    }

    void LateUpdate()
    {
        UpdateLabel();
        if (build == null || !build.Active) return;
        assembly = build.EditedAssembly;
        if (assembly == null) return;
        ShipStats stats = assembly.Stats;
        if (stats == null || stats.PartCount == 0) return;
        if (!EnsureResources()) return;
        if (stats != seenStats) { seenStats = stats; thrustOn = assembly.transform; Refresh(stats); } // the parts changed (a new ShipStats each time)

        float span = Mathf.Max(1f, Mathf.Max(stats.BoundsSize.X, Mathf.Max(stats.BoundsSize.Y, stats.BoundsSize.Z)));
        float ball = Mathf.Clamp(span * 0.12f, 0.6f, 1.2f);
        Transform t = assembly.transform;

        Vector3 com = t.TransformPoint(stats.Com.ToVector3());
        Draw(comMaterial, sphere, Matrix4x4.TRS(com, t.rotation, Vector3.one * ball));

        if (!hasThrust) return;
        Vector3 at = t.TransformPoint(thrust.Centre.ToVector3());
        Vector3 dir = t.TransformDirection(thrust.Direction.ToVector3());
        Quaternion look = Quaternion.LookRotation(dir, Mathf.Abs(Vector3.Dot(dir, t.up)) > 0.95f ? t.right : t.up);

        float lineLength = span * 1.6f + 2f;
        Draw(lineMaterial, cylinder, Matrix4x4.TRS(at - dir * (lineLength * 0.5f), look, new Vector3(0.05f, 0.05f, lineLength)));
        Draw(thrustMaterial, sphere, Matrix4x4.TRS(at, look, Vector3.one * (ball * 0.8f)));
        float arrow = Mathf.Clamp(span * 0.5f, 2f, 8f), head = Mathf.Min(arrow * 0.35f, 1.5f), shaft = arrow - head, width = ball * 0.3f;
        Draw(thrustMaterial, cylinder, Matrix4x4.TRS(at, look, new Vector3(width, width, shaft)));
        Draw(thrustMaterial, cone, Matrix4x4.TRS(at + dir * shaft, look, new Vector3(width * 2.4f, width * 2.4f, head)));
    }

    /// <summary>The forward thrusters' forces and the centre of thrust, found again after the parts change.</summary>
    void Refresh(ShipStats stats)
    {
        positions.Clear(); forces.Clear();
        int forward = ShipDirs.Index(new Int3(0, 0, 1));
        IReadOnlyList<ThrusterSpec> thrusters = stats.Thrusters;
        for (int i = 0; i < thrusters.Count; i++)
        {
            ThrusterSpec s = thrusters[i];
            if (s.DirIndex != forward || !s.Active || s.MaxForce <= 0f) continue; // a blocked nozzle gives no thrust
            positions.Add(s.Position);
            forces.Add(new Vec3(s.Direction) * s.MaxForce);
        }
        hasThrust = ThrustCentre.TryCompute(positions, forces, out thrust);
        offset = hasThrust ? thrust.OffsetFrom(stats.Com) : 0f;
    }

    void Draw(Material material, Mesh mesh, Matrix4x4 matrix)
    {
        var parameters = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, mesh, 0, matrix);
    }

    /// <summary>Puts the "Thrust off-centre" label on the screen over the thrust marker (a screen-space TMP label, shown only while the markers are).</summary>
    void UpdateLabel()
    {
        bool show = build != null && build.Active && hasThrust && thrustOn != null;
        if (show)
        {
            if (cam == null) cam = Camera.main;
            show = cam != null;
        }
        Vector3 screen = Vector3.zero;
        if (show)
        {
            Vector3 world = thrustOn.TransformPoint(thrust.Centre.ToVector3() + thrust.Direction.ToVector3() * 1.5f);
            screen = cam.WorldToScreenPoint(world);
            show = screen.z > 0f;
        }
        if (!show)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null) MakeLabel();
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        bool centred = offset <= CentredWithin;
        string text = centred ? "Thrust centred" : $"Thrust off-centre: {offset:0.0} m";
        if (text != shownText) { shownText = text; label.text = text; }
        if (centred != shownCentred || label.color == default) { shownCentred = centred; label.color = centred ? new Color(0.35f, 1f, 0.45f) : new Color(1f, 0.75f, 0.3f); }
        label.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y);
    }

    void MakeLabel()
    {
        var go = new GameObject("Build markers label", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        label = Ui.Label(go.transform, "", 20f, Color.white, UiWeight.Bold, TMPro.TextAlignmentOptions.Center);
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero; // lower left: the anchored position is the screen pixel
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(300f, 30f);
        label.gameObject.AddComponent<UnityEngine.UI.Shadow>().effectDistance = new Vector2(1f, -1f);
        shownText = null;
    }

    // ------------------------------------------------------------------ resources

    bool EnsureResources()
    {
        if (comMaterial != null) return true;
        Material baseMaterial = Resources.Load<Material>(ResourceName);
        if (baseMaterial == null)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return false;
            baseMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
        }
        comMaterial = Instance(baseMaterial, Yellow, Black, 1f);
        thrustMaterial = Instance(baseMaterial, Purple, Purple, 0f);
        lineMaterial = Instance(baseMaterial, PurpleLine, PurpleLine, 0f);
        if (sphere == null) sphere = MakeSphere(32, 16);
        if (cylinder == null) cylinder = MakeCylinder(16);
        if (cone == null) cone = MakeCone(16);
        return true;
    }

    static Material Instance(Material source, Color a, Color b, float checker)
    {
        var m = new Material(source) { hideFlags = HideFlags.DontSave };
        m.SetColor(ColorId, a); m.SetColor(Color2Id, b); m.SetFloat(CheckerId, checker);
        return m;
    }

    /// <summary>A sphere of radius 0.5 (so a vertex's direction is its position, which the checker uses).</summary>
    static Mesh MakeSphere(int segments, int rings)
    {
        var vertices = new Vector3[(segments + 1) * (rings + 1)];
        var triangles = new int[segments * rings * 6];
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * r / rings;
            for (int s = 0; s <= segments; s++)
            {
                float theta = 2f * Mathf.PI * s / segments;
                vertices[r * (segments + 1) + s] = 0.5f * new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            }
        }
        int t = 0;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * (segments + 1) + s, b = a + segments + 1;
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b;
                triangles[t++] = a + 1; triangles[t++] = b + 1; triangles[t++] = b;
            }
        return Build("BuildMarkerSphere", vertices, triangles);
    }

    /// <summary>A cylinder of radius 0.5 along +Z from 0 to 1 (capped).</summary>
    static Mesh MakeCylinder(int segments)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int s = 0; s < segments; s++)
        {
            float a = 2f * Mathf.PI * s / segments;
            Vector3 p = new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, 0f);
            vertices.Add(p); vertices.Add(p + Vector3.forward);
        }
        int bottom = vertices.Count; vertices.Add(Vector3.zero);
        int top = vertices.Count; vertices.Add(Vector3.forward);
        for (int s = 0; s < segments; s++)
        {
            int n = (s + 1) % segments, a0 = s * 2, a1 = s * 2 + 1, b0 = n * 2, b1 = n * 2 + 1;
            triangles.Add(a0); triangles.Add(a1); triangles.Add(b0);
            triangles.Add(a1); triangles.Add(b1); triangles.Add(b0);
            triangles.Add(bottom); triangles.Add(b0); triangles.Add(a0);
            triangles.Add(top); triangles.Add(a1); triangles.Add(b1);
        }
        return Build("BuildMarkerCylinder", vertices.ToArray(), triangles.ToArray());
    }

    /// <summary>A cone along +Z: radius 0.5 at 0, a point at 1.</summary>
    static Mesh MakeCone(int segments)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int s = 0; s < segments; s++)
        {
            float a = 2f * Mathf.PI * s / segments;
            vertices.Add(new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, 0f));
        }
        int apex = vertices.Count; vertices.Add(Vector3.forward);
        int centre = vertices.Count; vertices.Add(Vector3.zero);
        for (int s = 0; s < segments; s++)
        {
            int n = (s + 1) % segments;
            triangles.Add(s); triangles.Add(apex); triangles.Add(n);
            triangles.Add(centre); triangles.Add(n); triangles.Add(s);
        }
        return Build("BuildMarkerCone", vertices.ToArray(), triangles.ToArray());
    }

    static Mesh Build(string name, Vector3[] vertices, int[] triangles)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }
}
