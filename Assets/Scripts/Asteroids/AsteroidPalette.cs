using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// What one body is made of: up to twelve kinds of matter (asteroids use six). Slot 0 fills whatever
/// the others leave (BODIES.md: an asteroid has one natural material and 2-5 elements).
/// Each slot's share lives in Voxelica dimension slot + 1, and this component tells the asteroid
/// shader which texture each slot uses. Earlier element slots claim rock first, so put rare ones first.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(AsteroidBody))]
public class AsteroidPalette : MonoBehaviour
{
    [Tooltip("Slot 0 fills whatever the others leave. Up to 12 entries; earlier slots claim rock first.")]
    [SerializeField] List<Matter> slots = new List<Matter> { Matter.Regolith, Matter.Gold, Matter.Iron };

    static readonly Matter[] defaultPalette = { Matter.Regolith, Matter.Gold, Matter.Iron };
    static readonly int Slots0Id = Shader.PropertyToID("_SlotMatter0");
    static readonly int Slots1Id = Shader.PropertyToID("_SlotMatter1");
    static readonly int Slots2Id = Shader.PropertyToID("_SlotMatter2");
    static readonly Dictionary<VoxelGenerator, AsteroidPalette> cache = new Dictionary<VoxelGenerator, AsteroidPalette>();

    readonly List<Renderer> renderers = new List<Renderer>();
    MaterialPropertyBlock block;
    Matter[] array;

    public IReadOnlyList<Matter> Slots => slots;
    public int Count => Mathf.Min(slots.Count, AsteroidOres.MaxSlots);

    /// <summary>The palette of the body this generator belongs to (Regolith, Gold, Iron if it has none).</summary>
    public static Matter[] For(VoxelGenerator generator)
    {
        if (generator == null) return defaultPalette;
        if (Application.isPlaying) Prune();
        if (!cache.TryGetValue(generator, out AsteroidPalette palette) || palette == null)
        {
            palette = generator.GetComponentInParent<AsteroidPalette>();
            cache[generator] = palette;
        }
        return palette != null ? palette.ToArray() : defaultPalette;
    }

    Matter[] ToArray()
    {
        if (array == null || array.Length != Count)
            array = new Matter[Count];
        for (int i = 0; i < array.Length; i++) array[i] = slots[i];
        return array.Length > 0 ? array : defaultPalette;
    }

    /// <summary>Which kind of matter a palette slot holds, or null if the slot is unused.</summary>
    public Matter? SlotMatter(int slot) => slot < Count ? slots[slot] : (Matter?)null;

    /// <summary>Picks one natural material plus 2-5 distinct elements, rarest first (an asteroid, per BODIES.md).</summary>
    public void Randomize(System.Random random)
    {
        var naturals = new List<Matter>();
        var elements = new List<Matter>();
        for (int i = 0; i < AsteroidOres.MatterCount; i++)
        {
            Matter m = MatterInfo.OfBodySlice(i);
            if (!MatterInfo.IsOre(m)) continue; // a random test palette: no gases, no rare materials
            (AsteroidOres.IsNatural(m) ? naturals : elements).Add(m);
        }
        int count = random.Next(2, AsteroidOres.MaxAsteroidSlots);
        var picked = new List<Matter>();
        for (int i = 0; i < count; i++)
        {
            int index = random.Next(elements.Count);
            picked.Add(elements[index]);
            elements.RemoveAt(index);
        }
        // Rare elements claim rock first, otherwise the common ones would leave nothing for them.
        picked.Sort((a, b) => Rarity(a).CompareTo(Rarity(b)));
        slots.Clear();
        slots.Add(naturals[random.Next(naturals.Count)]);
        slots.AddRange(picked);
        array = null;
    }

    /// <summary>How rich each slot is, as a multiplier on the ore's usual abundance (null: all 1). Set by the asteroid generator, so a field's elements are richer than the usual.</summary>
    public IReadOnlyList<float> Richness => richness;
    [System.NonSerialized] float[] richness;

    /// <summary>Sets how rich each slot is (1 is the ore's usual share). Call before the body generates.</summary>
    public void SetRichness(float[] perSlot) => richness = perSlot;

    /// <summary>The richness of one slot of the body this generator belongs to (1 when the body sets none).</summary>
    public static float RichnessFor(VoxelGenerator generator, int slot)
    {
        if (generator == null) return 1f;
        if (Application.isPlaying) Prune();
        if (!cache.TryGetValue(generator, out AsteroidPalette palette) || palette == null)
        {
            palette = generator.GetComponentInParent<AsteroidPalette>();
            cache[generator] = palette;
        }
        return palette != null && palette.richness != null && slot < palette.richness.Length ? palette.richness[slot] : 1f;
    }

