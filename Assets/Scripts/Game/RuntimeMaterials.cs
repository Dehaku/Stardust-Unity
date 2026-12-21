using UnityEngine;

/// <summary>
/// Materials for objects made in code from primitives. GameObject.CreatePrimitive gives its renderer the engine's default material, which
/// in the editor is the render pipeline's (URP Lit) but in a player build is the built-in pipeline's, which URP can't draw: the object is
/// invisible there (derelicts were, on the web build). Give such renderers Lit instead. It is a URP Lit material asset in Resources, so it
/// and its shader variants are always in the build.
/// </summary>
public static class RuntimeMaterials
{
    static Material lit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => lit = null;

    /// <summary>A plain URP Lit material (Resources/Materials/RuntimeLit). Copy it before changing it.</summary>
    public static Material Lit
    {
        get
        {
            if (lit == null) lit = Resources.Load<Material>("Materials/RuntimeLit");
            if (lit == null) Debug.LogWarning("RuntimeMaterials: Resources/Materials/RuntimeLit is missing; primitives may not draw in a build.");
            return lit;
        }
    }

    /// <summary>Makes a primitive with the Lit material instead of the engine's default (see the class summary).</summary>
    public static GameObject Primitive(PrimitiveType type)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Material m = Lit;
        if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }
}
