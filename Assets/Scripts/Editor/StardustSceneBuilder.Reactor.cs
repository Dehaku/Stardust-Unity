using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    const string ReactorModelPath = "Assets/Prefabs/Stardust/Models/ReactorParts.fbx"; // made by Blender/reactor_parts.py

    /// <summary>
    /// The Fission generator, Fusion generator and Coolant pumps, from the meshes Blender/reactor_parts.py makes (one material each, in the
    /// part's own space, facing +Z). Fission: a riveted housing with corner pillars, side pipes and a round window on its face, the core glowing
    /// behind it. Fusion: a frame round a ring of copper field coils and a central solenoid, the plasma glowing between the coils. Pump: a small
    /// housing with the intake flange at the back (a blue ring: it takes heat), the outlet at the front (a red ring: it gives heat) and a finned motor
    /// on top, and the thrusters' build arrow along the way the heat goes; its sight glasses glow with the coolant
    /// (cyan Ammonia, icy white Cryonite). Each glow is the view's flame, evenly scaled, so it shows only while the part works (HeatGenerators).
    /// With the model missing, nothing is drawn here and the part falls back to a box.
    /// </summary>
    static void PartLookReactor(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        string prefix = def.Kind == PartKind.FissionGenerator ? "Fission" : def.Kind == PartKind.FusionGenerator ? "Fusion"
                      : ReactorRules.IsPump(def.Kind) ? "Pump" : null;
        if (prefix == null) return;
        if (AssetImporter.GetAtPath(ReactorModelPath) is ModelImporter importer && importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.SaveAndReimport();
        }
        Mesh Get(string name)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ReactorModelPath)) if (o is Mesh mesh && mesh.name == name) return mesh;
            return null;
        }
        if (Get(prefix + (prefix == "Pump" ? "Body" : prefix == "Fission" ? "Housing" : "Frame")) == null)
        {
            Debug.LogError("[Stardust] " + ReactorModelPath + " is missing; run Blender/reactor_parts.py.");
            return;
        }
        drawn = true;
        Material body = m.ByKind[(int)def.Kind];
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Transform glow;
        if (prefix == "Fission")
        {
            Piece(root, Get("FissionHousing"), body);
            Piece(root, Get("FissionTrim"), m.Dark);
            Piece(root, Get("FissionPipes"), m.Ring);
            glow = Glow(root, Get("FissionCore"), LitMaterial("PartFissionCore", new Color(1f, 0.6f, 0.25f), null, null, 0f, 0.8f, new Color(1f, 0.45f, 0.1f) * 2.2f));
        }
        else if (prefix == "Fusion")
        {
            Piece(root, Get("FusionFrame"), body);
            Piece(root, Get("FusionSteel"), m.Ring);
            Piece(root, Get("FusionCoils"), LitMaterial("PartFusionCoil", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.65f));
            glow = Glow(root, Get("FusionPlasma"), GlassMaterial("PartFusionPlasma", new Color(0.6f, 0.85f, 1f, 0.7f), new Color(0.5f, 0.8f, 1f) * 3f));
        }
        else
        {
            bool cryonite = def.Kind == PartKind.CryoniteCoolantPump;
            Piece(root, Get("PumpBody"), body);
            Piece(root, Get("PumpFlanges"), m.Dark);
            Piece(root, Get("PumpMotor"), m.Ring);
            Piece(root, Get("PumpRingHot"), LitMaterial("PartPaintHot", new Color(0.85f, 0.12f, 0.08f), null, null, 0.2f, 0.5f));   // the outlet: gives heat
            Piece(root, Get("PumpRingCold"), LitMaterial("PartPaintCold", new Color(0.1f, 0.3f, 0.9f), null, null, 0.2f, 0.5f));  // the intake: takes heat
            for (int side = -1; side <= 1; side += 2) // dark glass behind the sight glasses, seen while it pumps nothing
                Prim(PrimitiveType.Cylinder, root, "Sight glass", new Vector3(side * 0.36f, -0.08f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.26f, 0.02f, 0.26f), m.Dark);
            glow = Glow(root, Get("PumpCoolant"), cryonite
                ? LitMaterial("PartCryoniteCoolant", new Color(0.85f, 0.95f, 1f), null, null, 0f, 0.9f, new Color(0.75f, 0.9f, 1f) * 2f)
                : LitMaterial("PartAmmoniaCoolant", new Color(0.3f, 0.9f, 1f), null, null, 0f, 0.9f, new Color(0.2f, 0.8f, 1f) * 2f));
        }
        Set(view, "flame", p => p.objectReferenceValue = glow);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }

    static GameObject Piece(Transform parent, Mesh mesh, Material material)
    {
        var go = new GameObject(mesh.name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    /// <summary>A glowing piece under its own transform at the mesh's centre, so the flame scales it about itself; returns that transform.</summary>
    static Transform Glow(Transform parent, Mesh mesh, Material material)
    {
        var holder = new GameObject("Glow").transform;
        holder.SetParent(parent, false);
        holder.localPosition = mesh.bounds.center;
        GameObject piece = Piece(holder, mesh, material);
        piece.transform.localPosition = -mesh.bounds.center;
        piece.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return holder;
    }
}
