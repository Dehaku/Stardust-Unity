using UnityEngine;

/// <summary>
/// The Tractor beam as drawn: a soft cone of light from the part, wide enough at its end to wrap the target, with bands running along it towards the ship
/// when the target comes nearer and away when it goes off. Two small meshes made once, placed from transforms every frame (so a floating-origin shift
/// needs nothing), unlit and additive, no shadows, nothing allocated while it runs.
/// </summary>
public sealed class TractorBeamView
{
    const int Sides = 28, Rings = 9, Bands = 5;
    static readonly Color Calm = new Color(0.3f, 0.95f, 1f), Hard = new Color(1f, 0.72f, 0.25f);
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    readonly GameObject root;
    readonly Transform cone;
    readonly Transform[] bands = new Transform[Bands];
    readonly MeshRenderer coneRenderer;
    readonly MeshRenderer[] bandRenderers = new MeshRenderer[Bands];
    readonly Mesh coneMesh, bandMesh;
    readonly Vector3[] vertices = new Vector3[Rings * (Sides + 1)];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    float run, effort, shownNear = -1f, shownFar = -1f;

    public TractorBeamView(Transform ship, Material material)
    {
        root = new GameObject("Tractor beam light");
        root.transform.SetParent(ship, false);
        coneMesh = Tube(Rings, vertices, true);
        coneMesh.MarkDynamic();
        bandMesh = Tube(3, new Vector3[3 * (Sides + 1)], false);
        cone = Piece("Cone", coneMesh, material, out coneRenderer);
        for (int i = 0; i < Bands; i++) bands[i] = Piece("Band", bandMesh, material, out bandRenderers[i]);
        root.SetActive(false);
    }

    Transform Piece(string name, Mesh mesh, Material material, out MeshRenderer renderer)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go.transform;
    }

    /// <summary>An open tube along +Z, 1 long and 1 in radius, fading at both ends.</summary>
    static Mesh Tube(int rings, Vector3[] vertices, bool cone)
    {
        var colors = new Color[vertices.Length];
        var triangles = new int[(rings - 1) * Sides * 6];
        int t = 0;
        for (int r = 0; r < rings; r++)
        {
            float z = r / (float)(rings - 1);
            float alpha = cone ? Mathf.Lerp(0.5f, 0.1f, z) * Mathf.Clamp01((1f - z) * 6f) : 1f - Mathf.Abs(z * 2f - 1f);
            for (int s = 0; s <= Sides; s++)
            {
                float a = s * Mathf.PI * 2f / Sides;
                int v = r * (Sides + 1) + s;
                vertices[v] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), z);
                colors[v] = new Color(1f, 1f, 1f, alpha);
                if (r == rings - 1 || s == Sides) continue;
                triangles[t++] = v; triangles[t++] = v + Sides + 1; triangles[t++] = v + 1;
                triangles[t++] = v + 1; triangles[t++] = v + Sides + 1; triangles[t++] = v + Sides + 2;
            }
        }
        var mesh = new Mesh { name = cone ? "Tractor cone" : "Tractor band", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(2f, 2f, 1.1f));
        return mesh;
    }

    public void Hide()
    {
        if (root == null || !root.activeSelf) return;
        root.SetActive(false);
        effort = 0f;
    }

    /// <summary>Draws it this frame. Closing: how fast the target nears the ship, in m/s.</summary>
    public void Draw(Vector3 from, Vector3 to, float radius, float push, float closing, float scale)
    {
        Vector3 along = to - from;
        float length = along.magnitude;
        if (root == null || length < 0.05f) { Hide(); return; }
        if (!root.activeSelf) root.SetActive(true);
        effort = Mathf.Lerp(effort, push, 1f - Mathf.Exp(-6f * Time.deltaTime));
        // It ends at the target's near side, a little into it, as wide as most of it.
        float reach = Mathf.Max(length * 0.4f, length - radius * 0.55f);
        float near = 0.2f * Mathf.Max(1f, scale), far = Mathf.Max(near, radius * 0.85f);
        Quaternion facing = Quaternion.LookRotation(along, Mathf.Abs(along.normalized.y) < 0.98f ? Vector3.up : Vector3.right);
        float ratio = near / far;
        if (Mathf.Abs(ratio - shownNear) > 0.005f || shownFar < 0f)
        {
            shownNear = ratio; shownFar = far;
            for (int r = 0; r < Rings; r++)
            {
                float z = r / (float)(Rings - 1), w = Mathf.Lerp(ratio, 1f, z);
                for (int s = 0; s <= Sides; s++)
                {
                    float a = s * Mathf.PI * 2f / Sides;
                    vertices[r * (Sides + 1) + s] = new Vector3(Mathf.Cos(a) * w, Mathf.Sin(a) * w, z);
                }
            }
            coneMesh.SetVertices(vertices);
        }
        cone.SetPositionAndRotation(from, facing);
        cone.localScale = new Vector3(far, far, reach);
        Color color = Color.Lerp(Calm, Hard, Mathf.Clamp01(effort * 1.2f - 0.2f));
        Paint(coneRenderer, color, 0.3f + 0.25f * effort);

        // The bands: slowly outward while it only holds.
        float speed = Mathf.Abs(closing) > 0.02f ? -Mathf.Sign(closing) * Mathf.Lerp(0.12f, 0.6f, Mathf.Clamp01(Mathf.Abs(closing) / 8f)) : 0.05f;
        run = Mathf.Repeat(run + speed * Time.deltaTime, 1f);
        for (int i = 0; i < Bands; i++)
        {
            float z = Mathf.Repeat(run + i / (float)Bands, 1f), w = Mathf.Lerp(near, far, z);
            bands[i].SetPositionAndRotation(from + along / length * (z * reach), facing);
            bands[i].localScale = new Vector3(w, w, Mathf.Clamp(w * 0.5f, 0.15f, reach * 0.12f));
            Paint(bandRenderers[i], color, (0.18f + 0.35f * effort) * Mathf.Clamp01(z * 8f) * Mathf.Clamp01((1f - z) * 5f));
        }
    }

    void Paint(MeshRenderer renderer, Color color, float alpha)
    {
        color.a = alpha;
        block.SetColor(BaseColor, color);
        renderer.SetPropertyBlock(block);
    }

    public void Destroy()
    {
        if (root != null) Object.Destroy(root);
        Object.Destroy(coneMesh);
        Object.Destroy(bandMesh);
    }
}
