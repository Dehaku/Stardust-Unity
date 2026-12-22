using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Organic Goo's look on a uGUI Image: the warp's green-and-black swirl (Resources/Shaders/UiGoo, loaded with Resources.Load so a
/// player build keeps it). One shared material for every goo square, swatch and dot (they batch). Without the shader the Image keeps its
/// flat green colour.
/// </summary>
public static class GooLook
{
    static Material material;
    static bool tried;

    public static bool IsGoo(Matter m) => m == Matter.OrganicGoo;

    /// <summary>The swirl material, or null when the shader is missing.</summary>
    public static Material Material
    {
        get
        {
            if (material != null || tried) return material;
            tried = true;
            Shader s = Resources.Load<Shader>("Shaders/UiGoo");
            if (s != null && s.isSupported) material = new Material(s) { name = "UiGoo (runtime)", hideFlags = HideFlags.HideAndDontSave };
            return material;
        }
    }

    /// <summary>Give an Image the swirl when it shows goo, the stock material otherwise.</summary>
    public static void Apply(Image image, bool goo)
    {
        if (image == null) return;
        Material swirl = goo ? Material : null;
        bool showing = material != null && image.material == material;
        if (swirl != null && !showing) image.material = swirl;
        else if (swirl == null && showing) image.material = null;
    }
}
