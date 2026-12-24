using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The open-works industrial part looks (PARTSTYLE.md), from the models Blender/parts_*.py export. Each is a second prefab beside the part's original one
/// (Prefabs/Stardust/Parts/New/), listed in ShipAssembly.newPartPrefabs; Settings > General > Original part models switches between the sets (PartLooks).
/// A new look starts as the original one, so colliders, emitters, flames, vents and the heat shell are the same; then the drawn boxes go and the meshes come in.
/// </summary>
public static partial class StardustSceneBuilder
{
    const string NewLookFolder = "Parts/New", NewMaterialFolder = "New/";
    static readonly string[] NewLookFamilies = { "structure", "drives", "tools", "industry", "heat", "shredder", "shield" };

    /// <summary>A part's own colours: the frame's muted tint, the paint and the light. The scripts in Blender/ have the same numbers, for their previews.</summary>
    readonly struct LookColours
    {
        public readonly Color Tint, Paint, Light;
        public readonly float Strength;
        public LookColours(float tr, float tg, float tb, float pr = 0f, float pg = 0f, float pb = 0f, float lr = 0f, float lg = 0f, float lb = 0f, float strength = 1.6f)
        { Tint = new Color(tr, tg, tb); Paint = new Color(pr, pg, pb); Light = new Color(lr, lg, lb); Strength = strength; }
    }

