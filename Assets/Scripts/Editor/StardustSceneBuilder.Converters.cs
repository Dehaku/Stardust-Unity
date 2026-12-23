using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string ConverterModelPath = "Assets/Prefabs/Stardust/Models/ConverterParts.fbx"; // made by Blender/converter_parts.py

    /// <summary>
    /// The Fusion and Fission converters, from the meshes Blender/converter_parts.py makes (one material each, in the part's own space, facing +Z).
    /// The glow, violet for Fusion and green for Fission so neither is taken for a generator, is the view's flame, evenly scaled: it shows only while
    /// the converter works (ShipConverters). With the model missing, nothing is drawn here and the part falls back to a box.
    /// </summary>
    static void PartLookConverters(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (!Conversions.IsConverter(def.Kind)) return;
        bool fusion = def.Kind == PartKind.FusionConverter;
        string prefix = fusion ? "FusionConv" : "FissionConv";
        if (AssetImporter.GetAtPath(ConverterModelPath) is ModelImporter importer && importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.SaveAndReimport();
        }
        Mesh Get(string name)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ConverterModelPath)) if (o is Mesh mesh && mesh.name == prefix + name) return mesh;
            return null;
        }
        if (Get("Frame") == null)
        {
            Debug.LogError("[Stardust] " + ConverterModelPath + " is missing; run Blender/converter_parts.py.");
            return;
        }
        drawn = true;
        Piece(root, Get("Frame"), m.ByKind[(int)def.Kind]);
        Piece(root, Get("Dark"), m.Dark);
        Piece(root, Get("Steel"), m.Ring);
        Piece(root, Get("Coils"), LitMaterial("PartFusionCoil", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.65f)); // the Fusion generator's copper
        Transform glow = Glow(root, Get("Glow"), fusion
            ? LitMaterial("PartFusionConverterGlow", new Color(0.6f, 0.3f, 1f), null, null, 0f, 0.8f, new Color(0.5f, 0.1f, 1f) * 2.4f)
            : LitMaterial("PartFissionConverterGlow", new Color(0.35f, 1f, 0.2f), null, null, 0f, 0.8f, new Color(0.22f, 1f, 0.04f) * 1.8f));
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }
}
