using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The cheap rocks drawn for asteroids that are too far to be real bodies: a few low-poly lumpy meshes (80 flat-shaded triangles each) and ONE
/// material for all of them. Each rock's colour (what it is made of: StandInLook) and visibility travel per instance, as the _StandColour
/// property of a MaterialPropertyBlock (arrays for the instanced batches, a single value for the big stand-ins), so there is no material per field.
/// The material is a copy-free use of a template material asset with GPU instancing on (the streamer's Stand-in Material, shader
/// Stardust/StandInRock): a player build only keeps a shader's instanced variants when a material in the build uses instancing (Graphics
/// settings: Instancing Variants, Strip Unused), so a material made only from Shader.Find draws nothing in a build (the web build showed no stand-ins).
/// </summary>
public sealed class StandInSet
{
    /// <summary>How many rock shapes there are. An asteroid takes one by its shape seed.</summary>
    public const int Variants = 4;

    /// <summary>The per-instance property the shader reads: rgb = the rock's colour (linear), a = how visible (1 solid, less = dithered out).</summary>
    public static readonly int ColourId = Shader.PropertyToID("_StandColour");

    /// <summary>The colour of a rock with nothing known about it (a hand-placed body): dark grey-brown.</summary>
    public static readonly Vector4 NeutralColour = new Vector4(0.1f, 0.09f, 0.08f, 1f);

    readonly Mesh[] meshes = new Mesh[Variants];
    readonly Material template;
    Material rock;
    bool madeRock;
    MaterialPropertyBlock bigBlock;

    /// <summary>Template: a material asset with GPU instancing on (null makes one from the shader, which a player build only draws when something else keeps its variants).</summary>
    public StandInSet(Material template = null)
    {
        for (int v = 0; v < Variants; v++) meshes[v] = MakeRock(v);
        this.template = template;
    }

    public Mesh MeshOf(int variant) => meshes[variant];

    /// <summary>The one material every far rock is drawn with.</summary>
    public Material Rock
    {
        get
        {
            if (rock != null) return rock;
            if (template != null && template.HasProperty(ColourId)) return rock = template;
            Shader shader = Shader.Find("Stardust/StandInRock");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            rock = new Material(shader) { name = "Stand-in rock", hideFlags = HideFlags.DontSave, enableInstancing = true };
            madeRock = true;
            if (template != null) Debug.LogWarning("[Stardust] The streamer's Stand-in Material doesn't use the Stardust/StandInRock shader: far rocks lose their own colours. Run Stardust/Add Asteroid Streaming.");
            return rock;
        }
    }

    /// <summary>A property block that holds one rock's colour, for drawing a single stand-in (the big ones). Reused: set it, draw, set it again.</summary>
    public MaterialPropertyBlock BigBlock => bigBlock ??= new MaterialPropertyBlock();

    public void Dispose()
    {
        foreach (Mesh mesh in meshes) if (mesh != null) Object.Destroy(mesh);
        if (madeRock && rock != null) Object.Destroy(rock);
        if (sphere != null) Object.Destroy(sphere);
        rock = null;
    }


    // ------------------------------------------------------------------ the planet

    Mesh sphere;

    /// <summary>A smooth unit sphere (an icosphere split three times: 1,280 triangles), for planets.</summary>
    public Mesh Sphere => sphere != null ? sphere : sphere = MakeSphere();

    static Mesh MakeSphere()
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var vertices = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < vertices.Count; i++) vertices[i] = vertices[i].normalized;
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int pass = 0; pass < 3; pass++)
        {
            var middles = new Dictionary<long, int>();
            int Middle(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (middles.TryGetValue(key, out int index)) return index;
                index = vertices.Count;
                vertices.Add(((vertices[a] + vertices[b]) * 0.5f).normalized);
                middles[key] = index;
                return index;
            }
            var split = new List<int>(faces.Count * 4);
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = split;
        }
        var mesh = new Mesh { name = "Stand-in planet" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(vertices); // a unit sphere: the vertex is its own normal
        mesh.SetTriangles(faces, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------ the rock

    /// <summary>A unit-ish rock: an icosphere split once, each corner pushed in or out, stretched a little, with flat faces.</summary>
    static Mesh MakeRock(int variant)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var corners = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < corners.Count; i++) corners[i] = corners[i].normalized;
        int[] faces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var middles = new Dictionary<long, int>();
        int Middle(int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (middles.TryGetValue(key, out int index)) return index;
            index = corners.Count;
            corners.Add(((corners[a] + corners[b]) * 0.5f).normalized);
            middles[key] = index;
            return index;
        }
        var split = new List<int>();
        for (int f = 0; f < faces.Length; f += 3)
        {
            int a = faces[f], b = faces[f + 1], c = faces[f + 2];
            int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
            split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }

        // Each corner's own push, from a fixed random stream per variant, so the shape is the same every run.
        var random = new System.Random(7919 * (variant + 1));
        var radius = new float[corners.Count];
        for (int i = 0; i < radius.Length; i++) radius[i] = 0.78f + 0.3f * (float)random.NextDouble();
        Vector3 stretch = new Vector3(1f, 0.72f + 0.28f * (float)random.NextDouble(), 0.8f + 0.2f * (float)random.NextDouble());

        var vertices = new Vector3[split.Count];
        var triangles = new int[split.Count];
        for (int i = 0; i < split.Count; i++)
        {
            vertices[i] = Vector3.Scale(corners[split[i]] * radius[split[i]], stretch);
            triangles[i] = i;
        }
        var mesh = new Mesh { name = "Stand-in rock " + variant };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); // the vertices aren't shared, so each face gets its own normal: flat shading
        mesh.RecalculateBounds();
        return mesh;
    }
}
