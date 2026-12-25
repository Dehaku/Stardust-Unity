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
public static partial class NoiseLibraryBuilder
{
    public const string ScenePath = "Assets/Scenes/NoiseLibrary.unity";

    struct Entry
    {
        public string Label, Source, File, Layer, Proc, LayerProc;
        public string Prefab, LayerPrefab; // "Component.field" on Ship.prefab: the game's own clip
        public bool Reference, Silent;
        public float Gain; // 0: as it is
    }

    static Entry Pack(string label, string source, string file) => new Entry { Label = label, Source = source + " · " + file, File = file };

    /// <summary>A candidate turned down to about the loudness of the quietest ones, from its measured level (A-weighted, dB below full scale).</summary>
    static Entry Even(float level, Entry e)
    {
        e.Gain = Mathf.Min(1f, Mathf.Pow(10f, (-30f - level) / 20f));
        return e;
    }

    /// <summary>The same, down to the level of its own library's quieter candidates.</summary>
    static Entry Even(float target, float level, Entry e)
    {
        e.Gain = Mathf.Min(1f, Mathf.Pow(10f, (target - level) / 20f));
        return e;
    }

    /// <summary>What the game plays today, from a "Component.field" of the ship prefab.</summary>
    static Entry Today(string label, string prefab) => new Entry { Label = label, Source = "Ship prefab · " + prefab, Prefab = prefab, Reference = true };

    /// <summary>What the game plays today, synthesized.</summary>
    static Entry TodayMade(string label, string proc) => new Entry { Label = label, Source = "Synthesized · " + proc, Proc = proc, Reference = true };

    /// <summary>One library: what it is for, how it is played (NoiseShelf) and its candidates.</summary>
    class ShelfDef
    {
        public NoiseShelfKind Kind;
        public NoiseStage Stage;
        public string Group, Name, Hint, Note = "";
        public float Volume = 0.7f, Every = 2f, Hold, Distance = 20f;
        public Entry[] Entries;
    }

    static IEnumerable<ShelfDef> AllShelves()
    {
        foreach ((NoiseShelfKind kind, string name, string hint, Entry[] entries) in Shelves())
            yield return new ShelfDef { Kind = kind, Group = "BACKGROUND", Name = name, Hint = hint, Entries = entries };
    }

