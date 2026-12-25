using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How the engine site looks. The ground grinder's hole is the middle of the deck, ringed on the inside with steel grinding wheels like the ship's shredder, and
/// later the thruster's hole; the other sections stand in a ring round it and grow out of the deck as they are built. Each has two looks, switched by
/// PartLooks: its open-works industrial model (EngineSiteModels) and the first, very simple shapes, made here, whose colliders serve both.
/// Sizes and shapes are SiteLayout's; what is shown from far away is in EngineSite.Far.cs.
/// </summary>
public sealed partial class EngineSite
{
    /// <summary>Where the grinder's mouth is, in the site's own frame (the middle of the deck), and how wide it opens.</summary>
    public static readonly Vector3 MouthAt = Vector3.zero;
    const float MouthRadius = SiteLayout.MouthRadius;
    /// <summary>Degrees a second the wheels turn, waiting and at full work.</summary>
    const float IdleSpin = 9f, FullSpin = 160f;

    sealed class Wheel { public Transform At; public Vector3 Out; public Quaternion Turn; public float Centre, Hide, Y; }

    readonly Transform[] sectionRoots = new Transform[EngineRules.Sections.Count];
    /// <summary>How tall each section is shown, as a share of its full height; how fast that is changing; and what it is moving to.</summary>
    readonly float[] shown = new float[EngineRules.Sections.Count], speed = new float[EngineRules.Sections.Count], target = new float[EngineRules.Sections.Count];
    readonly List<Wheel> wheels = new List<Wheel>();
    readonly Transform[] cover = new Transform[2];
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    /// <summary>Everything that is hidden while the far model stands in for it.</summary>
    readonly List<Renderer> nearLook = new List<Renderer>();
    /// <summary>The two looks of the sections that have a model: one of them is drawn, by PartLooks. A section without one keeps its simple shapes in nearLook.</summary>
    readonly List<Renderer> originalLook = new List<Renderer>(), modelLook = new List<Renderer>();
    EngineProject shownOf;
    bool growing;
    float nextModel, spin, spinSpeed = IdleSpin;
    /// <summary>How hard the grinder is working, 0 to 1 (its wheels turn faster).</summary>
    float chewing;

    Material steel, dark, pale, glass, orange, gold, pink, yellow, wheelSteel, wheelEdge;
    /// <summary>What the crumbs over the working grinder are made of: rock.</summary>
    Material tooth;

    Material Paint(Color color, float metallic, float smooth)
    {
        var m = new Material(RuntimeMaterials.Lit) { hideFlags = HideFlags.DontSave };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        materials.Add(m);
        return m;
    }

    /// <summary>Paint with the worn metal's picture and bumps on it. The ship parts' materials use the same shader variant, so it is in every build.</summary>
    Material Metal(Color color, float metallic, float smooth, float bumps)
    {
        Material m = Paint(color, metallic, smooth);
        EnsureMetal();
        m.SetTexture("_BaseMap", metalColour);
        m.SetTexture("_BumpMap", metalBumps);
        m.SetFloat("_BumpScale", bumps);
        m.EnableKeyword("_NORMALMAP");
        return m;
    }

    static Texture2D metalColour, metalBumps;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetMetal()
    {
        if (metalColour != null) Destroy(metalColour);
        if (metalBumps != null) Destroy(metalBumps);
        metalColour = metalBumps = null;
    }

    /// <summary>The metal's two pictures, made once and kept (0.7 MB with their smaller sizes).</summary>
    static void EnsureMetal()
    {
        if (metalColour != null && metalBumps != null) return;
        const int size = 256;
        SiteMetal.Make(size, out byte[] colour, out byte[] bumps);
        metalColour = Picture("Site metal", size, colour, false);
        metalBumps = Picture("Site metal bumps", size, bumps, true);
    }

