using UnityEngine;

/// <summary>
/// The look of one ship part: a box mesh at the part's exact size plus a few primitive details (made by Stardust/Build Game Scene
/// as a prefab per kind). Its origin is the middle of the part's box and it faces +Z (the thruster's nozzle is on the -Z side, the
/// tractor's emitter on +Z); the assembly turns and places it. This switches the look between built, scaffold and the build ghost,
/// shows a thruster's flame and whether its exhaust is blocked, and how hot the part is: a glow shell just outside its box turns from dull
/// red at 100°C to bright orange-white at its shutdown temperature, and a part that has shut down shows a dark red pulse (see SetHeat).
/// </summary>
public class PartView : MonoBehaviour
{
    [SerializeField] PartKind kind;
    [Tooltip("The thruster's nozzle: turns the blocked material when the cell behind it is filled.")]
    [SerializeField] Renderer nozzle;
    [SerializeField] Material blockedMaterial;
    [Tooltip("The thruster's flame, scaled by how hard it fires.")]
    [SerializeField] Transform flame;
    [Tooltip("The tractor beam's emitter: the beam starts here and points along its +Z.")]
    [SerializeField] Transform emitter;
    [Tooltip("A see-through shell just outside the part's box, lit by its heat (made by Stardust/Build Game Scene). Hidden while the part is cool.")]
    [SerializeField] Renderer heatGlow;

    Renderer[] renderers;
    Material[][] original;
    Material nozzleOriginal;
    MaterialPropertyBlock block;
    Collider[] colliders;
    bool blocked, visible = true;
    float flameLevel;
    Vector3 flameScale = Vector3.one;
    MaterialPropertyBlock glowBlock;
    float glow;
    bool shutdown;

    /// <summary>The glow of a part just starting to heat, dull red.</summary>
    static readonly Color Dull = new Color(0.6f, 0.08f, 0.02f);
    /// <summary>The glow of a part at about two thirds of the way to shutdown, orange.</summary>
    static readonly Color Orange = new Color(1f, 0.42f, 0.05f);
    /// <summary>The glow of a part at its shutdown temperature, near white.</summary>
    static readonly Color Bright = new Color(1f, 0.92f, 0.7f);
    /// <summary>The look of a shut-down part: dark red, pulsing.</summary>
    static readonly Color Dead = new Color(0.45f, 0.02f, 0.02f);
    const float PulseHz = 1.5f;

    public PartKind Kind => kind;
    /// <summary>The part this shows; null for a ghost.</summary>
    public ShipPart Part { get; set; }
    public Transform Emitter => emitter != null ? emitter : transform;
    public bool Blocked => blocked;

    void Awake()
    {
        Capture();
        enabled = false; // Update only runs while the part is shut down, to pulse
    }

