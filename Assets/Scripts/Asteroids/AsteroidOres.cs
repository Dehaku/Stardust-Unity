using System.Collections.Generic;
using Fraktalia.Utility.NativeNoise;
using Fraktalia.VoxelGen;
using UnityEngine;

// The Matter enum lives in Assets/Scripts/Game/Core/Matter.cs (Stardust.Core), so the game logic and its tests can use it.

/// <summary>
/// One place to set what the voxel bodies are made of. Each body has its own palette
/// (AsteroidPalette): up to twelve kinds of matter, stored as shares in Voxelica dimensions 1-12
/// (dimension 0 is the rock density). This object holds how each kind is spread through a body
/// and how it looks. Changing a value regenerates the bodies through Asteroid Poly, which also undoes damage.
/// </summary>
[ExecuteAlways]
public class AsteroidOres : MonoBehaviour
{
    /// <summary>Mass per cubic metre of solid rock (BODIES.md: density is 10 Mass per cubic metre, a block is 1 m).</summary>
    public const float MassPerCubicMetre = 10f;
    /// <summary>Most matter slots a body can have: Voxelica's Multi Texture V2 carries 12 layers to the shader.</summary>
    public const int MaxSlots = 12;
    /// <summary>Asteroids and moons: 1 natural material + up to 5 elements (BODIES.md), a moon's rare material and a trace of a second natural one.</summary>
    public const int MaxAsteroidSlots = 8;
    /// <summary>The kinds of matter bodies are made of, one body slice each (MatterInfo.BodySlice: the ores, then Moovium and Gravitite).</summary>
    public static readonly int MatterCount = MatterInfo.BodySliceCount;
    /// <summary>A natural material's share when a body holds it as a trace (not its bulk): Regolith's own setting is 0, since it is usually the bulk.</summary>
    const float TraceNaturalAbundance = 0.25f;

    public static bool IsNatural(Matter m) => MatterInfo.IsNatural(m);

    /// <summary>Voxelica dimension that holds a palette slot's share.</summary>
    public static int Dimension(int slot) => slot + 1;

    [System.Serializable]
    public class MatterSettings
    {
        [HideInInspector] public string name;
        [Tooltip("Share of the rock it makes up on a body that has it, before the crust and core rules.")]
        [Range(0f, 0.6f)] public float abundance = 0.15f;
        [Tooltip("Rough size of a vein or pocket, in metres.")]
        [Range(0.3f, 10f)] public float veinSize = 2f;
        [Tooltip("Extra toward the core. 0 = even throughout.")]
        [Range(0f, 1f)] public float coreBias;
        [Tooltip("Only appears inside this fraction of the body's radius. 1.2 = anywhere.")]
        [UnityEngine.Serialization.FormerlySerializedAs("coreRadius")]
        [Range(0.1f, 1.2f)] public float outerRadius = 1.2f;
        [Tooltip("Only appears outside this fraction of the body's radius. 0 = right to the core. Use with Outer Radius for a shell, like surface ice.")]
        [Range(0f, 1.1f)] public float innerRadius;
        [Header("Look")]
        public Color uiColor = Color.white;
        [Range(0f, 1f)] public float metallic;
        [Range(0f, 1f)] public float smoothness = 0.3f;

        public MatterSettings() { }
        public MatterSettings(float abundance, float veinSize, float coreBias, float outerRadius, Color uiColor, float metallic, float smoothness, float innerRadius = 0f)
        {
            this.abundance = abundance; this.veinSize = veinSize; this.coreBias = coreBias; this.outerRadius = outerRadius;
            this.uiColor = uiColor; this.metallic = metallic; this.smoothness = smoothness; this.innerRadius = innerRadius;
        }
    }

    [Tooltip("One entry per kind of matter, in Matter order. Slot 0 of a palette fills whatever the others leave, so its spread values are unused there.")]
    [SerializeField] MatterSettings[] matter = Defaults();

