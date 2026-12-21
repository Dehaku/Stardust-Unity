using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a ship's Warp Drive looks like. Charging: red lightning sparks out of each drive (jagged arcs that re-randomise several times a
/// second; few at low charge, many, longer and brighter near full) with a flickering red light. The bubble: a swirling green-and-black
/// sphere that grows out of the drive until it holds the ship, calls onFull once, holds, then shrinks back into the drive; the whole
/// thing lasts WarpRules.BubbleSeconds. Everything is a child of the ship and in its local space (CLAUDE.md floating origin rules: the
/// arcs use useWorldSpace = false, the sphere is a child, no world positions are kept), and runs on Time.deltaTime.
/// Added to the ship root by the Warp Drive code on demand.
/// </summary>
public sealed class WarpFx : MonoBehaviour
{
    const int MaxArcsPerDrive = 14;
    const int MaxDrives = 4;
    const int ArcPoints = 9;

    struct Source { public Vector3 center, half; }

    sealed class Arc
    {
        public LineRenderer line;
        public float timer;   // seconds until it re-randomises
        public float rank;    // 0..1: how much charge it takes to show
    }

    readonly List<Source> sources = new List<Source>();
    readonly List<Arc> arcs = new List<Arc>();
    Transform arcRoot;
    Material arcMaterial, bubbleMaterial;
    Light glow;
    float charge;
    bool built;

    // bubble
    Transform bubble;
    MeshRenderer bubbleRenderer;
    bool bubbleOn;
    float bubbleTime;
    float bubbleRadius;
    bool fullFired;
    Action onFull;
    Vector3 shipCentre;
    AudioSource warpLoop;
    bool endPlayed;

    public bool BubbleActive => bubbleOn;

    // ---- API ----

    public void SetSources(IReadOnlyList<ShipPart> drives)
    {
        sources.Clear();
        for (int i = 0; drives != null && i < drives.Count && sources.Count < MaxDrives; i++)
        {
            ShipPart p = drives[i];
            if (p == null) continue;
            sources.Add(new Source { center = p.Center.ToVector3(), half = new Vector3(p.Footprint.X, p.Footprint.Y, p.Footprint.Z) * 0.5f });
        }
        // The ship's bounds centre (where the bubble ends up): from the ship's stats, else the drives' own middle.
        shipCentre = sources.Count > 0 ? sources[0].center : Vector3.zero;
        var assembly = GetComponent<ShipAssembly>();
        if (assembly != null && assembly.Stats != null)
        {
            Int3 min = assembly.Stats.BoundsMin, size = assembly.Stats.BoundsSize;
            if (size.X > 0 && size.Y > 0 && size.Z > 0)
                shipCentre = new Vector3(min.X + size.X * 0.5f, min.Y + size.Y * 0.5f, min.Z + size.Z * 0.5f);
        }
    }

    /// <summary>0 = off; 0 to 1 = charging.</summary>
    public void SetCharge(float t)
    {
        charge = Mathf.Clamp01(t);
        if (charge <= 0f) HideArcs();
    }

    public void PlayBubble(float radius, Action full)
    {
        EnsureBubble();
        bubbleRadius = Mathf.Max(1f, radius);
        bubbleTime = 0f;
        fullFired = false;
        onFull = full;
        bubbleOn = true;
        endPlayed = false;
        WorldSound.Play(SoundBank.WarpStart, transform.position, 1f, 1f, ShipSound.MinDistance, 800f);
        charge = 0f;
        HideArcs();
        bubbleRenderer.enabled = true;
        ApplyBubble();
    }

    // ---- lifecycle ----

    void OnDisable()
    {
        HideArcs();
        charge = 0f;
        bubbleOn = false;
        onFull = null;
        StopWarpLoop();
        if (bubbleRenderer != null) bubbleRenderer.enabled = false;
    }

    void OnDestroy()
    {
        StopWarpLoop();
        if (arcRoot != null) Destroy(arcRoot.gameObject);
        if (bubble != null) Destroy(bubble.gameObject);
        if (arcMaterial != null) Destroy(arcMaterial);
        if (bubbleMaterial != null) Destroy(bubbleMaterial);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (charge > 0f && sources.Count > 0) UpdateArcs(dt);
        else if (glow != null) glow.enabled = false;
        if (bubbleOn) UpdateBubble(dt);
    }

    // ---- lightning ----