    void Capture()
    {
        if (renderers != null) return;
        var all = GetComponentsInChildren<Renderer>(true);
        var list = new System.Collections.Generic.List<Renderer>(all.Length);
        foreach (Renderer r in all) if (r != heatGlow) list.Add(r); // the heat shell has its own block and isn't tinted, hidden or re-materialled with the body
        renderers = list.ToArray();
        if (heatGlow != null) { glowBlock = new MaterialPropertyBlock(); heatGlow.enabled = false; }
        original = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) original[i] = renderers[i].sharedMaterials;
        colliders = GetComponentsInChildren<Collider>(true);
        if (nozzle != null) nozzleOriginal = nozzle.sharedMaterial;
        if (flame != null) { flameScale = flame.localScale; flame.gameObject.SetActive(false); }
        block = new MaterialPropertyBlock();
    }

    /// <summary>Draws every renderer with one material (the scaffold's or the ghost's), whatever it normally has.</summary>
    public void ShowMaterial(Material material)
    {
        Capture();
        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] set = new Material[renderers[i].sharedMaterials.Length];
            for (int m = 0; m < set.Length; m++) set[m] = material;
            renderers[i].sharedMaterials = set;
        }
    }

    /// <summary>Back to the part's own materials (built).</summary>
    public void ShowBuilt()
    {
        Capture();
        for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = original[i];
        ClearTint();
        SetBlocked(blocked, true);
    }

    /// <summary>Tints the renderers' colour (alpha too): the scaffold fills in as it builds.</summary>
    public void SetTint(Color color)
    {
        Capture();
        block.SetColor("_BaseColor", color);
        foreach (Renderer r in renderers) r.SetPropertyBlock(block);
    }

    public void ClearTint()
    {
        Capture();
        foreach (Renderer r in renderers) r.SetPropertyBlock(null);
    }

    public void SetBlocked(bool isBlocked, bool force = false)
    {
        Capture();
        if (blocked == isBlocked && !force) return;
        blocked = isBlocked;
        if (nozzle != null && blockedMaterial != null) nozzle.sharedMaterial = isBlocked ? blockedMaterial : nozzleOriginal;
        if (isBlocked) SetFlame(0f);
    }

    /// <summary>Shows or hides the part's renderers (the grinder's own rig draws the built grinder instead of its prefab).</summary>
    public void SetVisible(bool show)
    {
        Capture();
        visible = show;
        foreach (Renderer r in renderers) r.enabled = show;
    }

    public void SetCollidersEnabled(bool on)
    {
        Capture();
        foreach (Collider c in colliders) c.enabled = on;
    }

    /// <summary>
    /// How hot the part is: Glow is 0 to 1 from 100°C up to its shutdown temperature (the shell goes from dull red through orange to
    /// near white, and gets more opaque), and a part that has Shutdown set shows a pulsing dark red instead. Cheap to call often.
    /// </summary>
    public void SetHeat(float level, bool isShutdown)
    {
        if (heatGlow == null) return;
        Capture();
        level = Mathf.Round(Mathf.Clamp01(level) * 32f) / 32f;
        if (level == glow && isShutdown == shutdown) return;
        glow = level;
        shutdown = isShutdown;
        enabled = shutdown;
        ShowHeat(0.5f);
    }

    void Update() => ShowHeat(0.5f + 0.5f * Mathf.Sin(Time.time * PulseHz * 2f * Mathf.PI));

    /// <summary>Draws the shell: hot colour by Glow, or the shut-down pulse (Pulse 0 to 1).</summary>
    void ShowHeat(float pulse)
    {
        bool on = shutdown || glow > 0f;
        if (heatGlow.enabled != on) heatGlow.enabled = on;
        if (!on) return;
        Color colour, emission;
        if (shutdown)
        {
            colour = new Color(Dead.r, Dead.g, Dead.b, Mathf.Lerp(0.3f, 0.7f, pulse));
            emission = Dead * Mathf.Lerp(0.2f, 1.2f, pulse);
        }
        else
        {
            Color hue = glow < 0.6f ? Color.Lerp(Dull, Orange, glow / 0.6f) : Color.Lerp(Orange, Bright, (glow - 0.6f) / 0.4f);
            colour = new Color(hue.r, hue.g, hue.b, Mathf.Lerp(0.12f, 0.5f, glow));
            emission = hue * Mathf.Lerp(0.4f, 3f, glow);
        }
        glowBlock.SetColor("_BaseColor", colour);
        glowBlock.SetColor("_EmissionColor", emission);
        heatGlow.SetPropertyBlock(glowBlock);
    }

    /// <summary>How hard the thruster fires, 0 to 1 (its flame grows).</summary>
    public void SetFlame(float level)
    {
        if (flame == null) return;
        Capture();
        level = blocked || !visible ? 0f : Mathf.Clamp01(level);
        if (Mathf.Approximately(level, flameLevel)) return;
        flameLevel = level;
        bool on = level > 0.02f;
        if (flame.gameObject.activeSelf != on) flame.gameObject.SetActive(on);
        if (on) flame.localScale = new Vector3(flameScale.x * (0.6f + 0.4f * level), flameScale.y * (0.6f + 0.4f * level), flameScale.z * level);
    }
}
