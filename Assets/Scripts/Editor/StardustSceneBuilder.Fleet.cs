using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class StardustSceneBuilder
{
    const string PlayerShipPrefabPath = PrefabFolder + "/PlayerShip.prefab";

    [MenuItem("Stardust/Add Fleet")]
    static void AddFleetMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Stardust] Add the fleet outside Play mode."); return; }
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.isLoaded) { Debug.LogError($"[Stardust] Open {ScenePath} first."); return; }
        var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
        AddFleet(scene, controls);
    }

    /// <summary>
    /// The fleet vessel prefab (Prefabs/Stardust/FleetVessel: a ship body with parts, thrusters, gyroscopes, power and heat, flown by an autopilot, with no
    /// keys, camera or player parts) and a Fleet object in the scene: the manager, the Fleet menu and the markers. Safe to run again.
    /// </summary>
    static void AddFleet(Scene scene, InputActionAsset controls)
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerShipPrefabPath);
        if (playerPrefab == null) { Debug.LogError($"[Stardust] {PlayerShipPrefabPath} not found: build the game scene first."); return; }
        GameObject vesselPrefab = MakeVesselPrefab(playerPrefab);

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<FleetManager>() != null) Object.DestroyImmediate(root);
        var fleet = new GameObject("Fleet");
        SceneManager.MoveGameObjectToScene(fleet, scene);
        var manager = fleet.AddComponent<FleetManager>();
        Set(manager, "vesselPrefab", p => p.objectReferenceValue = vesselPrefab);
        var menu = fleet.AddComponent<FleetMenu>();
        Set(menu, "controls", p => p.objectReferenceValue = controls);
        fleet.AddComponent<FleetMarkers>();
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Stardust] Added the fleet and {PrefabFolder}/FleetVessel.prefab to {scene.name}. Save the scene.");
    }

    /// <summary>
    /// The player's Grinder Rig (body with its collider, trim, harvest zone) and a Grinder on the vessel, so a Grinder part is drawn, solid and grinds on a
    /// vessel just as on the player's ship: ShipAssembly poses and shows the rig, FleetVessel gives the Grinder the vessel's own hold, ShipPower
    /// powers it. VesselGrinder is its (quiet) sound.
    /// </summary>
    static void AddVesselGrinder(GameObject vessel, GameObject playerPrefab, ShipAssembly assembly)
    {
        Transform sourceRig = playerPrefab.transform.Find("Grinder Rig");
        Grinder sourceGrinder = playerPrefab.GetComponent<Grinder>();
        if (sourceRig == null || sourceGrinder == null) return;
        GameObject rigObject = Object.Instantiate(sourceRig.gameObject, vessel.transform);
        rigObject.name = "Grinder Rig";
        foreach (string debug in new[] { "Readout", "Composition Readout" })
        {
            Transform t = rigObject.transform.Find(debug);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }
        rigObject.SetActive(false);
        Transform rig = rigObject.transform;
        Transform front = rig.Find("Front Trim");

        Grinder grinder = vessel.AddComponent<Grinder>();
        var source = new SerializedObject(sourceGrinder);
        foreach (string field in new[] { "tier", "stepInterval", "zoneDepth", "nearestFallback", "workReach", "zoneIdleColor", "zoneGrindingColor" })
        {
            string f = field;
            SerializedProperty from = source.FindProperty(f);
            if (from != null) Set(grinder, f, p => p.boxedValue = from.boxedValue);
        }
        Set(grinder, "setsMass", p => p.boolValue = false);
        Set(grinder, "harvestZone", p => p.objectReferenceValue = rig.Find("Harvest Zone"));
        Set(grinder, "body", p => p.objectReferenceValue = rig.Find("Body"));
        Set(grinder, "zoneRenderer", p => p.objectReferenceValue = rig.Find("Body/Glow Strip") != null ? rig.Find("Body/Glow Strip").GetComponent<Renderer>() : null);
        if (front != null)
        {
            Set(grinder, "trimTop", p => p.objectReferenceValue = front.Find("Top"));
            Set(grinder, "trimBottom", p => p.objectReferenceValue = front.Find("Bottom"));
            Set(grinder, "trimLeft", p => p.objectReferenceValue = front.Find("Left"));
            Set(grinder, "trimRight", p => p.objectReferenceValue = front.Find("Right"));
        }
        Set(assembly, "grinderRig", p => p.objectReferenceValue = rig);
        Set(assembly, "grinderBody", p => p.objectReferenceValue = rig.Find("Body") != null ? rig.Find("Body").GetComponent<MeshRenderer>() : null);

        var sound = vessel.AddComponent<VesselGrinder>();
        Set(sound, "loop", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Electric_Motor_Run_Loop_v1.wav"));
    }

    static GameObject MakeVesselPrefab(GameObject playerPrefab)
    {
        var vessel = new GameObject("FleetVessel");
        vessel.AddComponent<Rigidbody>();
        var flight = vessel.AddComponent<ShipFlight>();
        Set(flight, "drivesCamera", p => p.boolValue = false); // no controls asset: no keys; the autopilot flies it
        var assembly = vessel.AddComponent<ShipAssembly>();

        // The same part looks and materials as the player's ship.
        var source = new SerializedObject(playerPrefab.GetComponent<ShipAssembly>());
        Set(assembly, "partPrefabs", p =>
        {
            SerializedProperty from = source.FindProperty("partPrefabs");
            p.arraySize = from.arraySize;
            for (int i = 0; i < from.arraySize; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = from.GetArrayElementAtIndex(i).objectReferenceValue;
        });
        foreach (string field in new[] { "scaffoldMaterial", "ghostValidMaterial", "ghostInvalidMaterial", "ghostWarnMaterial" })
        {
            string f = field;
            Set(assembly, f, p => p.objectReferenceValue = source.FindProperty(f).objectReferenceValue);
        }
        Set(assembly, "externalDesign", p => p.boolValue = true);
        Set(assembly, "persist", p => p.boolValue = false);
        AddVesselGrinder(vessel, playerPrefab, assembly);

        vessel.AddComponent<ShipPower>();
        var heat = vessel.AddComponent<ShipHeat>();
        Set(heat, "readKeys", p => p.boolValue = false);
        vessel.AddComponent<FleetVessel>();
        AddDrillWork(vessel);
        AddHeatGenerators(vessel);
        vessel.AddComponent<HarvestRunner>();
        return SavePrefab(vessel, "FleetVessel");
    }
}
