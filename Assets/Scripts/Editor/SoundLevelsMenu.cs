using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Menu Stardust/Sound Levels: opens Assets/Resources/SoundLevels.asset (creating it) and lists every sound the game plays that it doesn't have yet at volume 1.</summary>
public static class SoundLevelsMenu
{
    const string AssetPath = "Assets/Resources/SoundLevels.asset";
    const string ShipPrefab = "Assets/Prefabs/Stardust/Ship.prefab";
    static readonly string[] Synthesized = { "SonarDeep" };

    [MenuItem("Stardust/Sound Levels")]
    static void Open()
    {
        var asset = AssetDatabase.LoadAssetAtPath<SoundLevels>(AssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<SoundLevels>();
            AssetDatabase.CreateAsset(asset, AssetPath);
        }
        var have = new HashSet<string>(asset.Levels.Where(l => l != null && !string.IsNullOrEmpty(l.Name)).Select(l => l.Name), System.StringComparer.OrdinalIgnoreCase);
        var found = new List<SoundLevels.Level>();
        void Add(string name, string note)
        {
            if (string.IsNullOrEmpty(name) || !have.Add(name)) return;
            found.Add(new SoundLevels.Level { Name = name, Volume = 1f, Note = note });
        }

        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/Resources/Audio/")) Add(System.IO.Path.GetFileNameWithoutExtension(path), path);
        }

        GameObject ship = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPrefab);
        if (ship != null)
            foreach (Component c in ship.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var so = new SerializedObject(c);
                for (SerializedProperty p = so.GetIterator(); p.NextVisible(true);)
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue is AudioClip clip)
                        Add(clip.name, "Ship.prefab " + c.GetType().Name + "." + p.propertyPath);
            }

        foreach (string n in Synthesized) Add(n, "synthesized");

        asset.Levels.AddRange(found);
        asset.Levels.Sort((a, b) => string.Compare(a?.Name, b?.Name, System.StringComparison.OrdinalIgnoreCase));
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
        Debug.Log("[Stardust] Sound Levels: " + found.Count + " added, " + asset.Levels.Count + " listed.");
    }
}
