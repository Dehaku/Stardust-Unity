using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string TractorModelPath = "Assets/Prefabs/Stardust/Models/TractorPart.fbx"; // made by Blender/tractor_part.py

    /// <summary>
    /// The Tractor beam, from the meshes Blender/tractor_part.py makes (one material each, in the part's own space, facing +Z). Its glow is the view's
    /// flame, evenly scaled: it shows while the beam grips something (TractorGrip). With the model missing the part falls back to a box.
    /// </summary>
    static void PartLookTractor(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.TractorProjector) return;
        var emitter = new GameObject("Emitter").transform; // the beam starts here and points along +Z
        emitter.SetParent(root, false);
        emitter.localPosition = new Vector3(0f, 0f, 0.3f);
        Set(view, "emitter", p => p.objectReferenceValue = emitter);
        if (AssetImporter.GetAtPath(TractorModelPath) is ModelImporter importer && importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.SaveAndReimport();
        }
        Mesh Get(string name)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(TractorModelPath)) if (o is Mesh mesh && mesh.name == "Tractor" + name) return mesh;
            return null;
        }
        if (Get("Frame") == null)
        {
            Debug.LogError("[Stardust] " + TractorModelPath + " is missing; run Blender/tractor_part.py.");
            return;
        }
        drawn = true;
        Piece(root, Get("Frame"), m.ByKind[(int)def.Kind]);
        Piece(root, Get("Dark"), m.Dark);
        Piece(root, Get("Steel"), m.Ring);
        Transform glow = Glow(root, Get("Glow"), LitMaterial("PartTractorGlow", new Color(0.3f, 0.95f, 1f), null, null, 0f, 0.8f, new Color(0.1f, 0.85f, 1f) * 2.4f));
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }
}
