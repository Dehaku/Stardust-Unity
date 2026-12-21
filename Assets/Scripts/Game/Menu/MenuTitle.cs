using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "STARDUST" title of the main menu: big letters filled with a boiling star surface (a tileable texture made in code in the look of the
/// Stardust/Sun shader: granules, dark lanes, sunspots, scrolled through the text material's face texture), a hot outline, a glow that breathes,
/// and a soft orange halo behind, all gently bobbing.
/// </summary>
public sealed class MenuTitle : MonoBehaviour
{
    static readonly int FaceTex = Shader.PropertyToID("_FaceTex");
    static readonly int FaceColor = Shader.PropertyToID("_FaceColor");
    static readonly int SpeedX = Shader.PropertyToID("_FaceUVSpeedX");
    static readonly int SpeedY = Shader.PropertyToID("_FaceUVSpeedY");
    static readonly int OutlineColor = Shader.PropertyToID("_OutlineColor");
    static readonly int OutlineWidth = Shader.PropertyToID("_OutlineWidth");
    static readonly int GlowColor = Shader.PropertyToID("_GlowColor");
    static readonly int GlowPower = Shader.PropertyToID("_GlowPower");
    static readonly int GlowOuter = Shader.PropertyToID("_GlowOuter");

    RectTransform rect, halo;
    Image haloImage;
    Material material;
    Texture2D texture;
    Sprite haloSprite;
    Vector2 home;
    float seed;

    /// <summary>Makes the title in Parent: centred at the top, Y down from the top edge.</summary>
    public static MenuTitle Create(Transform parent, float y)
    {
        RectTransform holder = Ui.Node("Title", parent);
        holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 1f);
        holder.pivot = new Vector2(0.5f, 1f);
        holder.anchoredPosition = new Vector2(0f, -y);
        holder.sizeDelta = new Vector2(1500f, 230f);
        var title = holder.gameObject.AddComponent<MenuTitle>();
        title.Build(holder);
        return title;
    }

    void Build(RectTransform holder)
    {
        rect = holder;
        home = holder.anchoredPosition;
        seed = Random.value * 10f;

        UiSkin skin = UiSkin.Active;
        RectTransform haloRect = Ui.Node("Halo", holder);
        haloRect.anchorMin = haloRect.anchorMax = new Vector2(0.5f, 0.5f);
        haloRect.sizeDelta = new Vector2(1500f, 420f);
        halo = haloRect;
        haloImage = haloRect.gameObject.AddComponent<Image>();
        haloImage.raycastTarget = false;
        haloSprite = RadialSprite.Make();
        haloImage.sprite = haloSprite;
        haloImage.color = new Color(1f, 0.5f, 0.12f, 0.32f);

        TMP_Text text = Ui.Label(holder, "STARDUST", 190f, Color.white, UiWeight.Bold, TextAlignmentOptions.Midline);
        text.characterSpacing = 22f;
        text.overflowMode = TextOverflowModes.Overflow;
        text.rectTransform.Stretch();

        texture = SunTexture.Make(256, 7);
        material = text.fontMaterial; // an instance: the other texts keep the plain one
        // The UI font's material uses TextMeshPro's mobile shader. Switch this instance to the star shader (Resources/Shaders/TitleStar: plasma
        // fill, white-hot rim, corona; it keeps the atlas and gradient settings), or to the plain full TMP shader if that is missing.
        Shader star = Resources.Load<Shader>("Shaders/TitleStar");
        if (star != null && star.isSupported) material.shader = star;
        else
        {
            var full = Resources.Load<Material>("Menu/TitleFace");
            if (full != null && full.shader != null && material.shader != full.shader) material.shader = full.shader;
        }
        material.SetFloat("_FaceDilate", 0.05f);
        if (material.HasProperty(FaceTex))
        {
            material.SetTexture(FaceTex, texture);
            material.SetTextureScale(FaceTex, new Vector2(2.2f, 2.2f));
            material.SetColor(FaceColor, Color.white);
            material.SetFloat(SpeedX, 0.025f);
            material.SetFloat(SpeedY, -0.012f);
        }
        if (material.HasProperty(OutlineWidth))
        {
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor(OutlineColor, new Color(1f, 0.66f, 0.2f, 1f));
            material.SetFloat(OutlineWidth, 0.07f);
        }
        if (material.HasProperty(GlowPower))
        {
            material.EnableKeyword("GLOW_ON");
            material.SetColor(GlowColor, new Color(1f, 0.55f, 0.15f, 1f));
            material.SetFloat(GlowOuter, 0.6f);
            material.SetFloat(GlowPower, 0.6f);
        }
        text.UpdateMeshPadding();
    }

    void Update()
    {
        float t = Time.unscaledTime + seed;
        rect.anchoredPosition = home + new Vector2(Mathf.Sin(t * 0.37f) * 6f, Mathf.Sin(t * 0.8f) * 10f);
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.23f) * 0.6f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 1.3f) * Mathf.Sin(t * 0.47f + 1f);
        if (haloImage != null) haloImage.color = new Color(1f, 0.5f, 0.12f, 0.2f + 0.2f * pulse);
        if (material != null && material.HasProperty(GlowPower)) material.SetFloat(GlowPower, 0.4f + 0.4f * pulse);
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
        if (haloSprite != null) { Destroy(haloSprite.texture); Destroy(haloSprite); }
    }
}

