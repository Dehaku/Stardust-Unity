using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The Cargo station's intake, built in code as a child of the station: a translucent holographic green sphere floating in front of the
/// station's opening (the end face of the model), a sign above it, and a quiet machine loop while it works. A body counts as
/// delivered-able only when its centre of mass is inside the sphere (Contains). Everything is local to the station, so a floating-origin
/// shift moves it for free. The station's dock radius is widened to reach it. A delivered body is paid for as before; the body itself is
/// removed at once (no half state to save or grab), and a shrinking visual copy of it flies into the opening and sinks into the station.
/// (The class keeps its old name, CargoIntakeBox.)
/// </summary>
public sealed class CargoIntakeBox : MonoBehaviour
{
    /// <summary>Which end of the model's long (local Z) axis is the opening: +1 or -1. Flip it if the sphere shows at the wrong end.</summary>
    const float OpeningSign = 1f;
    /// <summary>How far the sphere's near edge reaches back over the opening, as a fraction of its radius (it hugs the face).</summary>
    const float Overlap = 0.1f;
    /// <summary>How deep into the station a delivered body sinks, in metres.</summary>
    const float SinkDepth = 16f;
    const string ShaderResource = "Shaders/StardustHologram";
    const string ClipResource = "Audio/CargoProcessing";
    const string ClipEditorPath = "Assets/ThirdParty/ithappy/Industrial_Sound_FX/Mechanisms&Machinery/Winch_Hoist_Loop_v1.wav";
    static readonly Color Free = new Color(0.25f, 1f, 0.5f);
    static readonly Color Busy = new Color(1f, 0.62f, 0.2f);

    float radius;
    TextMeshPro sign;
    AudioSource hum;
    float humLevel;
    float humVolume = 0.22f;
    Material hologram;
    readonly List<Ghost> ghosts = new List<Ghost>();
    ParticleSystem dust;
    bool busy;
    TimeSpan remaining;
    string signShown;

    sealed class Ghost { public Transform Root; public Vector3 Start; public Vector3 Scale; public Quaternion Rotation; public float Age; }

    /// <summary>The sphere's centre, in the station's local space.</summary>
    public Vector3 LocalCentre { get; private set; }

    /// <summary>How far the sphere's far side is from the station's origin, in metres.</summary>
    public float ReachFromStation => LocalCentre.magnitude + radius;

    /// <summary>Builds the sphere in front of the station's opening and returns it. The model is whatever renderers the station has when this is called.</summary>
    public static CargoIntakeBox Build(Transform station)
    {
        var go = new GameObject("IntakeSphere");
        go.transform.SetParent(station, false);
        var box = go.AddComponent<CargoIntakeBox>();
        box.radius = CargoIntake.SphereRadius;

        // The model's extent in the station's local space, from each mesh's own bounds (exact under any yaw).
        bool any = false;
        var bounds = new Bounds();
        foreach (MeshFilter f in station.GetComponentsInChildren<MeshFilter>())
        {
            if (f.sharedMesh == null || f.GetComponent<MeshRenderer>() == null) continue;
            Bounds b = f.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = station.InverseTransformPoint(f.transform.TransformPoint(corner));
                if (!any) { bounds = new Bounds(local, Vector3.zero); any = true; }
                else bounds.Encapsulate(local);
            }
        }
        float faceZ = 40f; // the station model is about 80 m long
        float centreX = 0f, centreY = 0f;
        if (any)
        {
            faceZ = OpeningSign > 0f ? bounds.max.z : -bounds.min.z;
            centreX = bounds.center.x;
            centreY = bounds.center.y;
        }