    [Header("Crust")]
    [Tooltip("Thickness of the outer crust, as a fraction of the asteroid's radius.")]
    [SerializeField, Range(0f, 0.6f)] float crustThickness = 0.12f;
    [Tooltip("How much of the ore the crust hides. 1 = the crust is pure natural material.")]
    [SerializeField, Range(0f, 1f)] float crustPurity = 0.4f;

    [Header("Edges")]
    [Tooltip("How soft the border between materials is. 0 = hard edges.")]
    [SerializeField, Range(0f, 0.2f)] float edgeSoftness = 0.03f;

    static AsteroidOres active;
    static readonly MatterSettings[] fallback = Defaults();

    static MatterSettings[] Defaults() => new[]
    {
        //                  abundance vein  core  coreR  UI colour                         metal smooth
        new MatterSettings(0f,    2f,   0f,   1.2f, new Color(0.95f, 0.88f, 0.74f), 0f,    0.15f), // Regolith
        new MatterSettings(0.25f, 2.5f, 0.4f, 1.2f, new Color(1.00f, 0.62f, 0.48f), 0.85f, 0.50f), // Iron
        new MatterSettings(0.10f, 1.2f, 0f,   0.8f, new Color(1.00f, 0.86f, 0.30f), 1.00f, 0.75f), // Gold
        new MatterSettings(0.15f, 2.0f, 0.5f, 1.2f, new Color(0.80f, 0.86f, 0.80f), 0.90f, 0.55f), // Nickel
        new MatterSettings(0.12f, 1.5f, 0f,   1.2f, new Color(1.00f, 0.55f, 0.35f), 0.95f, 0.60f), // Copper
        new MatterSettings(0.12f, 2.0f, 0f,   1.2f, new Color(0.62f, 0.74f, 0.95f), 0.80f, 0.45f), // Titanium
        new MatterSettings(0.15f, 1.0f, 0f,   0.85f,new Color(0.92f, 0.94f, 1.00f), 1.00f, 0.80f), // Platinum
        new MatterSettings(0.20f, 3.0f, 0f,   1.2f, new Color(0.55f, 0.62f, 0.85f), 0.30f, 0.75f), // Silicon
        new MatterSettings(0.20f, 3.5f, 0f,   1.2f, new Color(0.62f, 0.62f, 0.66f), 0.00f, 0.25f), // Carbon
        new MatterSettings(0.15f, 2.5f, 0f,   1.2f, new Color(0.90f, 0.90f, 0.86f), 0.55f, 0.35f), // Magnesium
        new MatterSettings(0.15f, 2.5f, 0f,   1.2f, new Color(0.78f, 0.82f, 0.86f), 0.80f, 0.45f), // Aluminum
        new MatterSettings(0.15f, 0.9f, 0f,   0.8f, new Color(0.70f, 1.00f, 0.35f), 0.50f, 0.50f), // Uranium
        new MatterSettings(0.35f, 6.0f, 0.3f, 0.9f, new Color(0.62f, 0.62f, 0.66f), 0.10f, 0.30f), // Basalt
        new MatterSettings(0.30f, 5.0f, 0f,   1.2f, new Color(0.70f, 0.90f, 1.00f), 0.00f, 0.85f, 0.75f), // Water ice: a surface shell
        new MatterSettings(0.15f, 3.0f, 0f,   1.0f, new Color(0.95f, 0.95f, 0.75f), 0.00f, 0.60f, 0.6f),  // Ammonia: under the ice
        Gas(), Gas(),                                                                                   // Hydrogen, Helium
        new MatterSettings(0.12f, 1.5f, 0f,   1.2f, new Color(0.86f, 0.89f, 0.96f), 0.70f, 0.55f), // Lithium
        new MatterSettings(0.12f, 1.0f, 0f,   0.9f, new Color(0.72f, 0.80f, 0.82f), 0.75f, 0.55f), // Beryllium
        new MatterSettings(0.12f, 1.5f, 0f,   1.2f, new Color(0.62f, 0.46f, 0.38f), 0.30f, 0.35f), // Boron
        Gas(), Gas(), Gas(), Gas(),                                                                     // Nitrogen, Oxygen, Fluorine, Neon
        new MatterSettings(0.12f, 2.0f, 0f,   1.2f, new Color(0.92f, 0.42f, 0.36f), 0.00f, 0.30f), // Phosphorus
        new MatterSettings(0.15f, 2.5f, 0f,   1.2f, new Color(0.98f, 0.88f, 0.30f), 0.00f, 0.40f), // Sulfur
        Gas(), Gas(),                                                                                   // Chlorine, Argon
        new MatterSettings(0.12f, 1.5f, 0f,   1.2f, new Color(0.82f, 0.74f, 0.95f), 0.60f, 0.45f), // Potassium
        new MatterSettings(0.18f, 3.0f, 0f,   1.2f, new Color(0.94f, 0.92f, 0.84f), 0.40f, 0.30f), // Calcium
        new MatterSettings(0.12f, 1.5f, 0.3f, 1.2f, new Color(0.78f, 0.86f, 0.98f), 1.00f, 0.80f), // Chromium
        new MatterSettings(0.12f, 2.0f, 0.3f, 1.2f, new Color(0.86f, 0.64f, 0.70f), 0.80f, 0.45f), // Manganese
        new MatterSettings(0.12f, 2.0f, 0f,   1.2f, new Color(0.66f, 0.76f, 0.88f), 0.85f, 0.50f), // Zinc
        new MatterSettings(0.12f, 1.2f, 0.5f, 1.0f, new Color(0.55f, 0.57f, 0.62f), 0.90f, 0.55f), // Tungsten
        new MatterSettings(0.12f, 1.5f, 0.3f, 1.2f, new Color(0.56f, 0.60f, 0.72f), 0.70f, 0.30f), // Lead
        new MatterSettings(0.12f, 1.0f, 0f,   0.85f,new Color(0.90f, 0.85f, 0.66f), 0.90f, 0.65f), // Neodymium
        new MatterSettings(0.08f, 0.8f, 0.4f, 0.9f, new Color(0.98f, 0.45f, 0.86f), 0.20f, 0.85f), // Moovium: rare, deep crystal pockets
        new MatterSettings(0.08f, 0.8f, 0.6f, 0.8f, new Color(0.56f, 0.42f, 1.00f), 0.70f, 0.70f), // Gravitite: rare, near the core
    };