    /// <summary>A second sound played with the first.</summary>
    static Entry With(Entry e, string layer) { e.Layer = layer; e.Source += " + " + layer; return e; }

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
        foreach (ShelfDef d in AllShelves())
        {
            shelves.InsertArrayElementAtIndex(shelves.arraySize);
            SerializedProperty s = shelves.GetArrayElementAtIndex(shelves.arraySize - 1);
            s.FindPropertyRelative("Kind").enumValueIndex = (int)d.Kind;
            s.FindPropertyRelative("Name").stringValue = d.Name;
            s.FindPropertyRelative("Hint").stringValue = d.Hint;
            s.FindPropertyRelative("Group").stringValue = d.Group;
            s.FindPropertyRelative("Stage").enumValueIndex = (int)d.Stage;
            s.FindPropertyRelative("Note").stringValue = d.Note;
            s.FindPropertyRelative("Volume").floatValue = d.Volume;
            s.FindPropertyRelative("Every").floatValue = d.Every;
            s.FindPropertyRelative("Hold").floatValue = d.Hold;
            s.FindPropertyRelative("Distance").floatValue = d.Distance;
            SerializedProperty options = s.FindPropertyRelative("Options");
            options.ClearArray();
            foreach (Entry e in d.Entries)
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
                o.FindPropertyRelative("Gain").floatValue = e.Gain > 0f ? e.Gain : 1f;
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
        yield return (NoiseShelfKind.Music, "Background music, second set",
            "New candidates (2026-12-25), looped; cycling crossfades. In the game already: Explore the World, Calm Confidence, Midnight Shift.",
            new[]
            {
                Even(-27.0f, -28.2f, Pack("Zero Point", "Wikimedia (Dreamstate Logic, CC BY 3.0)", "Dreamstate Logic - Zero Point (space ambient, dark ambient).ogg")),
                Even(-27.0f, -19.0f, Pack("Living Voyage", "Wikimedia (Kevin MacLeod, CC BY 3.0)", "Kevin MacLeod - Living Voyage.ogg")),
                Even(-27.0f, -37.0f, Pack("Impact Lento", "Wikimedia (Kevin MacLeod, CC BY 3.0)", "Kevin MacLeod - 06 - Impact Lento.ogg")),
                Even(-27.0f, -22.2f, Pack("Ambient Hope", "Wikimedia (Komiku, CC0)", "Komiku - 10 - Ambiant Hope.ogg")),
                Even(-27.0f, -27.2f, Pack("Ambient Truth", "Wikimedia (Komiku, CC0)", "Komiku - 08 - Ambiant Truth.ogg")),
                Even(-27.0f, -27.2f, Pack("Obscure Technology", "Wikimedia (Komiku, CC0)", "Komiku - 18 - Ambiant Obscur Technology.ogg")),
                Even(-27.0f, -19.0f, Pack("Space Vamp", "Wikimedia (KASCHADE, CC BY 4.0)", "KASCHADE - 02 - Space Vamp.ogg")),
                Even(-27.0f, -16.3f, Pack("Melancholia", "Wikimedia (KASCHADE, CC BY 4.0)", "KASCHADE - 11 - Melancholia.ogg")),
                Even(-27.0f, -25.6f, Pack("Factory Groove", "Industrial Sound FX", "Factory_Groove.wav")),
                Even(-27.0f, -23.2f, Pack("Assembly Line Groove", "Industrial Sound FX", "Assembly_Line_Groove.wav")),
                Even(-27.0f, -21.1f, Pack("Factory Floor Groove", "Industrial Sound FX", "Factory_Floor_Groove.wav")),
                Even(-27.0f, -19.5f, Pack("Techno City", "Industrial Sound FX", "Techno_City.wav")),
            });
        yield return (NoiseShelfKind.AmbientSounds, "Ambient sounds, second set",
            "New beds (2026-12-25), looped and quiet under everything; cycling crossfades. In the game already: Sci-fi drones 6, 9 and 13, Crater, Hangar.",
            new[]
            {
                Even(-28.0f, -20.1f, Pack("Sci-fi drone 2", "Sci-Fi Game Sound Effects", "scifi_drone_02.wav")),
                Even(-28.0f, -24.3f, Pack("Sci-fi drone 3", "Sci-Fi Game Sound Effects", "scifi_drone_03.wav")),
                Even(-28.0f, -20.3f, Pack("Sci-fi drone 4", "Sci-Fi Game Sound Effects", "scifi_drone_04.wav")),
                Even(-28.0f, -30.4f, Pack("Sci-fi drone 7", "Sci-Fi Game Sound Effects", "scifi_drone_07.wav")),
                Even(-28.0f, -26.2f, Pack("Sci-fi drone 10", "Sci-Fi Game Sound Effects", "scifi_drone_10.wav")),
                Even(-28.0f, -25.7f, Pack("Sci-fi drone 12", "Sci-Fi Game Sound Effects", "scifi_drone_12.wav")),
                Even(-28.0f, -24.8f, Pack("Sci-fi drone 15", "Sci-Fi Game Sound Effects", "scifi_drone_15.wav")),
                Even(-28.0f, -30.9f, Pack("Mystery cave", "Sci-Fi Game Sound Effects", "scifi_amb_mystery_cave.wav")),
                Even(-28.0f, -22.5f, Pack("Large room", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_large_room_04.wav")),
                Even(-28.0f, -22.8f, Pack("Long space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_long_space_06.wav")),
                Even(-28.0f, -21.9f, Pack("Medium space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_medium_space_05.wav")),
                Even(-28.0f, -18.7f, Pack("Small space", "Shadowy Sci-Fi / Cyberpunk Ambiences Lite", "ambience_small_space_12.wav")),
            });
    }
}