        box.LocalCentre = new Vector3(centreX, centreY, OpeningSign * (faceZ + box.radius * (1f - Overlap)));
        go.transform.localPosition = box.LocalCentre;
        go.transform.localRotation = Quaternion.identity;
        box.BuildSphere();
        box.BuildSign();
        box.BuildHum();
        box.BuildDust();
        return box;
    }

    /// <summary>Whether a world point (a body's centre of mass) is inside the sphere.</summary>
    public bool Contains(Vector3 world)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        return CargoIntake.InsideSphere(p.x, p.y, p.z, radius);
    }

    /// <summary>Tells the sphere whether the station is processing and how long is left (called every frame by the station).</summary>
    public void SetState(bool processing, TimeSpan timeLeft)
    {
        busy = processing;
        remaining = timeLeft;
    }

    // ------------------------------------------------------------------ build

    void BuildSphere()
    {
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Hologram";
        Destroy(ball.GetComponent<Collider>()); // nothing is solid: bodies and ships pass through
        ball.transform.SetParent(transform, false);
        ball.transform.localPosition = Vector3.zero;
        ball.transform.localScale = Vector3.one * (radius * 2f);
        Shader shader = Resources.Load<Shader>(ShaderResource);
        if (shader == null) shader = Shader.Find("Sprites/Default");
        hologram = new Material(shader) { color = Free };
        var renderer = ball.GetComponent<Renderer>();
        renderer.sharedMaterial = hologram;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    void BuildSign()
    {
        var go = new GameObject("IntakeSign");
        go.transform.SetParent(transform, false);
        // Sized to the sphere (it was made for a 50 m radius), but never so small it can't be read from a distance.
        float k = Mathf.Max(0.35f, radius / 50f);
        go.transform.localPosition = new Vector3(0f, radius + 22f * k, 0f);
        sign = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = UiSkin.Font(UiWeight.Bold);
        if (font != null) sign.font = font;
        sign.fontSize = 70f * k;
        sign.alignment = TextAlignmentOptions.Center;
        sign.textWrappingMode = TextWrappingModes.NoWrap;
        sign.color = Free;
        sign.rectTransform.sizeDelta = new Vector2(120f, 30f) * k;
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
        go.transform.localPosition = new Vector3(0f, 0f, -OpeningSign * radius * 0.85f); // at the opening
        dust = go.AddComponent<ParticleSystem>();
        var main = dust.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = 2f;
        main.startSpeed = 3f;
        main.startSize = 1f;
        main.startColor = new Color(0.4f, 1f, 0.6f, 0.45f);
        var emission = dust.emission;
        emission.enabled = false;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 6f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null) renderer.sharedMaterial = new Material(shader);
    }

    // ------------------------------------------------------------------ delivery

    /// <summary>
    /// A body was delivered (paid for; the body is removed right after this returns): a copy of its mesh flies into the station's opening,
    /// shrinking, and sinks into the hull over CargoIntake.DissolveSeconds. The copy is only a visual: no collider, no body, never saved.
    /// </summary>
    public void Dissolve(AsteroidBody body)
    {
        if (body == null) return;
        if (dust != null) dust.Emit(40);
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
            ghosts.Add(new Ghost { Root = root, Start = root.localPosition, Scale = root.localScale, Rotation = root.localRotation });
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Stardust] The intake could not copy the body to take it in: " + e.Message);
        }
    }

    static float Safe(float value, float divisor) => Mathf.Abs(divisor) > 1e-4f ? value / divisor : 1f;

    // ------------------------------------------------------------------ frame

    void Update()
    {
        float dt = Time.deltaTime;

        // Everything below is in this object's local space (the sphere's centre is the origin), which is the station's frame: a shift is free.
        Vector3 opening = new Vector3(0f, 0f, -OpeningSign * radius * (1f - Overlap) * 0.95f);
        Vector3 inside = opening + new Vector3(0f, 0f, -OpeningSign * SinkDepth);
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
            // first it is drawn to the opening, then it sinks in; it shrinks all the way
            float toFace = Mathf.Clamp01(p / 0.6f);
            float sink = Mathf.Clamp01((p - 0.5f) / 0.5f);
            Vector3 at = Vector3.Lerp(g.Start, opening, toFace * toFace * (3f - 2f * toFace));
            at = Vector3.Lerp(at, inside, sink * sink);
            g.Root.localPosition = at;
            g.Root.localRotation = Quaternion.AngleAxis(p * 50f, Vector3.forward) * g.Rotation;
            g.Root.localScale = g.Scale * Mathf.Max(0.02f, 1f - p * p * 0.98f);
        }

        // The hologram glows green when free and pulses amber while working.
        Color colour = busy ? Color.Lerp(Busy * 0.55f, Busy, 0.5f + 0.5f * Mathf.Sin(Time.time * 2.4f)) : Free;
        colour.a = busy ? 0.7f : 1f;
        if (hologram != null) hologram.color = colour;

        if (sign != null)
        {
            string text = CargoIntake.SignText(busy ? remaining : TimeSpan.Zero);
            if (text != signShown) { signShown = text; sign.text = text; }
            colour.a = 1f;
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