    static int lastPrune;

    /// <summary>Forgets the generators that are gone (bodies come and go while the asteroid streamer runs).</summary>
    static void Prune()
    {
        if (Time.frameCount - lastPrune < 600) return;
        lastPrune = Time.frameCount;
        var dead = new List<VoxelGenerator>();
        foreach (KeyValuePair<VoxelGenerator, AsteroidPalette> kv in cache) if (kv.Key == null) dead.Add(kv.Key);
        foreach (VoxelGenerator key in dead) cache.Remove(key);
    }

    /// <summary>Sets the palette directly (slot 0 first).</summary>
    public void Set(IEnumerable<Matter> matter)
    {
        slots.Clear();
        slots.AddRange(matter);
        if (slots.Count > AsteroidOres.MaxSlots) slots.RemoveRange(AsteroidOres.MaxSlots, slots.Count - AsteroidOres.MaxSlots);
        array = null;
    }

    static int Rarity(Matter m) => AsteroidFamily.Rarity(m);

    [ContextMenu("Randomize Palette")]
    void RandomizeFromMenu()
    {
        Randomize(new System.Random());
        OnValidate();
    }

    void OnValidate()
    {
        if (slots.Count > AsteroidOres.MaxSlots) slots.RemoveRange(AsteroidOres.MaxSlots, slots.Count - AsteroidOres.MaxSlots);
        if (slots.Count == 0) slots.Add(Matter.Regolith);
        array = null;
        if (!isActiveAndEnabled) return;
        AsteroidPoly poly = FindAnyObjectByType<AsteroidPoly>();
        if (poly != null) poly.ApplyNow(); // regenerate with the new palette
    }

    // The shader reads which texture each slot uses from a property block on each hull piece's renderer. A renderer
    // keeps its block, so a piece is coloured once, when it first gets a mesh (ColliderBaker.MeshChanged; pieces the
    // hull makes anew, splits included, have none yet), and every piece again only when the slots change. Pushing it
    // to every renderer every frame cost 30+ ms on a big planet, and on every hierarchy change ~17 ms while one rebuilt.
    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Palette.LateUpdate");
    static bool listening;

    void OnEnable()
    {
        if (listening) return;
        listening = true;
        ColliderBaker.MeshChanged += Colour;
    }

    static void Colour(VoxelPiece piece)
    {
        MeshRenderer r = piece.meshrenderer;
        if (r == null || r.HasPropertyBlock()) return;
        AsteroidPalette palette = piece.GetComponentInParent<AsteroidPalette>();
        if (palette != null) palette.Stamp(r);
    }

    void Stamp(Renderer r)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetVector(Slots0Id, new Vector4(Slot(0), Slot(1), Slot(2), Slot(3)));
        block.SetVector(Slots1Id, new Vector4(Slot(4), Slot(5), Slot(6), Slot(7)));
        block.SetVector(Slots2Id, new Vector4(Slot(8), Slot(9), Slot(10), Slot(11)));
        r.SetPropertyBlock(block);
    }

    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        Vector4 s0 = new Vector4(Slot(0), Slot(1), Slot(2), Slot(3));
        Vector4 s1 = new Vector4(Slot(4), Slot(5), Slot(6), Slot(7));
        Vector4 s2 = new Vector4(Slot(8), Slot(9), Slot(10), Slot(11));
        if (applied && s0 == appliedS0 && s1 == appliedS1 && s2 == appliedS2) return;
        applied = true;
        appliedS0 = s0; appliedS1 = s1; appliedS2 = s2;
        GetComponentsInChildren(true, renderers);
        foreach (Renderer r in renderers)
            if (r is MeshRenderer && r.GetComponent<VoxelPiece>() != null) Stamp(r);
        renderers.Clear(); // only a scratch list: don't keep the body's renderers (and what they reference) alive between changes
    }

    void OnDestroy()
    {
        renderers.Clear();
        if (cache.Count == 0) return;
        List<VoxelGenerator> mine = null;
        foreach (KeyValuePair<VoxelGenerator, AsteroidPalette> kv in cache)
            if (kv.Value == this) (mine ??= new List<VoxelGenerator>()).Add(kv.Key);
        if (mine != null) foreach (VoxelGenerator key in mine) cache.Remove(key);
    }

    Vector4 appliedS0, appliedS1, appliedS2;
    bool applied;

    float Slot(int i) => i < Count ? MatterInfo.BodySlice(slots[i]) : -1f; // the shader's texture slice
}
