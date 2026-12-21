using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/NoiseLibrary.unity: the candidate sounds for each game sound being chosen (NoiseLibrary). The candidates are owned
/// store-pack files imported under Assets/ThirdParty (git-ignored, found here by file name), synthesized ones only where the packs had too
/// few (AGENTS.md). A file that isn't in the project (a fresh clone) is listed as missing. Rebuild after importing more.
/// </summary>
public static class NoiseLibraryBuilder
{
    public const string ScenePath = "Assets/Scenes/NoiseLibrary.unity";

    struct Entry
    {
        public string Label, Source, File, Layer, Proc, LayerProc;
        public string Prefab, LayerPrefab; // "Component.field" on Ship.prefab: the game's own clip
        public bool Reference, Silent;
    }

    static Entry Pack(string label, string source, string file) => new Entry { Label = label, Source = source + " · " + file, File = file };

    [MenuItem("Stardust/Noise Library (build and open)")]
    public static void BuildAndOpen()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    public static string Build()
    {
        Dictionary<string, List<string>> clips = ClipsByName();
        var missing = new List<string>();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Camera");
        Camera c = cam.AddComponent<Camera>();
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = new Color(0.03f, 0.04f, 0.07f);
        cam.tag = "MainCamera";
        cam.AddComponent<AudioListener>();

        GameObject ship = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Stardust/Ship.prefab");
        var go = new GameObject("Noise Library");
        NoiseLibrary lib = go.AddComponent<NoiseLibrary>();
        var so = new SerializedObject(lib);
        SerializedProperty shelves = so.FindProperty("shelves");
        shelves.ClearArray();
        foreach ((NoiseShelfKind kind, string name, string hint, Entry[] entries) in Shelves())
        {
            shelves.InsertArrayElementAtIndex(shelves.arraySize);
            SerializedProperty s = shelves.GetArrayElementAtIndex(shelves.arraySize - 1);
            s.FindPropertyRelative("Kind").enumValueIndex = (int)kind;
            s.FindPropertyRelative("Name").stringValue = name;
            s.FindPropertyRelative("Hint").stringValue = hint;
            SerializedProperty options = s.FindPropertyRelative("Options");
            options.ClearArray();
            foreach (Entry e in entries)
            {
                options.InsertArrayElementAtIndex(options.arraySize);
                SerializedProperty o = options.GetArrayElementAtIndex(options.arraySize - 1);
                o.FindPropertyRelative("Label").stringValue = e.Label;
                o.FindPropertyRelative("Source").stringValue = e.Source ?? "";
                o.FindPropertyRelative("Clip").objectReferenceValue = e.Prefab != null ? FromPrefab(ship, e.Prefab, missing) : Find(clips, e.File, missing);
                o.FindPropertyRelative("Layer").objectReferenceValue = e.LayerPrefab != null ? FromPrefab(ship, e.LayerPrefab, missing) : Find(clips, e.Layer, missing);
                o.FindPropertyRelative("Procedural").stringValue = e.Proc ?? "";
                o.FindPropertyRelative("LayerProcedural").stringValue = e.LayerProc ?? "";
                o.FindPropertyRelative("Reference").boolValue = e.Reference;
                o.FindPropertyRelative("Silent").boolValue = e.Silent;
            }
        }

        // the game's own sounds around the candidates, from the ship prefab
        if (ship != null) Copy(ship.GetComponentInChildren<LaserCutter>(true), "humLoop", so, "laserHum");
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        string report = missing.Count == 0 ? "every file found" : missing.Count + " missing: " + string.Join(", ", missing);
        Debug.Log("Noise Library built (" + ScenePath + "): " + report);
        return report;
    }

    /// <summary>The clip in a "Component.field" of the ship prefab (the game's own sound today).</summary>
    static AudioClip FromPrefab(GameObject ship, string spec, List<string> missing)
    {
        string[] f = spec.Split('.');
        Component c = ship != null ? ship.GetComponentInChildren(System.Type.GetType(f[0] + ", Assembly-CSharp"), true) : null;
        AudioClip clip = Read(c, f[1]);
        if (clip == null) missing.Add(spec);
        return clip;
    }

    static void Copy(Object from, string field, SerializedObject to, string toField)
    {
        AudioClip clip = Read(from, field);
        if (clip != null) to.FindProperty(toField).objectReferenceValue = clip;
    }

    static AudioClip Read(Object from, string field)
    {
        if (from == null) return null;
        SerializedProperty p = new SerializedObject(from).FindProperty(field);
        return p != null ? p.objectReferenceValue as AudioClip : null;
    }

