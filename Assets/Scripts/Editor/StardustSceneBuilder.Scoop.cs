using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string ScoopModelPath = "Assets/Prefabs/Stardust/Models/ScoopPart.fbx"; // made by Blender/scoop_part.py

    /// <summary>
    /// The Scoop, from the meshes Blender/scoop_part.py makes (one material each, in the part's own space, the intake facing +Z): an armoured
    /// square frame round a deep funnel with twisted guide vanes, copper compressor rings and conduits on the back, and a pale ring on the
    /// funnel's lip and throat that glows while it gathers (the view's flame, evenly scaled, driven by ShipScoops). With the model missing,
    /// nothing is drawn here and the part falls back to a box.
    /// </summary>
    static void PartLookScoop(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.Scoop) return;
        if (AssetImporter.GetAtPath(ScoopModelPath) is ModelImporter importer && importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.SaveAndReimport();
        }
        Mesh Get(string name)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ScoopModelPath)) if (o is Mesh mesh && mesh.name == name) return mesh;
            return null;
        }
        if (Get("ScoopFrame") == null)
        {
            Debug.LogError("[Stardust] " + ScoopModelPath + " is missing; run Blender/scoop_part.py.");
            return;
        }
        drawn = true;
        Piece(root, Get("ScoopFrame"), m.ByKind[(int)def.Kind]);
        Piece(root, Get("ScoopFunnel"), m.Dark);
        Piece(root, Get("ScoopVanes"), m.Ring);
        Piece(root, Get("ScoopPipes"), LitMaterial("PartScoopCopper", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.6f));
        Transform glow = Glow(root, Get("ScoopGlow"), LitMaterial("PartScoopGlow", new Color(0.8f, 0.95f, 1f), null, null, 0f, 0.9f, new Color(0.6f, 0.9f, 1f) * 2.5f));
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }
}
