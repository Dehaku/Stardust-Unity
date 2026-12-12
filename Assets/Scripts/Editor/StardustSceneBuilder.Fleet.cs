using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class StardustSceneBuilder
{
    const string ShipPrefabPath = PrefabFolder + "/Ship.prefab";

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
    /// The scene objects that run the game around the ships: Player (credits, parts, stations, saves), Pilot (which ship the player flies) and Fleet (the manager,
    /// the Fleet menu and the markers). There is one ship prefab (Prefabs/Stardust/Ship: every system on it) and every ship, the player's too, is made from it at
    /// Play by the FleetManager. Safe to run again.
    /// </summary>
    static void AddFleet(Scene scene, InputActionAsset controls)
    {
        var shipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPrefabPath);
        if (shipPrefab == null) { Debug.LogError($"[Stardust] {ShipPrefabPath} not found: build the game scene first."); return; }

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<FleetManager>() != null || root.GetComponent<Player>() != null || root.GetComponent<Pilot>() != null) Object.DestroyImmediate(root);

        var playerObject = new GameObject("Player");
        SceneManager.MoveGameObjectToScene(playerObject, scene);
        var player = playerObject.AddComponent<Player>();
        Set(player, "controls", p => p.objectReferenceValue = controls);

        var pilotObject = new GameObject("Pilot");
        SceneManager.MoveGameObjectToScene(pilotObject, scene);
        var pilot = pilotObject.AddComponent<Pilot>();
        Set(pilot, "controlsAsset", p => p.objectReferenceValue = controls);

        var fleet = new GameObject("Fleet");
        SceneManager.MoveGameObjectToScene(fleet, scene);
        var manager = fleet.AddComponent<FleetManager>();
        Set(manager, "shipPrefab", p => p.objectReferenceValue = shipPrefab);
        var menu = fleet.AddComponent<FleetMenu>();
        Set(menu, "controls", p => p.objectReferenceValue = controls);
        fleet.AddComponent<FleetMarkers>();
        fleet.AddComponent<CraftingWindow>(); // the crafting window (J), made in code
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Stardust] Added Player, Pilot and the fleet (ship prefab {ShipPrefabPath}) to {scene.name}. Save the scene.");
    }
}
