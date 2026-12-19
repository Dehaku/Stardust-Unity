using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The Cargo station's intake box, built in code as a child of the station: an open-topped dark steel container (solid floor and walls the
/// body can rest against) with lit edge strips, a sign above it, and a quiet machine loop while it works. A body counts as delivered-able
/// only when its centre of mass is inside it (Contains). Everything is local to the station, so a floating-origin shift moves it for free.
/// The box sits beside the station's model on the model's local +X side, clear of the approach, and the station's dock radius is widened to
/// reach it. A delivered body is paid for, then sinks out of the box over a few seconds (a shrinking copy of its mesh, plus dust).
/// </summary>
public sealed class CargoIntakeBox : MonoBehaviour
{
    const float Wall = 3f;
    const float ModelGap = 22f;
    const float SignHeight = 20f;
    const string ClipResource = "Audio/CargoProcessing";
    const string ClipEditorPath = "Assets/ThirdParty/ithappy/Industrial_Sound_FX/Mechanisms&Machinery/Winch_Hoist_Loop_v1.wav";
    static readonly Color Free = new Color(0.35f, 0.85f, 1f);
    static readonly Color Busy = new Color(1f, 0.62f, 0.2f);

    float half;
    float halfHeight;
    TextMeshPro sign;
    AudioSource hum;
    float humLevel;
    float humVolume = 0.22f;
    readonly List<Material> strips = new List<Material>();
    readonly List<Ghost> ghosts = new List<Ghost>();
    ParticleSystem dust;
    bool busy;
    TimeSpan remaining;
    string signShown;
    static Material steel;

    sealed class Ghost { public Transform Root; public Vector3 Start; public Vector3 Scale; public float Age; }

    /// <summary>The box's centre, in the station's local space.</summary>
    public Vector3 LocalCentre { get; private set; }

    /// <summary>How far the box's far side is from the station's origin along its local X, in metres.</summary>
    public float ReachFromStation => LocalCentre.x + half + Wall;

