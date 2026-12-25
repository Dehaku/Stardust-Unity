using UnityEngine;

/// <summary>
/// The look of one ship part: a box mesh at the part's exact size plus a few primitive details (made by Stardust/Build Game Scene
/// as a prefab per kind). Its origin is the middle of the part's box and it faces +Z (the thruster's nozzle is on the -Z side, the
/// tractor's emitter on +Z); the assembly turns and places it. This switches the look between built, scaffold and the build ghost,
/// shows a thruster's flame and whether its exhaust is blocked, and how hot the part is: a glow shell just outside its box turns from dull
/// red at 100°C to bright orange-white at its shutdown temperature, and a part that has shut down shows a dark red pulse (see SetHeat).
/// The heat overlay (SetHeatOverlay) draws a built part in one flat glowing colour by temperature instead of its own look (see SetOverlayHeat).
/// </summary>
public class PartView : MonoBehaviour
{
    [SerializeField] PartKind kind;
    [Tooltip("The thruster's nozzle: turns the blocked material when the cell behind it is filled.")]
    [SerializeField] Renderer nozzle;
    [SerializeField] Material blockedMaterial;
    [Tooltip("The thruster's flame, scaled by how hard it fires.")]
    [SerializeField] Transform flame;
    /// <summary>The flame is a glow round the part (an omni-thruster): it grows evenly with the throttle instead of stretching along Z.</summary>
    [SerializeField] bool flameEvenly;
    [Tooltip("How big an even flame is when it is only just on, as a share of its full size (a glow held in a cage hardly grows).")]
    [SerializeField, Range(0f, 1f)] float flameFrom = 0.4f;

    /// <summary>A model of its own for the bigger tiers.</summary>
    [System.Serializable]
    public struct TierLook
    {
        public GameObject look;
        [Tooltip("The first tier drawn with it.")]
        public int fromTier;
    }
    [Tooltip("Parts with different models for bigger tiers (the Storage bay), smallest first: the last one whose tier is reached is shown. Empty: one model, scaled.")]
    [SerializeField] TierLook[] tierLooks;

    [Tooltip("The towing tether's emitter: the beam starts here and points along its +Z.")]
    [SerializeField] Transform emitter;
    [Tooltip("A see-through shell just outside the part's box, lit by its heat (made by Stardust/Build Game Scene). Hidden while the part is cool.")]
    [SerializeField] Renderer heatGlow;
    [Tooltip("An arrow along the way a thruster pushes, hidden on the ship and shown on build ghosts (made by Stardust/Build Game Scene).")]
    [SerializeField] GameObject thrustArrow;
    /// <summary>The thrust arrow (thrusters only): build mode copies it for its forward arrow.</summary>
    public GameObject ThrustArrowTemplate => thrustArrow;
    [Tooltip("The one glowing material every built part is drawn with while the heat overlay is on; its colour comes from a property block (made by Stardust/Build Game Scene).")]
    [SerializeField] Material overlayMaterial;

    Renderer[] renderers;
    Material[][] original;
    Material nozzleOriginal;
    MaterialPropertyBlock block;
    Collider[] colliders;
    bool blocked, visible = true, tierSet;
    float flameLevel;
    Vector3 flameScale = Vector3.one;
    MaterialPropertyBlock glowBlock;
    float glow;
    bool shutdown;

    /// <summary>How a renderer takes part in the heat overlay.</summary>
    enum OverlayRole : byte { Paint, Keep, Hide }
    OverlayRole[] roles;
    Material[][] overlaySets;
    MaterialPropertyBlock overlayBlock;
    bool overlayOn, overlayApplied, tinted, paintValid, overlayDown;
    float overlayFraction;
    Color lastPaint, tintColor;

    /// <summary>The glow of a part just starting to heat, dull red.</summary>
    static readonly Color Dull = new Color(0.6f, 0.08f, 0.02f);
    /// <summary>The glow of a part at about two thirds of the way to shutdown, orange.</summary>
    static readonly Color Orange = new Color(1f, 0.42f, 0.05f);
    /// <summary>The glow of a part at its shutdown temperature, near white.</summary>
    static readonly Color Bright = new Color(1f, 0.92f, 0.7f);
    /// <summary>The look of a shut-down part: dark red, pulsing.</summary>
    static readonly Color Dead = new Color(0.45f, 0.02f, 0.02f);
    const float PulseHz = 1.5f;
    /// <summary>How much of the heat colour the overlay's lit base takes (the rest is its glow), so the ship keeps some shading.</summary>
    const float OverlayBase = 0.3f;