    void EnsureArcs()
    {
        if (built) return;
        built = true;
        var root = new GameObject("Warp arcs");
        arcRoot = root.transform;
        arcRoot.SetParent(transform, false);

        Shader shader = Resources.Load<Shader>("Shaders/WarpArc");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        arcMaterial = new Material(shader) { name = "WarpArc (runtime)" };
        arcMaterial.renderQueue = 3010;

        for (int d = 0; d < MaxDrives; d++)
            for (int i = 0; i < MaxArcsPerDrive; i++)
            {
                var go = new GameObject("Arc");
                go.transform.SetParent(arcRoot, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = ArcPoints;
                lr.numCapVertices = 2;
                lr.alignment = LineAlignment.View;
                lr.sharedMaterial = arcMaterial;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                arcs.Add(new Arc { line = lr, timer = UnityEngine.Random.value * 0.1f, rank = (i + 0.5f) / MaxArcsPerDrive });
            }

        var lightGo = new GameObject("Warp glow");
        lightGo.transform.SetParent(arcRoot, false);
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.15f, 0.1f);
        glow.shadows = LightShadows.None;
        glow.enabled = false;
    }

    void HideArcs()
    {
        for (int i = 0; i < arcs.Count; i++) if (arcs[i].line != null) arcs[i].line.enabled = false;
        if (glow != null) glow.enabled = false;
    }

    void UpdateArcs(float dt)
    {
        EnsureArcs();
        // Few arcs at low charge, 14 per drive near full.
        float shown = Mathf.Lerp(1f, MaxArcsPerDrive, charge);
        float bright = Mathf.Lerp(0.35f, 1f, charge);
        for (int d = 0; d < MaxDrives; d++)
        {
            bool has = d < sources.Count;
            Source src = has ? sources[d] : default(Source);
            for (int i = 0; i < MaxArcsPerDrive; i++)
            {
                Arc arc = arcs[d * MaxArcsPerDrive + i];
                bool on = has && i < shown;
                if (!on) { if (arc.line.enabled) arc.line.enabled = false; continue; }
                arc.timer -= dt;
                if (!arc.line.enabled || arc.timer <= 0f)
                {
                    arc.timer = UnityEngine.Random.Range(0.04f, 0.12f);
                    Randomise(arc, src, bright);
                    arc.line.enabled = true;
                }
            }
        }
        if (sources.Count > 0)
        {
            glow.enabled = true;
            glow.transform.localPosition = sources[0].center;
            float size = Mathf.Max(sources[0].half.x, Mathf.Max(sources[0].half.y, sources[0].half.z));
            glow.range = size * 6f + 4f;
            glow.intensity = Mathf.Lerp(0.5f, 3f, charge) * UnityEngine.Random.Range(0.6f, 1.2f);
        }
    }

    void Randomise(Arc arc, Source src, float bright)
    {
        float size = Mathf.Max(src.half.x, Mathf.Max(src.half.y, src.half.z)) * 2f;
        // Start: a point on the drive's box surface in a random direction.
        Vector3 dir = UnityEngine.Random.onUnitSphere;
        float k = Mathf.Max(Mathf.Abs(dir.x) / Mathf.Max(0.1f, src.half.x), Mathf.Max(Mathf.Abs(dir.y) / Mathf.Max(0.1f, src.half.y), Mathf.Abs(dir.z) / Mathf.Max(0.1f, src.half.z)));
        Vector3 start = src.center + dir / Mathf.Max(0.001f, k);
        // End: out from there, a few metres scaled by the drive and the charge.
        float reach = (1.5f + size * 0.6f) * Mathf.Lerp(0.6f, 1.6f, charge) * UnityEngine.Random.Range(0.5f, 1.2f);
        Vector3 end = start + (dir + UnityEngine.Random.insideUnitSphere * 0.8f).normalized * reach;

        Vector3 axis = end - start;
        Vector3 side = Vector3.Cross(axis, UnityEngine.Random.onUnitSphere);
        if (side.sqrMagnitude < 1e-6f) side = Vector3.up;
        side.Normalize();
        Vector3 up = Vector3.Cross(axis.normalized, side);
        float jag = reach * 0.18f;
        LineRenderer lr = arc.line;
        for (int p = 0; p < ArcPoints; p++)
        {
            float f = p / (float)(ArcPoints - 1);
            float envelope = Mathf.Sin(f * Mathf.PI); // no jitter at the ends
            Vector3 pos = Vector3.Lerp(start, end, f)
                        + (side * UnityEngine.Random.Range(-1f, 1f) + up * UnityEngine.Random.Range(-1f, 1f)) * jag * envelope;
            lr.SetPosition(p, pos);
        }
        float width = Mathf.Lerp(0.04f, 0.14f, charge) * (0.6f + size * 0.08f) * UnityEngine.Random.Range(0.7f, 1.3f);
        lr.widthMultiplier = width;
        var hot = new Color(1f, 0.3f, 0.22f, bright);    // hot red core
        var cool = new Color(1f, 0.08f, 0.04f, bright * 0.5f); // red tail
        lr.startColor = hot;
        lr.endColor = cool;
    }

    // ---- bubble ----

