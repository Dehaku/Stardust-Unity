using UnityEngine;

/// <summary>
/// The moving parts of a Mass cannon's look (on the part's prefab, wired by Stardust/Build Game Scene), driven by MassCannon: rings along the
/// barrel that light one after another, back to front, as the shot charges; a glow round the barrel that builds with the charge and fades after
/// the shot; vents that hiss just before it; and at the shot a muzzle flash, a flash of light, an expanding shockwave ring and the barrel
/// sliding back and easing forward. Everything is a child of the part (or its own lazily made child), so it moves with the ship and a floating
/// origin shift never touches it. Heat and scaffold looks (PartView) don't disturb it: the effects objects are made after PartView has
/// captured its renderers.
/// </summary>
public class CannonView : MonoBehaviour
{
    [Header("Parts")]
    [Tooltip("The barrel: everything that slides back at the shot (its rings and glow are its children).")]
    [SerializeField] Transform barrel;
    [Tooltip("The lit rings along the barrel, in the order they light: back to front. Each is hidden until its turn, then pops on.")]
    [SerializeField] Transform[] litRings;
    [Tooltip("The material of the see-through shell round the barrel, tinted by the heat of the charge and the shot (an emissive transparent URP Lit material). The shell is made when the cannon first works, so PartView's own renderer handling (it switches every renderer it knows on and off) leaves it alone.")]
    [SerializeField] Material glowMaterial;
    [Tooltip("The mesh of that shell: a cylinder one unit across and two long, along +Y, which is laid along the barrel.")]
    [SerializeField] Mesh glowMesh;
    [Tooltip("The shell's place on the barrel: the middle of its length and how long it is, in metres.")]
    [SerializeField] Vector2 glowSpan = new Vector2(0.575f, 1f);
    [SerializeField, Min(0.1f)] float glowWidth = 0.47f;
    [Tooltip("Where the slug leaves: the middle of the muzzle, +Z along the barrel.")]
    [SerializeField] Transform muzzle;
    [Tooltip("The vents that hiss just before the shot: each one's +Z points the way the steam goes.")]
    [SerializeField] Transform[] vents;

    [Header("Feel")]
    [Tooltip("How far the barrel slides back at the shot, in metres (for a one block cannon).")]
    [SerializeField, Min(0f)] float slideDistance = 0.3f;
    [Tooltip("The share of the recovery the barrel takes sliding back (fast); it spends the rest easing forward.")]
    [SerializeField, Range(0.02f, 0.5f)] float slideBackShare = 0.15f;
    [Tooltip("The glow's colour at full heat (brightness is in the colour: HDR).")]
    [SerializeField, ColorUsage(false, true)] Color glowColour = new Color(1f, 0.38f, 0.08f) * 2.5f;
    [Tooltip("How much glow the charge-up builds before the shot (0 to 1).")]
    [SerializeField, Range(0f, 1f)] float chargeGlow = 0.7f;
    [Tooltip("Seconds the glow takes to fade after the shot.")]
    [SerializeField, Min(0.1f)] float coolSeconds = 1.4f;
    [Tooltip("The muzzle flash: colour and how long it lasts, in seconds.")]
    [SerializeField, ColorUsage(false, true)] Color flashColour = new Color(1f, 0.82f, 0.45f) * 2f;
    [SerializeField, Min(0.02f)] float flashSeconds = 0.14f;
    [Tooltip("The shockwave ring: how far it grows (metres, for a one block cannon) and how long it takes.")]
    [SerializeField, Min(0.5f)] float ringRadius = 3.5f;
    [SerializeField, Min(0.05f)] float ringSeconds = 0.4f;
    [SerializeField, ColorUsage(false, true)] Color ringColour = new Color(1f, 0.85f, 0.6f) * 1.5f;
    [Tooltip("The flash of light at the muzzle: its intensity and range.")]
    [SerializeField, Min(0f)] float lightIntensity = 6f;
    [SerializeField, Min(0.5f)] float lightRange = 12f;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    const int RingPoints = 40;

    Renderer barrelGlow;
    MaterialPropertyBlock glowBlock;
    Vector3 barrelRest;
    float sinceShot = 99f, recoverSeconds = 0.25f, glow, scale = 1f;
    float ventedAt = -10f;

    // The shot's effects, made the first time it fires.
    Transform flash, ring;
    LineRenderer ringLine;
    Light flashLight;
    MaterialPropertyBlock flashBlock;
    Renderer flashRenderer;

    /// <summary>Where the slug leaves, in the part's own frame (the middle of the muzzle).</summary>
    public Vector3 MuzzleLocal => muzzle != null ? transform.InverseTransformPoint(muzzle.position) : new Vector3(0f, 0f, 1f);

    /// <summary>The muzzle as drawn.</summary>
    public Transform Muzzle => muzzle != null ? muzzle : transform;

