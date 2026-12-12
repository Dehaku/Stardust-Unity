using TMPro;
using UnityEngine;

/// <summary>Font weights of the UI's typeface (Rajdhani, from the Shift UI kit).</summary>
public enum UiWeight { Regular, Medium, SemiBold, Bold }

/// <summary>
/// The game UI's look, from the Shift - Complete Sci-Fi UI kit (Assets/ThirdParty/Shift): its Rajdhani fonts and its cut-corner frames,
/// pills, glows and icons. One asset, Resources/UiSkin (made by Stardust/Build UI Skin, and by Build Game Scene), read by the code-built UI
/// (Ui, FleetUi). The fonts become TextMeshPro font assets when first used (dynamic: glyphs are added as text needs them).
/// Without the asset the UI falls back to plain boxes and TextMeshPro's default font.
/// </summary>
[CreateAssetMenu(menuName = "Stardust/UI Skin")]
public class UiSkin : ScriptableObject
{
    [Header("Fonts")]
    public Font regular;
    public Font medium;
    public Font semiBold;
    public Font bold;

    [Header("Frames (9-sliced)")]
    [Tooltip("A window's fill: cut corners.")] public Sprite windowFill;
    [Tooltip("A window's thin glowing outline.")] public Sprite windowEdge;
    [Tooltip("A card's or button's fill: small cut corners.")] public Sprite boxFill;
    [Tooltip("A card's or button's outline.")] public Sprite boxEdge;
    [Tooltip("A chip's or switch's fill: rounded ends.")] public Sprite pillFill;
    [Tooltip("A chip's outline.")] public Sprite pillEdge;
    [Tooltip("A filled circle (switch knobs, dots).")] public Sprite circle;

    [Header("Glows")]
    public Sprite glow;
    public Sprite gradientTop;
    public Sprite gradientBottom;
    public Sprite shadow;

    [Header("Icons")]
    public Sprite iconClose;
    public Sprite iconSearch;
    public Sprite iconLeft;
    public Sprite iconRight;
    public Sprite iconAdd;
    public Sprite iconLock;
    public Sprite iconSettings;

    [Header("Sounds")]
    public AudioClip click;
    public AudioClip hover;
    [Range(0f, 1f)] public float clickVolume = 0.35f;

    static UiSkin active;
    static bool looked;
    static readonly TMP_FontAsset[] fonts = new TMP_FontAsset[4];

    /// <summary>The skin (null when the asset is missing).</summary>
    public static UiSkin Active
    {
        get
        {
            if (!looked)
            {
                looked = true;
                active = Resources.Load<UiSkin>("UiSkin");
            }
            return active;
        }
    }

    /// <summary>The TextMeshPro font of a weight, or null (TextMeshPro's default) without the skin.</summary>
    public static TMP_FontAsset Font(UiWeight weight)
    {
        int i = (int)weight;
        if (fonts[i] != null) return fonts[i];
        UiSkin s = Active;
        if (s == null) return null;
        Font f = weight switch { UiWeight.Medium => s.medium, UiWeight.SemiBold => s.semiBold, UiWeight.Bold => s.bold, _ => s.regular };
        if (f == null) f = s.regular;
        if (f == null) return null;
        TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(f, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024,
                                                            AtlasPopulationMode.Dynamic, true);
        if (asset == null) return null;
        asset.name = f.name + " (UI)";
        asset.hideFlags = HideFlags.DontSave;
        // Glyphs Rajdhani lacks (arrows, symbols) come from TextMeshPro's default font.
        TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
        if (fallback != null)
        {
            asset.fallbackFontAssetTable ??= new System.Collections.Generic.List<TMP_FontAsset>();
            asset.fallbackFontAssetTable.Add(fallback);
        }
        fonts[i] = asset;
        return asset;
    }

    static AudioSource audio;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        looked = false;
        active = null;
        if (audio != null) Destroy(audio.gameObject);
        audio = null;
    }

    /// <summary>Plays the UI click (quietly, once per press).</summary>
    public static void Click()
    {
        UiSkin s = Active;
        if (s == null || s.click == null) return;
        if (audio == null)
        {
            var go = new GameObject("UI sounds") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            audio = go.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
        }
        audio.PlayOneShot(s.click, s.clickVolume);
    }
}