    static readonly Dictionary<PartKind, LookColours> newLookColours = new Dictionary<PartKind, LookColours>
    {
        [PartKind.Thruster] = new LookColours(0.44f, 0.4f, 0.38f, 0.85f, 0.36f, 0.1f, 1f, 0.42f, 0.1f, 1.6f),
        [PartKind.PhotonThruster] = new LookColours(0.42f, 0.41f, 0.36f, 0.96f, 0.78f, 0.26f, 0.35f, 0.68f, 1f, 1.2f),
        [PartKind.MooviumThruster] = new LookColours(0.47f, 0.38f, 0.42f, 0.97f, 0.84f, 0.9f, 1f, 0.48f, 0.78f, 1.2f),
        [PartKind.PropellantOmniThruster] = new LookColours(0.44f, 0.4f, 0.38f, 0.85f, 0.36f, 0.1f, 1f, 0.42f, 0.1f, 1.6f),
        [PartKind.PhotonOmniThruster] = new LookColours(0.42f, 0.41f, 0.36f, 0.96f, 0.78f, 0.26f, 0.35f, 0.68f, 1f, 1.2f),
        [PartKind.MooviumOmniThruster] = new LookColours(0.47f, 0.38f, 0.42f, 0.97f, 0.84f, 0.9f, 1f, 0.48f, 0.78f, 1.2f),
        [PartKind.Gyroscope] = new LookColours(0.39f, 0.35f, 0.5f, 0.46f, 0.2f, 0.88f, 0.62f, 0.38f, 1f, 1.2f),
        [PartKind.Hyperdrive] = new LookColours(0.085f, 0.115f, 0.23f, 0.03f, 0.12f, 0.6f, 0.08f, 0.75f, 1f, 1.2f),
        [PartKind.WarpDrive] = new LookColours(0.045f, 0.08f, 0.06f, 0.05f, 0.42f, 0.18f, 0.12f, 1f, 0.38f, 1.2f),
        [PartKind.ThermalGenerator] = new LookColours(0.47f, 0.41f, 0.37f, 0.86f, 0.42f, 0.14f, 1f, 0.36f, 0.06f, 1.1f),
        [PartKind.CombustionHeater] = new LookColours(0.46f, 0.38f, 0.37f, 0.58f, 0.09f, 0.06f, 1f, 0.32f, 0.04f, 1.1f),
        [PartKind.RadioisotopeHeater] = new LookColours(0.42f, 0.44f, 0.36f, 0.36f, 0.42f, 0.14f, 1f, 0.62f, 0.16f, 1.1f),
        [PartKind.CoolantPump] = new LookColours(0.38f, 0.45f, 0.53f, 0.35f, 0.68f, 0.92f, 0.06f, 0.7f, 1f, 1f),
        [PartKind.CryoniteCoolantPump] = new LookColours(0.42f, 0.47f, 0.54f, 0.88f, 0.95f, 1f, 0.68f, 0.94f, 1f, 1.1f),
        [PartKind.FissionGenerator] = new LookColours(0.41f, 0.42f, 0.45f, 0.66f, 0.67f, 0.7f, 1f, 0.42f, 0.06f, 1.1f),
        [PartKind.FusionGenerator] = new LookColours(0.42f, 0.47f, 0.54f, 0.5f, 0.64f, 0.82f, 0.45f, 0.78f, 1f, 1.1f),
        [PartKind.Scoop] = new LookColours(0.44f, 0.46f, 0.49f, 0.62f, 0.65f, 0.68f, 0.5f, 0.88f, 1f, 1.1f),
        [PartKind.ShieldGenerator] = new LookColours(0.36f, 0.42f, 0.52f, 0.1f, 0.45f, 0.8f, 0.25f, 0.75f, 1f, 1.3f),
        [PartKind.Fabricator] = new LookColours(0.4f, 0.46f, 0.54f, 0.22f, 0.52f, 1f, 0.45f, 0.78f, 1f, 1.6f),
        [PartKind.Assembler] = new LookColours(0.34f, 0.38f, 0.5f, 0.06f, 0.14f, 0.75f, 0.3f, 0.5f, 1f, 1.6f),
        [PartKind.Factory] = new LookColours(0.48f, 0.43f, 0.38f, 1f, 0.36f, 0.04f, 1f, 0.55f, 0.15f, 1.6f),
        [PartKind.Electrolysis] = new LookColours(0.38f, 0.48f, 0.52f, 0.05f, 0.62f, 0.72f, 0.35f, 0.95f, 1f, 1.6f),
        [PartKind.Refinery] = new LookColours(0.46f, 0.4f, 0.37f, 0.26f, 0.085f, 0.045f, 1f, 0.48f, 0.12f, 1.6f),
        [PartKind.BuilderBay] = new LookColours(0.38f, 0.48f, 0.44f, 0.25f, 0.85f, 0.58f, 0.25f, 0.85f, 1f, 1.6f),
        [PartKind.TransportBay] = new LookColours(0.42f, 0.47f, 0.53f, 0.13f, 0.3f, 0.5f, 0.35f, 0.75f, 1f, 1.6f),
        [PartKind.MooviumProducer] = new LookColours(0.52f, 0.44f, 0.52f, 0.95f, 0.35f, 0.75f, 1f, 0.55f, 0.9f, 1.6f),
        [PartKind.GravititeProducer] = new LookColours(0.4f, 0.38f, 0.54f, 0.34f, 0.2f, 0.95f, 0.5f, 0.4f, 1f, 1.6f),
        [PartKind.Helium3Producer] = new LookColours(0.54f, 0.48f, 0.36f, 0.95f, 0.62f, 0.1f, 1f, 0.8f, 0.3f, 1.6f),
        [PartKind.CryoniteProducer] = new LookColours(0.42f, 0.5f, 0.54f, 0.3f, 0.78f, 0.95f, 0.5f, 0.9f, 1f, 1.6f),
        [PartKind.Hull] = new LookColours(0.5f, 0.54f, 0.6f, 0.8f, 0.5f, 0.2f, 0f, 0f, 0f, 1.6f),
        [PartKind.ReinforcedHull] = new LookColours(0.22f, 0.28f, 0.4f, 0.8f, 0.5f, 0.2f, 0f, 0f, 0f, 1.6f),
        [PartKind.Insulation] = new LookColours(0.66f, 0.61f, 0.5f, 0.93f, 0.86f, 0.66f, 0f, 0f, 0f, 1.6f),
        [PartKind.HeatSink] = new LookColours(0.27f, 0.22f, 0.2f, 0.52f, 0.17f, 0.07f, 0f, 0f, 0f, 1.6f),
        [PartKind.Radiator] = new LookColours(0.46f, 0.38f, 0.39f, 0.82f, 0.07f, 0.05f, 0f, 0f, 0f, 1.6f),
        [PartKind.Battery] = new LookColours(0.33f, 0.45f, 0.36f, 0.1f, 0.62f, 0.16f, 0.15f, 1f, 0.3f, 1.6f),
        [PartKind.SolarGenerator] = new LookColours(0.36f, 0.43f, 0.56f, 0.06f, 0.24f, 0.85f, 0f, 0f, 0f, 1.6f),
        [PartKind.Cockpit] = new LookColours(0.66f, 0.69f, 0.74f, 0.86f, 0.88f, 0.92f, 0.1f, 0.95f, 1f, 1.6f),
        [PartKind.CargoBay] = new LookColours(0.4f, 0.43f, 0.32f, 0.9f, 0.66f, 0.08f, 0f, 0f, 0f, 1.6f),
        [PartKind.Drill] = new LookColours(0.4f, 0.36f, 0.27f, 0.88f, 0.52f, 0.05f, 1f, 0.5f, 0.1f, 1.6f),
        [PartKind.LaserCutter] = new LookColours(0.42f, 0.31f, 0.34f, 0.72f, 0.07f, 0.15f, 1f, 0.08f, 0.14f, 1.6f),
        [PartKind.OozeBeam] = new LookColours(0.33f, 0.4f, 0.33f, 0.22f, 0.62f, 0.12f, 0.35f, 1f, 0.15f, 1.6f),
        [PartKind.MassCannon] = new LookColours(0.36f, 0.37f, 0.39f, 0.9f, 0.4f, 0.08f, 1f, 0.5f, 0.12f, 1.6f),
        [PartKind.ChargeLauncher] = new LookColours(0.38f, 0.36f, 0.33f, 0.9f, 0.36f, 0.04f, 1f, 0.1f, 0.05f, 1.6f),
        [PartKind.TowingTether] = new LookColours(0.31f, 0.38f, 0.41f, 0.05f, 0.6f, 0.72f, 0.15f, 0.9f, 1f, 1.6f),
        [PartKind.SensorArray] = new LookColours(0.32f, 0.41f, 0.38f, 0.04f, 0.5f, 0.38f, 0.2f, 1f, 0.7f, 1.6f),
        [PartKind.MooringClamp] = new LookColours(0.42f, 0.4f, 0.31f, 0.92f, 0.66f, 0.04f, 0.75f, 0.95f, 0.22f, 1.6f),
        [PartKind.DockingArm] = new LookColours(0.35f, 0.4f, 0.46f, 0.1f, 0.45f, 0.85f, 0.4f, 0.8f, 1f, 1.6f),
        [PartKind.Grinder] = new LookColours(0.36f, 0.27f, 0.21f, 0.72f, 0.24f, 0.03f, 1f, 0.35f, 0.05f, 1.6f),
        [PartKind.StorageBay] = new LookColours(0.5f, 0.45f, 0.32f, 0.85f, 0.52f, 0.04f, 0.25f, 1f, 0.35f, 1.6f),
    };