    /// <summary>A gas's entry: the shader and palettes index every body slice, but no body ever holds a gas.</summary>
    static MatterSettings Gas() => new MatterSettings(0f, 2f, 0f, 1.2f, new Color(0.7f, 0.85f, 1f), 0f, 0.3f);

    /// <summary>One look per matter index, read by AsteroidOre.shader (its array is MatterSlices long: keep the two in step).</summary>
    static readonly int SurfaceId = Shader.PropertyToID("_MatterSurfaces");
    public const int MatterSlices = MatterInfo.BodySliceCount;
    static readonly Vector4[] surfaces = new Vector4[MatterSlices];

    void OnEnable() { active = this; FixList(); PushToShaders(); }
    void OnDisable() { if (active == this) active = null; }

    void OnValidate()
    {
        FixList();
        if (!isActiveAndEnabled) return;
        active = this;
        PushToShaders();
        // Regenerate through Asteroid Poly so it can wait until the generators are idle.
        AsteroidPoly poly = FindAnyObjectByType<AsteroidPoly>();
        if (poly != null) poly.ApplyNow();
    }

    void FixList()
    {
        MatterSettings[] defaults = Defaults();
        if (matter == null || matter.Length != MatterCount)
        {
            var resized = new MatterSettings[MatterCount];
            for (int i = 0; i < MatterCount; i++) resized[i] = matter != null && i < matter.Length && matter[i] != null ? matter[i] : defaults[i];
            matter = resized;
        }
        for (int i = 0; i < MatterCount; i++) matter[i].name = MatterInfo.OfBodySlice(i).ToString();
    }