    void Awake()
    {
        if (barrel != null) barrelRest = barrel.localPosition;
    }

    /// <summary>Sets how big the cannon is, for the size of the shot's effects (its side in blocks: 1 for tier 1, 3 for tier 2).</summary>
    public void SetScale(float blocksAcross) => scale = Mathf.Max(1f, blocksAcross);

    /// <summary>The effect size for things drawn in the part's own space: the part's look is already scaled to its tier, so only what is left over (a bigger cannon that isn't a bigger look).</summary>
    float LocalScale => scale / Mathf.Max(1f, transform.localScale.x);

    /// <summary>
    /// Poses the cannon for this frame: Charge is how charged the shot is (0 to 1), Recovery how far through the recovery (0 just fired, 1 done,
    /// anything over 1 means no recovery under way). Called every frame by MassCannon while it is built.
    /// </summary>
    public void Pose(float charge, bool charging)
    {
        // Rings: ring i lights when the charge reaches its share, and pops to full size over a short moment.
        int count = litRings != null ? litRings.Length : 0;
        for (int i = 0; i < count; i++)
        {
            Transform r = litRings[i];
            if (r == null) continue;
            float start = count > 1 ? i / (float)(count - 1) * 0.72f : 0.05f; // the last ring lights at 72 percent, just before the vents hiss
            float pop = charging ? Mathf.Clamp01((charge - start) / 0.06f) : 0f;
            if (pop <= 0f) { if (r.gameObject.activeSelf) r.gameObject.SetActive(false); continue; }
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            r.localScale = new Vector3(1f, 1f, 0.4f + 0.6f * pop);
        }

        // The barrel: back at the shot, then easing forward.
        sinceShot += Time.deltaTime;
        if (barrel != null)
        {
            float t = Mathf.Clamp01(sinceShot / Mathf.Max(0.02f, recoverSeconds));
            float back = t < slideBackShare ? t / slideBackShare : 1f - Mathf.SmoothStep(0f, 1f, (t - slideBackShare) / (1f - slideBackShare));
            barrel.localPosition = barrelRest - new Vector3(0f, 0f, slideDistance * LocalScale * back);
        }

        // The glow: builds with the charge, jumps at the shot and cools.
        float want = charging ? charge * charge * chargeGlow : 0f;
        glow = Mathf.Max(want, glow - Time.deltaTime / coolSeconds);
        ShowGlow(glow);

        AnimateEffects();
    }

    void EnsureGlow()
    {
        if (barrelGlow != null || glowMaterial == null || glowMesh == null || barrel == null) return;
        var shell = new GameObject("Heat glow").transform;
        shell.SetParent(barrel, false);
        shell.SetLocalPositionAndRotation(new Vector3(0f, 0f, glowSpan.x), Quaternion.Euler(90f, 0f, 0f));
        shell.localScale = new Vector3(glowWidth, glowSpan.y * 0.5f, glowWidth);
        shell.gameObject.AddComponent<MeshFilter>().sharedMesh = glowMesh;
        barrelGlow = shell.gameObject.AddComponent<MeshRenderer>();
        barrelGlow.sharedMaterial = glowMaterial;
        barrelGlow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        barrelGlow.receiveShadows = false;
        barrelGlow.enabled = false;
    }

    void ShowGlow(float level)
    {
        bool show = level > 0.01f;
        if (show) EnsureGlow();
        if (barrelGlow == null) return;
        if (barrelGlow.enabled != show) barrelGlow.enabled = show;
        if (!show) return;
        glowBlock ??= new MaterialPropertyBlock();
        Color c = glowColour * level;
        glowBlock.SetColor(EmissionColor, c);
        glowBlock.SetColor(BaseColor, new Color(glowColour.r, glowColour.g, glowColour.b, 0.5f * level));
        barrelGlow.SetPropertyBlock(glowBlock);
    }

    /// <summary>The vents hiss: a puff of steam from each, going the way it points. Once per shot.</summary>
    public void Vent()
    {
        if (Time.time - ventedAt < 0.2f || vents == null) return;
        ventedAt = Time.time;
        foreach (Transform v in vents)
        {
            if (v == null) continue;
            for (int i = 0; i < 3; i++)
                CannonEffects.Puff(v.position + Random.insideUnitSphere * 0.05f, v.forward * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 0.5f,
                              Random.Range(0.18f, 0.3f) * scale, Random.Range(0.7f, 1.2f), new Color(0.85f, 0.88f, 0.92f, 0.5f));
        }
    }

