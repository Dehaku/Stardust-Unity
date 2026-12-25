using System;
using UnityEngine;

/// <summary>
/// The open-works industrial models of the engine site's buildings (PARTSTYLE.md): Assets/Resources/EngineSiteModels.asset, made by the menu
/// Stardust/Build Engine Site Models from what Blender/site_*.py export. Each stands on its section's root as it is: metres, its base on the deck.
/// </summary>
public class EngineSiteModels : ScriptableObject
{
    public const string ResourcePath = "EngineSiteModels";

    [Serializable]
    public class Building
    {
        /// <summary>The section's name in EngineSection.</summary>
        public string Section;
        /// <summary>One mesh to a material.</summary>
        public Mesh[] Meshes;
        public Material[] Materials;
        /// <summary>Which of them cast shadows: the big ones (the rest sit on them).</summary>
        public bool[] Casts;
    }

    public Building[] Buildings = new Building[0];

    /// <summary>A section's model, or null when it has none (it then keeps its original look).</summary>
    public Building Of(EngineSection section)
    {
        string name = section.ToString();
        foreach (Building b in Buildings) if (b.Section == name && b.Meshes != null && b.Meshes.Length > 0 && b.Meshes[0] != null) return b;
        return null;
    }
}
