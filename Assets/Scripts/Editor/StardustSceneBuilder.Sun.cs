using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// Makes the materials SunView draws stars with, and the Shield generator's bubble, under Assets/Resources/Sun, so a player build keeps the Stardust/Sun and
    /// Stardust/SunCorona shaders (a shader found only by name is stripped). Safe to run again: it updates what is there.
    /// </summary>
    [MenuItem("Stardust/Sun Assets")]
    public static void CreateSunAssets()
    {
        MakeSunMaterial("Assets/Resources/Sun/SunSurface.mat", "Stardust/Sun");
        MakeSunMaterial("Assets/Resources/Sun/SunCorona.mat", "Stardust/SunCorona");
        MakeSunMaterial("Assets/Resources/Sun/SunFlare.mat", "Stardust/SunFlare");
        MakeSunMaterial("Assets/Resources/Sun/SunBeam.mat", "Stardust/SunBeam");           // a neutron star's beams
        MakeSunMaterial("Assets/Resources/Sun/Belt.mat", "Stardust/Belt");                 // an asteroid belt from afar
        MakeSunMaterial("Assets/Resources/Sun/ShieldBubble.mat", "Stardust/ShieldBubble"); // ShipFlare, and the shell of the sun's collapse
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Stardust] Sun materials written to Assets/Resources/Sun.");
    }

    static void MakeSunMaterial(string path, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) { Debug.LogError("[Stardust] Shader not found: " + shaderName); return; }
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else material.shader = shader;
        EditorUtility.SetDirty(material);
    }
}
