using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string TractorModelPath = "Assets/Prefabs/Stardust/Models/TractorPart.fbx"; // made by Blender/tractor_part.py

    /// <summary>
    /// The Tractor beam's look for Original part models, in the first parts' style: a textured box with a dish on its front face and a prong at each corner
    /// of it, from primitives. The lens is the view's flame: it lights while the beam grips something (TractorGrip).
    /// </summary>
    static void PartLookTractor(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.TractorProjector) return;
        var emitter = new GameObject("Emitter").transform; // the beam starts here and points along +Z
        emitter.SetParent(root, false);
        emitter.localPosition = new Vector3(0f, 0f, 0.3f);
        Set(view, "emitter", p => p.objectReferenceValue = emitter);
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Material body = LitMaterial("PartTractorBeamOriginal", new Color(0.5f, 0.66f, 0.8f), "floortile09.png", "floortile09_n.png", 0.6f, 0.5f);
        Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(1f, 1f, 0.6f), body);
        Prim(PrimitiveType.Cylinder, root, "Dish ring", new Vector3(0f, 0f, 0.13f), alongZ, new Vector3(0.84f, 0.06f, 0.84f), m.Ring);
        Prim(PrimitiveType.Cylinder, root, "Dish", new Vector3(0f, 0f, 0.14f), alongZ, new Vector3(0.7f, 0.06f, 0.7f), m.Dark);
        for (int i = 0; i < 4; i++)
        {
            Quaternion turn = Quaternion.Euler(0f, 0f, 45f + i * 90f);
            Prim(PrimitiveType.Cube, root, "Prong", turn * new Vector3(0.52f, 0f, 0.26f), turn, new Vector3(0.12f, 0.16f, 0.4f), m.Dark);
            Prim(PrimitiveType.Cube, root, "Prong tip", turn * new Vector3(0.45f, 0f, 0.44f), turn, new Vector3(0.22f, 0.12f, 0.1f), m.Ring);
        }
        var flame = new GameObject("Glow").transform;
        flame.SetParent(root, false);
        flame.localPosition = new Vector3(0f, 0f, 0.2f);
        GameObject lens = Prim(PrimitiveType.Sphere, flame, "Lens", Vector3.zero, Quaternion.identity, new Vector3(0.44f, 0.44f, 0.16f), TractorGlow());
        lens.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Set(view, "flame", p => p.objectReferenceValue = flame);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }

    static Material TractorGlow() => LitMaterial("PartTractorGlow", new Color(0.3f, 0.95f, 1f), null, null, 0f, 0.8f, new Color(0.1f, 0.85f, 1f) * 2.4f);

    /// <summary>
    /// The Tractor beam's new look, from the meshes Blender/tractor_part.py makes (one material each, in the part's own space, facing +Z). Its glow is the
    /// view's flame, evenly scaled: it shows while the beam grips something. Returns the frame, or null with the model missing.
    /// </summary>
    static GameObject NewLookTractor(PartDef def, Transform root, PartView view, PartMaterials m)
    {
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
            return null;
        }
        GameObject frame = Piece(root, Get("Frame"), m.ByKind[(int)def.Kind]);
        Piece(root, Get("Dark"), m.Dark);
        Piece(root, Get("Steel"), m.Ring);
        Transform glow = Glow(root, Get("Glow"), TractorGlow());
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
        return frame;
    }
}