    /// <summary>The shader reads each matter's look from global arrays indexed by Matter.</summary>
    void PushToShaders()
    {
        for (int i = 0; i < MatterCount; i++)
        {
            MatterSettings m = matter[i];
            surfaces[i] = new Vector4(m.metallic, m.smoothness, GlintOf(MatterInfo.OfBodySlice(i)), GlowOrIceOf(MatterInfo.OfBodySlice(i)));
        }
        Shader.SetGlobalVectorArray(SurfaceId, surfaces);
    }

    /// <summary>How strongly a matter glints (the shader's _MatterSurfaces z): the bright metals. Derived here, so no scene needs changing.</summary>
    static float GlintOf(Matter m)
    {
        switch (m)
        {
            case Matter.Gold: return 1f;
            case Matter.Platinum: return 0.9f;
            case Matter.Copper: return 0.8f;
            case Matter.Titanium: return 0.6f;
            case Matter.Iron: return 0.55f;
            case Matter.Nickel: return 0.5f;
            case Matter.Aluminum: return 0.5f;
            default: return 0f;
        }
    }

    /// <summary>The shader's _MatterSurfaces w: above 0 = glow (rare matter), below 0 = ice sheen.</summary>
    static float GlowOrIceOf(Matter m)
    {
        switch (m)
        {
            case Matter.Moovium: return 0.8f;
            case Matter.Gravitite: return 0.6f;
            case Matter.WaterIce: return -1f;
            case Matter.Ammonia: return -0.6f;
            default: return 0f;
        }
    }

    static MatterSettings[] Settings
    {
        get
        {
            if (active == null) active = FindAnyObjectByType<AsteroidOres>();
            return active != null && active.matter != null && active.matter.Length == MatterCount ? active.matter : fallback;
        }
    }

    public static string Name(Matter m) => m.ToString();
    /// <summary>The matter's HUD colour. Kinds bodies aren't made of (refined elements, made materials) share one per group.</summary>
    public static Color UiColor(Matter m)
    {
        int slice = MatterInfo.BodySlice(m);
        if (slice >= 0 && slice < Settings.Length) return Settings[slice].uiColor;
        return MatterInfo.Group(m) == MatterGroup.Material ? new Color(0.95f, 0.85f, 0.6f) : new Color(0.7f, 0.85f, 1f);
    }

    /// <summary>Smallest vein, in composition cells (see AsteroidPoly's Composition Depth Cap).</summary>
    const float MinVeinCells = 8f;

    /// <summary>The ore layout for this generator's body, in the generator's local units (metres when unscaled).</summary>
    public static OreField GetField(VoxelGenerator generator, ref PermutationTable_Native permutation)
    {
        float bodyRadius = Mathf.Max(0.01f, BodyChunks.BodySize(generator) * AsteroidPoly.RadiusFor(generator)); // the whole body, not one chunk
        Matter[] palette = AsteroidPalette.For(generator);
        AsteroidOres s = active != null ? active : FindAnyObjectByType<AsteroidOres>();
        MatterSettings[] settings = Settings;

        var field = new OreField
        {
            BodyRadius = bodyRadius,
            Crust = s != null ? s.crustThickness : 0f,
            CrustPurity = s != null ? s.crustPurity : 0f,
            Softness = Mathf.Max(0.0005f, s != null ? s.edgeSoftness : 0.03f),
            SlotCount = Mathf.Min(palette.Length, MaxSlots),
        };
        // Veins are stored at the composition depth. One smaller than a few of those cells breaks up into
        // a checkerboard, so big bodies (coarser composition) get a noise wavelength of at least MinVeinCells cells.
        float compositionCell = AsteroidPoly.CompositionVoxelSize(generator);
        float minVein = compositionCell > AsteroidPoly.SpacingFor(generator) * 1.01f ? compositionCell * MinVeinCells : 0f;

        // Slot 0 fills the rest. Slots 1-11 claim rock in order, so earlier slots win where they overlap.
        for (int slot = 1; slot < field.SlotCount; slot++)
        {
            MatterSettings m = settings[Mathf.Max(0, MatterInfo.BodySlice(palette[slot]))];
            var layer = new OreLayer
            {
                Frequency = 1f / Mathf.Max(m.veinSize, minVein),
                CoreBias = m.coreBias,
                InnerRadius = m.innerRadius,
                OuterRadius = m.outerRadius,
                Natural = IsNatural(palette[slot]) ? 1 : 0,
                // A different part of the noise for each kind of matter, so two bodies with the same seed but different palettes differ.
                Offset = new Vector3(101.3f, 47.9f, 233.1f) * (1 + (int)palette[slot]) + new Vector3(-311.7f, 158.2f, -77.4f) * slot,
            };
            float share = IsNatural(palette[slot]) && m.abundance <= 0f ? TraceNaturalAbundance : m.abundance;
            float abundance = Mathf.Clamp(share * AsteroidPalette.RichnessFor(generator, slot), 0f, 0.6f);
            layer.Threshold = Quantile(ref permutation, layer.Frequency, layer.Offset, bodyRadius, 1f - abundance);
            field.SetLayer(slot - 1, layer);
        }
        return field;
    }

