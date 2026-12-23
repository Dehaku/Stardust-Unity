using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How the engine site looks: very simple shapes for now (the user, 2026-12-22; better models later). Each section has a place on the deck and grows out of
/// it as it is built. The ground grinder is a round hole ringed with rows of teeth, like a dune worm's mouth.
/// </summary>
public sealed partial class EngineSite
{
    const float DeckRadius = 70f;
    /// <summary>Where the grinder's mouth is, in the site's own frame, and how wide it opens.</summary>
    public static readonly Vector3 MouthAt = new Vector3(0f, 4f, 118f);
    const float MouthRadius = 34f;

    readonly Transform[] sectionRoots = new Transform[EngineRules.Sections.Count];
    readonly float[] shownAt = new float[EngineRules.Sections.Count];
    readonly List<Transform> toothRings = new List<Transform>();
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    float nextModel;
    /// <summary>How hard the grinder's teeth are working, 0 to 1 (they turn faster).</summary>
    float chewing;

    Material steel, dark, pale, glass, orange, gold, pink, tooth;

    Material Paint(Color color, float metallic, float smooth)
    {
        var m = new Material(RuntimeMaterials.Lit) { hideFlags = HideFlags.DontSave };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        materials.Add(m);
        return m;
    }

    void BuildModel(float planetRadius)
    {
        steel = Paint(new Color(0.42f, 0.45f, 0.5f), 0.6f, 0.45f);
        dark = Paint(new Color(0.09f, 0.1f, 0.12f), 0.4f, 0.3f);
        pale = Paint(new Color(0.78f, 0.76f, 0.7f), 0.1f, 0.3f);
        glass = Paint(new Color(0.35f, 0.6f, 0.75f), 0.3f, 0.9f);
        orange = Paint(new Color(0.9f, 0.45f, 0.12f), 0.3f, 0.45f);
        gold = Paint(new Color(0.95f, 0.72f, 0.25f), 0.9f, 0.65f);
        pink = Paint(new Color(0.96f, 0.6f, 0.88f), 0.3f, 0.7f);
        tooth = Paint(new Color(0.88f, 0.84f, 0.72f), 0.1f, 0.4f);

        // The deck, and the pillar down into the planet (no collider under the deck: nothing of the site ever touches the planet).
        Transform deck = Shape(PrimitiveType.Cylinder, transform, new Vector3(0f, -3f, 0f), new Vector3(DeckRadius * 2f, 3f, DeckRadius * 2f), pale, true);
        deck.name = "Deck";
        Shape(PrimitiveType.Cylinder, transform, new Vector3(0f, -6.4f, 0f), new Vector3(DeckRadius * 2.06f, 0.6f, DeckRadius * 2.06f), orange);
        float deep = Mathf.Min(planetRadius * 0.4f, 160f);
        Shape(PrimitiveType.Cylinder, transform, new Vector3(0f, -6f - deep * 0.5f, 0f), new Vector3(46f, deep * 0.5f, 46f), steel);

        // Every section's place: round the deck in build order, the grinder on its own arm off the edge.
        for (int i = 0; i < sectionRoots.Length; i++)
        {
            var section = (EngineSection)i;
            var root = new GameObject(EngineRules.Sections[i].Name).transform;
            root.SetParent(transform, false);
            sectionRoots[i] = root;
            shownAt[i] = -1f;
            if (section == EngineSection.GroundGrinder) root.localPosition = MouthAt;
            else
            {
                int slot = i > (int)EngineSection.GroundGrinder ? i - 1 : i;
                float angle = (slot + 1) * (360f / sectionRoots.Length);
                root.localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 50f);
                root.localRotation = Quaternion.Euler(0f, angle, 0f);
            }
            BuildSection(section, root);
            root.gameObject.SetActive(false);
        }
        UpdateModel(0f);
    }

    void BuildSection(EngineSection section, Transform t)
    {
        switch (section)
        {
            case EngineSection.SurveyCamp:
                Shape(PrimitiveType.Cube, t, new Vector3(-6f, 2f, 0f), new Vector3(8f, 4f, 6f), orange, true);
                Shape(PrimitiveType.Cube, t, new Vector3(4f, 1.5f, 3f), new Vector3(6f, 3f, 5f), pale, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(4f, 7f, -4f), new Vector3(0.6f, 7f, 0.6f), steel);
                break;
            case EngineSection.Observatory:
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 3f, 0f), new Vector3(14f, 3f, 14f), pale, true);
                Shape(PrimitiveType.Sphere, t, new Vector3(0f, 6f, 0f), new Vector3(14f, 14f, 14f), glass, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 13f, 4f), new Vector3(3f, 5f, 3f), dark).localRotation = Quaternion.Euler(35f, 0f, 0f);
                break;
            case EngineSection.Vault:
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 6f, 0f), new Vector3(22f, 6f, 22f), steel, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 12.4f, 0f), new Vector3(16f, 0.6f, 16f), gold);
                break;
            case EngineSection.GroundGrinder: BuildGrinder(t); break;
            case EngineSection.Refinery:
                for (int i = 0; i < 3; i++) Shape(PrimitiveType.Cylinder, t, new Vector3(-7f + i * 7f, 7f, 0f), new Vector3(6f, 7f, 6f), i == 1 ? orange : steel, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 14f, 0f), new Vector3(1.2f, 8f, 1.2f), dark).localRotation = Quaternion.Euler(0f, 0f, 90f);
                break;
            case EngineSection.VaultFactories:
                for (int i = 0; i < 3; i++) Shape(PrimitiveType.Cube, t, new Vector3(-8f + i * 8f, 3.5f, 0f), new Vector3(7f, 7f, 14f), i == 1 ? pale : steel, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(8f, 10f, -4f), new Vector3(2f, 4f, 2f), dark);
                break;
            case EngineSection.HomeShipyard:
                foreach (float x in new[] { -10f, 10f }) foreach (float z in new[] { -7f, 7f }) Shape(PrimitiveType.Cube, t, new Vector3(x, 10f, z), new Vector3(1.6f, 20f, 1.6f), orange);
                foreach (float z in new[] { -7f, 7f }) Shape(PrimitiveType.Cube, t, new Vector3(0f, 20f, z), new Vector3(22f, 1.6f, 1.6f), orange);
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 0.6f, 0f), new Vector3(18f, 1.2f, 14f), dark, true);
                break;
            case EngineSection.TractorArray:
                for (int i = 0; i < 3; i++)
                {
                    Transform dish = Shape(PrimitiveType.Sphere, t, new Vector3(-9f + i * 9f, 9f, 0f), new Vector3(8f, 2f, 8f), glass);
                    dish.localRotation = Quaternion.Euler(25f, 0f, (i - 1) * -20f);
                    dishes.Add(dish);
                    Shape(PrimitiveType.Cylinder, t, new Vector3(-9f + i * 9f, 4.5f, 0f), new Vector3(1.4f, 4.5f, 1.4f), steel);
                }
                break;
            case EngineSection.MooviumThruster:
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 5f, 0f), new Vector3(12f, 5f, 12f), steel, true);
                Shape(PrimitiveType.Sphere, t, new Vector3(0f, 10f, 0f), new Vector3(10f, 6f, 10f), pink);
                break;
            case EngineSection.MooviumOmniThruster:
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 8f, 0f), new Vector3(8f, 8f, 8f), steel, true);
                foreach (Vector3 d in new[] { Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back }) Shape(PrimitiveType.Sphere, t, new Vector3(0f, 8f, 0f) + d * 4f, Vector3.one * 4f, pink);
                break;
            case EngineSection.PlanetLaser:
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 3f, 0f), new Vector3(18f, 3f, 18f), steel, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 22f, 0f), new Vector3(6f, 18f, 6f), dark, true);
                for (int i = 0; i < 4; i++) Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 12f + i * 8f, 0f), new Vector3(9f, 0.8f, 9f), gold);
                break;
            case EngineSection.Dicing:
                foreach (float x in new[] { -4f, 4f }) foreach (float z in new[] { -4f, 4f }) Shape(PrimitiveType.Cylinder, t, new Vector3(x, 9f, z), new Vector3(2f, 9f, 2f), gold);
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 1.5f, 0f), new Vector3(14f, 3f, 14f), dark, true);
                break;
        }
    }

    /// <summary>The ground grinder: a wide ring at the top of a dark throat, with three rows of teeth leaning in, each row a ring that turns.</summary>
    void BuildGrinder(Transform t)
    {
        const int sides = 40;
        float r = MouthRadius;
        // The lip and the throat: a profile turned round the up axis, thick enough to be seen from both sides.
        Solid(t, "Lip", Lathe(new[] { new Vector2(r, 2f), new Vector2(r + 5f, 3f), new Vector2(r + 10f, -1f), new Vector2(r + 8f, -8f), new Vector2(r * 0.4f, -46f), new Vector2(r * 0.32f, -44f), new Vector2(r - 2f, -5f), new Vector2(r, 2f) }, sides), orange);
        Solid(t, "Throat", Lathe(new[] { new Vector2(0.01f, -40f), new Vector2(r * 0.42f, -40f), new Vector2(r * 0.42f, -42f), new Vector2(0.01f, -42f) }, sides), dark);
        float[] down = { -2f, -12f, -23f };
        for (int row = 0; row < down.Length; row++)
        {
            float at = Mathf.Lerp(r - 1f, r * 0.45f, (-down[row] - 2f) / 34f);
            int count = 22 - row * 5;
            float length = 13f - row * 2.5f, wide = 3.2f - row * 0.5f;
            var cones = new CombineInstance[count];
            Mesh cone = Lathe(new[] { new Vector2(wide, 0f), new Vector2(0.01f, length), new Vector2(0.01f, 0f), new Vector2(wide, 0f) }, 8);
            for (int i = 0; i < count; i++)
            {
                Quaternion round = Quaternion.Euler(0f, i * 360f / count, 0f);
                // Rooted in the wall, pointing in and a little down.
                cones[i] = new CombineInstance { mesh = cone, transform = Matrix4x4.TRS(round * new Vector3(0f, 0f, at), round * Quaternion.Euler(-105f, 0f, 0f), Vector3.one) };
            }
            var teeth = new Mesh { name = "Teeth", hideFlags = HideFlags.DontSave };
            teeth.CombineMeshes(cones, true, true);
            meshes.Add(teeth);
            Transform ring = Solid(t, "Teeth " + (row + 1), teeth, tooth);
            ring.localPosition = new Vector3(0f, down[row], 0f);
            toothRings.Add(ring);
        }
        // The arm back to the deck.
        Shape(PrimitiveType.Cube, t, new Vector3(0f, -8f, -(MouthRadius + 12f)), new Vector3(24f, 5f, 26f), steel);
    }

    Transform Shape(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Material material, bool solid = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = material;
        // Only what stands on the deck stops a ship; a convex hull of the shape (a cylinder primitive's own collider is a capsule).
        if (solid) { var c = go.AddComponent<MeshCollider>(); c.convex = true; c.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; }
        return go.transform;
    }

    Transform Solid(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go.transform;
    }

    /// <summary>A closed profile (radius, height) turned round the up axis, with flat shaded sides.</summary>
    Mesh Lathe(Vector2[] profile, int sides)
    {
        // The faces look outward when the profile runs counter-clockwise (radius to the right, height up): turn one that doesn't.
        float area = 0f;
        for (int i = 0; i + 1 < profile.Length; i++) area += profile[i].x * profile[i + 1].y - profile[i + 1].x * profile[i].y;
        if (area < 0f) { profile = (Vector2[])profile.Clone(); System.Array.Reverse(profile); }
        int n = (profile.Length - 1) * sides;
        var vertices = new Vector3[n * 4];
        var triangles = new int[n * 6];
        int v = 0, k = 0;
        for (int p = 0; p + 1 < profile.Length; p++)
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides, b = (s + 1) * Mathf.PI * 2f / sides;
                Vector2 p0 = profile[p], p1 = profile[p + 1];
                vertices[v] = new Vector3(Mathf.Sin(a) * p0.x, p0.y, Mathf.Cos(a) * p0.x);
                vertices[v + 1] = new Vector3(Mathf.Sin(b) * p0.x, p0.y, Mathf.Cos(b) * p0.x);
                vertices[v + 2] = new Vector3(Mathf.Sin(b) * p1.x, p1.y, Mathf.Cos(b) * p1.x);
                vertices[v + 3] = new Vector3(Mathf.Sin(a) * p1.x, p1.y, Mathf.Cos(a) * p1.x);
                triangles[k++] = v; triangles[k++] = v + 1; triangles[k++] = v + 2;
                triangles[k++] = v; triangles[k++] = v + 2; triangles[k++] = v + 3;
                v += 4;
            }
        var mesh = new Mesh { name = "Site part", hideFlags = HideFlags.DontSave, vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        meshes.Add(mesh);
        return mesh;
    }

    /// <summary>Grows the sections to what has been given, and turns the grinder's teeth.</summary>
    void UpdateModel(float dt)
    {
        if (toothRings.Count > 0 && EngineRunner.Has(EngineSection.GroundGrinder))
        {
            chewing = Mathf.MoveTowards(chewing, 0f, dt * 0.25f);
            float speed = 4f + 90f * chewing;
            for (int i = 0; i < toothRings.Count; i++) toothRings[i].Rotate(0f, (i % 2 == 0 ? speed : -speed) * dt, 0f, Space.Self);
        }
        if (Time.unscaledTime < nextModel) return;
        nextModel = Time.unscaledTime + 0.5f;
        EngineProject p = EngineRunner.Project;
        if (p == null) return;
        for (int i = 0; i < sectionRoots.Length; i++)
        {
            float progress = (float)p.Progress((EngineSection)i);
            if (Mathf.Approximately(progress, shownAt[i])) continue;
            shownAt[i] = progress;
            sectionRoots[i].gameObject.SetActive(progress > 0f);
            sectionRoots[i].localScale = new Vector3(1f, Mathf.Lerp(0.08f, 1f, progress), 1f);
        }
    }

    void OnDestroy()
    {
        foreach (Meal m in meals) BodyCopy.Destroy(m.Look);
        foreach (Material m in materials) Destroy(m);
        foreach (Mesh m in meshes) Destroy(m);
    }
}