/// <summary>A soft round falloff (white in the middle, nothing at the rim) made in code, for glows that must show no edge.</summary>
public static class RadialSprite
{
    public static Sprite Make(int size = 128)
    {
        var colors = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                float a = d * d * (3f - 2f * d); // smoothstep: soft at both ends
                a *= a;
                colors[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Menu radial glow" };
        tex.SetPixels32(colors);
        tex.Apply(false);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}

/// <summary>A tileable star-surface texture made in code, in the look of the Stardust/Sun shader (warped granules, dark lanes, sunspots).</summary>
public static class SunTexture
{
    /// <summary>A Size x Size texture (repeating, bilinear) that tiles without a seam.</summary>
    public static Texture2D Make(int size, int seed)
    {
        var colors = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                // A slow warp (periodic over the tile), then three octaves of cells at 4, 8 and 16 across.
                float wx = Noise(u, v, 3, seed + 11) - 0.5f, wy = Noise(u, v, 3, seed + 29) - 0.5f;
                float uu = u + wx * 0.18f, vv = v + wy * 0.18f;
                float a = Noise(uu, vv, 4, seed), b = Noise(uu, vv, 8, seed + 3), c = Noise(uu, vv, 16, seed + 7);
                float cells = a * 0.5f + b * 0.32f + c * 0.18f;
                float lanes = Smooth(0.25f, 0.75f, cells);
                float granule = Mathf.Lerp(0.45f, 1.25f, lanes);
                float spot = Smooth(0.62f, 0.8f, Noise(u, v, 2, seed + 41)) * 0.5f;
                granule *= 1f - 0.55f * spot;
                Vector3 edge = new Vector3(1f, 0.82f, 0.45f);
                Vector3 deep = new Vector3(edge.x * edge.x, edge.y * edge.y * 0.8f, edge.z * edge.z * 0.6f);
                Vector3 hot = Vector3.Lerp(deep, edge * 1.1f, lanes) * granule;
                colors[y * size + x] = new Color32(To8(hot.x), To8(hot.y), To8(hot.z), 255);
            }
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Menu sun surface" };
        tex.SetPixels32(colors);
        tex.Apply(true);
        return tex;
    }

    static byte To8(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    /// <summary>Value noise over the unit square that repeats every Period cells.</summary>
    static float Noise(float u, float v, int period, int seed)
    {
        float x = u * period, y = v * period;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        int xa = Wrap(x0, period), xb = Wrap(x0 + 1, period), ya = Wrap(y0, period), yb = Wrap(y0 + 1, period);
        float top = Mathf.Lerp(Hash(xa, ya, seed), Hash(xb, ya, seed), fx);
        float bottom = Mathf.Lerp(Hash(xa, yb, seed), Hash(xb, yb, seed), fx);
        return Mathf.Lerp(top, bottom, fy);
    }

    static int Wrap(int i, int period) => ((i % period) + period) % period;

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
