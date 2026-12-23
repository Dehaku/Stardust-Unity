using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>The six faces of a part, outward.</summary>
    static readonly Vector3[] omniFaces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

    /// <summary>
    /// The omni-thrusters: a squat block with an outlet on every face, since they push every way. The Propellant one has six small dark
    /// nozzles and puffs of flame; the Moovium one six rings with glowing milky-pink Moovium lenses and a soft pink glow; the Photon one the same with pale blue light. The puffs
    /// (the PartView flame, grown evenly) light up whichever way it pushes.
    /// </summary>
    static void PartLookOmni(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (!def.Omni) return;
        drawn = true;
        bool moovium = def.Kind == PartKind.MooviumOmniThruster, photon = def.Kind == PartKind.PhotonOmniThruster;
        Material body = m.ByKind[(int)def.Kind];
        Material puff = moovium
            ? GlassMaterial("PartMooviumGlow", new Color(1f, 0.6f, 0.92f, 0.4f), new Color(1f, 0.35f, 0.85f) * 1.1f)
            : photon ? GlassMaterial("PartPhotonGlow", new Color(0.75f, 0.9f, 1f, 0.45f), new Color(0.45f, 0.7f, 1f) * 2f)
            : GlassMaterial("PartOmniPuff", new Color(1f, 0.6f, 0.22f, 0.5f), new Color(1f, 0.45f, 0.08f) * 1.4f);

        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(0.84f, 0.84f, 0.84f), body);
        Material core = moovium ? LitMaterial("PartMooviumCore", new Color(1f, 0.9f, 1f), null, null, 0.1f, 0.95f, new Color(1f, 0.45f, 0.85f) * 1.2f)
            : photon ? LitMaterial("PartPhotonLens", new Color(0.88f, 0.96f, 1f), null, null, 0.2f, 0.95f, new Color(0.55f, 0.75f, 1f) * 1.2f) : null;

        var flame = new GameObject("Glow").transform; // grown evenly by the throttle (PartView.flameEvenly)
        flame.SetParent(root, false);
        foreach (Vector3 face in omniFaces)
        {
            Quaternion out_ = Quaternion.FromToRotation(Vector3.up, face); // a cylinder primitive stands along Y
            if (moovium || photon)
            {
                Prim(PrimitiveType.Cylinder, root, "Ring", face * 0.43f, out_, new Vector3(0.6f, 0.02f, 0.6f), m.Ring);
                Prim(PrimitiveType.Cylinder, root, "Lens", face * 0.45f, out_, new Vector3(0.36f, 0.01f, 0.36f), core);
            }
            else
            {
                Prim(PrimitiveType.Cylinder, root, "Nozzle bell", face * 0.46f, out_, new Vector3(0.44f, 0.05f, 0.44f), m.Dark);
                Prim(PrimitiveType.Cylinder, root, "Nozzle", face * 0.51f, out_, new Vector3(0.3f, 0.015f, 0.3f), m.Nozzle);
            }
            GameObject p = Prim(PrimitiveType.Sphere, flame, "Puff", face * 0.68f, Quaternion.identity, new Vector3(0.34f, 0.34f, 0.34f), puff);
            p.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Set(view, "flame", p => p.objectReferenceValue = flame);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }

    /// <summary>
    /// Makes the prefab of every part kind that has none yet and puts it in the Ship prefab's part list, without touching the others or
    /// any scene. For new parts, instead of rebuilding the whole game scene.
    /// </summary>
    [MenuItem("Stardust/Add Missing Part Prefabs")]
    public static void AddMissingPartPrefabs()
    {
        PartMaterials m = MakePartMaterials();
        var ship = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Ship.prefab");
        ShipAssembly assembly = ship != null ? ship.GetComponentInChildren<ShipAssembly>(true) : null;
        if (assembly == null) { Debug.LogError("Add Missing Part Prefabs: no ShipAssembly on " + PrefabFolder + "/Ship.prefab"); return; }
        var so = new SerializedObject(assembly);
        SerializedProperty list = so.FindProperty("partPrefabs");
        if (list.arraySize < PartDef.All.Count) list.arraySize = PartDef.All.Count;
        int made = 0;
        foreach (PartDef def in PartDef.All)
        {
            var view = AssetDatabase.LoadAssetAtPath<PartView>($"{PrefabFolder}/Parts/Part_{def.Kind}.prefab");
            if (view == null) { view = MakePartPrefab(def, m); made++; }
            SerializedProperty slot = list.GetArrayElementAtIndex((int)def.Kind);
            if (slot.objectReferenceValue != view) slot.objectReferenceValue = view;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ship);
        AssetDatabase.SaveAssets();
        Debug.Log($"Add Missing Part Prefabs: made {made}, the Ship prefab lists {list.arraySize} parts");
    }
}