    void EnsureBubble()
    {
        if (bubble != null) return;
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Warp bubble";
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        bubble = go.transform;
        bubble.SetParent(transform, false);
        bubbleRenderer = go.GetComponent<MeshRenderer>();
        bubbleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bubbleRenderer.receiveShadows = false;
        bubbleRenderer.sharedMaterial = MakeBubbleMaterial();
        bubbleRenderer.enabled = false;
    }

    Material MakeBubbleMaterial()
    {
        Shader shader = Resources.Load<Shader>("Shaders/WarpBubble");
        if (shader != null) { bubbleMaterial = new Material(shader) { name = "WarpBubble (runtime)" }; return bubbleMaterial; }

        // Fallback: URP Unlit, opaque, dark green: never pink.
        shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        bubbleMaterial = new Material(shader) { name = "WarpBubble fallback (runtime)" };
        var green = new Color(0.02f, 0.25f, 0.08f, 1f);
        if (bubbleMaterial.HasProperty("_BaseColor")) bubbleMaterial.SetColor("_BaseColor", green);
        if (bubbleMaterial.HasProperty("_Color")) bubbleMaterial.SetColor("_Color", green);
        if (bubbleMaterial.HasProperty("_Cull")) bubbleMaterial.SetFloat("_Cull", 0f);
        return bubbleMaterial;
    }

    void UpdateBubble(float dt)
    {
        bubbleTime += dt;
        ApplyBubble();
        UpdateWarpSound();
        if (!fullFired && bubbleTime >= WarpRules.GrowSeconds)
        {
            fullFired = true;
            Action cb = onFull;
            onFull = null;
            cb?.Invoke();
        }
        if (bubbleTime >= WarpRules.BubbleSeconds)
        {
            bubbleOn = false;
            StopWarpLoop();
            bubbleRenderer.enabled = false;
            if (!fullFired) { fullFired = true; Action cb = onFull; onFull = null; cb?.Invoke(); }
        }
    }

    /// <summary>The warp sounds: a start sound, a loop that swells and fades with the bubble (a child of the ship, so it moves with it), an end sound as it shrinks.</summary>
    void UpdateWarpSound()
    {
        float bubbleLen = WarpRules.BubbleSeconds, grow = WarpRules.GrowSeconds, shrink = WarpRules.ShrinkSeconds;
        if (!endPlayed && bubbleTime >= bubbleLen - shrink)
        {
            endPlayed = true;
            WorldSound.Play(SoundBank.WarpEnd, transform.position, 1f, 1f, ShipSound.MinDistance, 800f);
        }
        AudioClip clip = SoundBank.WarpLoop;
        if (clip == null) { StopWarpLoop(); return; }
        if (warpLoop == null)
        {
            var go = new GameObject("Warp loop");
            go.transform.SetParent(transform, false);
            warpLoop = go.AddComponent<AudioSource>();
            warpLoop.playOnAwake = false;
            warpLoop.loop = true;
            warpLoop.spatialBlend = 1f;
            warpLoop.rolloffMode = AudioRolloffMode.Logarithmic;
            warpLoop.minDistance = ShipSound.MinDistance;
            warpLoop.maxDistance = 800f;
            warpLoop.dopplerLevel = 0f;
        }
        if (warpLoop.clip != clip) { warpLoop.Stop(); warpLoop.clip = clip; }
        warpLoop.volume = 0.8f * Mathf.Clamp01(bubbleTime / grow) * Mathf.Clamp01((bubbleLen - bubbleTime) / shrink) * SoundLevels.Of(clip);
        if (!warpLoop.isPlaying) warpLoop.Play();
    }

    void StopWarpLoop()
    {
        if (warpLoop != null && warpLoop.isPlaying) warpLoop.Stop();
    }

    void ApplyBubble()
    {
        float grow = Mathf.Clamp01(bubbleTime / WarpRules.GrowSeconds);
        float shrink = Mathf.Clamp01((bubbleTime - (WarpRules.BubbleSeconds - WarpRules.ShrinkSeconds)) / WarpRules.ShrinkSeconds);
        // Ease out going up, ease in going down; the size is the product of the two.
        float up = 1f - (1f - grow) * (1f - grow);
        float down = 1f - shrink * shrink;
        float size = up * down;
        Vector3 drive = sources.Count > 0 ? sources[0].center : shipCentre;
        // The centre moves from the drive to the ship's middle as it grows, and back as it shrinks.
        float travel = Mathf.SmoothStep(0f, 1f, Mathf.Min(grow, 1f - shrink));
        bubble.localPosition = Vector3.Lerp(drive, shipCentre, travel);
        float diameter = Mathf.Max(0.01f, bubbleRadius * 2f * size);
        bubble.localScale = new Vector3(diameter, diameter, diameter);
        if (bubbleMaterial != null)
        {
            float fade = Mathf.Clamp01(size * 3f);
            if (bubbleMaterial.HasProperty("_Fade")) bubbleMaterial.SetFloat("_Fade", fade);
        }
        bubble.localRotation = Quaternion.identity;
    }
}
