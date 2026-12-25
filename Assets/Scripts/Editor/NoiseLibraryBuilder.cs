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

    /// <summary>The same, down to the level of its own library's quieter candidates (GameShelves).</summary>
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
        foreach (ShelfDef d in GameShelves()) yield return d;
        foreach ((NoiseShelfKind kind, string name, string hint, Entry[] entries) in Shelves())
            yield return new ShelfDef { Kind = kind, Group = "ASKED FOR BEFORE", Name = name, Hint = hint, Entries = entries };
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
        yield return (NoiseShelfKind.DroneLaunch, "Transport drone launch",
            "A Transport bay launching a drone: launches, engine starts, fly-bys and bursts of steam from the owned packs. The sound starts at the bay and flies off with the drone.",
            new[]
            {
                Pack("Robot launch, clean", "Sci-Fi Game Sound Effects", "scifi_robotic_launch_clean.wav"),
                Pack("Robot launch, long tail", "Sci-Fi Game Sound Effects", "scifi_robotic_launch_tail.wav"),
                Pack("Energy launch", "Sci-Fi Game Sound Effects", "scifi_energy_particle_launch_01.wav"),
                Pack("Energy launch, short", "Sci-Fi Game Sound Effects", "scifi_energy_particle_launch_03.wav"),
                Pack("Small engine start", "Sci-Fi Effects (FORGE3D)", "engine_start_004.wav"),
                Pack("Small engine start, quicker", "Sci-Fi Effects (FORGE3D)", "engine_start_005.wav"),
                Pack("Engine fly-by", "Sci-Fi Effects (FORGE3D)", "engine_flyby_001.wav"),
                Pack("Engine fly-by, longer", "Sci-Fi Effects (FORGE3D)", "engine_flyby_003.wav"),
                Pack("Missile launch", "Space Combat Kit", "MissileLaunch.wav"),
                Pack("Blow-torch boost", "Karts Multiplayer (Photon Fusion)", "BoostSFXBlowTorch.wav"),
                Pack("Steam burst", "Industrial Sound FX", "Steam_Burst_Release_v1.wav"),
                With(Pack("Airlock, then an energy launch", "Sci-Fi Game Sound Effects", "scifi_mechanism_airlock_01.wav"), "scifi_energy_particle_launch_04.wav"),
            });
        yield return (NoiseShelfKind.FusionConverter, "Fusion converter",
            "The Fusion converter running: plasma, energy and engine loops from the owned packs. The Power slider plays it the way the game would, from a trickle to a full gigawatt.",
            new[]
            {
                Even(-32.1f, Pack("Plasma drone, subtle", "RPG Magic Sound Effects Pack 3", "RPG3_PlasmaMagic_DroneSubtle02_Loop.wav")),
                Even(-23.3f, Pack("Plasma drone, big", "RPG Magic Sound Effects Pack 3", "RPG3_PlasmaMagic_DroneEpic01_Loop.wav")),
                Even(-23.9f, Pack("Plasma beam", "RPG Magic Sound Effects Pack 3", "RPG3_PlasmaMagicEpic3_P5_BeamFull_v2Loop.wav")),
                Even(-21.6f, Pack("Plasma beam, one layer", "RPG Magic Sound Effects Pack 3", "RPG3_PlasmaMagicEpic3_P5_BeamLayer_Loop.wav")),
                Even(-34.4f, Pack("Light drone, pulsing", "RPG Magic Sound Effects Pack 3", "RPG3_LightMagic_Drone03Pulsing_Loop.wav")),
                Even(-31.9f, Pack("Light drone, big", "RPG Magic Sound Effects Pack 3", "RPG3_LightMagic_Drone02Epic_Loop.wav")),
                Even(-29.4f, Pack("Deep energy (almost all bass)", "Sci-Fi Arsenal", "loop_energy.wav")),
                Even(-19.4f, Pack("Warp core", "Sci-Fi Effects (FORGE3D)", "engine_inwarp.wav")),
                Even(-25.6f, Pack("Sci-fi engine 1", "Sci-Fi Game Sound Effects", "scifi_engine_design_stereo_loop_01.wav")),
                Even(-22.3f, Pack("Sci-fi engine 10", "Sci-Fi Game Sound Effects", "scifi_engine_design_stereo_loop_10.wav")),
                Even(-29.6f, Pack("Starship room", "Sci-Fi Game Sound Effects", "scifi_amb_starship.wav")),
            });
        yield return (NoiseShelfKind.FissionConverter, "Fission converter",
            "The Fission converter running: hums, crackles, bubbling and motors from the owned packs. The Power slider plays it the way the game would, from a trickle to a full gigawatt.",
            new[]
            {
                Even(-27.1f, Pack("Electrical hum (the tractor and laser hum today)", "Industrial Sound FX", "Electrical_Hum_Loop_v1.wav")),
                Even(-27.5f, Pack("Boiler room hum", "Industrial Sound FX", "Boiler_Room_Hum_Loop_v1.wav")),
                Even(-26.1f, Pack("Bubbling boiler", "Industrial Sound FX", "Boiler_Bubble_Loop_v1.wav")),
                Even(-31.2f, Pack("Welding arc", "Industrial Sound FX", "Welding_Arc_Loop_v1.wav")),
                Even(-29.4f, Pack("Welding arc 2", "Industrial Sound FX", "Welding_Arc_Loop_v2.wav")),
                Even(-22.5f, Pack("Generator idling", "Industrial Sound FX", "Generator_Idle_Loop_v1.wav")),
                Even(-24.7f, Pack("Electric drone, subtle", "RPG Magic Sound Effects Pack 3", "RPG3_ElectricMagic_Drone01Subtle_Loop.wav")),
                Even(-25.2f, Pack("Electric drone, big", "RPG Magic Sound Effects Pack 3", "RPG3_ElectricMagic_Drone02Epic_Loop.wav")),
                Even(-20.8f, Pack("Lightning", "Sci-Fi Arsenal", "loop_lightning.wav")),
                Even(-17.6f, Pack("Sci-fi motor 1", "Sci-Fi Game Sound Effects", "scifi_motor_clean_mono_loop_01.wav")),
                Even(-16.6f, Pack("Sci-fi motor 4", "Sci-Fi Game Sound Effects", "scifi_motor_clean_mono_loop_04.wav")),
            });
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