    static readonly float[] samples = new float[2048];
    // Every chunk of a body, and every slot's pass in a chunk, asks for the same thresholds. Each one is 2048 noise
    // samples and a sort on the main thread, so they're remembered by everything they depend on.
    static readonly Dictionary<(int seed, int size, float frequency, Vector3 offset, float radius, float q), float> quantiles =
        new Dictionary<(int, int, float, Vector3, float, float), float>();

    static float Quantile(ref PermutationTable_Native permutation, float frequency, Vector3 offset, float radius, float q)
    {
        if (q >= 1f) return 10f;  // abundance 0: nothing passes
        if (q <= 0f) return -10f; // abundance 1: everything passes
        var key = (permutation.Seed, permutation.Size, frequency, offset, radius, q);
        if (quantiles.TryGetValue(key, out float known)) return known;
        if (quantiles.Count > 4096) quantiles.Clear(); // settings tweaked a lot in the editor
        return quantiles[key] = SampleQuantile(ref permutation, frequency, offset, radius, q);
    }

    static float SampleQuantile(ref PermutationTable_Native permutation, float frequency, Vector3 offset, float radius, float q)
    {
        var random = new System.Random(1234);
        for (int i = 0; i < samples.Length; i++)
        {
            Vector3 p = new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f) * radius;
            samples[i] = OreField.Noise(p + offset, frequency, ref permutation);
        }
        System.Array.Sort(samples);
        return samples[Mathf.Clamp(Mathf.RoundToInt(q * (samples.Length - 1)), 0, samples.Length - 1)];
    }
}

/// <summary>How one kind of matter is spread through a body.</summary>
public struct OreLayer
{
    public float Frequency, Threshold, CoreBias, InnerRadius, OuterRadius;
    public int Natural; // natural materials aren't hidden by the crust
    public Vector3 Offset;
}

/// <summary>Ore distribution maths for one body, shared by the world-generation job. Burst-safe: no arrays.</summary>
public struct OreField
{
    public float BodyRadius, Crust, CrustPurity, Softness;
    public int SlotCount;
    public OreLayer L1, L2, L3, L4, L5, L6, L7, L8, L9, L10, L11; // palette slots 1-11

    public void SetLayer(int i, OreLayer layer)
    {
        switch (i)
        {
            case 0: L1 = layer; break; case 1: L2 = layer; break; case 2: L3 = layer; break; case 3: L4 = layer; break;
            case 4: L5 = layer; break; case 5: L6 = layer; break; case 6: L7 = layer; break; case 7: L8 = layer; break;
            case 8: L9 = layer; break; case 9: L10 = layer; break; default: L11 = layer; break;
        }
    }

    OreLayer Layer(int i)
    {
        switch (i)
        {
            case 0: return L1; case 1: return L2; case 2: return L3; case 3: return L4; case 4: return L5; case 5: return L6;
            case 6: return L7; case 7: return L8; case 8: return L9; case 9: return L10; default: return L11;
        }
    }