    static Texture2D Picture(string name, int size, byte[] pixels, bool linear)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
        t.SetPixelData(pixels, 0);
        t.Apply(true, true);
        return t;
    }

    void BuildModel(float planetRadius, float groundRadius)
    {
        steel = Metal(new Color(0.55f, 0.57f, 0.61f), 0.7f, 0.45f, 0.5f);
        wheelSteel = Metal(new Color(0.44f, 0.45f, 0.48f), 0.85f, 0.5f, 0.8f); // with the picture's grey over it, the ship's shredder steel
        wheelEdge = Metal(new Color(0.92f, 0.92f, 0.95f), 1f, 0.7f, 0.5f);
        dark = Paint(new Color(0.09f, 0.1f, 0.12f), 0.4f, 0.3f);
        pale = Paint(new Color(0.78f, 0.76f, 0.7f), 0.1f, 0.3f);
        glass = Paint(new Color(0.35f, 0.6f, 0.75f), 0.3f, 0.9f);
        orange = Paint(new Color(0.9f, 0.45f, 0.12f), 0.3f, 0.45f);
        yellow = Paint(new Color(0.95f, 0.72f, 0.1f), 0.1f, 0.35f);
        gold = Paint(new Color(0.95f, 0.72f, 0.25f), 0.9f, 0.65f);
        pink = Paint(new Color(0.96f, 0.6f, 0.88f), 0.3f, 0.7f);
        tooth = Paint(new Color(0.36f, 0.33f, 0.3f), 0f, 0.2f);

        // The deck, its hole and the hollow shaft into the planet are one skin (no collider under the deck: nothing of the site ever touches the planet).
        float underground = (float)EngineRules.DeckHeight + planetRadius * 0.15f + 10f; // deeper than the ground can lie anywhere under the deck
        Put(transform, "Deck", SiteLayout.Deck(underground), pale, orange, steel, dark, yellow);
        Mesh wedge = Keep(ToMesh(SiteLayout.DeckWedge()));
        for (int i = 0; i < SiteLayout.Wedges; i++)
        {
            var piece = new GameObject("Deck floor");
            piece.transform.SetParent(transform, false);
            piece.transform.localRotation = Quaternion.Euler(0f, i * 360f / SiteLayout.Wedges, 0f);
            Block(piece, wedge);
        }
        // The cover over the hole, in two halves that slide into the deck as the grinder is built.
        Mesh half = Keep(ToMesh(SiteLayout.CoverHalf()));
        for (int i = 0; i < 2; i++)
        {
            cover[i] = Look(transform, "Cover", half, steel);
            cover[i].localRotation = Quaternion.Euler(0f, i * 180f, 0f);
            Block(cover[i].gameObject, half);
        }

        var models = Resources.Load<EngineSiteModels>(EngineSiteModels.ResourcePath);
        for (int i = 0; i < sectionRoots.Length; i++)
        {
            var section = (EngineSection)i;
            SiteSpot spot = SiteLayout.Spot(section);
            var root = new GameObject(EngineRules.Sections[i].Name).transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(spot.At.X, spot.At.Y, spot.At.Z);
            root.localRotation = Quaternion.Euler(0f, spot.Angle, 0f);
            sectionRoots[i] = root;
            int first = nearLook.Count;
            BuildSection(section, root);
            if (Dress(models != null ? models.Of(section) : null, root))
            {
                originalLook.AddRange(nearLook.GetRange(first, nearLook.Count - first));
                nearLook.RemoveRange(first, nearLook.Count - first);
            }
            root.gameObject.SetActive(false);
        }
        BuildFar(groundRadius, planetRadius);
        ShowLook();
        PartLooks.Changed += ShowLook;
        UpdateModel(0f);
    }

    /// <summary>Stands a section's model on its root, beside its simple shapes. Whether it has one.</summary>
    bool Dress(EngineSiteModels.Building model, Transform root)
    {
        if (model == null) return false;
        for (int i = 0; i < model.Meshes.Length; i++)
        {
            var go = new GameObject("Model", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = model.Meshes[i]; // the asset's own: never destroyed with the site
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = model.Materials[i];
            r.shadowCastingMode = model.Casts[i] ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            modelLook.Add(r);
        }
        return true;
    }

    /// <summary>Draws the near or the far model, each in the look the player chose (Settings > General > Original part models). Colliders never change.</summary>
    void ShowLook()
    {
        bool original = PartLooks.Original;
        foreach (Renderer r in nearLook) if (r != null) r.enabled = !isFar;
        foreach (Renderer r in originalLook) if (r != null) r.enabled = !isFar && original;
        foreach (Renderer r in modelLook) if (r != null) r.enabled = !isFar && !original;
        ShowFarLook(original);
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
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 13f, 0f), new Vector3(16f, 2f, 16f), gold);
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
                foreach (float z in new[] { -7f, 7f }) Shape(PrimitiveType.Cube, t, new Vector3(0f, 20f, z), new Vector3(22f, 1.6f, 1.7f), orange);
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 1.5f, 0f), new Vector3(18f, 3f, 14f), dark, true);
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
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 2.5f, 0f), new Vector3(4f, 2.5f, 4f), dark);
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 8f, 0f), new Vector3(8f, 8f, 8f), steel, true);
                foreach (Vector3 d in new[] { Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back }) Shape(PrimitiveType.Sphere, t, new Vector3(0f, 8f, 0f) + d * 4f, Vector3.one * 4f, pink);
                break;
            case EngineSection.PlanetLaser:
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 3f, 0f), new Vector3(18f, 3f, 18f), steel, true);
                Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 22f, 0f), new Vector3(6f, 18f, 6f), dark, true);
                for (int i = 0; i < 4; i++) Shape(PrimitiveType.Cylinder, t, new Vector3(0f, 12f + i * 8f, 0f), new Vector3(11f, 0.8f, 11f), gold);
                break;
            case EngineSection.Dicing:
                foreach (float x in new[] { -4f, 4f }) foreach (float z in new[] { -4f, 4f }) Shape(PrimitiveType.Cylinder, t, new Vector3(x, 9f, z), new Vector3(2f, 9f, 2f), gold);
                Shape(PrimitiveType.Cube, t, new Vector3(0f, 1.5f, 0f), new Vector3(14f, 3f, 14f), dark, true);
                break;
        }
    }

    /// <summary>The ground grinder: three rings of toothed steel wheels in the hole's wall, their axes along the wall, between plates that hold their ends.</summary>
    void BuildGrinder(Transform t)
    {
        Put(t, "Bearings", SiteLayout.Bearings(), steel);
        foreach (WheelRow row in SiteLayout.Wheels)
        {
            Mesh mesh = Keep(ToMesh(SiteLayout.Wheel(row))); // one for the whole ring
            for (int i = 0; i < row.Count; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, row.AngleOf(i), 0f);
                Transform at = Look(t, "Wheel", mesh, wheelSteel, wheelEdge);
                at.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                wheels.Add(new Wheel { At = at, Out = turn * Vector3.forward, Turn = turn, Centre = row.Centre, Hide = row.Hide, Y = row.Y });
            }
        }
    }

    Transform Shape(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Material material, bool solid = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        nearLook.Add(r);
        // Only what stands on the deck stops a ship; a convex hull of the shape (a cylinder primitive's own collider is a capsule).
        if (solid) Block(go, go.GetComponent<MeshFilter>().sharedMesh);
        return go.transform;
    }

    static void Block(GameObject go, Mesh mesh)
    {
        var c = go.AddComponent<MeshCollider>();
        c.convex = true;
        c.sharedMesh = mesh;
    }

    /// <summary>Shows a shape, with a material for each of its bands.</summary>
    Transform Put(Transform parent, string name, SiteShape shape, params Material[] bands) => Look(parent, name, Keep(ToMesh(shape)), bands);

    Transform Look(Transform parent, string name, Mesh mesh, params Material[] bands)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterials = bands;
        nearLook.Add(r);
        return go.transform;
    }

    Mesh Keep(Mesh mesh) { meshes.Add(mesh); return mesh; }

    /// <summary>A shape as a mesh: one submesh to a band, with what the metal's bumps need.</summary>
    static Mesh ToMesh(SiteShape shape)
    {
        int n = shape.Points.Count;
        var points = new Vector3[n];
        var normals = new Vector3[n];
        var uv = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vec3 p = shape.Points[i], d = shape.Normals[i];
            points[i] = new Vector3(p.X, p.Y, p.Z);
            normals[i] = new Vector3(d.X, d.Y, d.Z);
            uv[i] = new Vector2(shape.U[i], shape.V[i]);
        }
        var mesh = new Mesh { name = "Site part", hideFlags = HideFlags.DontSave, vertices = points, normals = normals, uv = uv, subMeshCount = shape.Bands.Count };
        for (int b = 0; b < shape.Bands.Count; b++) mesh.SetTriangles(shape.Bands[b], b);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A profile (radius, height) turned round the up axis, whichever way it runs.</summary>
    Mesh Lathe(Vector2[] profile, int sides)
    {
        float area = 0f;
        for (int i = 0; i + 1 < profile.Length; i++) area += profile[i].x * profile[i + 1].y - profile[i + 1].x * profile[i].y;
        var points = new (float r, float y, int band)[profile.Length];
        for (int i = 0; i < points.Length; i++) { Vector2 p = profile[area < 0f ? points.Length - 1 - i : i]; points[i] = (p.x, p.y, 0); }
        return Keep(ToMesh(new SiteShape { Tile = 1f }.Lathe(sides, points)));
    }

    // ------------------------------------------------------------------ every frame

    /// <summary>Whether a section can be seen: something has been given to it.</summary>
    public bool Stands(EngineSection section) => shown[(int)section] > 0f;

    /// <summary>Grows the sections toward what has been given, over about a second each time, and turns the grinder's wheels.</summary>
    void UpdateModel(float dt)
    {
        if (Time.unscaledTime >= nextModel)
        {
            nextModel = Time.unscaledTime + 0.25f;
            EngineProject p = EngineRunner.Project;
            if (p != null)
            {
                bool fresh = p != shownOf; // just made, or another game: it stands as it is, without growing
                shownOf = p;
                for (int i = 0; i < target.Length; i++)
                {
                    float height = SiteLayout.Growth(p.Progress((EngineSection)i));
                    if (!fresh && height == target[i]) continue;
                    target[i] = height;
                    if (fresh) { shown[i] = height; speed[i] = 0f; Stand(i); }
                    else growing = true;
                }
            }
        }
        if (growing)
        {
            growing = false;
            for (int i = 0; i < target.Length; i++)
            {
                if (shown[i] == target[i] && speed[i] == 0f) continue;
                growing |= SiteLayout.Grow(ref shown[i], ref speed[i], target[i], dt);
                shown[i] = Mathf.Clamp01(shown[i]);
                Stand(i);
            }
        }
        TurnWheels(dt);
    }

    /// <summary>Puts one section at the height it is shown at.</summary>
    void Stand(int i)
    {
        bool on = shown[i] > 0f;
        if (sectionRoots[i].gameObject.activeSelf != on) sectionRoots[i].gameObject.SetActive(on);
        farStale = true;
        if (i == (int)EngineSection.GroundGrinder) { OpenMouth(); return; }
        if (on) sectionRoots[i].localScale = new Vector3(1f, shown[i], 1f);
    }

    /// <summary>The grinder is in the deck, so it doesn't grow up: its cover slides open and its wheels come out of the wall.</summary>
    void OpenMouth()
    {
        float open = shown[(int)EngineSection.GroundGrinder];
        for (int i = 0; i < cover.Length; i++)
        {
            cover[i].localPosition = new Vector3((i == 0 ? 1f : -1f) * open * SiteLayout.CoverSlide, 0f, 0f);
            if (cover[i].gameObject.activeSelf != open < 1f) cover[i].gameObject.SetActive(open < 1f);
        }
        PlaceWheels(true);
    }

    void PlaceWheels(bool moved)
    {
        float back = 1f - shown[(int)EngineSection.GroundGrinder];
        // Turning the negative way about their own x moves the side toward the middle down, on every wheel: all of them pull into the hole.
        Quaternion turned = Quaternion.Euler(-spin, 0f, 0f);
        for (int i = 0; i < wheels.Count; i++)
        {
            Wheel w = wheels[i];
            w.At.localRotation = w.Turn * turned;
            if (moved) w.At.localPosition = w.Out * (w.Centre + w.Hide * back) + new Vector3(0f, w.Y, 0f);
        }
    }

    void TurnWheels(float dt)
    {
        if (wheels.Count == 0 || !EngineRunner.Has(EngineSection.GroundGrinder)) return;
        chewing = Mathf.MoveTowards(chewing, 0f, dt * 0.25f);
        spinSpeed = Mathf.MoveTowards(spinSpeed, Mathf.Lerp(IdleSpin, FullSpin, chewing), dt * FullSpin); // about a second to full speed
        spin = Mathf.Repeat(spin + spinSpeed * dt, 360f);
        if (!isFar) PlaceWheels(false);
    }

    void OnDestroy()
    {
        PartLooks.Changed -= ShowLook;
        foreach (Meal m in meals) BodyCopy.Destroy(m.Look);
        foreach (Material m in materials) Destroy(m);
        foreach (Mesh m in meshes) Destroy(m);
    }
}
