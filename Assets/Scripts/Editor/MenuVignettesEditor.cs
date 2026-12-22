using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor helpers for the main menu's vignettes: fill in the component's prefab references, copy the default camera shots in to tune,
/// and play one vignette (or all of them) in an empty scene without the menu scene. Everything is an eval-friendly static method too.
/// </summary>
public static class MenuVignettesEditor
{
    const string ShipPath = "Assets/Prefabs/Stardust/Ship.prefab", AsteroidPath = "Assets/Prefabs/Stardust/StreamedAsteroid.prefab";

    /// <summary>Gives every MenuVignettes in the open scenes the Ship and StreamedAsteroid prefabs. Returns how many it set up.</summary>
    [MenuItem("Stardust/Menu/Assign Vignette References")]
    public static int AssignReferences()
    {
        var ship = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPath);
        var asteroid = AssetDatabase.LoadAssetAtPath<GameObject>(AsteroidPath);
        int n = 0;
        foreach (MenuVignettes v in Object.FindObjectsByType<MenuVignettes>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(v);
            so.FindProperty("shipPrefab").objectReferenceValue = ship;
            so.FindProperty("asteroidPrefab").objectReferenceValue = asteroid;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(v);
            n++;
        }
        if (n > 0) EditorSceneManager.MarkAllScenesDirty();
        return n;
    }

    /// <summary>Copies every vignette's default shot into each MenuVignettes' overrides (switched off) so a framing can be tuned in the inspector.</summary>
    [MenuItem("Stardust/Menu/Copy Default Shots Into Overrides")]
    public static int CopyDefaultShots()
    {
        int n = 0;
        foreach (MenuVignettes v in Object.FindObjectsByType<MenuVignettes>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(v, "Copy default shots");
            v.CopyDefaultShots();
            EditorUtility.SetDirty(v);
            n++;
        }
        return n;
    }

    /// <summary>Plays one vignette over and over (0-based; negative: all in order) in a new empty scene, then enters Play mode. Asks to save the open scenes first.</summary>
    public static string PlayVignette(int index)
    {
        if (EditorApplication.isPlaying) return "Stop Play mode first";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return "Cancelled";
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single); // a camera and a light
        var go = new GameObject("Menu vignettes (test)");
        var v = go.AddComponent<MenuVignettes>();
        var so = new SerializedObject(v);
        so.FindProperty("shipPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPath);
        so.FindProperty("asteroidPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(AsteroidPath);
        so.FindProperty("onlyThis").intValue = index;
        so.ApplyModifiedProperties();
        EditorApplication.EnterPlaymode();
        return "Playing vignette " + index;
    }

    [MenuItem("Stardust/Menu/Play Vignette/All")] static void PlayAll() => PlayVignette(-1);
    [MenuItem("Stardust/Menu/Play Vignette/1 Dock")] static void Play0() => PlayVignette(0);
    [MenuItem("Stardust/Menu/Play Vignette/2 Clamp")] static void Play1() => PlayVignette(1);
    [MenuItem("Stardust/Menu/Play Vignette/3 Laser")] static void Play2() => PlayVignette(2);
    [MenuItem("Stardust/Menu/Play Vignette/4 Moon")] static void Play3() => PlayVignette(3);
    [MenuItem("Stardust/Menu/Play Vignette/5 Grinder")] static void Play4() => PlayVignette(4);
    [MenuItem("Stardust/Menu/Play Vignette/6 Builder")] static void Play5() => PlayVignette(5);
    [MenuItem("Stardust/Menu/Play Vignette/7 Scan")] static void Play6() => PlayVignette(6);
    [MenuItem("Stardust/Menu/Play Vignette/8 Charge")] static void Play7() => PlayVignette(7);
}
