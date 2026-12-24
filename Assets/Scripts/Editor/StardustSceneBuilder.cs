using System;
using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Stardust/Build Game Scene: makes the first playable scene (Assets/Scenes/Stardust.unity) and the prefabs it uses
/// (Assets/Prefabs/Stardust: PlayerShip, TradeStation, CargoStation, QuestStation, GameHud). Safe to run again: it rebuilds the scene and the
/// prefabs (overwriting them in place, so their GUIDs and references stay) and touches no other scene.
///
/// The ship and the managers are copies of what GrinderPrototype has. That scene is opened additively (if it isn't open already)
/// and is only read: it's closed again without saving, or left as it was if it was already open. There are no hand-placed bodies:
/// the home asteroids, moon and planet are generated. One of the source's asteroids is copied (the way AsteroidSpawner and AsteroidPoly
/// copy them: hull pieces removed first, "Voxelica Stardust Edits.md" 2.7, and the generator's editor id reset) only to make the
/// streamed asteroid prefab from.
/// </summary>
public static partial class StardustSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Stardust.unity";
    const string SourceScenePath = "Assets/Scenes/GrinderPrototype.unity";
    const string PrefabFolder = "Assets/Prefabs/Stardust";
    const string ControlsPath = "Assets/Settings/Input/StardustControls.inputactions";
    const string ModelFolder = "Assets/ThirdParty/SpaceStationsCreator/Prefabs/Examples/Arcade/";
    const string SoundFolder = "Assets/ThirdParty/ithappy/Industrial_Sound_FX/";

    // Stations: 200-350 m from the ship's start, in three different directions.
    const float StationSize = 80f; // metres across
    static readonly Color TradeColor = new Color(0.5f, 0.89f, 1f);
    static readonly Color CargoColor = new Color(1f, 0.74f, 0.28f);
    static readonly Color QuestColor = new Color(0.82f, 0.58f, 1f);
    // Where they are is shared with generation (GalaxyRules), which keeps the home field's asteroids clear of them.
    static readonly Vector3 TradePosition = ToVector(GalaxyRules.TradeStationAt);
    static readonly Vector3 CargoPosition = ToVector(GalaxyRules.CargoStationAt);
    static readonly Vector3 QuestPosition = ToVector(GalaxyRules.QuestStationAt);
    static Vector3 ToVector(Double3 d) => new Vector3((float)d.X, (float)d.Y, (float)d.Z);

    [MenuItem("Stardust/Build Game Scene")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Stardust] Build the game scene outside Play mode."); return; }
        try { BuildInner(); }
        catch (Exception e) { Debug.LogError($"[Stardust] Build Game Scene failed: {e}"); }
        finally { EditorUtility.ClearProgressBar(); }
    }

    static void BuildInner()
    {
        UiSkinBuilder.Build(); // the code-built UI's look (Resources/UiSkin), from the Shift kit
        EnsureFolder(PrefabFolder);
        EnsureFolder(PrefabFolder + "/Materials");

        AssetDatabase.ImportAsset(ControlsPath);
        var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
        if (controls == null) { Debug.LogError($"[Stardust] {ControlsPath} not found (or not imported yet)."); return; }

        // The scene to copy from: used as it is if it's open, otherwise opened additively and closed again after.
        Scene source = SceneManager.GetSceneByPath(SourceScenePath);
        bool openedSource = false;
        if (!source.isLoaded)
        {
            EditorUtility.DisplayProgressBar("Stardust", "Opening GrinderPrototype (read only)", 0.1f);
            source = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Additive);
            openedSource = true;
        }
        if (!source.IsValid()) { Debug.LogError($"[Stardust] Couldn't open {SourceScenePath}."); return; }

        GameObject srcGrinder = FindRoot(source, "Grinder");
        GameObject srcField = FindRoot(source, "Asteroid Field");
        if (srcGrinder == null || srcField == null)
        {
            Debug.LogError("[Stardust] GrinderPrototype has no 'Grinder' or 'Asteroid Field' root object.");
            if (openedSource) EditorSceneManager.CloseScene(source, true);
            return;
        }

        EditorUtility.DisplayProgressBar("Stardust", "Building the scene", 0.3f);
        // Unity refuses an additive new scene while an untitled scene is open (the Test Runner leaves one behind).
        // Close untitled scenes that hold nothing unsaved; one with unsaved changes is the user's, so stop instead.
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (!string.IsNullOrEmpty(s.path)) continue;
            if (s.isDirty)
            {
                Debug.LogError("[Stardust] An untitled scene with unsaved changes is open. Save or close it, then build again.");
                if (openedSource) EditorSceneManager.CloseScene(source, true);
                return;
            }
            SceneManager.SetActiveScene(source);
            EditorSceneManager.CloseScene(s, true);
        }
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        Scene old = SceneManager.GetSceneByPath(ScenePath);
        if (old.isLoaded && old != scene) EditorSceneManager.CloseScene(old, true); // our own earlier build
        SceneManager.SetActiveScene(scene);

        // Copies are made under an inactive holder, set up, then moved out (which wakes them).
        var holder = new GameObject("~holder");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, scene);

        // --- managers (a scene with voxel bodies needs these; see GrinderPrototype)
        GameObject light = MoveOut(Clone(FindRoot(source, "Directional Light"), holder.transform));
        MoveOut(Clone(FindRoot(source, "Skybox Controller"), holder.transform));
        MoveOut(Clone(FindRoot(source, "Asteroid Ores"), holder.transform));
        MoveOut(Clone(FindRoot(source, "Asteroid Poly"), holder.transform));
        MoveOut(Clone(FindRoot(source, "Voxel LOD"), holder.transform));
        GameObject budget = Clone(FindRoot(source, "Hull Budget Controller"), holder.transform);
        if (budget != null) Set(budget.GetComponent<HullBudgetController>(), "showOnScreen", p => p.boolValue = false); // no IMGUI panel
        MoveOut(budget);
        MoveOut(Clone(FindRoot(source, "Body Saves"), holder.transform));

        // --- camera: the scene's own, without the free-fly debug tools
        GameObject cameraObject = Clone(FindRoot(source, "Main Camera"), holder.transform);
        if (cameraObject != null)
        {
            AsteroidPlayerTools tools = cameraObject.GetComponent<AsteroidPlayerTools>();
            if (tools != null) Object.DestroyImmediate(tools);
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 3.5f, -14f), Quaternion.identity);
            MoveOut(cameraObject);
        }

        // --- no hand-placed bodies: the home asteroids, moon and planet are all generated (GalaxyLayout, BigBodyLayout). One of the source
        // scene's field asteroids is copied only as the template the streamed asteroid prefab is made from, and removed again after.
        GameObject template = null;
        if (srcField.transform.childCount > 0)
        {
            template = Clone(srcField.transform.GetChild(0).gameObject, holder.transform);
            template.name = "~asteroid template";
            template.transform.position = new Vector3(0f, -5000f, 0f);
            SetSpacing(template, 0.5f, FindRoot(source, "Asteroid Poly")?.GetComponent<AsteroidPoly>());
            MoveOut(template);
        }
        else Debug.LogWarning("[Stardust] The source scene's Asteroid Field has no children: no template for the streamed asteroid.");

        // --- ship, stations, HUD (prefabs, then instances)
        EditorUtility.DisplayProgressBar("Stardust", "Making prefabs", 0.6f);
        GameObject shipPrefab = MakeShipPrefab(srcGrinder, holder.transform, controls);
        GameObject tradePrefab = MakeStationPrefab<TradeStation>("TradeStation", "Trade Station", "Arcade_SpaceStation4.prefab", TradeColor);
        GameObject cargoPrefab = MakeStationPrefab<CargoStation>("CargoStation", StationNames.SavedMining, "Arcade_SpaceStation1.prefab", CargoColor);
        GameObject questPrefab = MakeStationPrefab<QuestStation>("QuestStation", "Quest Station", "Arcade_SpaceStation8.prefab", QuestColor);
        GameObject hudPrefab = MakeHudPrefab();

        PlaceStation(tradePrefab, scene, "Trade Station", TradePosition, 200f);
        PlaceStation(cargoPrefab, scene, StationNames.Mining, CargoPosition, 70f);
        PlaceStation(questPrefab, scene, "Quest Station", QuestPosition, 320f);
        var hud = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab, scene);
        hud.name = "Game HUD";

        Object.DestroyImmediate(holder);
        AddAsteroidStreaming(scene);
        AddFleet(scene, controls);
        if (template != null) Object.DestroyImmediate(template);

        // --- lighting: the skybox, ambient from it, the directional light as the sun
        ApplyEnvironment(scene, light);

        EditorUtility.DisplayProgressBar("Stardust", "Saving", 0.9f);
        foreach (GameObject root in scene.GetRootGameObjects()) DropStaleVoxelMaps(root);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) { Debug.LogError($"[Stardust] Couldn't save {ScenePath}."); return; }

        AddToBuildSettings();

        if (openedSource) EditorSceneManager.CloseScene(source, true); // not saved
        SceneManager.SetActiveScene(scene);

        // Leave the editor with just the new scene when nothing else has unsaved changes; otherwise leave the others alone.
        bool othersDirty = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s != scene && s.isDirty) othersDirty = true;
        }
        if (!othersDirty) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        else Debug.LogWarning("[Stardust] Another open scene has unsaved changes, so Stardust.unity was left open next to it. Save or close that scene before pressing Play (Play would run both).");

        Debug.Log($"[Stardust] Built {ScenePath}: ship, three stations, HUD and the asteroid streamer (every body is generated). " +
                  $"Prefabs are in {PrefabFolder}.");
    }

    // ------------------------------------------------------------------ copying

    static GameObject FindRoot(Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects()) if (go.name == name) return go;
        Debug.LogWarning($"[Stardust] '{name}' isn't in {scene.name}.");
        return null;
    }

    /// <summary>
    /// A copy under the holder (so nothing wakes up yet). Voxelica bodies: the hull pieces are removed (a copy's would share the
    /// original's meshes) and each generator's editor id is reset (otherwise Voxelica takes the copy for an editor duplicate and
    /// copies the original's voxels into it).
    /// </summary>
    static GameObject Clone(GameObject source, Transform holder)
    {
        if (source == null) return null;
        GameObject copy = Object.Instantiate(source, holder);
        copy.name = source.name;
        foreach (VoxelPiece piece in copy.GetComponentsInChildren<VoxelPiece>(true))
        {
            if (piece == null) continue;
            if (piece.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            if (piece.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = null;
            piece.voxelMesh = null;
            Object.DestroyImmediate(piece.gameObject);
        }
        foreach (VoxelGenerator generator in copy.GetComponentsInChildren<VoxelGenerator>(true))
            generator.instanceID = generator.gameObject.GetEntityId();
        return copy;
    }

    /// <summary>Takes a copy out of the holder, to the scene's root; it wakes up here.</summary>
    static GameObject MoveOut(GameObject copy)
    {
        if (copy != null) copy.transform.SetParent(null, true);
        return copy;
    }

    static void Set(Object target, string field, Action<SerializedProperty> change)
    {
        if (target == null) return;
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning($"[Stardust] {target.GetType().Name} has no serialized field '{field}'."); return; }
        change(p);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ApplyEnvironment(Scene scene, GameObject sunObject)
    {
        // The SkyboxController (copied) names the skybox material; it also sets it itself when it wakes.
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (!go.TryGetComponent(out SkyboxController controller)) continue;
            SerializedProperty sky = new SerializedObject(controller).FindProperty("skybox");
            if (sky != null && sky.objectReferenceValue is Material m) RenderSettings.skybox = m;
            break;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
        if (sunObject != null && sunObject.TryGetComponent(out Light sun)) RenderSettings.sun = sun;
    }

    static void AddToBuildSettings()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(s => s.path == ScenePath);
        scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = path.Substring(0, path.LastIndexOf('/'));
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
    }

    static AudioClip LoadClip(params string[] names)
    {
        foreach (string name in names)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundFolder + name);
            if (clip != null) return clip;
        }
        Debug.LogWarning($"[Stardust] No audio clip found at {SoundFolder}{names[0]}: that sound slot stays empty.");
        return null;
    }

    // ------------------------------------------------------------------ ship

    /// <summary>
    /// The grinder rig drawn like any part: the body and trim in the Grinder part's material, the harvest zone box not drawn at all, and a glow strip on the
    /// front face (opaque, with emission) that Grinder lights dim when idle and bright while it grinds.
    /// </summary>
    static void OpaqueGrinderRig(Transform rig, PartMaterials materials, Grinder grinder)
    {
        Material partMaterial = materials.ByKind[(int)PartKind.Grinder];
        foreach (MeshRenderer r in rig.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.transform.name == "Harvest Zone") { r.enabled = false; continue; }
            if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
            r.sharedMaterial = partMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        Transform body = rig.Find("Body");
        if (body == null) return;
        Transform strip = body.Find("Glow Strip");
        if (strip == null)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Glow Strip";
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            strip = cube.transform;
            strip.SetParent(body, false);
        }
        strip.localPosition = new Vector3(0f, 0f, 0.5f);
        strip.localScale = new Vector3(0.84f, 0.84f, 0.012f);
        var glow = strip.GetComponent<MeshRenderer>();
        glow.sharedMaterial = LitMaterial("GrinderGlow", new Color(0.28f, 0.15f, 0.07f), null, null, 0.1f, 0.35f, new Color(0.3f, 0.12f, 0.02f));
        Set(grinder, "zoneRenderer", p => p.objectReferenceValue = glow);
        Set(grinder, "zoneIdleColor", p => p.colorValue = new Color(0.3f, 0.12f, 0.02f));
        Set(grinder, "zoneGrindingColor", p => p.colorValue = new Color(1.3f, 0.52f, 0.08f));
        AddShredder(rig);
    }

    const string ShredderModelPath = "Assets/Prefabs/Stardust/Models/ShredderRotor.fbx"; // made by Blender/shredder_rotor.py

    /// <summary>The spinning cutter shafts in the grinder's harvest zone (GrinderShredder): visual only. Fleet vessels copy the rig, so they get it too.</summary>
    static void AddShredder(Transform rig)
    {
        if (AssetImporter.GetAtPath(ShredderModelPath) is ModelImporter importer
            && (!importer.isReadable || importer.materialImportMode != ModelImporterMaterialImportMode.None))
        {
            importer.isReadable = true;                                        // the shafts are combined from the module at run time
            importer.materialImportMode = ModelImporterMaterialImportMode.None; // the materials are made here
            importer.SaveAndReimport();
        }
        Mesh module = null, bearing = null, cheek = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ShredderModelPath))
        {
            if (o is Mesh m && m.name == "RotorModule") module = m;
            if (o is Mesh b && b.name == "Bearing") bearing = b;
            if (o is Mesh c && c.name == "Cheek") cheek = c;
        }
        if (module == null) { Debug.LogError("[Stardust] " + ShredderModelPath + " is missing; run Blender/shredder_rotor.py."); return; }
        GrinderShredder shredder = rig.GetComponent<GrinderShredder>();
        if (shredder == null) shredder = rig.gameObject.AddComponent<GrinderShredder>();
        Set(shredder, "rotorModule", p => p.objectReferenceValue = module);
        Set(shredder, "bearing", p => p.objectReferenceValue = bearing);
        Set(shredder, "cheek", p => p.objectReferenceValue = cheek);
        Set(shredder, "steel", p => p.objectReferenceValue = LitMaterial("ShredderSteel", new Color(0.34f, 0.35f, 0.37f), null, null, 0.85f, 0.5f));
        // The hook tips: brighter steel, with emission on (near black) so GrinderShredder can make them glow hot while they bite.
        Set(shredder, "edge", p => p.objectReferenceValue = LitMaterial("ShredderEdge", new Color(0.72f, 0.72f, 0.74f), null, null, 1f, 0.7f, new Color(0.002f, 0.002f, 0.002f)));
    }

    static GameObject MakeShipPrefab(GameObject sourceGrinder, Transform holder, InputActionAsset controls)
    {
        GameObject ship = Clone(sourceGrinder, holder);
        ship.name = "Ship";

        // The world-space harvest readout and composition readout are debug panels (they wrapped badly and sat over the reticle);
        // the HUD shows the cargo and, next to the reticle, what the targeted or latched body is made of.
        Transform readout = ship.transform.Find("Readout");
        if (readout != null) readout.gameObject.SetActive(false);
        Transform composition = null;
        foreach (Transform child in ship.GetComponentsInChildren<Transform>(true)) if (child.name == "Composition Readout") composition = child;
        if (composition != null) composition.gameObject.SetActive(false);
        Set(ship.GetComponent<Grinder>(), "compositionReadout", p => p.objectReferenceValue = null); // so the grinder never switches it back on

        // The grinder rig (body, trim, harvest zone, readouts) becomes one object the ship's parts can place wherever the grinder part is.
        var rig = new GameObject("Grinder Rig").transform;
        rig.SetParent(ship.transform, false);
        foreach (string childName in new[] { "Body", "Front Trim", "Harvest Zone", "Readout", "Composition Readout" })
        {
            Transform child = FindDeep(ship.transform, childName);
            if (child != null) child.SetParent(rig, false);
        }
        MeshRenderer rigBody = rig.Find("Body") != null ? rig.Find("Body").GetComponent<MeshRenderer>() : null;

        // The old pilot's force code is gone from this scene (ShipFlight flies from parts); its see-through material stays, for the grinder body.
        GrinderPilot oldPilot = ship.GetComponent<GrinderPilot>();
        Material seeThrough = null;
        if (oldPilot != null)
        {
            SerializedProperty st = new SerializedObject(oldPilot).FindProperty("seeThroughMaterial");
            if (st != null) seeThrough = st.objectReferenceValue as Material;
            Object.DestroyImmediate(oldPilot);
        }
        Grinder grinderComponent = ship.GetComponent<Grinder>();
        Set(grinderComponent, "setsMass", p => p.boolValue = false); // the parts' cells set the ship's Mass

        ShipFlight flight = ship.AddComponent<ShipFlight>();
        Set(flight, "controls", p => p.objectReferenceValue = controls);


        OrbitCamera orbit = ship.AddComponent<OrbitCamera>();
        Set(orbit, "controls", p => p.objectReferenceValue = controls);

        // The parts: a look per kind, the materials for scaffolds and the build ghost, and build mode.
        PartMaterials partMaterials = MakePartMaterials();
        PartView[] partViews = MakePartPrefabs(partMaterials);
        ShipAssembly assembly = ship.AddComponent<ShipAssembly>();
        Set(assembly, "partPrefabs", p =>
        {
            p.arraySize = partViews.Length;
            for (int i = 0; i < partViews.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = partViews[i];
        });
        Set(assembly, "scaffoldMaterial", p => p.objectReferenceValue = partMaterials.Scaffold);
        Set(assembly, "ghostValidMaterial", p => p.objectReferenceValue = partMaterials.GhostValid);
        Set(assembly, "ghostInvalidMaterial", p => p.objectReferenceValue = partMaterials.GhostInvalid);
        Set(assembly, "ghostWarnMaterial", p => p.objectReferenceValue = partMaterials.GhostWarn);
        Set(assembly, "grinderRig", p => p.objectReferenceValue = rig);
        Set(assembly, "grinderBody", p => p.objectReferenceValue = rigBody);
        Set(assembly, "seeThroughMaterial", p => p.objectReferenceValue = null); // the grinder is solid and lit like every other part (no see-through)
        OpaqueGrinderRig(rig, partMaterials, grinderComponent);
        ShipBuildMode buildMode = ship.AddComponent<ShipBuildMode>();
        Set(buildMode, "controls", p => p.objectReferenceValue = controls);
        Set(buildMode, "anchorMaterial", p => p.objectReferenceValue = partMaterials.Anchor);

        // The tractor: its beam is a LineRenderer on a child, with an unlit additive material (made here).
        var beamObject = new GameObject("Tractor beam");
        beamObject.transform.SetParent(ship.transform, false);
        var beamLine = beamObject.AddComponent<LineRenderer>();
        Material beamMaterial = MakeBeamMaterial();
        beamLine.sharedMaterial = beamMaterial;
        beamLine.enabled = false;
        TowingTether tractor = ship.AddComponent<TowingTether>();
        Set(tractor, "controls", p => p.objectReferenceValue = controls);
        Set(tractor, "line", p => p.objectReferenceValue = beamLine);
        Set(tractor, "beamMaterial", p => p.objectReferenceValue = beamMaterial);
        Set(buildMode, "edgeMaterial", p => p.objectReferenceValue = beamMaterial); // the selection box's edges: the same unlit additive look, tinted yellow by the line

        // All the ship's and the stations' sounds come from the Industrial Sound FX pack. Any clip that's missing stays silent.
        ShipAudio audio = ship.AddComponent<ShipAudio>();
        Set(audio, "thrusterLoop", p => p.objectReferenceValue = LoadClip("Tools&Crafting/Blowtorch_Flame_Loop_v1.wav"));
        Set(audio, "tractorHum", p => p.objectReferenceValue = LoadClip("Ambience/Electrical_Hum_Loop_v1.wav"));
        Set(audio, "tractorReel", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Winch_Hoist_Loop_v1.wav"));
        Set(audio, "latchClick", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
        Set(audio, "releaseHiss", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Hydraulic_Hiss_v1.wav"));
        Set(audio, "sellChime", p => p.objectReferenceValue = LoadClip("UI/UI_Confirm_v1.wav"));
        Set(audio, "questChime", p => p.objectReferenceValue = LoadClip("UI/UI_Success_v1.wav"));
        Set(audio, "storageFullBlip", p => p.objectReferenceValue = LoadClip("UI/UI_Access_Denied_v1.wav"));
        Set(audio, "errorBlip", p => p.objectReferenceValue = LoadClip("UI/UI_Error_v1.wav"));
        Set(audio, "dockBlip", p => p.objectReferenceValue = LoadClip("UI/UI_Open.wav"));

        ShipEconomy(ship, controls);
        ShipPower(ship, controls);
        ShipBuilders(ship, controls);
        ShipCrafting(ship, controls);
        ShipFuel(ship, controls);
        ShipHeat(ship, controls);
        ShipCargo(ship, controls);
        ShipToolSelector(ship, controls);
        ShipCannon(ship, controls);
        ShipLaser(ship, controls);
        ShipCharge(ship, controls);
        ShipHyper(ship, controls);
        ShipDrill(ship, controls);
        ShipOoze(ship, controls);
        // Every system on every ship: the autopilot's harvest behaviour (the grinder's sound is ShipAudio's, 3D, on every ship).
        if (ship.GetComponent<Ship>() == null) ship.AddComponent<Ship>(); // (ShipAudio already added it)
        ship.AddComponent<HarvestRunner>();
        return SavePrefab(ship, "Ship");
    }

    // Extension points, each implemented in its own file (StardustSceneBuilder.Economy.cs, .Power.cs, .Builders.cs).
    // Ship*: add and wire that feature's components on the ship prefab root before it is saved.
    // Hud*: add that feature's panels under the HUD canvas, wire them into GameHud through the SerializedObject (the caller applies
    // it), and add any panel the station markers should keep out of to avoidPanels.
    static partial void ShipEconomy(GameObject ship, InputActionAsset controls);
    static partial void ShipPower(GameObject ship, InputActionAsset controls);
    static partial void ShipBuilders(GameObject ship, InputActionAsset controls);
    static partial void HudEconomy(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    static partial void HudPower(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    static partial void HudBuilders(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    // Milestone 7: StardustSceneBuilder.Crafting.cs, .Fuel.cs, .Heat.cs, .Cargo.cs.
    static partial void ShipCrafting(GameObject ship, InputActionAsset controls);
    static partial void ShipFuel(GameObject ship, InputActionAsset controls);
    static partial void ShipHeat(GameObject ship, InputActionAsset controls);
    static partial void ShipCargo(GameObject ship, InputActionAsset controls);
    static partial void HudFuel(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    static partial void HudHeat(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    static partial void HudCargo(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    // Milestone 9: StardustSceneBuilder.Tools.cs (the lead: the tool selector and the HUD's tool panel), .Cannon.cs, .Laser.cs, .Charge.cs.
    static partial void ShipToolSelector(GameObject ship, InputActionAsset controls);
    static partial void ShipCannon(GameObject ship, InputActionAsset controls);
    static partial void ShipLaser(GameObject ship, InputActionAsset controls);
    static partial void ShipCharge(GameObject ship, InputActionAsset controls);
    static partial void ShipHyper(GameObject ship, InputActionAsset controls);
    static partial void ShipDrill(GameObject ship, InputActionAsset controls);
    static partial void ShipOoze(GameObject ship, InputActionAsset controls);
    static partial void HudTools(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    static partial void HudHyper(Transform canvas, SerializedObject hud, List<Object> avoidPanels);
    /// <summary>
    /// Part looks for each feature's own kinds, called for every part prefab before its default look. Root is the part's root (its
    /// BoxCollider is the def's whole box; replace it for a hollow part). Set drawn true to skip the default "Body" cube and details.
    /// Each implementation handles only its own kinds and leaves the rest alone.
    /// </summary>
    static partial void PartLookCrafting(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookFuel(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookHeat(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookCargo(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookCannon(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookLaser(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookCharge(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookHyper(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookDrill(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookOoze(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    static partial void PartLookWarp(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn);
    /// <summary>Hook for the HUD layout (Tab to arrange): Panels is every panel the player may move and scale.</summary>
    static partial void HudLayout(Transform canvas, SerializedObject hud, List<Object> panels);

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t != root && t.name == name) return t;
        return null;
    }

    /// <summary>The tractor beam's material: unlit and additive, from URP's particle shader (blend set by hand, as its inspector would).</summary>
    static Material MakeBeamMaterial()
    {
        string path = $"{PrefabFolder}/Materials/TractorBeam.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        bool urp = shader != null;
        if (!urp) shader = Shader.Find("Sprites/Default"); // alpha-blended, still unlit and takes the line's colours
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else material.shader = shader;
        if (urp)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            SetFloat(material, "_Surface", 1f);                                  // transparent
            SetFloat(material, "_Blend", 2f);                                    // additive
            SetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            SetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            SetFloat(material, "_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            SetFloat(material, "_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            SetFloat(material, "_ZWrite", 0f);
            SetFloat(material, "_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    static void SetFloat(Material material, string property, float value)
    {
        if (material.HasProperty(property)) material.SetFloat(property, value);
    }

    /// <summary>Gives a copied body its own voxel spacing, which sets its size, and keeps the shape Asteroid Poly would have given it.</summary>
    static void SetSpacing(GameObject body, float spacing, AsteroidPoly defaults)
    {
        if (body == null) return;
        BodyShape shape = body.GetComponent<BodyShape>();
        if (shape == null)
        {
            shape = body.AddComponent<BodyShape>();
            float radius = 0.33f, lumpiness = 0.08f, frequency = 2.5f;
            int layers = 3;
            if (defaults != null)
            {
                var so = new SerializedObject(defaults);
                radius = so.FindProperty("radius")?.floatValue ?? radius;
                lumpiness = so.FindProperty("lumpiness")?.floatValue ?? lumpiness;
                frequency = so.FindProperty("lumpFrequency")?.floatValue ?? frequency;
                layers = so.FindProperty("detailLayers")?.intValue ?? layers;
            }
            Set(shape, "radius", p => p.floatValue = radius);
            Set(shape, "lumpiness", p => p.floatValue = lumpiness);
            Set(shape, "lumpFrequency", p => p.floatValue = frequency);
            Set(shape, "detailLayers", p => p.intValue = layers);
            Set(shape, "overrideCellSize", p => p.boolValue = false); // Asteroid Poly's cell size, as before
        }
        Set(shape, "voxelSpacing", p => p.floatValue = spacing);
    }

    /// <summary>
    /// Clears the voxel map Voxelica's save system keeps in its ScriptableObject module. The bodies copied from the prototype scene carry
    /// Voxelica's 37 MB VoxelMap_Benchmark there, left over from its sample prefab: nothing loads it (LoadOnStart and AutoLoad are off, and
    /// the game saves and loads bodies itself, BodySaves), but a reference is enough for a build to include the whole map.
    /// </summary>
    static void DropStaleVoxelMaps(GameObject root)
    {
        foreach (VoxelSaveSystem save in root.GetComponentsInChildren<VoxelSaveSystem>(true))
        {
            var so = new SerializedObject(save);
            SerializedProperty map = so.FindProperty("ModuleScriptableObject._VoxelMap");
            SerializedProperty top = so.FindProperty("_VoxelMap");
            bool changed = false;
            if (map != null && map.objectReferenceValue != null) { map.objectReferenceValue = null; changed = true; }
            if (top != null && top.objectReferenceValue != null) { top.objectReferenceValue = null; changed = true; }
            if (changed) so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void PlaceStation(GameObject prefab, Scene scene, string name, Vector3 position, float yaw)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        instance.name = name;
        instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
    }

    static GameObject SavePrefab(GameObject root, string name)
    {
        DropStaleVoxelMaps(root);
        string path = $"{PrefabFolder}/{name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ------------------------------------------------------------------ ship parts (looks)

    const string TextureFolder = "Assets/ThirdParty/Archanor/Sci-Fi Arsenal/Sci-Fi Textures/Textures/";

    /// <summary>The materials the part looks and the build ghost use (all assets in Prefabs/Stardust/Materials).</summary>
    sealed class PartMaterials
    {
        public Material[] ByKind = new Material[PartDef.All.Count];
        public Material Scaffold, GhostValid, GhostInvalid, GhostWarn, Anchor;
        public Material Nozzle, NozzleBlocked, Flame, Band, Panel, Ring, Dark, Lens, Terminal, Window;
    }

    static Texture2D LoadTexture(string file)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + file);
        if (texture == null) Debug.LogWarning($"[Stardust] Texture {TextureFolder}{file} not found: that material is a flat colour.");
        return texture;
    }

    /// <summary>A URP Lit material made (or updated in place) as an asset: tinted, with an optional base map and normal map from the project's Sci-Fi Arsenal textures.</summary>
    static Material LitMaterial(string name, Color tint, string baseMap, string normalMap, float metallic, float smoothness, Color? emission = null)
    {
        string path = $"{PrefabFolder}/Materials/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", tint);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        Texture2D map = string.IsNullOrEmpty(baseMap) ? null : LoadTexture(baseMap);
        material.SetTexture("_BaseMap", map);
        Texture2D normal = string.IsNullOrEmpty(normalMap) ? null : LoadTexture(normalMap);
        material.SetTexture("_BumpMap", normal);
        if (normal != null) { material.EnableKeyword("_NORMALMAP"); material.SetFloat("_BumpScale", 1f); }
        else material.DisableKeyword("_NORMALMAP");
        if (emission.HasValue && emission.Value.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission.Value);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }
        else { material.DisableKeyword("_EMISSION"); material.SetColor("_EmissionColor", Color.black); }
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>A see-through URP Lit material (alpha blended, no depth write, no shadows): the scaffold, the ghost and the flame.</summary>
    static Material GlassMaterial(string name, Color color, Color emission)
    {
        Material material = LitMaterial(name, color, null, null, 0f, 0.5f, emission);
        material.SetOverrideTag("RenderType", "Transparent");
        SetFloat(material, "_Surface", 1f);                                  // transparent
        SetFloat(material, "_Blend", 0f);                                    // alpha
        SetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        SetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetFloat(material, "_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        SetFloat(material, "_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetFloat(material, "_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetShaderPassEnabled("ShadowCaster", false);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }

    static PartMaterials MakePartMaterials()
    {
        var m = new PartMaterials();
        // Each kind has its own tint over the project's textures: floor tiles, crates and pipes.
        m.ByKind[(int)PartKind.Hull] = LitMaterial("PartHull", new Color(0.72f, 0.78f, 0.86f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Thruster] = LitMaterial("PartThruster", new Color(1f, 0.62f, 0.3f), "pipe01.png", "pipe01_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.Gyroscope] = LitMaterial("PartGyroscope", new Color(0.75f, 0.55f, 1f), "pipe01.png", "pipe01_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.StorageBay] = LitMaterial("PartStorage", new Color(1f, 0.85f, 0.45f), "crate2.png", "crate2_n.png", 0.2f, 0.35f);
        m.ByKind[(int)PartKind.Battery] = LitMaterial("PartBattery", new Color(0.55f, 1f, 0.6f), "floortile09.png", "floortile09_n.png", 0.4f, 0.4f);
        m.ByKind[(int)PartKind.SolarGenerator] = LitMaterial("PartSolar", new Color(0.35f, 0.45f, 0.62f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Grinder] = LitMaterial("PartGrinder", new Color(0.85f, 0.6f, 0.35f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.TowingTether] = LitMaterial("PartTractor", new Color(0.4f, 0.9f, 1f), "pipe01.png", "pipe01_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.BuilderBay] = LitMaterial("PartBuilder", new Color(0.5f, 0.95f, 0.8f), "floortile09.png", "floortile09_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Cockpit] = LitMaterial("PartCockpit", new Color(0.78f, 0.82f, 0.9f), "floortile4.png", "floortile4_n.png", 0.5f, 0.5f);
        // Milestone 7 defaults: each feature's PartLook hook may draw its own kinds over these.
        m.ByKind[(int)PartKind.PropellantOmniThruster] = LitMaterial("PartPropellantOmni", new Color(1f, 0.7f, 0.42f), "pipe01.png", "pipe01_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.MooviumOmniThruster] = LitMaterial("PartMooviumOmni", new Color(0.96f, 0.86f, 0.96f), "floortile09.png", "floortile09_n.png", 0.5f, 0.65f);
        m.ByKind[(int)PartKind.PhotonOmniThruster] = LitMaterial("PartPhotonOmni", new Color(1f, 0.96f, 0.72f), "pipe01.png", "pipe01_n.png", 0.7f, 0.6f);
        m.ByKind[(int)PartKind.MooviumThruster] = LitMaterial("PartMooviumThruster", new Color(0.96f, 0.86f, 0.96f), "floortile09.png", "floortile09_n.png", 0.5f, 0.65f);
        m.ByKind[(int)PartKind.PhotonThruster] = LitMaterial("PartPhoton", new Color(1f, 0.95f, 0.6f), "pipe01.png", "pipe01_n.png", 0.7f, 0.6f);
        m.ByKind[(int)PartKind.Radiator] = LitMaterial("PartRadiator", new Color(0.95f, 0.45f, 0.35f), "floortile09.png", "floortile09_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.HeatSink] = LitMaterial("PartHeatSink", new Color(0.45f, 0.42f, 0.4f), "floortile09.png", "floortile09_n.png", 0.7f, 0.4f);
        m.ByKind[(int)PartKind.Insulation] = LitMaterial("PartInsulation", new Color(0.95f, 0.92f, 0.8f), "crate2.png", "crate2_n.png", 0.0f, 0.2f);
        m.ByKind[(int)PartKind.Fabricator] = LitMaterial("PartFabricator", new Color(0.55f, 0.75f, 1f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Assembler] = LitMaterial("PartAssembler", new Color(0.4f, 0.55f, 0.95f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Factory] = LitMaterial("PartFactory", new Color(0.95f, 0.62f, 0.3f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Refinery] = LitMaterial("PartRefinery", new Color(0.7f, 0.5f, 0.4f), "floortile4.png", "floortile4_n.png", 0.5f, 0.45f);
        m.ByKind[(int)PartKind.Electrolysis] = LitMaterial("PartElectrolysis", new Color(0.45f, 0.85f, 0.95f), "pipe01.png", "pipe01_n.png", 0.6f, 0.55f);
        m.ByKind[(int)PartKind.CargoBay] = LitMaterial("PartCargoBay", new Color(0.6f, 0.62f, 0.58f), "floortile4.png", "floortile4_n.png", 0.5f, 0.4f);
        m.ByKind[(int)PartKind.MooringClamp] = LitMaterial("PartClamp", new Color(0.95f, 0.75f, 0.2f), "pipe01.png", "pipe01_n.png", 0.7f, 0.5f);
        m.ByKind[(int)PartKind.DockingArm] = LitMaterial("PartDockingArm", new Color(0.35f, 0.78f, 0.95f), "pipe01.png", "pipe01_n.png", 0.75f, 0.55f);
        m.ByKind[(int)PartKind.ReinforcedHull] = LitMaterial("PartReinforced", new Color(0.5f, 0.55f, 0.62f), "floortile4.png", "floortile4_n.png", 0.8f, 0.55f);
        // Milestone 9 defaults: the mining tools' PartLook hooks draw over these.
        m.ByKind[(int)PartKind.MassCannon] = LitMaterial("PartMassCannon", new Color(0.62f, 0.6f, 0.56f), "pipe01.png", "pipe01_n.png", 0.8f, 0.5f);
        m.ByKind[(int)PartKind.LaserCutter] = LitMaterial("PartLaserCutter", new Color(0.95f, 0.35f, 0.5f), "floortile09.png", "floortile09_n.png", 0.6f, 0.6f);
        m.ByKind[(int)PartKind.ChargeLauncher] = LitMaterial("PartChargeLauncher", new Color(0.95f, 0.55f, 0.15f), "crate2.png", "crate2_n.png", 0.4f, 0.4f);
        m.ByKind[(int)PartKind.Hyperdrive] = LitMaterial("PartHyperdrive", new Color(0.22f, 0.3f, 0.46f), "floortile4.png", "floortile4_n.png", 0.85f, 0.7f);
        m.ByKind[(int)PartKind.WarpDrive] = LitMaterial("PartWarpDrive", new Color(0.17f, 0.3f, 0.21f), "floortile09.png", "floortile09_n.png", 0.85f, 0.7f);
        // Milestone 15: the Drill and the Transport bay.
        m.ByKind[(int)PartKind.OozeBeam] = LitMaterial("PartOozeBeam", new Color(0.35f, 0.75f, 0.45f), "floortile09.png", "floortile09_n.png", 0.6f, 0.6f);
        m.ByKind[(int)PartKind.Drill] = LitMaterial("PartDrill", new Color(0.85f, 0.62f, 0.2f), "pipe01.png", "pipe01_n.png", 0.8f, 0.5f);
        m.ByKind[(int)PartKind.ThermalGenerator] = LitMaterial("PartThermalGen", new Color(0.75f, 0.45f, 0.2f), "pipe01.png", "pipe01_n.png", 0.7f, 0.6f);
        m.ByKind[(int)PartKind.CombustionHeater] = LitMaterial("PartHeater", new Color(0.55f, 0.2f, 0.15f), "floortile4.png", "floortile4_n.png", 0.7f, 0.5f);
        m.ByKind[(int)PartKind.RadioisotopeHeater] = LitMaterial("PartIsotope", new Color(0.4f, 0.55f, 0.3f), "floortile4.png", "floortile4_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.SensorArray] = LitMaterial("PartSensor", new Color(0.35f, 0.8f, 0.6f), "floortile4.png", "floortile4_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.FissionGenerator] = LitMaterial("PartFission", new Color(0.5f, 0.53f, 0.56f), "floortile4.png", "floortile4_n.png", 0.7f, 0.5f);
        m.ByKind[(int)PartKind.FusionGenerator] = LitMaterial("PartFusion", new Color(0.66f, 0.7f, 0.78f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.CoolantPump] = LitMaterial("PartCoolantPump", new Color(0.45f, 0.72f, 0.82f), "pipe01.png", "pipe01_n.png", 0.7f, 0.5f);
        m.ByKind[(int)PartKind.Scoop] = LitMaterial("PartScoop", new Color(0.5f, 0.52f, 0.55f), "floortile4.png", "floortile4_n.png", 0.6f, 0.5f);
        m.ByKind[(int)PartKind.CryoniteCoolantPump] = LitMaterial("PartCryonitePump", new Color(0.82f, 0.9f, 1f), "pipe01.png", "pipe01_n.png", 0.7f, 0.6f);
        // The Specialized producers: a steel housing in the colour of the material they make (StardustSceneBuilder.Producers draws the rest).
        m.ByKind[(int)PartKind.MooviumProducer] = LitMaterial("PartMooviumProducer", new Color(0.86f, 0.74f, 0.9f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.GravititeProducer] = LitMaterial("PartGravititeProducer", new Color(0.55f, 0.5f, 0.8f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.Helium3Producer] = LitMaterial("PartHelium3Producer", new Color(0.95f, 0.8f, 0.45f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.CryoniteProducer] = LitMaterial("PartCryoniteProducer", new Color(0.6f, 0.85f, 0.95f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.FusionConverter] = LitMaterial("PartFusionConverter", new Color(0.4f, 0.38f, 0.5f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.FissionConverter] = LitMaterial("PartFissionConverter", new Color(0.34f, 0.38f, 0.33f), "floortile4.png", "floortile4_n.png", 0.7f, 0.5f);
        m.ByKind[(int)PartKind.TractorProjector] = LitMaterial("PartTractorBeam", new Color(0.56f, 0.62f, 0.7f), null, null, 0.75f, 0.55f);
        m.ByKind[(int)PartKind.ShieldGenerator] = LitMaterial("PartShieldGenerator", new Color(0.42f, 0.56f, 0.75f), "floortile09.png", "floortile09_n.png", 0.7f, 0.55f);
        m.ByKind[(int)PartKind.TransportBay] = LitMaterial("PartTransportBay", new Color(0.5f, 0.62f, 0.7f), "floortile4.png", "floortile4_n.png", 0.6f, 0.5f);
        m.Nozzle = LitMaterial("PartNozzle", new Color(1f, 0.55f, 0.2f), null, null, 0.2f, 0.4f, new Color(1f, 0.4f, 0.1f) * 1.5f);
        m.NozzleBlocked = LitMaterial("PartNozzleBlocked", new Color(0.9f, 0.1f, 0.08f), null, null, 0.2f, 0.4f, new Color(1f, 0.05f, 0.03f) * 2f);
        m.Band = LitMaterial("PartBand", new Color(0.25f, 0.2f, 0.12f), null, null, 0.6f, 0.4f);
        m.Panel = LitMaterial("PartSolarPanel", new Color(0.05f, 0.12f, 0.35f), null, null, 0.9f, 0.9f, new Color(0.02f, 0.06f, 0.2f));
        m.Ring = LitMaterial("PartRing", new Color(0.8f, 0.82f, 0.9f), null, null, 0.95f, 0.8f);
        m.Dark = LitMaterial("PartDark", new Color(0.12f, 0.13f, 0.16f), null, null, 0.7f, 0.4f);
        m.Lens = LitMaterial("PartLens", new Color(0.3f, 0.9f, 1f), null, null, 0.2f, 0.9f, new Color(0.2f, 0.8f, 1f) * 1.5f);
        m.Window = LitMaterial("PartWindow", new Color(1f, 0.85f, 0.45f), null, null, 0.1f, 0.95f, new Color(1f, 0.75f, 0.3f) * 1.6f);
        m.Terminal = LitMaterial("PartTerminal", new Color(0.9f, 0.9f, 0.4f), null, null, 0.9f, 0.7f);
        m.Flame = GlassMaterial("PartFlame", new Color(1f, 0.6f, 0.2f, 0.75f), new Color(1f, 0.5f, 0.1f) * 2.5f);
        m.Scaffold = GlassMaterial("PartScaffold", new Color(0.35f, 0.9f, 1f, 0.35f), new Color(0.1f, 0.4f, 0.55f));
        m.GhostValid = GlassMaterial("GhostValid", new Color(0.3f, 1f, 0.45f, 0.4f), new Color(0.05f, 0.5f, 0.15f));
        m.GhostInvalid = GlassMaterial("GhostInvalid", new Color(1f, 0.2f, 0.2f, 0.4f), new Color(0.55f, 0.04f, 0.04f));
        m.GhostWarn = GlassMaterial("GhostWarn", new Color(1f, 0.75f, 0.2f, 0.4f), new Color(0.5f, 0.3f, 0.02f));
        m.Anchor = GlassMaterial("AnchorGlass", new Color(1f, 0.35f, 0.9f, 0.5f), new Color(0.55f, 0.08f, 0.45f)); // magenta: cyan is the scaffold colour
        return m;
    }

    /// <summary>One look per kind of part, saved as prefabs (Prefabs/Stardust/Parts/Part_X.prefab). Returns their PartViews in PartKind order.</summary>
    static PartView[] MakePartPrefabs(PartMaterials m)
    {
        EnsureFolder(PrefabFolder + "/Parts");
        var views = new PartView[PartDef.All.Count];
        foreach (PartDef def in PartDef.All) views[(int)def.Kind] = MakePartPrefab(def, m);
        return views;
    }

    /// <summary>One kind's look, saved as its prefab (Prefabs/Stardust/Parts/Part_X.prefab).</summary>
    static PartView MakePartPrefab(PartDef def, PartMaterials m) => SavePrefab(MakePartLook(def, m), $"Parts/Part_{def.Kind}").GetComponent<PartView>();

    /// <summary>One kind's original look, wired up, in the open scene (the new look starts from it: StardustSceneBuilder.NewLooks).</summary>
    static GameObject MakePartLook(PartDef def, PartMaterials m)
    {
        {
            var root = new GameObject("Part_" + def.Kind);
            var view = root.AddComponent<PartView>();
            Set(view, "kind", p => p.enumValueIndex = (int)def.Kind);
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(def.Size.X, def.Size.Y, def.Size.Z);
            Transform t = root.transform;
            Material body = m.ByKind[(int)def.Kind];
            Vector3 size = new Vector3(def.Size.X, def.Size.Y, def.Size.Z);
            Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z

            bool drawn = false;
            PartLookCrafting(def, t, view, m, ref drawn);
            PartLookFuel(def, t, view, m, ref drawn);
            PartLookHeat(def, t, view, m, ref drawn);
            PartLookCargo(def, t, view, m, ref drawn);
            PartLookCannon(def, t, view, m, ref drawn);
            PartLookLaser(def, t, view, m, ref drawn);
            PartLookCharge(def, t, view, m, ref drawn);
            PartLookHyper(def, t, view, m, ref drawn);
            PartLookDrill(def, t, view, m, ref drawn);
            PartLookOoze(def, t, view, m, ref drawn);
            PartLookWarp(def, t, view, m, ref drawn);
            PartLookOmni(def, t, view, m, ref drawn);
            PartLookReactor(def, t, view, m, ref drawn);
            PartLookScoop(def, t, view, m, ref drawn);
            PartLookProducers(def, t, view, m, ref drawn);
            PartLookConverters(def, t, view, m, ref drawn);
            PartLookTractor(def, t, view, m, ref drawn);
            PartLookShield(def, t, view, m, ref drawn);
            if (!drawn) Prim(PrimitiveType.Cube, t, "Body", Vector3.zero, Quaternion.identity, size, body);
            if (!drawn) switch (def.Kind)
            {
                case PartKind.Thruster:
                {
                    // Pushes along +Z; the nozzle and its exhaust are on the -Z side.
                    Prim(PrimitiveType.Cylinder, t, "Nozzle bell", new Vector3(0f, 0f, -0.58f), alongZ, new Vector3(0.74f, 0.1f, 0.74f), m.Dark);
                    GameObject lip = Prim(PrimitiveType.Cylinder, t, "Nozzle", new Vector3(0f, 0f, -0.7f), alongZ, new Vector3(0.52f, 0.04f, 0.52f), m.Nozzle);
                    var flame = new GameObject("Flame").transform; // scaled along Z by the throttle
                    flame.SetParent(t, false);
                    flame.localPosition = new Vector3(0f, 0f, -0.74f);
                    GameObject cone = Prim(PrimitiveType.Cylinder, flame, "Flame cone", new Vector3(0f, 0f, -0.6f), alongZ, new Vector3(0.4f, 0.6f, 0.4f), m.Flame);
                    cone.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Set(view, "nozzle", p => p.objectReferenceValue = lip.GetComponent<MeshRenderer>());
                    Set(view, "blockedMaterial", p => p.objectReferenceValue = m.NozzleBlocked);
                    Set(view, "flame", p => p.objectReferenceValue = flame);
                    break;
                }
                case PartKind.Gyroscope:
                    Prim(PrimitiveType.Cylinder, t, "Ring", Vector3.zero, Quaternion.identity, new Vector3(1.08f, 0.05f, 1.08f), m.Ring);
                    Prim(PrimitiveType.Cylinder, t, "Disc top", new Vector3(0f, 0.5f, 0f), Quaternion.identity, new Vector3(0.6f, 0.02f, 0.6f), m.Ring);
                    Prim(PrimitiveType.Cylinder, t, "Disc bottom", new Vector3(0f, -0.5f, 0f), Quaternion.identity, new Vector3(0.6f, 0.02f, 0.6f), m.Ring);
                    break;
                case PartKind.StorageBay:
                    Prim(PrimitiveType.Cube, t, "Band top", new Vector3(0f, 0.3f, 0f), Quaternion.identity, new Vector3(1.04f, 0.12f, 1.04f), m.Band);
                    Prim(PrimitiveType.Cube, t, "Band bottom", new Vector3(0f, -0.3f, 0f), Quaternion.identity, new Vector3(1.04f, 0.12f, 1.04f), m.Band);
                    break;
                case PartKind.Battery:
                    Prim(PrimitiveType.Cylinder, t, "Terminal left", new Vector3(-0.2f, 0.53f, 0f), Quaternion.identity, new Vector3(0.2f, 0.03f, 0.2f), m.Terminal);
                    Prim(PrimitiveType.Cylinder, t, "Terminal right", new Vector3(0.2f, 0.53f, 0f), Quaternion.identity, new Vector3(0.2f, 0.03f, 0.2f), m.Terminal);
                    break;
                case PartKind.SolarGenerator:
                    // A flat panel on the +Z face of the 3 x 3 x 1 box.
                    Prim(PrimitiveType.Cube, t, "Panel", new Vector3(0f, 0f, 0.53f), Quaternion.identity, new Vector3(2.8f, 2.8f, 0.06f), m.Panel);
                    break;
                case PartKind.TowingTether:
                {
                    Prim(PrimitiveType.Cylinder, t, "Barrel", new Vector3(0f, 0f, 0.62f), alongZ, new Vector3(0.5f, 0.12f, 0.5f), m.Ring);
                    Prim(PrimitiveType.Cylinder, t, "Lens", new Vector3(0f, 0f, 0.75f), alongZ, new Vector3(0.34f, 0.02f, 0.34f), m.Lens);
                    var emitter = new GameObject("Emitter").transform; // the beam starts here and points along +Z
                    emitter.SetParent(t, false);
                    emitter.localPosition = new Vector3(0f, 0f, 0.78f);
                    Set(view, "emitter", p => p.objectReferenceValue = emitter);
                    break;
                }
                case PartKind.BuilderBay:
                {
                    // A hatch on the +Z face: a dark opening in a frame of four bars, with the dock pad the drones land on in front of it.
                    Prim(PrimitiveType.Cube, t, "Hatch", new Vector3(0f, 0f, 0.505f), Quaternion.identity, new Vector3(0.64f, 0.64f, 0.02f), m.Dark);
                    Prim(PrimitiveType.Cube, t, "Frame top", new Vector3(0f, 0.36f, 0.52f), Quaternion.identity, new Vector3(0.8f, 0.08f, 0.06f), m.Terminal);
                    Prim(PrimitiveType.Cube, t, "Frame bottom", new Vector3(0f, -0.36f, 0.52f), Quaternion.identity, new Vector3(0.8f, 0.08f, 0.06f), m.Terminal);
                    Prim(PrimitiveType.Cube, t, "Frame left", new Vector3(-0.36f, 0f, 0.52f), Quaternion.identity, new Vector3(0.08f, 0.64f, 0.06f), m.Terminal);
                    Prim(PrimitiveType.Cube, t, "Frame right", new Vector3(0.36f, 0f, 0.52f), Quaternion.identity, new Vector3(0.08f, 0.64f, 0.06f), m.Terminal);
                    Prim(PrimitiveType.Cylinder, t, "Dock pad", new Vector3(0f, 0f, 0.56f), alongZ, new Vector3(0.5f, 0.03f, 0.5f), m.Ring);
                    Prim(PrimitiveType.Cylinder, t, "Dock light", new Vector3(0f, 0f, 0.595f), alongZ, new Vector3(0.22f, 0.01f, 0.22f), m.Lens);
                    break;
                }
                case PartKind.Cockpit:
                    // A hull-coloured cube with a glowing window on its forward (+Z) side, in a dark frame, and a small beacon on its roof.
                    Prim(PrimitiveType.Cube, t, "Window frame", new Vector3(0f, 0.08f, 0.503f), Quaternion.identity, new Vector3(0.82f, 0.52f, 0.012f), m.Dark);
                    Prim(PrimitiveType.Cube, t, "Window", new Vector3(0f, 0.08f, 0.51f), Quaternion.identity, new Vector3(0.7f, 0.4f, 0.012f), m.Window);
                    Prim(PrimitiveType.Cylinder, t, "Beacon", new Vector3(0f, 0.53f, -0.2f), Quaternion.identity, new Vector3(0.14f, 0.03f, 0.14f), m.Lens);
                    break;
                case PartKind.Grinder:
                {
                    // Only the scaffold and the ghost use this: a 5 x 5 x 5 block with its harvest zone in front. Built, the ship's own rig is drawn.
                    Prim(PrimitiveType.Cube, t, "Zone", new Vector3(0f, 0f, 3.5f), Quaternion.identity, new Vector3(5f, 5f, 2f), body);
                    break;
                }
            }
            if ((def.Thrust > 0f && !def.Omni) || ReactorRules.IsPump(def.Kind)) ThrustArrow(t, view, m); // an omni-thruster pushes every way: no arrow; a pump's shows where the heat goes
            return root;
        }
    }

    /// <summary>
    /// The arrow build ghosts of thrusters show: along +Z, the way the part pushes the ship, from behind its exhaust side to just past its
    /// front, in the glowing lens colour so it reads against the ghost. Hidden on the built part (PartView.ShowThrustArrow).
    /// </summary>
    static void ThrustArrow(Transform root, PartView view, PartMaterials m)
    {
        var arrow = new GameObject("Thrust arrow").transform;
        arrow.SetParent(root, false);
        void Piece(string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            GameObject g = Prim(PrimitiveType.Cube, arrow, name, pos, rot, scale, m.Lens);
            g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Piece("Shaft", new Vector3(0f, 0f, -0.15f), Quaternion.identity, new Vector3(0.12f, 0.12f, 2.3f));
        Piece("Head left", new Vector3(-0.17f, 0f, 0.85f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.12f, 0.12f, 0.55f));
        Piece("Head right", new Vector3(0.17f, 0f, 0.85f), Quaternion.Euler(0f, -45f, 0f), new Vector3(0.12f, 0.12f, 0.55f));
        arrow.gameObject.SetActive(false);
        Set(view, "thrustArrow", p => p.objectReferenceValue = arrow.gameObject);
    }

    // ------------------------------------------------------------------ station

    static GameObject MakeStationPrefab<T>(string prefabName, string label, string modelFile, Color markerColor) where T : Station
    {
        string modelPath = ModelFolder + modelFile;
        var root = new GameObject(prefabName);
        var body = root.AddComponent<Rigidbody>();
        body.isKinematic = true; // asteroids and the ship can't shove it, and ColliderBaker counts it as something to switch asteroid colliders on for
        body.useGravity = false;
        var model = new GameObject("Model"); // the slot: put the station's look in here
        model.transform.SetParent(root.transform, false);
        var collision = new GameObject("Collision"); // simple colliders, separate from the look
        collision.transform.SetParent(root.transform, false);
        var station = root.AddComponent<T>();
        Set(station, "stationName", p => p.stringValue = label);
        Set(station, "markerColor", p => p.colorValue = markerColor);

        var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        Bounds bounds;
        if (modelPrefab != null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, model.transform);
            instance.transform.localPosition = Vector3.zero;
            bounds = MeshBounds(instance);
            float largest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (largest > 0.01f) instance.transform.localScale *= StationSize / largest;
            bounds = MeshBounds(instance);
            instance.transform.position -= bounds.center; // centred on the station's origin
            bounds = MeshBounds(instance);
            // The model brings its own simple box colliders; if it had none, a box over its bounds stands in.
            if (instance.GetComponentsInChildren<Collider>(true).Length == 0)
            {
                var box = collision.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size * 0.7f;
            }
        }
        else
        {
            Debug.LogWarning($"[Stardust] Station model {modelPath} not found: using the primitive placeholder.");
            bounds = BuildPlaceholder(model.transform, collision.transform);
        }

        float reach = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
        station.DockRadius = Mathf.Max(60f, reach + 45f);
        return SavePrefab(root, prefabName);
    }

    /// <summary>World bounds of every mesh under an object, worked out from the meshes (Renderer.bounds is unreliable for objects that aren't active).</summary>
    static Bounds MeshBounds(GameObject go)
    {
        bool any = false;
        Bounds result = new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (mesh == null) continue;
            Bounds local = mesh.bounds;
            Matrix4x4 m = r.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 world = m.MultiplyPoint3x4(corner);
                if (!any) { result = new Bounds(world, Vector3.zero); any = true; }
                else result.Encapsulate(world);
            }
        }
        if (!any) result = new Bounds(go.transform.position, Vector3.one * 10f);
        return result;
    }

    /// <summary>A temporary station from primitives, for when the model isn't there. Returns its bounds.</summary>
    static Bounds BuildPlaceholder(Transform model, Transform collision)
    {
        Material hull = MakeMaterial("StationPlaceholderHull", new Color(0.55f, 0.6f, 0.68f), Color.black);
        Material trim = MakeMaterial("StationPlaceholderTrim", new Color(0.2f, 0.25f, 0.32f), Color.black);
        Material glow = MakeMaterial("StationPlaceholderBeacon", new Color(0.4f, 0.9f, 1f), new Color(0.4f, 0.9f, 1f) * 3f);
        var root = new GameObject("PlaceholderModel (temporary: replace with the station model)");
        root.transform.SetParent(model, false);

        Prim(PrimitiveType.Cylinder, root.transform, "Hub", Vector3.zero, Quaternion.identity, new Vector3(16f, 20f, 16f), hull);
        Prim(PrimitiveType.Sphere, root.transform, "Beacon", new Vector3(0f, 24f, 0f), Quaternion.identity, Vector3.one * 5f, glow);
        const int segments = 12;
        const float ringRadius = 30f;
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ringRadius;
            Quaternion rot = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), Vector3.up);
            Prim(PrimitiveType.Cube, root.transform, "Ring " + i, pos, rot, new Vector3(4f, 3f, 17f), trim);
            var c = new GameObject("Ring collider " + i);
            c.transform.SetParent(collision, false);
            c.transform.SetLocalPositionAndRotation(pos, rot);
            c.AddComponent<BoxCollider>().size = new Vector3(4f, 3f, 17f);
        }
        Prim(PrimitiveType.Cube, root.transform, "Spoke X", Vector3.zero, Quaternion.identity, new Vector3(60f, 1.5f, 1.5f), trim);
        Prim(PrimitiveType.Cube, root.transform, "Spoke Z", Vector3.zero, Quaternion.identity, new Vector3(1.5f, 1.5f, 60f), trim);
        var hubCollider = collision.gameObject.AddComponent<CapsuleCollider>();
        hubCollider.radius = 8f; hubCollider.height = 40f; hubCollider.direction = 1;
        collision.gameObject.AddComponent<BoxCollider>().size = new Vector3(60f, 1.5f, 1.5f);
        var spokeZ = new GameObject("Spoke collider Z");
        spokeZ.transform.SetParent(collision, false);
        spokeZ.AddComponent<BoxCollider>().size = new Vector3(1.5f, 1.5f, 60f);

        return new Bounds(Vector3.zero, new Vector3(68f, 40f, 68f));
    }

    static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>()); // collision lives on the Collision child
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    static Material MakeMaterial(string name, Color color, Color emission)
    {
        string path = $"{PrefabFolder}/Materials/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", 0.4f);
        material.SetFloat("_Smoothness", 0.5f);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    // ------------------------------------------------------------------ HUD

    static readonly Color Accent = new Color(0.5f, 0.89f, 1f);
    static readonly Color Dim = new Color(0.55f, 0.65f, 0.72f);
    static readonly Color PanelColor = new Color(0.03f, 0.06f, 0.09f, 0.84f);

    static GameObject MakeHudPrefab()
    {
        var root = new GameObject("GameHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        var hud = root.AddComponent<GameHud>();
        Transform t = root.transform;

        // Top left: credits and rank.
        RectTransform topLeft = Panel("Credits and rank", t, new Vector2(0f, 1f), new Vector2(32f, -32f), new Vector2(560f, 176f));
        Text("Credits label", topLeft, "CREDITS", 20, Dim, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -14f), new Vector2(300f, 26f));
        TMP_Text credits = Text("Credits", topLeft, "100 CR", 58, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -38f), new Vector2(512f, 70f), FontStyles.Bold);
        TMP_Text rank = Text("Rank", topLeft, "RANK", 24, Accent, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -112f), new Vector2(512f, 30f));
        RectTransform rankFill = Bar("Rank bar", topLeft, new Vector2(24f, -150f), new Vector2(512f, 8f), out _);

        // Bottom left: storage.
        RectTransform bottomLeft = Panel("Storage", t, new Vector2(0f, 0f), new Vector2(32f, 32f), new Vector2(560f, 250f));
        TMP_Text cargoLabel = Text("Cargo label", bottomLeft, "CARGO", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -14f), new Vector2(512f, 34f));
        RectTransform cargoFill = Bar("Cargo bar", bottomLeft, new Vector2(24f, -58f), new Vector2(512f, 14f), out Image cargoFillImage);
        TMP_Text cargoList = Text("Cargo list", bottomLeft, "", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -86f), new Vector2(512f, 150f));
        cargoList.lineSpacing = -5f;

        // Bottom right: flight readout.
        TMP_Text flight = Text("Flight", t, "", 28, Color.white, TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(-32f, 32f), new Vector2(360f, 100f));

        // Centre: warnings, prompts, notices, receipt.
        TMP_Text warning = Text("Storage full", t, "STORAGE FULL: GRINDER OFFLINE", 34, new Color(1f, 0.55f, 0.3f), TextAlignmentOptions.Top, new Vector2(0.5f, 1f), new Vector2(-40f, -40f), new Vector2(640f, 50f), FontStyles.Bold);
        TMP_Text prompt = Text("Prompt", t, "", 44, Accent, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 240f), new Vector2(1200f, 64f), FontStyles.Bold);
        TMP_Text promptSub = Text("Prompt detail", t, "", 28, Dim, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 196f), new Vector2(1200f, 40f));
        TMP_Text notice = Text("Notice", t, "", 28, new Color(1f, 0.75f, 0.4f), TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 316f), new Vector2(1200f, 40f));

        RectTransform salePanelRect = Panel("Sale receipt", t, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(760f, 340f));
        var saleGroup = salePanelRect.gameObject.AddComponent<CanvasGroup>();
        saleGroup.interactable = false;
        saleGroup.blocksRaycasts = false;
        TMP_Text saleText = Text("Receipt text", salePanelRect, "", 30, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(30f, -26f), new Vector2(700f, 290f));

        // Station marker: a diamond, plus a pointer when the station is off screen, and its name and distance.
        RectTransform marker = Rect("Station marker", t, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        RectTransform diamond = Rect("Diamond", marker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0.5f, 0.5f));
        diamond.sizeDelta = new Vector2(22f, 22f);
        diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var diamondImage = diamond.gameObject.AddComponent<Image>();
        diamondImage.color = Accent;
        diamondImage.raycastTarget = false;
        RectTransform pointerRoot = Rect("Pointer", marker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0.5f, 0.5f));
        RectTransform arrow = Rect("Arrow", pointerRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26f, 0f), new Vector2(0f, 0.5f));
        arrow.sizeDelta = new Vector2(30f, 7f);
        var arrowImage = arrow.gameObject.AddComponent<Image>();
        arrowImage.color = Accent;
        arrowImage.raycastTarget = false;
        TMP_Text markerLabel = Text("Label", marker, "TRADE STATION", 22, Accent, TextAlignmentOptions.Top, new Vector2(0.5f, 0.5f), new Vector2(0f, -22f), new Vector2(320f, 64f), FontStyles.Bold, new Vector2(0.5f, 1f));

        // Tractor reticle and target readout: follows the targeted body (or where the nose points).
        RectTransform targetRoot = Rect("Tractor target", t, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        TMP_Text reticle = Text("Reticle", targetRoot, "+", 34, new Color(1f, 1f, 1f, 0.45f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 48f), FontStyles.Bold);
        TMP_Text targetInfo = Text("Target info", targetRoot, "", 22, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0.5f, 0.5f), new Vector2(50f, 24f), new Vector2(520f, 340f), FontStyles.Normal, new Vector2(0f, 1f));

        // Top right: the Quest station's current request.
        RectTransform questRect = Panel("Quest", t, new Vector2(1f, 1f), new Vector2(-32f, -32f), new Vector2(640f, 150f));
        Transform questLine = questRect.Find("Accent line");
        if (questLine != null) questLine.GetComponent<Image>().color = QuestColor;
        TMP_Text questText = Text("Quest text", questRect, "", 23, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(20f, -14f), new Vector2(600f, 126f));
        questText.textWrappingMode = TextWrappingModes.Normal;

        // Top centre, under the storage warning: a toast for a completed quest.
        TMP_Text toast = Text("Toast", t, "", 40, QuestColor, TextAlignmentOptions.Top, new Vector2(0.5f, 1f), new Vector2(-40f, -100f), new Vector2(640f, 60f), FontStyles.Bold);

        // Build mode (B): the part palette on the left, the ship's stats on the right, and under them what the ghost's colour means and the keys.
        RectTransform palette = Panel("Build palette", t, new Vector2(0f, 0.5f), new Vector2(32f, -16f), new Vector2(560f, 456f)); // ten part lines: clear of the part shop above (top 328 px from the screen top) and the storage panel below
        TMP_Text paletteText = Text("Palette", palette, "", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(512f, 316f));
        paletteText.lineSpacing = -5f;
        TMP_Text partInfo = Text("Part info", palette, "", 24, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -336f), new Vector2(512f, 110f));
        partInfo.textWrappingMode = TextWrappingModes.Normal;
        RectTransform statsPanel = Panel("Build stats", t, new Vector2(1f, 0.5f), new Vector2(-32f, -30f), new Vector2(560f, 590f));
        TMP_Text statsText = Text("Stats", statsPanel, "", 24, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(512f, 556f));
        statsText.textWrappingMode = TextWrappingModes.Normal;
        TMP_Text buildReason = Text("Build reason", t, "", 30, Color.white, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 76f), new Vector2(1500f, 44f), FontStyles.Bold);

        var so = new SerializedObject(hud);
        void Ref(string field, Object value)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p != null) p.objectReferenceValue = value; else Debug.LogWarning($"[Stardust] GameHud has no field '{field}'.");
        }
        Ref("canvas", canvas);
        Ref("creditsValue", credits); Ref("rankText", rank); Ref("rankFill", rankFill);
        Ref("cargoLabel", cargoLabel); Ref("cargoFill", cargoFill); Ref("cargoFillImage", cargoFillImage); Ref("cargoList", cargoList);
        Ref("warning", warning); Ref("prompt", prompt); Ref("promptSub", promptSub); Ref("notice", notice);
        Ref("salePanel", saleGroup); Ref("saleText", saleText); Ref("flightText", flight);
        Ref("marker", marker); Ref("markerPointer", pointerRoot); Ref("markerLabel", markerLabel);
        Ref("targetRoot", targetRoot); Ref("reticleText", reticle); Ref("targetText", targetInfo);
        Ref("questPanel", questRect); Ref("questText", questText); Ref("toast", toast);
        Ref("buildPalette", palette); Ref("paletteText", paletteText); Ref("partInfoText", partInfo);
        Ref("buildStats", statsPanel); Ref("statsText", statsText); Ref("buildReason", buildReason);
        var extraPanels = new List<Object>();
        HudEconomy(t, so, extraPanels);
        HudPower(t, so, extraPanels);
        HudBuilders(t, so, extraPanels);
        HudFuel(t, so, extraPanels);
        HudHeat(t, so, extraPanels);
        HudCargo(t, so, extraPanels);
        HudTools(t, so, extraPanels);
        HudHyper(t, so, extraPanels);
        SerializedProperty avoid = so.FindProperty("avoidRects"); // the panels the station markers keep out of
        var panelList = new List<Object> { topLeft, bottomLeft, questRect, flight.rectTransform, palette, statsPanel };
        panelList.AddRange(extraPanels);
        HudLayout(t, so, panelList);
        Object[] panels = panelList.ToArray();
        avoid.arraySize = panels.Length;
        for (int i = 0; i < panels.Length; i++) avoid.GetArrayElementAtIndex(i).objectReferenceValue = panels[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        warning.gameObject.SetActive(false);
        prompt.gameObject.SetActive(false);
        promptSub.gameObject.SetActive(false);
        notice.gameObject.SetActive(false);
        toast.gameObject.SetActive(false);
        targetRoot.gameObject.SetActive(false);
        marker.gameObject.SetActive(false); // a template: the HUD makes one marker per station from it
        palette.gameObject.SetActive(false); // the HUD shows these while the ship is in build mode
        statsPanel.gameObject.SetActive(false);
        buildReason.gameObject.SetActive(false);
        salePanelRect.gameObject.SetActive(false);
        salePanelRect.SetAsLastSibling(); // the receipt is drawn over everything else
        return SavePrefab(root, "GameHud");
    }

    static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 pivot)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = position;
        return rt;
    }

    /// <summary>A translucent panel with a thin accent line along its top edge. Anchored and pivoted at the same corner.</summary>
    static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        RectTransform rt = Rect(name, parent, anchor, anchor, position, anchor);
        rt.sizeDelta = size;
        var image = rt.gameObject.AddComponent<Image>();
        image.color = PanelColor;
        image.raycastTarget = false;
        RectTransform line = Rect("Accent line", rt, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0.5f, 1f));
        line.sizeDelta = new Vector2(0f, 3f);
        var lineImage = line.gameObject.AddComponent<Image>();
        lineImage.color = Accent;
        lineImage.raycastTarget = false;
        return rt;
    }

    /// <summary>A bar: a dark track with a fill whose right anchor the HUD moves. Returns the fill's rect.</summary>
    static RectTransform Bar(string name, Transform parent, Vector2 position, Vector2 size, out Image fillImage)
    {
        RectTransform track = Rect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), position, new Vector2(0f, 1f));
        track.sizeDelta = size;
        var trackImage = track.gameObject.AddComponent<Image>();
        trackImage.color = new Color(1f, 1f, 1f, 0.12f);
        trackImage.raycastTarget = false;
        RectTransform fill = Rect("Fill", track, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(0f, 0.5f));
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = Accent;
        fillImage.raycastTarget = false;
        return fill;
    }

    /// <summary>A text box anchored at a point, with its pivot at the same point unless given.</summary>
    static TMP_Text Text(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align,
        Vector2 anchor, Vector2 position, Vector2 box, FontStyles style = FontStyles.Normal, Vector2? pivot = null)
    {
        RectTransform rt = Rect(name, parent, anchor, anchor, position, pivot ?? anchor);
        rt.sizeDelta = box;
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.fontStyle = style;
        tmp.richText = true;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        return tmp;
    }
}
