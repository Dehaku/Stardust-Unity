using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One cut plane as drawn on a body: a faint translucent disc clipped to the body's size, the outline where the plane meets the body (the scar:
/// bright where the beam has burned, dim where it still has to), and a small translucent pin at the cut's starting point. The objects are made
/// once and only moved and tinted after that. Show places everything from body-space numbers each time it is called (once a frame, in
/// LateUpdate after the camera), so a spinning, drifting body or a floating-origin shift needs nothing more (CLAUDE.md, Floating origin).
///
/// The disc and the scar are additive and depth-tested: the part of the plane inside the rock is hidden by the rock, so what shows is the rim
/// of the disc round the body and the scar along the surface, which reads as a slice through the body.
/// </summary>
public sealed class LaserPlaneView
{
    const int DiscSegments = 48;
    /// <summary>The most outline cubes a view draws (a very big body's outline is thinned to this).</summary>
    const int MaxOutline = 1400;

    static Mesh discMesh;

    readonly GameObject root;
    readonly Transform discTransform, pinTransform;
    readonly Mesh burnedMesh, restMesh;
    readonly Material discMaterial, pinMaterial, burnedMaterial, restMaterial;
    readonly List<float> burnedPoints = new List<float>(), restPoints = new List<float>();
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<int> indices = new List<int>();

    LaserSection builtFor;
    float builtRadius = -1f;
    bool shown;

    /// <summary>The colours a view is drawn in.</summary>
    public struct Look
    {
        public Color Disc, Burned, Rest, Pin;
    }

    public LaserPlaneView(string name, Material glow, Transform parent)
    {
        EnsureMeshes();
        root = new GameObject(name);
        root.transform.SetParent(parent, false);
        discTransform = Child("Plane", root.transform, discMesh, glow, out discMaterial);
        pinTransform = Child("Pin", root.transform, SphereMesh(), glow, out pinMaterial);
        burnedMesh = new Mesh { name = name + " burned" };
        restMesh = new Mesh { name = name + " rest" };
        burnedMesh.MarkDynamic();
        restMesh.MarkDynamic();
        Child("Scar", root.transform, burnedMesh, glow, out burnedMaterial);
        Child("Outline", root.transform, restMesh, glow, out restMaterial);
        root.SetActive(false);
    }