    /// <summary>Makes (or remakes) every new look, the grinder's on the ship's rig too, and lists them on the Ship prefab. The original looks aren't touched.</summary>
    [MenuItem("Stardust/Build New Part Looks")]
    public static void BuildNewPartLooks()
    {
        EnsureFolder(PrefabFolder + "/" + NewLookFolder);
        EnsureFolder(PrefabFolder + "/Materials/New");
        var meshes = new Dictionary<string, Mesh>();
        var pivots = new Dictionary<string, Vector3>();
        foreach (string family in NewLookFamilies) LoadLookMeshes($"{PrefabFolder}/Models/Parts_{family}.fbx", family == "structure" || family == "shredder", meshes, pivots);

        PartMaterials m = MakePartMaterials();
        string shipPath = PrefabFolder + "/Ship.prefab";
        GameObject ship = PrefabUtility.LoadPrefabContents(shipPath);
        try
        {
            var assembly = ship.GetComponentInChildren<ShipAssembly>(true);
            var views = new PartView[PartDef.All.Count];
            int made = 0;
            foreach (PartDef def in PartDef.All)
            {
                if (!meshes.ContainsKey(def.Kind + "Frame") && !HasOwnModel(def.Kind)) continue;
                GameObject root = MakePartLook(def, m);
                DressNewLook(def, root, m, meshes, pivots);
                views[(int)def.Kind] = SavePrefab(root, $"{NewLookFolder}/Part_{def.Kind}").GetComponent<PartView>();
                made++;
            }
            Set(assembly, "newPartPrefabs", p =>
            {
                p.arraySize = views.Length;
                for (int i = 0; i < views.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = views[i];
            });
            NewGrinderRig(assembly.transform.Find("Grinder Rig"), ship.GetComponentInChildren<Grinder>(true), m, meshes);
            PrefabUtility.SaveAsPrefabAsset(ship, shipPath);
            Debug.Log($"Build New Part Looks: made {made} looks from {meshes.Count} meshes");
        }
        finally { PrefabUtility.UnloadPrefabContents(ship); }
        AssetDatabase.SaveAssets();
    }

    static void LoadLookMeshes(string path, bool readable, Dictionary<string, Mesh> meshes, Dictionary<string, Vector3> pivots)
    {
        if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) { Debug.LogError("[Stardust] " + path + " is missing; run its Blender/parts_*.py."); return; }
        if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.isReadable != readable || importer.importTangents != ModelImporterTangents.None || importer.importAnimation || !importer.generateMeshLods)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.importTangents = ModelImporterTangents.None;               // no normal maps
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = importer.importCameras = importer.importLights = importer.importBlendShapes = false;
            importer.generateMeshLods = true;                                   // fewer triangles far away
            importer.isReadable = readable;                                     // the cargo bay's are stretched at run time (CargoBayMeshes), the shredder's joined (GrinderShredder)
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true))
        {
            meshes[f.sharedMesh.name] = f.sharedMesh;
            pivots[f.sharedMesh.name] = f.transform.position - model.transform.position;
        }
    }

    /// <summary>The parts the style came from: their models are files of their own, not in the families (StardustSceneBuilder.Converters and .Tractor).</summary>
    static bool HasOwnModel(PartKind kind) => kind == PartKind.TractorProjector || Conversions.IsConverter(kind);

    /// <summary>Takes the boxes out of a look made by MakePartLook and puts the part's meshes in, each moving or glowing piece where the game drives it.</summary>
    static void DressNewLook(PartDef def, GameObject root, PartMaterials m, Dictionary<string, Mesh> meshes, Dictionary<string, Vector3> pivots)
    {
        PartKind kind = def.Kind;
        Transform t = root.transform;
        var view = root.GetComponent<PartView>();
        var so = new SerializedObject(view);
        var flame = so.FindProperty("flame").objectReferenceValue as Transform;
        bool keepFlame = flame != null && (def.Thrust > 0f || kind == PartKind.Hyperdrive); // exhaust and field cones, not a part's own glowing piece

        // Out with the drawn pieces: all but the heat shell, the build arrow, the exhaust, the drill's field and the grinder ghost's harvest zone.
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name;
            if (n == "Heat glow" || (n == "Zone" && kind == PartKind.Grinder) || (n == "Field" && kind == PartKind.Drill)) continue;
            if (r.transform.parent != null && r.transform.parent.name == "Thrust arrow") continue;
            if (keepFlame && r.transform.IsChildOf(flame)) continue;
            if (r.TryGetComponent(out BoxCollider _)) // a cargo bay wall: its collider stays
            {
                Object.DestroyImmediate(r.GetComponent<MeshFilter>());
                Object.DestroyImmediate(r);
            }
            else Object.DestroyImmediate(r.gameObject);
        }
        if (flame != null && !keepFlame) { Object.DestroyImmediate(flame.gameObject); Set(view, "flame", p => p.objectReferenceValue = null); }

        if (HasOwnModel(kind))
        {
            GameObject frame = kind == PartKind.TractorProjector ? NewLookTractor(def, t, view, m) : NewLookConverters(def, t, view, m);
            Transform hot = t.Find("Heat glow");
            if (frame == null || hot == null) return;
            hot.GetComponent<MeshFilter>().sharedMesh = frame.GetComponent<MeshFilter>().sharedMesh;
            hot.localScale = Vector3.one;
            return;
        }

        Transform barrel = t.Find("Barrel"), bit = t.Find("Bit");
        string name = kind.ToString();
        if (kind == PartKind.StorageBay)
        {
            // Three models: the small one, one for tiers 2 and 3, and one for the big tiers.
            var looks = new (string set, int from)[] { ("StorageBay", 1), ("StorageBayMedium", 2), ("StorageBayLarge", 4) };
            var made = new GameObject[looks.Length];
            for (int i = 0; i < looks.Length; i++)
            {
                made[i] = new GameObject(looks[i].set);
                made[i].transform.SetParent(t, false);
                foreach (string piece in new[] { "Frame", "Dark", "Steel", "Copper", "Paint", "Lit" })
                    if (meshes.TryGetValue(looks[i].set + piece, out Mesh mesh)) LookPiece(made[i].transform, mesh, piece, kind, m, Vector3.zero);
                made[i].SetActive(i == 0);
            }
            Set(view, "tierLooks", p =>
            {
                p.arraySize = looks.Length;
                for (int i = 0; i < looks.Length; i++)
                {
                    p.GetArrayElementAtIndex(i).FindPropertyRelative("look").objectReferenceValue = made[i];
                    p.GetArrayElementAtIndex(i).FindPropertyRelative("fromTier").intValue = looks[i].from;
                }
            });
            return;
        }

        var bayPieces = new List<(MeshFilter filter, Mesh mesh, Vector3 pivot)>();
        foreach (string piece in LookPieceNames)
        {
            if (!meshes.TryGetValue(name + piece, out Mesh mesh)) continue;
            Vector3 pivot = pivots[name + piece];
            if (piece == "Glow" && kind != PartKind.Drill && kind != PartKind.Grinder)
            {
                Transform glow = Glow(t, mesh, LookMaterial(piece, kind, m));
                Set(view, "flame", p => p.objectReferenceValue = glow);
                Set(view, "flameEvenly", p => p.boolValue = true);
                Set(view, "flameFrom", p => p.floatValue = 0.92f);
                continue;
            }
            Transform parent = t;
            Vector3 at = pivot;
            if (piece.StartsWith("Barrel")) parent = barrel;
            else if (piece.StartsWith("Bit")) { parent = bit; at = pivot - bit.localPosition; }
            else if (piece.StartsWith("Ring") && char.IsDigit(piece[piece.Length - 1])) { parent = barrel.Find("Lit ring " + piece[piece.Length - 1]); at = pivot - parent.localPosition; }
            else if (piece.StartsWith("Door")) { parent = t.Find(piece.StartsWith("DoorLeft") ? "Door left" : "Door right"); at = pivot - parent.localPosition; }
            GameObject go = LookPiece(parent, mesh, piece, kind, m, at);
            if (piece == "Nozzle" && so.FindProperty("nozzle").objectReferenceValue == null && !def.Omni) Set(view, "nozzle", p => p.objectReferenceValue = go.GetComponent<MeshRenderer>());
            if (kind == PartKind.CargoBay) bayPieces.Add((go.GetComponent<MeshFilter>(), mesh, pivot));
            if (kind == PartKind.Drill && piece == "Glow")
            {
                go.GetComponent<MeshRenderer>().enabled = false;
                Set(root.GetComponent<DrillView>(), "glow", p => p.objectReferenceValue = go.GetComponent<MeshRenderer>());
            }
        }
        // A hot part's shell follows the frame of an open part; the solid boxes keep the box.
        Transform shell = t.Find("Heat glow");
        if (shell != null && kind != PartKind.Hull && kind != PartKind.ReinforcedHull && kind != PartKind.CargoBay)
        {
            shell.GetComponent<MeshFilter>().sharedMesh = meshes[name + "Frame"];
            shell.SetLocalPositionAndRotation(pivots[name + "Frame"], Quaternion.identity);
            shell.localScale = Vector3.one;
        }
        if (kind == PartKind.CargoBay)
        {
            var bay = root.AddComponent<CargoBayMeshes>();
            Set(bay, "pieces", p =>
            {
                p.arraySize = bayPieces.Count;
                for (int i = 0; i < bayPieces.Count; i++)
                {
                    SerializedProperty e = p.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("filter").objectReferenceValue = bayPieces[i].filter;
                    e.FindPropertyRelative("mesh").objectReferenceValue = bayPieces[i].mesh;
                    e.FindPropertyRelative("pivot").vector3Value = bayPieces[i].pivot;
                }
            });
        }
    }

    static readonly string[] LookPieceNames =
    {
        "Frame", "Dark", "Steel", "Copper", "Paint", "Yellow", "Foil", "Solar", "Window", "Lit", "Glow", "Nozzle", "RingHot", "RingCold", "Spark", "Charge",
        "BitSteel", "BitDark", "BarrelFrame", "BarrelDark", "BarrelSteel", "Ring0", "Ring1", "Ring2", "Ring3",
        "DoorLeftFrame", "DoorLeftDark", "DoorLeftYellow", "DoorRightFrame", "DoorRightDark", "DoorRightYellow",
    };

    static GameObject LookPiece(Transform parent, Mesh mesh, string piece, PartKind kind, PartMaterials m, Vector3 at)
    {
        GameObject go = Piece(parent, mesh, LookMaterial(piece, kind, m));
        go.transform.localPosition = at;
        bool casts = piece.EndsWith("Frame") || piece.EndsWith("Dark") || piece.EndsWith("Steel") || piece == "Foil" || piece == "Solar"; // the big pieces: the rest sits on them
        go.GetComponent<MeshRenderer>().shadowCastingMode = casts ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    /// <summary>The material of a piece: the frame, paint and light are the part's own, the rest are shared by every part.</summary>
    static Material LookMaterial(string piece, PartKind kind, PartMaterials m)
    {
        LookColours c = newLookColours[kind];
        if (piece == "Nozzle") return kind == PartKind.Thruster || kind == PartKind.PropellantOmniThruster ? m.Nozzle : m.Dark;
        if (piece == "Spark") return LitMaterial("PartWarpSpark", new Color(0.85f, 0.08f, 0.06f), null, null, 0.2f, 0.8f, new Color(1f, 0.055f, 0.03f) * 2.2f);
        if (piece == "RingHot") return LitMaterial("PartPaintHot", new Color(0.85f, 0.12f, 0.08f), null, null, 0.2f, 0.5f);
        if (piece == "RingCold") return LitMaterial("PartPaintCold", new Color(0.1f, 0.3f, 0.9f), null, null, 0.2f, 0.5f);
        if (piece == "Foil") return LitMaterial("PartFoil", new Color(0.95f, 0.8f, 0.3f), null, null, 0.95f, 0.85f);
        if (piece == "Solar") return m.Panel;
        if (piece == "Window") return m.Window;
        if (piece == "Copper") return LitMaterial("PartFusionCoil", new Color(0.8f, 0.45f, 0.22f), null, null, 0.95f, 0.65f);
        if (piece == "Lit" || piece == "Glow" || piece.StartsWith("Ring")) return LitMaterial(NewMaterialFolder + kind + "Light", c.Light * 0.7f, null, null, 0f, 0.8f, c.Light * (1.4f * c.Strength));
        if (piece == "Paint" || piece == "Charge") return LitMaterial(NewMaterialFolder + kind + "Paint", c.Paint, null, null, 0.45f, 0.55f);
        if (piece.EndsWith("Yellow")) return m.Terminal;
        if (piece.EndsWith("Steel")) return m.Ring;
        if (piece.EndsWith("Dark")) return m.Dark;
        return LitMaterial(NewMaterialFolder + kind + "Frame", c.Tint, null, null, 0.7f, 0.5f);
    }

    /// <summary>The built grinder is drawn by the ship's rig: its new look goes beside the original block, and Grinder shows one of them.</summary>
    static void NewGrinderRig(Transform rig, Grinder grinder, PartMaterials m, Dictionary<string, Mesh> meshes)
    {
        Transform old = rig.Find("New look");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var look = new GameObject("New look").transform;
        look.SetParent(rig, false);
        MeshRenderer throat = null;
        foreach (string piece in new[] { "Frame", "Dark", "Steel", "Copper", "Paint", "Glow" })
        {
            GameObject go = LookPiece(look, meshes["Grinder" + piece], piece, PartKind.Grinder, m, Vector3.zero);
            if (piece == "Glow") { throat = go.GetComponent<MeshRenderer>(); throat.sharedMaterial = LitMaterial("GrinderGlow", new Color(0.28f, 0.15f, 0.07f), null, null, 0.1f, 0.35f, new Color(0.3f, 0.12f, 0.02f)); }
        }
        look.gameObject.SetActive(false);
        Set(grinder, "newLook", p => p.objectReferenceValue = look);
        Set(grinder, "newZone", p => p.objectReferenceValue = throat);
        Set(grinder, "originalLook", p =>
        {
            p.arraySize = 2;
            p.GetArrayElementAtIndex(0).objectReferenceValue = rig.Find("Body").gameObject;
            p.GetArrayElementAtIndex(1).objectReferenceValue = rig.Find("Front Trim").gameObject;
        });

        // The shredder in front: GrinderShredder lays these out for the grinder's width. The hard tips keep the original's material, which it lights.
        var shredder = rig.GetComponent<GrinderShredder>();
        Material edge = LitMaterial("ShredderEdge", new Color(0.72f, 0.72f, 0.74f), null, null, 1f, 0.7f, new Color(0.002f, 0.002f, 0.002f));
        string[] pieces = { "Frame", "Edge", "Dark", "Steel", "Paint", "Copper" };
        void Fill(string field, string model) => Set(shredder, field, p =>
        {
            string[] made = System.Array.FindAll(pieces, n => meshes.ContainsKey(model + n));
            p.arraySize = made.Length;
            for (int i = 0; i < made.Length; i++)
            {
                p.GetArrayElementAtIndex(i).FindPropertyRelative("mesh").objectReferenceValue = meshes[model + made[i]];
                p.GetArrayElementAtIndex(i).FindPropertyRelative("material").objectReferenceValue = made[i] == "Edge" ? edge : LookMaterial(made[i], PartKind.Grinder, m);
            }
        });
        Fill("newRotor", "GrinderRotor");
        Fill("newMount", "GrinderMount");
        Fill("newLink", "GrinderLink");
        Set(shredder, "newEdge", p => p.intValue = 1);
    }
}
