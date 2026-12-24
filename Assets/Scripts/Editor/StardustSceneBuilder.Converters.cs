using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string ConverterModelPath = "Assets/Prefabs/Stardust/Models/ConverterParts.fbx"; // made by Blender/converter_parts.py

    /// <summary>
    /// The converters' look for Original part models, in the first parts' style: a textured box with its workings plumbed on the front face, from primitives.
    /// Fusion: two small ports piped into one big one. Fission: one big port piped out to three small ones. The lenses are the view's flame, as on the
    /// real models.
    /// </summary>
    static void PartLookConverters(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (!Conversions.IsConverter(def.Kind)) return;
        drawn = true;
        bool fusion = def.Kind == PartKind.FusionConverter;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        const float face = 1.2f; // the body's front; the plumbing stands on it, inside the part's box
        Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.12f), Quaternion.identity, new Vector3(2.8f, 2.8f, 2.64f), m.ByKind[(int)def.Kind]);
        Material copper = LitMaterial("PartFusionCoil", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.65f);
        if (fusion) for (int i = 0; i < 3; i++) // three magnet coils round the box
            Prim(PrimitiveType.Cube, root, "Coil", new Vector3(0f, 0f, -1.05f + i * 0.75f), Quaternion.identity, new Vector3(3f, 3f, 0.26f), copper);
        else for (int side = -1; side <= 1; side += 2) // two yellow warning bands
            Prim(PrimitiveType.Cube, root, "Band", new Vector3(0f, side * 1.1f, -0.2f), Quaternion.identity, new Vector3(3f, 0.18f, 2.6f), m.Terminal);

        var flame = new GameObject("Glow").transform; // the lenses that light while it works, grown evenly about the middle of the face
        flame.SetParent(root, false);
        flame.localPosition = new Vector3(0f, 0f, face + 0.14f);
        Material glow = ConverterGlow(fusion);
        void Port(Vector2 at, float across, bool lit)
        {
            Prim(PrimitiveType.Cylinder, root, "Port ring", new Vector3(at.x, at.y, face + 0.06f), alongZ, new Vector3(across, 0.08f, across), m.Ring);
            Prim(PrimitiveType.Cylinder, root, "Port", new Vector3(at.x, at.y, face + 0.08f), alongZ, new Vector3(across * 0.78f, 0.08f, across * 0.78f), m.Dark);
            if (!lit) return;
            GameObject lens = Prim(PrimitiveType.Sphere, flame, "Lens", new Vector3(at.x, at.y, 0f), Quaternion.identity, new Vector3(across * 0.62f, across * 0.62f, 0.26f), glow);
            lens.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        void Pipe(Vector2 from, Vector2 to)
        {
            Vector2 way = to - from;
            Prim(PrimitiveType.Cylinder, root, "Pipe", new Vector3((from.x + to.x) * 0.5f, (from.y + to.y) * 0.5f, face), Quaternion.FromToRotation(Vector3.up, way), new Vector3(0.2f, way.magnitude * 0.5f, 0.2f), m.Ring);
        }
        Vector2 big = new Vector2(0f, fusion ? -0.4f : 0.5f);
        Vector2[] small = fusion ? new[] { new Vector2(-0.85f, 0.9f), new Vector2(0.85f, 0.9f) } : new[] { new Vector2(-0.95f, -0.75f), new Vector2(0f, -0.95f), new Vector2(0.95f, -0.75f) };
        foreach (Vector2 at in small)
        {
            Pipe(big, at);
            Port(at, fusion ? 0.75f : 0.7f, !fusion);
        }
        Port(big, fusion ? 1.6f : 1.2f, fusion);
        Set(view, "flame", p => p.objectReferenceValue = flame);
        Set(view, "flameEvenly", p => p.boolValue = true);
        Set(view, "flameFrom", p => p.floatValue = 0.92f);
    }

    /// <summary>The converters' light: violet for Fusion, green for Fission.</summary>
    static Material ConverterGlow(bool fusion) => fusion
        ? LitMaterial("PartFusionConverterGlow", new Color(0.6f, 0.3f, 1f), null, null, 0f, 0.8f, new Color(0.5f, 0.1f, 1f) * 2.4f)
        : LitMaterial("PartFissionConverterGlow", new Color(0.35f, 1f, 0.2f), null, null, 0f, 0.8f, new Color(0.22f, 1f, 0.04f) * 1.8f);

    /// <summary>
    /// The Fusion and Fission converters' new look, from the meshes Blender/converter_parts.py makes (one material each, in the part's own space, facing +Z).
    /// The glow, violet for Fusion and green for Fission so neither is taken for a generator, is the view's flame, evenly scaled: it shows only while
    /// the converter works (ShipConverters). Returns the frame, or null with the model missing.
    /// </summary>
    static GameObject NewLookConverters(PartDef def, Transform root, PartView view, PartMaterials m)
    {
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
            return null;
        }
        GameObject frame = Piece(root, Get("Frame"), m.ByKind[(int)def.Kind]);
        Piece(root, Get("Dark"), m.Dark);
        Piece(root, Get("Steel"), m.Ring);
        Piece(root, Get("Coils"), LitMaterial("PartFusionCoil", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.65f)); // the Fusion generator's copper
        Transform glow = Glow(root, Get("Glow"), ConverterGlow(fusion));
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
        return frame;
    }
}