    /// <summary>Builds the box beside a station's model and returns it. The model is whatever renderers the station has when this is called.</summary>
    public static CargoIntakeBox Build(Transform station)
    {
        var go = new GameObject("IntakeBox");
        go.transform.SetParent(station, false);
        var box = go.AddComponent<CargoIntakeBox>();
        box.half = CargoIntake.BoxInside * 0.5f;
        box.halfHeight = CargoIntake.BoxHeight * 0.5f;

        float modelReach = 40f; // a model's usual half width (the station model is about 80 m across)
        var bounds = new Bounds();
        bool any = false;
        foreach (Renderer r in station.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer) continue;
            Bounds b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = station.InverseTransformPoint(corner);
                if (!any) { bounds = new Bounds(local, Vector3.zero); any = true; }
                else bounds.Encapsulate(local);
            }
        }
        if (any) modelReach = Mathf.Max(modelReach * 0.5f, bounds.max.x);

        box.LocalCentre = new Vector3(modelReach + ModelGap + box.half + Wall, 0f, 0f);
        go.transform.localPosition = box.LocalCentre;
        go.transform.localRotation = Quaternion.identity;
        box.BuildShell();
        box.BuildSign();
        box.BuildHum();
        box.BuildDust();
        return box;
    }

    /// <summary>Whether a world point (a body's centre of mass) is inside the box.</summary>
    public bool Contains(Vector3 world)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        return CargoIntake.Inside(p.x, p.y, p.z, half, halfHeight, half);
    }

    /// <summary>Tells the box whether the station is processing and how long is left (called every frame by the station).</summary>
    public void SetState(bool processing, TimeSpan timeLeft)
    {
        busy = processing;
        remaining = timeLeft;
    }

    // ------------------------------------------------------------------ build

    void BuildShell()
    {
        float t = Wall;
        float outer = half * 2f + t * 2f;
        Part("Floor", new Vector3(0f, -halfHeight - t * 0.5f, 0f), new Vector3(outer, t, outer));
        Part("WallE", new Vector3(half + t * 0.5f, 0f, 0f), new Vector3(t, halfHeight * 2f, outer));
        Part("WallW", new Vector3(-half - t * 0.5f, 0f, 0f), new Vector3(t, halfHeight * 2f, outer));
        Part("WallN", new Vector3(0f, 0f, half + t * 0.5f), new Vector3(half * 2f, halfHeight * 2f, t));
        Part("WallS", new Vector3(0f, 0f, -half - t * 0.5f), new Vector3(half * 2f, halfHeight * 2f, t));

        // Lit strips: a rim round the open top, a ring just above the floor, and the four corners.
        float s = 0.8f;
        float rimY = halfHeight - s * 0.5f;
        float inner = half - 0.05f;
        Strip("RimE", new Vector3(inner, rimY, 0f), new Vector3(s, s, half * 2f));
        Strip("RimW", new Vector3(-inner, rimY, 0f), new Vector3(s, s, half * 2f));
        Strip("RimN", new Vector3(0f, rimY, inner), new Vector3(half * 2f, s, s));
        Strip("RimS", new Vector3(0f, rimY, -inner), new Vector3(half * 2f, s, s));
        float lowY = -halfHeight + s * 0.5f;
        Strip("FootE", new Vector3(inner, lowY, 0f), new Vector3(s, s, half * 2f));
        Strip("FootW", new Vector3(-inner, lowY, 0f), new Vector3(s, s, half * 2f));
        Strip("FootN", new Vector3(0f, lowY, inner), new Vector3(half * 2f, s, s));
        Strip("FootS", new Vector3(0f, lowY, -inner), new Vector3(half * 2f, s, s));
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
            Strip("Post" + i, new Vector3(sx * inner, 0f, sz * inner), new Vector3(s, halfHeight * 2f, s));
        }
    }

    /// <summary>A solid dark steel slab (it keeps its box collider, so a body rests against it).</summary>
    void Part(string name, Vector3 at, Vector3 size)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(transform, false);
        cube.transform.localPosition = at;
        cube.transform.localScale = size;
        cube.GetComponent<Renderer>().sharedMaterial = SteelMaterial();
    }

    /// <summary>A lit strip with no collider.</summary>
    void Strip(string name, Vector3 at, Vector3 size)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        Destroy(cube.GetComponent<Collider>());
        cube.transform.SetParent(transform, false);
        cube.transform.localPosition = at;
        cube.transform.localScale = size;
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var material = new Material(shader) { color = Free };
        cube.GetComponent<Renderer>().sharedMaterial = material;
        strips.Add(material);
    }

    static Material SteelMaterial()
    {
        if (steel != null) return steel;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        steel = new Material(shader) { color = new Color(0.16f, 0.18f, 0.2f) };
        if (steel.HasProperty("_Metallic")) steel.SetFloat("_Metallic", 0.75f);
        if (steel.HasProperty("_Smoothness")) steel.SetFloat("_Smoothness", 0.35f);
        return steel;
    }

    void BuildSign()
    {
        var go = new GameObject("IntakeSign");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, halfHeight + SignHeight, 0f);
        sign = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = UiSkin.Font(UiWeight.Bold);
        if (font != null) sign.font = font;
        sign.fontSize = 70f;
        sign.alignment = TextAlignmentOptions.Center;
        sign.textWrappingMode = TextWrappingModes.NoWrap;
        sign.color = Free;
        sign.rectTransform.sizeDelta = new Vector2(120f, 30f);
        sign.text = CargoIntake.SignText(TimeSpan.Zero);
        signShown = sign.text;
    }

    void BuildHum()
    {
        AudioClip clip = Resources.Load<AudioClip>(ClipResource);
#if UNITY_EDITOR
        if (clip == null) clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ClipEditorPath); // the pack is git-ignored and isn't in Resources until the eval script copies it