    /// <summary>The shot has gone: the barrel slides back, the glow jumps, the muzzle flashes and the shockwave goes out. Seconds is the recovery.</summary>
    public void Fired(float recovery)
    {
        recoverSeconds = Mathf.Max(0.05f, recovery);
        sinceShot = 0f;
        glow = 1f;
        EnsureEffects();
        flashAge = 0f;
        flashing = true;

        Transform m = Muzzle;
        // Hot gas and smoke at the muzzle, thrown ahead of it (the ship has left it behind by the time it clears).
        for (int i = 0; i < 5; i++)
            CannonEffects.Puff(m.position + m.forward * Random.Range(0f, 0.6f) + Random.insideUnitSphere * 0.1f,
                          m.forward * Random.Range(3f, 9f) + Random.insideUnitSphere * 1.5f,
                          Random.Range(0.3f, 0.6f) * scale, Random.Range(1.2f, 2.2f), new Color(0.55f, 0.52f, 0.5f, 0.55f));
        CannonEffects.Flash(m.position + m.forward * 0.3f, 1.1f * scale, 0.1f, new Color(1f, 0.7f, 0.3f, 1f));
        CannonEffects.Sparks(m.position, m.forward, 14f, 10, new Color(1f, 0.75f, 0.35f, 1f));
    }

    float flashAge;
    bool flashing;

    void EnsureEffects()
    {
        if (flash != null) return;
        Transform m = Muzzle;

        flash = new GameObject("Muzzle flash").transform;
        flash.SetParent(m, false);
        flash.localPosition = new Vector3(0f, 0f, 0.15f);
        if (CannonEffects.Ready)
        {
            flash.gameObject.AddComponent<MeshFilter>().sharedMesh = CannonEffects.SphereMesh;
            flashRenderer = flash.gameObject.AddComponent<MeshRenderer>();
            flashRenderer.sharedMaterial = CannonEffects.AdditiveMaterial;
            flashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            flashRenderer.receiveShadows = false;
            flashBlock = new MaterialPropertyBlock();
        }

        var lightObject = new GameObject("Muzzle light");
        lightObject.transform.SetParent(m, false);
        lightObject.transform.localPosition = new Vector3(0f, 0f, 0.6f);
        flashLight = lightObject.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = new Color(1f, 0.7f, 0.35f);
        flashLight.shadows = LightShadows.None;
        flashLight.intensity = 0f;
        flashLight.range = lightRange;

        ring = new GameObject("Shockwave").transform;
        ring.SetParent(m, false);
        ring.localPosition = new Vector3(0f, 0f, 0.4f);
        ringLine = ring.gameObject.AddComponent<LineRenderer>();
        ringLine.useWorldSpace = false; // a circle in the muzzle's own frame: it rides with the ship, and nothing about it is a world position
        ringLine.loop = true;
        ringLine.positionCount = RingPoints;
        for (int i = 0; i < RingPoints; i++)
        {
            float a = i * Mathf.PI * 2f / RingPoints;
            ringLine.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
        ringLine.alignment = LineAlignment.TransformZ;
        ringLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ringLine.receiveShadows = false;
        if (CannonEffects.Ready) ringLine.sharedMaterial = CannonEffects.AdditiveMaterial;
        ringLine.enabled = false;
    }

    void AnimateEffects()
    {
        if (!flashing) return;
        flashAge += Time.deltaTime;
        float f = flashAge / flashSeconds;
        float r = flashAge / ringSeconds;
        if (r >= 1f && f >= 1f)
        {
            flashing = false;
            if (flashRenderer != null) flashRenderer.enabled = false;
            if (flashLight != null) flashLight.intensity = 0f;
            if (ringLine != null) ringLine.enabled = false;
            return;
        }

        if (flashRenderer != null)
        {
            bool on = f < 1f;
            flashRenderer.enabled = on;
            if (on)
            {
                float s = Mathf.Lerp(0.4f, 1.3f, Mathf.Sqrt(f)) * LocalScale;
                flash.localScale = new Vector3(s, s, s * 1.8f); // longer along the barrel
                flashBlock.SetColor(BaseColor, new Color(flashColour.r, flashColour.g, flashColour.b, 1f - f));
                flashRenderer.SetPropertyBlock(flashBlock);
            }
        }
        if (flashLight != null) flashLight.intensity = f < 1f ? lightIntensity * scale * (1f - f) * (1f - f) : 0f;

        if (ringLine != null)
        {
            bool on = r < 1f;
            ringLine.enabled = on;
            if (on)
            {
                float eased = 1f - (1f - r) * (1f - r); // fast out, slowing
                ring.localScale = Vector3.one * Mathf.Lerp(0.3f, ringRadius * LocalScale, eased);
                float fade = 1f - r;
                ringLine.startColor = ringLine.endColor = new Color(ringColour.r, ringColour.g, ringColour.b, fade);
                ringLine.widthMultiplier = Mathf.Lerp(0.18f, 0.03f, r) * Mathf.Sqrt(scale);
            }
        }
    }

    void OnDisable()
    {
        flashing = false;
        if (flashRenderer != null) flashRenderer.enabled = false;
        if (flashLight != null) flashLight.intensity = 0f;
        if (ringLine != null) ringLine.enabled = false;
    }
}
