using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Asteroid generation for the Stardust scene: the prefab every streamed asteroid is copied from (Prefabs/Stardust/StreamedAsteroid) and the
/// streamer object that makes them (see AsteroidStreamer). Stardust/Add Asteroid Streaming adds both to the open Stardust scene, and can be run
/// again: it replaces the prefab's contents and the streamer. Build Game Scene makes a new scene, so run it again after building (or call
/// AddAsteroidStreaming(scene) from BuildInner, with the template asteroid in the scene).
/// </summary>
public static partial class StardustSceneBuilder
{
    [MenuItem("Stardust/Add Asteroid Streaming")]
    static void AddAsteroidStreamingMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Stardust] Add asteroid streaming outside Play mode."); return; }
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.isLoaded) { Debug.LogError($"[Stardust] Open {ScenePath} first (Stardust/Build Game Scene makes it)."); return; }
        AddAsteroidStreaming(scene);
    }

    /// <summary>Makes the streamed asteroid prefab from one of the scene's asteroids and puts an Asteroid Streamer object in the scene.</summary>
    static void AddAsteroidStreaming(Scene scene)
    {
        EnsureFolder(PrefabFolder);

        AsteroidBody source = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (AsteroidBody body in root.GetComponentsInChildren<AsteroidBody>(true))
                if (body.ChunksPerAxis <= 1 && body.GetComponent<BodyShape>() != null) { source = body; break; }
            if (source != null) break;
        }
        if (source == null) { Debug.LogError("[Stardust] The scene has no single-chunk asteroid to copy the streamed asteroid from."); return; }

        // The prefab: a clean copy (no hull pieces, own generator id), upright at the origin and not moving. The streamer sets everything
        // else (shape, palette, world seed, size, pose, motion) on each copy it makes.
        var holder = new GameObject("~streaming holder");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, scene);
        GameObject copy = Clone(source.gameObject, holder.transform);
        copy.name = "Streamed Asteroid";
        copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        AsteroidBody copyBody = copy.GetComponent<AsteroidBody>();
        Set(copyBody, "startVelocity", p => p.vector3Value = Vector3.zero);
        Set(copyBody, "startSpin", p => p.vector3Value = Vector3.zero);
        GameObject prefab = SavePrefab(copy, "StreamedAsteroid");
        Object.DestroyImmediate(holder);

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponent<AsteroidStreamer>() != null) Object.DestroyImmediate(root);
        var streamerObject = new GameObject("Asteroid Streamer");
        SceneManager.MoveGameObjectToScene(streamerObject, scene);
        var streamer = streamerObject.AddComponent<AsteroidStreamer>();
        Set(streamer, "bodyPrefab", p => p.objectReferenceValue = prefab);
        // Stand-ins are drawn instanced: a material asset with instancing on keeps the shader's instanced variant in builds.
        Material standIn = LitMaterial("StandInRock", new Color(0.4f, 0.37f, 0.34f), null, null, 0.05f, 0.2f);
        // One material for every far rock (the colour is per instance): its own shader, with instancing on.
        Shader standInShader = Shader.Find("Stardust/StandInRock");
        if (standInShader != null) standIn.shader = standInShader;
        standIn.enableInstancing = true;
        EditorUtility.SetDirty(standIn);
        Set(streamer, "standInMaterial", p => p.objectReferenceValue = standIn);

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Stardust] Added the asteroid streamer and {PrefabFolder}/StreamedAsteroid.prefab to {scene.name}. Save the scene.");
    }
}