    public static float Noise(Vector3 p, float frequency, ref PermutationTable_Native permutation)
    {
        float n = PerlinNoise_Native.Sample3D(p.x, p.y, p.z, frequency, 1f, ref permutation);
        n += 0.5f * PerlinNoise_Native.Sample3D(p.x, p.y, p.z, frequency * 2.03f, 1f, ref permutation);
        return n;
    }

    /// <summary>Share (0-1) of one palette slot at a point relative to the body's centre. All slots sum to 1.</summary>
    public float Sample(Vector3 p, int slot, ref PermutationTable_Native permutation)
    {
        if (slot >= SlotCount) return 0f;
        float r = p.magnitude / BodyRadius; // 0 at the core, about 1 at the surface
        float crustBlend = Crust > 0f ? Smooth(1f - Crust, 1f - Crust * 0.5f, r) : 0f;
        float oreScale = 1f - crustBlend * CrustPurity;

        // Slots claim rock in order; slot 0 gets the rest.
        float remaining = 1f;
        for (int i = 1; i < SlotCount; i++)
        {
            OreLayer layer = Layer(i - 1);
            float noise = Noise(p + layer.Offset, layer.Frequency, ref permutation) + layer.CoreBias * 0.3f * (1f - Mathf.Clamp01(r));
            float zone = layer.OuterRadius >= 1.2f ? 1f : 1f - Smooth(layer.OuterRadius * 0.85f, layer.OuterRadius, r);
            if (layer.InnerRadius > 0f) zone *= Smooth(layer.InnerRadius * 0.9f, layer.InnerRadius, r);
            float scale = layer.Natural != 0 ? 1f : oreScale;
            float share = Mathf.Min(Smooth(layer.Threshold - Softness, layer.Threshold + Softness, noise) * zone * scale, remaining);
            if (i == slot) return share;
            remaining -= share;
        }
        return remaining;
    }

    /// <summary>
    /// Every slot's share at a point at once, each exactly as Sample gives it (same maths, same order): slot s is in a, b or c, at
    /// [s % 4] of the s / 4th. Slots from SlotCount on are 0. One pass instead of one per slot, which repeats every slot before it.
    /// </summary>
    public void SampleAll(Vector3 p, ref PermutationTable_Native permutation, out Vector4 a, out Vector4 b, out Vector4 c)
    {
        a = b = c = default;
        if (SlotCount <= 0) return;
        float r = p.magnitude / BodyRadius;
        float crustBlend = Crust > 0f ? Smooth(1f - Crust, 1f - Crust * 0.5f, r) : 0f;
        float oreScale = 1f - crustBlend * CrustPurity;

        float remaining = 1f;
        for (int i = 1; i < SlotCount; i++)
        {
            OreLayer layer = Layer(i - 1);
            float noise = Noise(p + layer.Offset, layer.Frequency, ref permutation) + layer.CoreBias * 0.3f * (1f - Mathf.Clamp01(r));
            float zone = layer.OuterRadius >= 1.2f ? 1f : 1f - Smooth(layer.OuterRadius * 0.85f, layer.OuterRadius, r);
            if (layer.InnerRadius > 0f) zone *= Smooth(layer.InnerRadius * 0.9f, layer.InnerRadius, r);
            float scale = layer.Natural != 0 ? 1f : oreScale;
            float share = Mathf.Min(Smooth(layer.Threshold - Softness, layer.Threshold + Softness, noise) * zone * scale, remaining);
            if (i < 4) a[i] = share; else if (i < 8) b[i - 4] = share; else c[i - 8] = share;
            remaining -= share;
        }
        a.x = remaining;
    }

    /// <summary>Slot s of a SampleAll result.</summary>
    public static float Slot(int s, Vector4 a, Vector4 b, Vector4 c) => s < 4 ? a[s] : s < 8 ? b[s - 4] : s < 12 ? c[s - 8] : 0f;

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }
}
