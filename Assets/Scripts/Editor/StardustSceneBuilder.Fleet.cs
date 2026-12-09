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

        vessel.AddComponent<ShipPower>();
        var heat = vessel.AddComponent<ShipHeat>();
        Set(heat, "readKeys", p => p.boolValue = false);
        vessel.AddComponent<FleetVessel>();
        AddDrillWork(vessel);
        vessel.AddComponent<HarvestRunner>();
        return SavePrefab(vessel, "FleetVessel");
    }
}