    static Transform Child(string name, Transform parent, Mesh mesh, Material material, out Material instance)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        instance = material != null ? new Material(material) : null;
        renderer.sharedMaterial = instance;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        return go.transform;
    }

    static Mesh sphere;
    static Mesh SphereMesh()
    {
        if (sphere != null) return sphere;
        GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere = primitive.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(primitive);
        return sphere;
    }

    static void EnsureMeshes()
    {
        if (discMesh == null)
        {
            // A unit disc in the XY plane: a fan.
            var verts = new Vector3[DiscSegments + 1];
            var tris = new int[DiscSegments * 3];
            for (int i = 0; i < DiscSegments; i++)
            {
                float a = i * Mathf.PI * 2f / DiscSegments;
                verts[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                tris[i * 3] = 0; tris[i * 3 + 1] = 1 + i; tris[i * 3 + 2] = 1 + (i + 1) % DiscSegments;
            }
            discMesh = new Mesh { name = "Laser plane disc", vertices = verts, triangles = tris };
            discMesh.RecalculateBounds();
        }
    }

    /// <summary>Hides the view.</summary>
    public void Hide()
    {
        if (!shown) return;
        shown = false;
        root.SetActive(false);
    }

    public bool Shown => shown;

    /// <summary>
    /// Draws the plane. Point and Normal are the plane in the body's space; Section is its cross-section (null: no outline, and the disc is
    /// the body's chunk box); BurnedArea is how much of it is burned (square body units; 0 for a preview, which draws only the dim outline);
    /// PinSize is the pin's radius in metres (0: no pin).
    /// </summary>
    public void Show(Transform body, Vector3 point, Vector3 normal, LaserSection section, float burnedArea, float pinSize, in Look look, float boundsRadius)
    {
        if (!shown) { shown = true; root.SetActive(true); }
        LaserSampler.Basis(normal, out _, out Vector3 v);
        // Plane space: x along U, y along V, z along the normal, in the body's units (so the body's scale carries over).
        Quaternion toBody = Quaternion.LookRotation(normal.normalized, v);
        root.transform.SetPositionAndRotation(body.TransformPoint(point), body.rotation * toBody);
        root.transform.localScale = body.lossyScale;

        float discRadius = boundsRadius;
        float cx = 0f, cy = 0f;
        if (section != null && section.RockCells > 0)
        {
            discRadius = section.Extent(out cx, out cy) * 1.12f + section.Cell;
            float radius = burnedArea > 0f ? section.RadiusForArea(burnedArea) : 0f;
            RebuildOutline(section, radius);
        }
        else ClearOutline();

        discTransform.localPosition = new Vector3(cx, cy, 0f);
        discTransform.localScale = new Vector3(discRadius, discRadius, 1f);
        SetColor(discMaterial, look.Disc);
        SetColor(burnedMaterial, look.Burned);
        SetColor(restMaterial, look.Rest);

        pinTransform.gameObject.SetActive(pinSize > 0f);
        if (pinSize > 0f)
        {
            float local = pinSize / Mathf.Max(1e-4f, body.lossyScale.x);
            pinTransform.localScale = Vector3.one * (2f * local);
            SetColor(pinMaterial, look.Pin);
        }
    }

    static void SetColor(Material material, Color color)
    {
        if (material == null) return;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
    }

    void ClearOutline()
    {
        if (builtFor == null && builtRadius < 0f) return;
        builtFor = null;
        builtRadius = -1f;
        burnedMesh.Clear();
        restMesh.Clear();
    }

    /// <summary>Rebuilds the scar and the outline when the section or the burned radius has changed enough to see.</summary>
    void RebuildOutline(LaserSection section, float radius)
    {
        if (section == builtFor && Mathf.Abs(radius - builtRadius) < section.Cell * 0.2f) return;
        builtFor = section;
        builtRadius = radius;
        burnedPoints.Clear();
        restPoints.Clear();
        int count = section.Outline(radius, burnedPoints, restPoints, int.MaxValue);
        // A very big outline is thinned: every n-th point, with bigger cubes to keep it joined up.
        int stride = Mathf.Max(1, Mathf.CeilToInt(count / (float)MaxOutline));
        float size = section.Cell * Mathf.Sqrt(stride) * 0.9f;
        Fill(burnedMesh, burnedPoints, stride, size);
        Fill(restMesh, restPoints, stride, size * 0.7f);
    }

    void Fill(Mesh mesh, List<float> points, int stride, float size)
    {
        vertices.Clear();
        indices.Clear();
        float h = size * 0.5f;
        for (int p = 0; p < points.Count / 2; p += stride)
        {
            float x = points[p * 2], y = points[p * 2 + 1];
            int b = vertices.Count;
            for (int c = 0; c < 8; c++) vertices.Add(new Vector3(x + ((c & 1) == 0 ? -h : h), y + ((c & 2) == 0 ? -h : h), (c & 4) == 0 ? -h : h));
            AddCube(b);
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateBounds();
    }

    static readonly int[] cubeTriangles =
    {
        0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,   0, 1, 4, 1, 5, 4,   2, 6, 3, 3, 6, 7,   0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,
    };

    void AddCube(int first)
    {
        for (int i = 0; i < cubeTriangles.Length; i++) indices.Add(first + cubeTriangles[i]);
    }

    /// <summary>Destroys what the view made.</summary>
    public void Destroy()
    {
        if (root != null) Object.Destroy(root);
        if (burnedMesh != null) Object.Destroy(burnedMesh);
        if (restMesh != null) Object.Destroy(restMesh);
        foreach (Material m in new[] { discMaterial, pinMaterial, burnedMaterial, restMaterial }) if (m != null) Object.Destroy(m);
    }
}