    public PartKind Kind => kind;
    /// <summary>The tier this look is sized for (see SetTier).</summary>
    public int Tier { get; private set; } = 1;
    /// <summary>The scale the look's root has at its tier: the tier's box over the tier 1 box on each axis (one for a cargo bay, whose pieces are placed instead).</summary>
    public Vector3 TierScale { get; private set; } = Vector3.one;
    /// <summary>The part this shows; null for a ghost.</summary>
    public ShipPart Part { get; set; }
    public Transform Emitter => emitter != null ? emitter : transform;
    public bool Blocked => blocked;
    /// <summary>Half the part's biggest side in metres, from its drawn pieces (the part panels keep clear of it). Cheap enough to ask once a frame per open panel.</summary>
    public float ApproxRadius
    {
        get
        {
            Capture();
            bool any = false;
            Bounds b = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return 0.5f;
            Vector3 e = b.extents;
            return Mathf.Max(0.25f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
        }
    }
    /// <summary>Its pieces are being put together or taken off by a drone (PartAssembler): its own renderers are the assembler's to show.</summary>
    public bool Assembling
    {
        get => assembling;
        set
        {
            if (assembling == value) return;
            Capture();
            assembling = value;
            if (value)
            {
                for (int i = 0; i < renderers.Length; i++) { renderers[i].sharedMaterials = original[i]; renderers[i].SetPropertyBlock(null); }
                overlayApplied = tinted = paintValid = false;
                if (heatGlow != null) heatGlow.enabled = false;
            }
            else { RefreshOverlay(); if (heatGlow != null) ShowHeat(0.5f); }
        }
    }
    bool assembling;

    /// <summary>Whether a drone's work on it can be shown piece by piece (not a part something else draws, as the grinder's rig does).</summary>
    public bool CanAssemble => visible && !assembling;

    /// <summary>The renderers a drone puts in place: what is drawn of the part now, but for its flame and the grinder's harvest zone.</summary>
    public void AssemblySources(System.Collections.Generic.List<Renderer> list)
    {
        Capture();
        list.Clear();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (roles[i] != OverlayRole.Paint || !(r is MeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null && original[i].Length > 0 && original[i][0] != null) list.Add(r);
        }
    }

    /// <summary>A renderer's own materials, whatever it is drawn with now.</summary>
    public Material[] MaterialsOf(Renderer r)
    {
        Capture();
        int i = System.Array.IndexOf(renderers, r);
        return i >= 0 ? original[i] : r.sharedMaterials;
    }

    /// <summary>Stops the piece by piece look, if it is on.</summary>
    void EndAssembly() { if (assembling && TryGetComponent(out PartAssembler a)) a.End(); }

    /// <summary>True while the heat overlay is drawing this part (it is built and the overlay is on).</summary>
    public bool OverlayShown => overlayApplied;

    void Awake()
    {
        Capture();
        enabled = false; // Update only runs while the part is shut down, to pulse
    }

    /// <summary>
    /// Sizes the look for a tier: the tier 1 look scaled to the tier's box (a flat part grows only in width). A cargo bay's pieces are
    /// moved instead of scaled, so its walls stay a cell thick (CargoBayShape). Nothing happens when the tier is the one shown already.
    /// </summary>
    public void SetTier(int tier)
    {
        PartDef def = PartDef.Of(kind);
        tier = def.ClampTier(tier);
        if (tierSet && tier == Tier) return;
        tierSet = true;
        Tier = tier;
        if (tierLooks != null && tierLooks.Length > 0)
        {
            int shown = 0;
            for (int i = 1; i < tierLooks.Length; i++) if (tier >= tierLooks[i].fromTier) shown = i;
            for (int i = 0; i < tierLooks.Length; i++) if (tierLooks[i].look != null) tierLooks[i].look.SetActive(i == shown);
        }
        Int3 one = def.Size, size = def.SizeAt(tier);
        if (kind == PartKind.CargoBay)
        {
            TierScale = Vector3.one;
            CargoBayShape.Fit(transform, size);
        }
        else TierScale = new Vector3((float)size.X / one.X, (float)size.Y / one.Y, (float)size.Z / one.Z);
        transform.localScale = TierScale;
    }

    void Capture()
    {
        if (renderers != null) return;
        var all = GetComponentsInChildren<Renderer>(true);
        var list = new System.Collections.Generic.List<Renderer>(all.Length);
        foreach (Renderer r in all)
            if (r != heatGlow && (thrustArrow == null || !r.transform.IsChildOf(thrustArrow.transform))) list.Add(r); // the heat shell and the thrust arrow keep their own look
        renderers = list.ToArray();
        if (heatGlow != null) { glowBlock = new MaterialPropertyBlock(); heatGlow.enabled = false; }
        original = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) original[i] = renderers[i].sharedMaterials;
        colliders = GetComponentsInChildren<Collider>(true);
        if (nozzle != null) nozzleOriginal = nozzle.sharedMaterial;
        if (flame != null) { flameScale = flame.localScale; flame.gameObject.SetActive(false); }
        block = new MaterialPropertyBlock();
        overlayBlock = new MaterialPropertyBlock();
        roles = new OverlayRole[renderers.Length];
        overlaySets = new Material[renderers.Length][];
        Vector3 half = new Vector3(PartDef.Of(kind).Size.X, PartDef.Of(kind).Size.Y, PartDef.Of(kind).Size.Z) * 0.5f;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (flame != null && renderers[i].transform.IsChildOf(flame)) roles[i] = OverlayRole.Keep; // the flame keeps its own look
            else if (kind == PartKind.Grinder)
            {
                // The grinder's prefab has a harvest zone block out in front of its box: the overlay colours the box only.
                Vector3 centre = transform.InverseTransformPoint(renderers[i].bounds.center);
                if (Mathf.Abs(centre.x) > half.x || Mathf.Abs(centre.y) > half.y || Mathf.Abs(centre.z) > half.z) roles[i] = OverlayRole.Hide;
            }
        }
    }

    /// <summary>Draws every renderer with one material (the scaffold's or the ghost's), whatever it normally has.</summary>
    public void ShowMaterial(Material material)
    {
        Capture();
        EndAssembly();
        overlayApplied = false;
        paintValid = false;
        UpdatePulse();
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
        EndAssembly();
        overlayApplied = false; // the originals come back whole; the overlay is put on again below if it is on
        paintValid = false;
        for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = original[i];
        ApplyVisibility();
        ClearTint();
        SetBlocked(blocked, true);
        RefreshOverlay();
    }

    /// <summary>Shows the thrust arrow (build ghosts of thrusters). Does nothing on parts without one.</summary>
    public void ShowThrustArrow(bool show)
    {
        if (thrustArrow != null && thrustArrow.activeSelf != show) thrustArrow.SetActive(show);
    }

    /// <summary>Tints the renderers' colour (alpha too): the scaffold fills in as it builds.</summary>
    public void SetTint(Color color)
    {
        Capture();
        if (assembling) return; // its pieces show the work
        tinted = true;
        tintColor = color;
        paintValid = false;
        block.Clear();
        block.SetColor("_BaseColor", color);
        if (overlayApplied) block.SetColor("_EmissionColor", new Color(color.r, color.g, color.b, 1f) * 0.6f); // a part being taken off still reddens in the heat view
        foreach (Renderer r in renderers) r.SetPropertyBlock(block);
    }

    public void ClearTint()
    {
        Capture();
        tinted = false;
        paintValid = false;
        foreach (Renderer r in renderers) r.SetPropertyBlock(null);
        if (overlayApplied) PaintOverlay(0.5f);
    }

    public void SetBlocked(bool isBlocked, bool force = false)
    {
        Capture();
        if (blocked == isBlocked && !force) return;
        blocked = isBlocked;
        if (nozzle != null && blockedMaterial != null && !overlayApplied) nozzle.sharedMaterial = isBlocked ? blockedMaterial : nozzleOriginal;
        if (isBlocked) SetFlame(0f);
    }

    /// <summary>Shows or hides the part's renderers (the grinder's own rig draws the built grinder instead of its prefab).</summary>
    public void SetVisible(bool show)
    {
        Capture();
        visible = show;
        ApplyVisibility();
    }

    /// <summary>Shows each renderer as it should be: all follow SetVisible, except that while the overlay draws the part its Hide renderers are off and the rest are on.</summary>
    void ApplyVisibility()
    {
        if (assembling) return;
        for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = overlayApplied ? roles[i] != OverlayRole.Hide : visible;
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
        UpdatePulse();
        ShowHeat(0.5f);
    }

    /// <summary>Update only runs while something pulses: a shut-down part's glow shell, or its overlay colour.</summary>
    void UpdatePulse() => enabled = (heatGlow != null && shutdown) || (overlayApplied && overlayDown);

    void Update()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * PulseHz * 2f * Mathf.PI);
        if (overlayApplied) PaintOverlay(pulse);
        else ShowHeat(pulse);
    }

    // ------------------------------------------------------------------ the heat overlay

    /// <summary>
    /// Switches the heat overlay on or off for this part. While on, a built part (not a scaffold or a ghost) is drawn with the shared
    /// overlay material in a colour by its temperature (SetOverlayHeat) instead of its own look, and its heat shell is hidden; off, everything
    /// comes back as it was. Cheap to call every time: nothing happens unless the state changed.
    /// </summary>
    public void SetHeatOverlay(bool on)
    {
        if (overlayOn == on) return;
        Capture();
        overlayOn = on;
        RefreshOverlay();
    }

    /// <summary>
    /// The part's heat for the overlay: Fraction is 0 at ambient up to 1 at its shutdown temperature (ShipThermal.Fraction), and a part that
    /// has shut down pulses magenta. Cheap to call often: the colour is only redrawn when it changes.
    /// </summary>
    public void SetOverlayHeat(float fraction, bool isShutdown)
    {
        fraction = Mathf.Round(Mathf.Clamp01(fraction) * 64f) / 64f;
        if (fraction == overlayFraction && isShutdown == overlayDown) return;
        overlayFraction = fraction;
        overlayDown = isShutdown;
        if (!overlayApplied) return;
        UpdatePulse();
        PaintOverlay(0.5f);
    }

    /// <summary>Puts the overlay on or takes it off to match what is wanted (it is on, and the part is built).</summary>
    void RefreshOverlay()
    {
        Capture();
        bool want = overlayOn && !assembling && overlayMaterial != null && Part != null && Part.Built;
        if (want == overlayApplied) return;
        overlayApplied = want;
        paintValid = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (roles[i] != OverlayRole.Paint) continue;
            if (!want) { renderers[i].sharedMaterials = original[i]; continue; }
            Material[] set = overlaySets[i];
            if (set == null)
            {
                set = new Material[original[i].Length];
                for (int m = 0; m < set.Length; m++) set[m] = overlayMaterial;
                overlaySets[i] = set;
            }
            renderers[i].sharedMaterials = set;
        }
        ApplyVisibility();
        if (!want) SetBlocked(blocked, true); // the nozzle's blocked look goes back on
        UpdatePulse();
        if (heatGlow != null) ShowHeat(0.5f);
        if (tinted) SetTint(tintColor); // a part being taken off keeps its removal tint
        else if (want) PaintOverlay(0.5f);
        else foreach (Renderer r in renderers) r.SetPropertyBlock(null);
    }

    /// <summary>Colours the overlay: the heat colour by fraction (or the shut-down pulse, Pulse 0 to 1) as a dim lit base plus a glow. A removal tint is left alone.</summary>
    void PaintOverlay(float pulse)
    {
        if (tinted) return;
        Vec3 rgb = overlayDown ? HeatPalette.ShutdownRgb(pulse) : HeatPalette.Rgb(overlayFraction);
        var colour = new Color(rgb.X, rgb.Y, rgb.Z, 1f);
        if (paintValid && colour == lastPaint) return;
        paintValid = true;
        lastPaint = colour;
        overlayBlock.SetColor("_BaseColor", new Color(rgb.X * OverlayBase, rgb.Y * OverlayBase, rgb.Z * OverlayBase, 1f));
        overlayBlock.SetColor("_EmissionColor", colour);
        for (int i = 0; i < renderers.Length; i++)
            if (roles[i] == OverlayRole.Paint) renderers[i].SetPropertyBlock(overlayBlock);
    }

    /// <summary>Draws the shell: hot colour by Glow, or the shut-down pulse (Pulse 0 to 1).</summary>
    void ShowHeat(float pulse)
    {
        bool on = !overlayApplied && !assembling && (shutdown || glow > 0f); // the overlay colours the part itself: no shell on top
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
    /// <summary>The flame's current level, 0 to 1 (what SetFlame last set).</summary>
    public float FlameLevel => flameLevel;

    public void SetFlame(float level)
    {
        if (flame == null) return;
        Capture();
        level = blocked || !visible ? 0f : Mathf.Clamp01(level);
        if (Mathf.Approximately(level, flameLevel)) return;
        flameLevel = level;
        bool on = level > 0.02f;
        if (flame.gameObject.activeSelf != on) flame.gameObject.SetActive(on);
        if (on && flameEvenly) flame.localScale = flameScale * (flameFrom + (1f - flameFrom) * level);
        else if (on) flame.localScale = new Vector3(flameScale.x * (0.6f + 0.4f * level), flameScale.y * (0.6f + 0.4f * level), flameScale.z * level);
    }
}