#endif
        if (clip == null) return; // no pack, no sound
        hum = gameObject.AddComponent<AudioSource>();
        hum.clip = clip;
        hum.loop = true;
        hum.playOnAwake = false;
        hum.spatialBlend = 1f;
        hum.rolloffMode = AudioRolloffMode.Linear;
        hum.minDistance = 25f;
        hum.maxDistance = 260f;
        hum.dopplerLevel = 0f;
        hum.pitch = 0.6f;
        hum.volume = 0f;
    }

    void BuildDust()
    {
        var go = new GameObject("IntakeDust");
        go.transform.SetParent(transform, false);
        dust = go.AddComponent<ParticleSystem>();
        var main = dust.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = 4f;
        main.startSpeed = 4f;
        main.startSize = 1.2f;
        main.startColor = new Color(1f, 0.7f, 0.35f, 0.5f);
        var emission = dust.emission;
        emission.enabled = false;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(half, 2f, half);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null) renderer.sharedMaterial = new Material(shader);
    }

    // ------------------------------------------------------------------ delivery

    /// <summary>A body was delivered: a shrinking copy of it sinks through the floor over CargoIntake.DissolveSeconds, in a puff of dust.</summary>
    public void Dissolve(AsteroidBody body)
    {
        if (body == null) return;
        if (dust != null) dust.Emit(60);
        try
        {
            MeshFilter[] filters = body.GetComponentsInChildren<MeshFilter>();
            int vertices = 0;
            foreach (MeshFilter f in filters) if (f.sharedMesh != null) vertices += f.sharedMesh.vertexCount;
            if (filters.Length == 0 || vertices == 0 || vertices > 400000) return;

            Transform source = body.transform;
            var root = new GameObject("DissolvingBody").transform;
            root.SetParent(transform, true);
            root.position = source.position;
            root.rotation = source.rotation;
            Vector3 sourceScale = source.lossyScale;
            foreach (MeshFilter f in filters)
            {
                MeshRenderer r = f.GetComponent<MeshRenderer>();
                if (f.sharedMesh == null || r == null || !r.enabled) continue;
                var part = new GameObject(f.name);
                part.transform.SetParent(root, false);
                part.transform.position = f.transform.position;
                part.transform.rotation = f.transform.rotation;
                Vector3 s = f.transform.lossyScale;
                part.transform.localScale = new Vector3(Safe(s.x, sourceScale.x), Safe(s.y, sourceScale.y), Safe(s.z, sourceScale.z));
                part.AddComponent<MeshFilter>().sharedMesh = Instantiate(f.sharedMesh); // the body's own mesh dies with it
                part.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
            }
            if (root.childCount == 0) { Destroy(root.gameObject); return; }
            ghosts.Add(new Ghost { Root = root, Start = root.localPosition, Scale = root.localScale });
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Stardust] The intake box could not copy the body to dissolve it: " + e.Message);
        }
    }

    static float Safe(float value, float divisor) => Mathf.Abs(divisor) > 1e-4f ? value / divisor : 1f;

    // ------------------------------------------------------------------ frame

    void Update()
    {
        float dt = Time.deltaTime;

        for (int i = ghosts.Count - 1; i >= 0; i--)
        {
            Ghost g = ghosts[i];
            g.Age += dt;
            if (g.Root == null || g.Age >= CargoIntake.DissolveSeconds)
            {
                if (g.Root != null) DestroyGhost(g.Root);
                ghosts.RemoveAt(i);
                continue;
            }
            float p = CargoIntake.DissolveProgress(g.Age);
            g.Root.localPosition = g.Start + Vector3.down * (p * (halfHeight + half));
            g.Root.localScale = g.Scale * (1f - p * 0.85f);
        }

        // Strips glow cyan when free and pulse amber while working.
        Color colour = busy ? Color.Lerp(Busy * 0.55f, Busy, 0.5f + 0.5f * Mathf.Sin(Time.time * 2.4f)) : Free;
        colour.a = 1f;
        foreach (Material m in strips) m.color = colour;

        if (sign != null)
        {
            string text = CargoIntake.SignText(busy ? remaining : TimeSpan.Zero);
            if (text != signShown) { signShown = text; sign.text = text; }
            sign.color = colour;
            Camera cam = Camera.main;
            if (cam != null) sign.transform.rotation = Quaternion.LookRotation(sign.transform.position - cam.transform.position, cam.transform.up);
        }

        if (hum != null)
        {
            humLevel = CargoIntake.SoundLevel(humLevel, busy, dt);
            hum.volume = humLevel * humVolume;
            if (humLevel > 0f && !hum.isPlaying) hum.Play();
            else if (humLevel <= 0f && hum.isPlaying) hum.Stop();
        }
    }

    static void DestroyGhost(Transform root)
    {
        foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>()) if (f.sharedMesh != null) Destroy(f.sharedMesh);
        Destroy(root.gameObject);
    }
}
