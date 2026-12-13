using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The shapes chips are drawn with: a handful of rock chunks, partly heat-melted. Each is a finely split icosahedron shaped two ways: the
/// broken side is cut by a dozen random planes, so it has the flat prismatic facets and sharp edges of fractured rock (flat shaded, they
/// catch the light like cut glass), and the other side has slumped and run smooth, like rock that half melted where a cutter or a blast
/// touched it (smooth shaded). They are made once and shared by every chip; a chip picks one and turns it, so no two look alike.
/// </summary>
public static class ChipMeshes
{
    const int Count = 8;
    static readonly Mesh[] meshes = new Mesh[Count];

    /// <summary>One of the chunk shapes, about a unit across (the size of the cube it replaces), picked with Random.</summary>
    public static Mesh Pick(System.Random random)
    {
        int i = random != null ? random.Next(Count) : UnityEngine.Random.Range(0, Count);
        if (meshes[i] == null) meshes[i] = Make(9173 + i * 7919); // made again if a scene change destroyed it
        return meshes[i];
    }

    static Mesh Make(int seed)
    {
        var rng = new System.Random(seed);
        var points = new List<Vector3>();
        var faces = new List<int>();
        Icosahedron(points, faces);
        Split(points, faces);
        Split(points, faces);
        Split(points, faces); // 1280 triangles: fine enough that few straddle two facets, so the facets read as clean planes

        // The melted side faces a random way, so the shapes differ in more than their cuts.
        Vector3 down = RandomVector(rng).normalized;
        int cutCount = 10 + rng.Next(5);
        var cutNormals = new Vector3[cutCount];
        var cutDistances = new float[cutCount];
        for (int k = 0; k < cutCount; k++)
        {
            cutNormals[k] = RandomVector(rng).normalized;
            cutDistances[k] = 0.42f + (float)rng.NextDouble() * 0.2f;
        }
        Vector3 phase = new Vector3((float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f);

        var melts = new float[points.Count];
        var planeOf = new int[points.Count]; // the cut plane a broken-side point lies on (-1: none)
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 n = points[i].normalized;
            float melt = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Vector3.Dot(n, down) * 2.6f + 0.2f)); // 1 slumped, 0 broken; a narrow band between
            melts[i] = melt;
            // Broken side: the nearest cut plane along this direction (a convex, faceted shard).
            float cut = 0.95f;
            planeOf[i] = -1;
            for (int k = 0; k < cutCount; k++)
            {
                float d = Vector3.Dot(n, cutNormals[k]);
                if (d > 0.01f && cutDistances[k] / d < cut) { cut = cutDistances[k] / d; planeOf[i] = k; }
            }
            // Melted side: rounded, with a soft swell or two where it ran.
            float run = 0.5f + Lump(n * 1.6f + phase) * 0.05f;
            float r = Mathf.Lerp(cut, run, melt);
            // Slumped side: flattened toward the base and rounded, a little wider where it ran.
            Vector3 p = n * r;
            float along = Vector3.Dot(p, down);
            p -= down * (along * 0.38f * melt);
            p += (p - down * Vector3.Dot(p, down)) * (0.12f * melt);
            points[i] = p;
        }

        // Centre it and size it to about a unit across, like the cube it stands in for.
        Bounds b = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 p in points) b.Encapsulate(p);
        float scale = 1f / Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z))) * 1.08f;
        for (int i = 0; i < points.Count; i++) points[i] = (points[i] - b.center) * scale;

        // Smooth normals for the melted side (shared by position), each facet's own plane normal on the broken side.
        var smooth = new Vector3[points.Count];
        for (int i = 0; i < faces.Count; i += 3)
        {
            Vector3 n = Vector3.Cross(points[faces[i + 1]] - points[faces[i]], points[faces[i + 2]] - points[faces[i]]);
            for (int j = 0; j < 3; j++) smooth[faces[i + j]] += n;
        }
        var vertices = new Vector3[faces.Count];
        var normals = new Vector3[faces.Count];
        var triangles = new int[faces.Count];
        for (int i = 0; i < faces.Count; i += 3)
        {
            int fa = faces[i], fb = faces[i + 1], fc = faces[i + 2];
            bool melted = (melts[fa] + melts[fb] + melts[fc]) / 3f > 0.5f;
            // Broken side: a triangle lying wholly on one facet takes that plane's exact normal, so the facet shades as one flat face;
            // one that crosses from a facet to the next is flat shaded by its own slope, a narrow crisp bevel along the edge.
            Vector3 flat = planeOf[fa] >= 0 && planeOf[fa] == planeOf[fb] && planeOf[fa] == planeOf[fc] && Mathf.Max(melts[fa], Mathf.Max(melts[fb], melts[fc])) < 0.02f
                ? cutNormals[planeOf[fa]]
                : Vector3.Cross(points[fb] - points[fa], points[fc] - points[fa]).normalized;
            for (int j = 0; j < 3; j++)
            {
                int v = faces[i + j];
                vertices[i + j] = points[v];
                normals[i + j] = melted ? smooth[v].normalized : flat;
                triangles[i + j] = i + j;
            }
        }
        var mesh = new Mesh { name = "Chip chunk " + seed };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true); // the CPU copy isn't needed again
        return mesh;
    }

    static Vector3 RandomVector(System.Random rng) => new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);

    /// <summary>A lumpy value from -1 to 1 of a position: smooth noise folded, so its ridges are sharp.</summary>
    static float Lump(Vector3 p)
    {
        float a = Mathf.PerlinNoise(p.x + 13.1f, p.y - 7.7f), b = Mathf.PerlinNoise(p.y + 3.3f, p.z + 21.9f), c = Mathf.PerlinNoise(p.z - 9.4f, p.x + 5.2f);
        float v = (a + b + c) / 3f * 2f - 1f;
        return 1f - Mathf.Abs(v) * 2.2f;
    }

    static void Icosahedron(List<Vector3> points, List<int> faces)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        Vector3[] v =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        foreach (Vector3 p in v) points.Add(p.normalized);
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        faces.AddRange(f);
    }

    /// <summary>Splits every triangle in four, with the new points pushed out onto the unit sphere.</summary>
    static void Split(List<Vector3> points, List<int> faces)
    {
        var middles = new Dictionary<long, int>();
        int Middle(int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (middles.TryGetValue(key, out int i)) return i;
            points.Add(((points[a] + points[b]) * 0.5f).normalized);
            middles[key] = points.Count - 1;
            return points.Count - 1;
        }
        var result = new List<int>(faces.Count * 4);
        for (int i = 0; i < faces.Count; i += 3)
        {
            int a = faces[i], b = faces[i + 1], c = faces[i + 2];
            int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
            result.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        faces.Clear();
        faces.AddRange(result);
    }
}