    static Dictionary<string, List<string>> ClipsByName()
    {
        var map = new Dictionary<string, List<string>>();
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string key = Path.GetFileName(path).ToLowerInvariant();
            if (!map.TryGetValue(key, out List<string> list)) map[key] = list = new List<string>();
            list.Add(path);
        }
        return map;
    }

    /// <summary>The clip with this file name, preferring one imported for the library, then the game's own Resources/Audio.</summary>
    static AudioClip Find(Dictionary<string, List<string>> clips, string file, List<string> missing)
    {
        if (string.IsNullOrEmpty(file)) return null;
        if (!clips.TryGetValue(file.ToLowerInvariant(), out List<string> paths)) { missing.Add(file); return null; }
        string best = paths.Find(p => p.Contains("/NoiseLibrary/")) ?? paths.Find(p => p.Contains("/Resources/Audio/")) ?? paths[0];
        return AssetDatabase.LoadAssetAtPath<AudioClip>(best);
    }

    static IEnumerable<(NoiseShelfKind, string, string, Entry[])> Shelves()
    {
        yield return (NoiseShelfKind.Music, "Background music",
            "Music from the owned music packs (none synthesized), looped; cycling crossfades. The game plays its picks now and then (BackgroundAudio).",
            new[]
            {
                Pack("Limitless", "Discovery & Exploration Music Batch", "Limitless.wav"),
                Pack("Dream Bigger", "Discovery & Exploration Music Batch", "Dream Bigger.wav"),
                Pack("Digital Transcendence", "Hybrid Action Music Pack 3", "Epikton - Digital Transcendence.wav"),
                Pack("Mechanized Monolith", "Hybrid Action Music Pack 3", "Epikton - Mechanized Monolith.wav"),
                Pack("Acceleration Zone", "Hybrid Action Music Pack 3", "Epikton - Acceleration Zone.wav"),
                Pack("Calm Confidence", "Industrial Sound FX", "Calm_\u0421onfidence.wav"),
                Pack("Midnight Shift", "Industrial Sound FX", "Midnight_Shift.wav"),
                Pack("Quiet Shift", "Industrial Sound FX", "Quiet_Shift.wav"),
                Pack("Powering Up", "Industrial Sound FX", "Powering_Up.wav"),
                Pack("Machine Power", "Industrial Sound FX", "Machine_Power.wav"),
            });
        yield return (NoiseShelfKind.AmbientSounds, "Ambient sounds",
            "Background sound beds (not music) from the owned packs: room tones, hums and spaces, looped and quiet under everything; cycling crossfades.",
            new[]
            {
                Pack("Room tone", "Sci-Fi Game Sound Effects", "scifi_amb_roomtone.wav"),
                Pack("Crater", "Sci-Fi Game Sound Effects", "scifi_amb_crater.wav"),
                Pack("Cracking", "Sci-Fi Game Sound Effects", "scifi_amb_cracking.wav"),
                Pack("Alien cave", "Sci-Fi Game Sound Effects", "scifi_amb_alien_cave.wav"),
                Pack("Small space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_small_space_05.wav"),
                Pack("Medium space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_medium_space_09.wav"),
                Pack("Long space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_long_space_13.wav"),
                Pack("Hangar", "Space Combat Kit", "Ambience_Hangar.wav"),
                Pack("Electrical hum", "Industrial Sound FX", "Electrical_Hum_Loop_v2.wav"),
                Pack("Boiler room hum", "Industrial Sound FX", "Boiler_Room_Hum_Loop_v2.wav"),
                Pack("Black hole", "Magic Effects Pack 5", "BlackHoleSpace.wav"),
            });
        yield return (NoiseShelfKind.GasGiant, "Gas giant",
            "Near and inside a gas giant: winds, storms and deep rumbles from the owned packs, looped. The Depth slider plays it the way the game would, from the muffled edge of the atmosphere to deep in the clouds.",
            new[]
            {
                Pack("Stormy wind", "UniStorm", "Stormy Wind 1.wav"),
                Pack("Stormy wind, gustier", "UniStorm", "Stormy Wind 2.wav"),
                Pack("Howling winter wind", "UniStorm", "Winter Wind.wav"),
                Pack("Steady wind", "HDRP Time Of Day", "Ambient Wind Sound FX.mp3"),
                Pack("Low wind drone", "RPG Magic Sound Effects Pack 3", "RPG3_WindMagic_Drone01_LowSubtleLoop.wav"),
                Pack("Dark wind loop", "RPG Magic Sound Effects Pack 3", "RPG3_WindMagic_Drone01_DarkWindLoop.wav"),
                Pack("Dark swirling wind", "RPG Magic Sound Effects Pack 3", "RPG3_WindMagicMisc_Dark03_Loop.wav"),
                Pack("Slow-motion wind pad", "RPG Magic Sound Effects Pack 3", "RPG3_DarkMagicEpic_SlowMo_DroneWindPad.wav"),
                Pack("Underworld drone", "RPG Magic Sound Effects Pack 3", "RPG3_DarkMagic_DroneUnderworld_Loop.wav"),
                Pack("Magic wind loop", "Magic Spell Sound Effects Pack Vol 1", "Wind Loop 1.wav"),
                Pack("Long thunder rumble", "HDRP Time Of Day", "Long Thunder Rumble 01 Sound FX.mp3"),
                Pack("Distant thunder and rain", "HDRP Time Of Day", "Distant Thunder w_ Rain 01 Sound FX.mp3"),
            });
    }
}
