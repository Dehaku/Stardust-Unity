using UnityEngine;

/// <summary>
/// The look of one ship part: a box mesh at the part's exact size plus a few primitive details (made by Stardust/Build Game Scene
/// as a prefab per kind). Its origin is the middle of the part's box and it faces +Z (the thruster's nozzle is on the -Z side, the
/// tractor's emitter on +Z); the assembly turns and places it. This switches the look between built, scaffold and the build ghost,
/// shows a thruster's flame and whether its exhaust is blocked.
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

    Renderer[] renderers;
    Material[][] original;
    Material nozzleOriginal;
    MaterialPropertyBlock block;
    Collider[] colliders;
    bool blocked, visible = true;
    float flameLevel;
    Vector3 flameScale = Vector3.one;

    public PartKind Kind => kind;
    /// <summary>The part this shows; null for a ghost.</summary>
    public ShipPart Part { get; set; }
    public Transform Emitter => emitter != null ? emitter : transform;
    public bool Blocked => blocked;

    void Awake() => Capture();

    void Capture()
    {
        if (renderers != null) return;
        renderers = GetComponentsInChildren<Renderer>(true);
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
