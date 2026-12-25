using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>The libraries in the Noise Library scene, one per game sound being chosen. The scene and Picks.txt keep them: add new ones at the end.</summary>
public enum NoiseShelfKind
{
    GrinderBite, BeamSplit, Music, AmbientSounds, GasGiant, FusionConverter, FissionConverter, DroneLaunch,
    OozeBeam, TractorBeam, MachineLoop, CraftDone, PartBuilt, PartLost, Dock, Undock, LowPower, Overheat, FlareWarning, FlareStrike,
    GoalDone, Bought, WindowOpen, CometPass, Scoop, StationNear, GrinderJam, Anchor, DroneArrive, EngineSection, SunStage,
}

/// <summary>One candidate sound in a library: an imported clip, or a synthesized one by ProceduralSounds.Library name.</summary>
[Serializable]
public class NoiseOption
{
    public string Label;
    [Tooltip("Where it came from: the pack and file, or \"synthesized\".")]
    public string Source;
    public AudioClip Clip;
    [Tooltip("A ProceduralSounds.Library name, used when Clip is empty.")]
    public string Procedural;
    [Tooltip("A second sound played with the first (the beam's split: today's click + hiss).")]
    public AudioClip Layer;
    public string LayerProcedural;
    [Tooltip("What the game plays today (or played before): listed first for comparison, not one of the candidates.")]
    public bool Reference;

    public AudioClip Main => Clip != null ? Clip : ProceduralSounds.Library(Procedural);
    public AudioClip LayerClip => Layer != null ? Layer : ProceduralSounds.Library(LayerProcedural);
    [Tooltip("The \"no sound\" choice.")]
    public bool Silent;
    [Tooltip("Evens out how loud the candidates of one library are, so none wins by being louder. A pick takes it along as its SoundLevels volume.")]
    public float Gain = 1f;
}

[Serializable]
public class NoiseShelf
{
    public NoiseShelfKind Kind;
    public string Name;
    [TextArea] public string Hint;
    [Tooltip("The heading it stands under in the list of libraries.")]
    public string Group;
    public NoiseStage Stage;
    [Tooltip("What the game plays there today.")]
    public string Note;
    [Tooltip("How loud the game would play it, on top of each candidate's Gain.")]
    public float Volume = 0.7f;
    [Tooltip("One-shots: seconds of quiet before it plays again.")]
    public float Every = 2f;
    [Tooltip("Warnings: cut after this many seconds. 0: played to the end.")]
    public float Hold;
    [Tooltip("In the world: metres out to which it is at full volume.")]
    public float Distance = 20f;
    public List<NoiseOption> Options = new List<NoiseOption>();
}

/// <summary>
/// The Noise Library (Assets/Scenes/NoiseLibrary.unity, built by Stardust/Noise Library): candidate sounds for one game sound at a time, each
/// played the way the game would play it, around the game's own sounds (SoundBank): the grinder's bite as the grinder loop starts and goes
/// deeper; the beam's own split sounds as the laser's crack comes from the rock; music and ambient beds looped, crossfading as you cycle; a
/// converter running at the ship, following its power.
/// Most libraries share a player by their kind of sound (NoiseLibrary.Stages.cs).
/// Cycle with the arrows, repeat, and pick one per library; the picks go to Assets/ThirdParty/NoiseLibrary/Picks.txt (older picks for
/// libraries that are gone stay in the file). Music and ambient tracks show a scrub bar. The grinder-bite and beam-split players stay for
/// when those sounds are chosen again (add their shelves back in NoiseLibraryBuilder).
/// </summary>
public partial class NoiseLibrary : MonoBehaviour
{
    [SerializeField] List<NoiseShelf> shelves = new List<NoiseShelf>();
    [Header("The game's own sounds around them (from the ship prefab; the grinder loop and the crack come from SoundBank)")]
    [SerializeField] AudioClip laserHum;

    // where things are: the listener (camera) at the origin, the ship 20 m ahead of it like the chase camera
    static readonly Vector3 ShipAt = new Vector3(0f, -4f, 20f);

    int shelf;
    int[] index;
    readonly Dictionary<NoiseShelfKind, int> picks = new Dictionary<NoiseShelfKind, int>();
    readonly List<string> otherPicks = new List<string>(); // lines for libraries no longer here, kept as they were
    bool playing = true, repeat = true;
    float master = 1f;
    string status = "";

    // grinder
    bool autoDepth = true, grinding;
    float level = 0.6f, levelTarget = 0.6f;
    AudioSource grindMain;
    // laser
    float crackDistance = 120f;
    // drone launch
    float bayDistance = 20f;
    // music and ambient beds
    float musicVolume = 0.6f, bedVolume = 0.5f, giantDepth = 0.5f;
    AudioSource ambience, ambienceOld;
    // converters: where the Power slider is, 0 (100 kW) to 1 (1 GW), each step along it ten times the power
    bool autoPower = true;
    float powerAt = 0.75f, powerClock;

    struct Shot { public AudioSource Source; public float FadeFrom, FadeEnd; public float Volume; }
    readonly List<Shot> shots = new List<Shot>();
    Vector2 scroll;
    Coroutine run;

    string PicksPath => Path.Combine(Application.dataPath, "ThirdParty/NoiseLibrary/Picks.txt");

    NoiseShelf Shelf => shelves[shelf];
    NoiseOption Option(NoiseShelfKind kind)
    {
        int s = shelves.FindIndex(x => x.Kind == kind);
        if (s < 0 || shelves[s].Options.Count == 0) return null;
        return shelves[s].Options[Mathf.Clamp(index[s], 0, shelves[s].Options.Count - 1)];
    }

    void Start()
    {
        index = new int[shelves.Count];
        LoadPicks();
        for (int s = 0; s < shelves.Count; s++)
        {
            // start each library on its pick, else on its first candidate
            int first = shelves[s].Options.FindIndex(o => !o.Reference);
            index[s] = picks.TryGetValue(shelves[s].Kind, out int p) && p < shelves[s].Options.Count ? p : Mathf.Max(0, first);
        }
        grindMain = MakeSource("Grind main", true);
        ResetStage();
        Restart();
    }

    AudioSource MakeSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = ShipAt;
        AudioSource s = go.AddComponent<AudioSource>();
        s.loop = loop;
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = ShipSound.MinDistance;
        s.maxDistance = 400f;
        s.dopplerLevel = 0f;
        return s;
    }

    /// <summary>A one-shot at a place, like WorldSound.Play; with fade > 0 it fades out over its last <paramref name="fade"/> seconds of <paramref name="hold"/>.</summary>
    AudioSource PlayAt(AudioClip clip, Vector3 at, float volume, float pitch, float minDistance, float maxDistance, float startAt = 0f, float hold = 0f, float fade = 0f, bool spatial = true)
    {
        if (clip == null || volume <= 0f) return null;
        AudioSource s = MakeSource(clip.name, false);
        s.transform.position = at;
        s.clip = clip;
        s.volume = volume * SoundLevels.Of(clip) * master;
        s.pitch = pitch;
        s.minDistance = minDistance;
        s.maxDistance = maxDistance;
        s.spatialBlend = spatial ? 1f : 0f;
        if (startAt > 0f && startAt < clip.length) s.time = startAt;
        s.Play();
        float left = (clip.length - s.time) / Mathf.Max(0.05f, pitch);
        float end = Time.time + (hold > 0f ? Mathf.Min(hold, left) : left);
        shots.Add(new Shot { Source = s, Volume = s.volume, FadeEnd = end, FadeFrom = fade > 0f ? end - fade : end });
        return s;
    }

    void StopAll()
    {
        if (run != null) StopCoroutine(run);
        run = null;
        foreach (Shot s in shots) if (s.Source != null) Destroy(s.Source.gameObject);
        shots.Clear();
        grinding = false;
        if (grindMain != null) grindMain.Stop();
        status = playing ? "" : "Stopped";
    }

    void Restart()
    {
        StopAll();
        if (!ShelfLoops) FadeAmbienceOut();
        if (!playing) return;
        NoiseOption o = Shelf.Options.Count > 0 ? Shelf.Options[index[shelf]] : null;
        if (PlayStage(o)) return;
        switch (Shelf.Kind)
        {
            case NoiseShelfKind.GrinderBite: run = StartCoroutine(Grind(o)); break;
            case NoiseShelfKind.BeamSplit: run = StartCoroutine(Laser(o)); break;
            case NoiseShelfKind.DroneLaunch: run = StartCoroutine(DroneLaunch(o)); break;
            default: PlayAmbience(o); break;
        }
    }

    static bool Looped(NoiseShelfKind kind) => kind == NoiseShelfKind.Music || kind == NoiseShelfKind.AmbientSounds || kind == NoiseShelfKind.GasGiant || Converter(kind);

    static bool Converter(NoiseShelfKind kind) => kind == NoiseShelfKind.FusionConverter || kind == NoiseShelfKind.FissionConverter;

    // ---- grinder: the bite as it starts, then the game's grinder loop following how hard it eats (deeper = harder), a rest, again ----

    IEnumerator Grind(NoiseOption o)
    {
        while (true)
        {
            if (o == null || (o.Main == null && !o.Silent)) { status = "Nothing to play (file missing)"; yield break; }
            grinding = true;
            if (o.Main != null) PlayAt(o.Main, ShipAt, 0.8f, 1f, ShipSound.MinDistance, 400f); // ShipAudio: the bite, at the one-shot volume
            float t = 0f, seconds = repeat ? 6f : 1e9f, seed = UnityEngine.Random.value * 100f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                if (autoDepth)
                {
                    // a pass: in through the crust, deeper into the rock (eating harder), wobbling with the rock, then back out
                    float depth = Mathf.Clamp01(t / 3f) * (repeat ? Mathf.Clamp01((seconds - t) / 1.5f) : 1f);
                    float wobble = (Mathf.PerlinNoise(seed, t * 0.9f) - 0.5f) * 0.35f;
                    levelTarget = Mathf.Clamp01(0.2f + 0.8f * depth + wobble);
                }
                yield return null;
            }
            grinding = false;
            if (!repeat) yield break;
            yield return new WaitForSeconds(2.5f); // idle long enough for the game to bite again
        }
    }

    void UpdateGrinder(float dt)
    {
        // ShipAudio: a working grinder is always heard (at least 0.35), and the level eases toward the harvest rate
        float target = grinding ? Mathf.Max(0.35f, levelTarget) : 0f;
        if (GrinderUnder) target = 0.55f;
        level = Mathf.Lerp(level, target, 1f - Mathf.Exp(-dt * 4f));
        if (!GrinderUnder && (Shelf.Kind != NoiseShelfKind.GrinderBite || !playing)) { if (grindMain.isPlaying) grindMain.Stop(); return; }
        if (!GrinderUnder) status = grinding ? $"Grinding: biting {Mathf.RoundToInt(level * 100f)}% ({(level > 0.8f ? "deep in the rock" : level > 0.5f ? "eating in" : "skimming the crust")})" : "Grinder idle";
        AudioClip loop = SoundBank.Grinder; // the game's grinder ("Rolling earth")
        if (grindMain.clip != loop) { grindMain.Stop(); grindMain.clip = loop; }
        grindMain.volume = level * 0.75f * SoundLevels.Of(loop) * master; // ShipAudio: grinderVolume 0.5 x 1.5
        grindMain.pitch = Mathf.Lerp(0.8f, 1.25f, level);
        if (level > 0.01f) { if (!grindMain.isPlaying) grindMain.Play(); }
        else if (grindMain.isPlaying) grindMain.Pause();
    }

    // ---- laser: the beam cuts for a while, then the rock parts with the game's crack where it is, and the beam's own split sounds ----

    IEnumerator Laser(NoiseOption o)
    {
        while (true)
        {
            if (o == null || (o.Main == null && !o.Silent)) { status = "Nothing to play (file missing)"; yield break; }
            Vector3 rock = ShipAt + new Vector3(crackDistance * 0.25f, 0f, crackDistance);
            status = "Cutting…";
            if (laserHum != null) PlayAt(laserHum, ShipAt, 0.45f, 1f, ShipSound.MinDistance, 400f, 0f, 2.6f, 0.15f);
            yield return new WaitForSeconds(2.5f);
            status = $"Split, {Mathf.RoundToInt(crackDistance)} m away";
            PlayAt(SoundBank.SliceCrack, rock, 1f, UnityEngine.Random.Range(0.92f, 1.08f), 40f, 700f); // the game's crack ("Blast on stone")
            // LaserCutter: the split sounds on the tool's own source, the second one a little softer
            PlayAt(o.Main, ShipAt, 0.6f, 1f, ShipSound.MinDistance, 400f, 0f, 0f, 0f, false);
            PlayAt(o.LayerClip, ShipAt, 0.42f, 1f, ShipSound.MinDistance, 400f, 0f, 0f, 0f, false);
            if (!repeat) yield break;
            yield return new WaitForSeconds(3.5f);
        }
    }

    // ---- drone launch: a Transport bay sends a drone off every few seconds; the sound starts at the bay and flies away with the drone ----

    IEnumerator DroneLaunch(NoiseOption o)
    {
        while (true)
        {
            if (o == null || o.Main == null) { status = "Nothing to play (file missing)"; yield break; }
            Vector3 bay = new Vector3(0f, -4f, bayDistance), away = new Vector3(0.8f, 0.35f, 0.5f).normalized;
            status = "Launch";
            AudioSource s = PlayAt(o.Main, bay, 0.7f, 1f, ShipSound.MinDistance, 400f);
            AudioSource layer = PlayAt(o.LayerClip, bay, 0.5f, 1f, ShipSound.MinDistance, 400f);
            float t = 0f, wait = Mathf.Max(3.5f, o.Main.length + 1f);
            while (t < wait)
            {
                yield return null;
                t += Time.deltaTime;
                float gone = 0.5f * DroneAcceleration * t * t;
                if (t > 1f) status = $"The drone is {Mathf.RoundToInt(gone)} m away";
                if (s != null) s.transform.position = bay + away * gone;
                if (layer != null) layer.transform.position = bay + away * gone;
            }
            if (!repeat) { status = "Done"; yield break; }
        }
    }

    const float DroneAcceleration = 12f;

    // ---- music and ambient beds: the track looped (2D), crossfading when you cycle ----

    void PlayAmbience(NoiseOption o)
    {
        FadeAmbienceOut();
        if (o == null || o.Main == null) { status = o != null && o.Silent ? "Silence" : "Nothing to play (file missing)"; return; }
        ambience = MakeSource("Ambience", repeat);
        ambience.spatialBlend = Converter(Shelf.Kind) || LoopedStage(Shelf.Stage) ? 1f : 0f; // a converter or a tool is heard at its place, the beds everywhere
        ambience.clip = o.Main;
        ambience.volume = 0f;
        ambience.Play();
        status = "Playing: " + o.Label;
    }

    void FadeAmbienceOut()
    {
        if (ambienceOld != null) Destroy(ambienceOld.gameObject);
        ambienceOld = ambience;
        ambience = null;
    }

    void UpdateAmbience(float dt)
    {
        float k = dt / 1.5f;
        float want = (Shelf.Kind == NoiseShelfKind.Music ? musicVolume : bedVolume) * master;
        if (Shelf.Kind == NoiseShelfKind.GasGiant) want *= GiantLevel(giantDepth);
        if (Converter(Shelf.Kind))
        {
            if (autoPower && playing)
            {
                powerClock += dt;
                powerAt = 0.5f - 0.5f * Mathf.Cos(powerClock * Mathf.PI * 2f / PowerSweep);
            }
            float share = PowerShare(powerAt);
            want = ConverterVolume * ConverterLevel(share) * Shelf.Options[index[shelf]].Gain * master;
            if (ambience != null) ambience.pitch = ConverterPitch(share);
        }
        bool stage = DriveStage(dt, out float stageWant);
        if (stage) want = stageWant;
        if (ambience != null)
        {
            ambience.volume = Mathf.MoveTowards(ambience.volume, want * SoundLevels.Of(ambience.clip), stage ? dt * 3f : k); // tools start and stop at once
            Muffle(ambience, Shelf.Kind == NoiseShelfKind.GasGiant ? GiantCutoff(giantDepth) : 22000f);
        }
        if (ambienceOld != null)
        {
            ambienceOld.volume = Mathf.MoveTowards(ambienceOld.volume, 0f, k);
            if (ambienceOld.volume <= 0f) { Destroy(ambienceOld.gameObject); ambienceOld = null; }
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        UpdateGrinder(dt);
        UpdateAmbience(dt);
        float now = Time.time;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot s = shots[i];
            if (s.Source == null) { shots.RemoveAt(i); continue; }
            if (now >= s.FadeEnd || (!s.Source.isPlaying && s.FadeEnd != float.MaxValue)) { Destroy(s.Source.gameObject); shots.RemoveAt(i); continue; }
            if (now > s.FadeFrom) s.Source.volume = s.Volume * Mathf.Clamp01((s.FadeEnd - now) / Mathf.Max(0.01f, s.FadeEnd - s.FadeFrom));
        }
    }

    // ---- choosing ----

    void Cycle(int step)
    {
        int n = Shelf.Options.Count;
        if (n == 0) return;
        index[shelf] = (index[shelf] + step + n) % n;
        scroll.y = Mathf.Max(0f, index[shelf] * 34f - 200f);
        Restart();
    }

    void SelectShelf(int s)
    {
        if (s == shelf) return;
        shelf = (s + shelves.Count) % shelves.Count;
        scroll = Vector2.zero;
        ResetStage();
        ShowShelf();
        Restart();
    }

    void Pick()
    {
        picks[Shelf.Kind] = index[shelf];
        SavePicks();
    }

    void LoadPicks()
    {
        try
        {
            if (!File.Exists(PicksPath)) return;
            foreach (string line in File.ReadAllLines(PicksPath))
            {
                string[] f = line.Split('\t');
                if (line.StartsWith("#") || f.Length < 2) continue;
                if (Enum.TryParse(f[0], out NoiseShelfKind kind) && int.TryParse(f[1], out int i)) picks[kind] = i;
                else otherPicks.Add(line);
            }
        }
        catch (Exception e) { Debug.LogWarning("Noise Library: couldn't read the picks: " + e.Message); }
    }

    void SavePicks()
    {
        var lines = new List<string> { "# Noise Library picks: library, option number, label, source. Written by the Noise Library scene." };
        lines.AddRange(otherPicks);
        foreach (NoiseShelf s in shelves)
        {
            if (!picks.TryGetValue(s.Kind, out int i) || i >= s.Options.Count) continue;
            NoiseOption o = s.Options[i];
            string path = "";
#if UNITY_EDITOR
            if (o.Clip != null) path = UnityEditor.AssetDatabase.GetAssetPath(o.Clip);
#endif
            lines.Add($"{s.Kind}\t{i}\t{o.Label}\t{o.Source}\t{(path != "" ? path : o.Procedural)}");
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PicksPath));
            File.WriteAllLines(PicksPath, lines);
            Debug.Log("Noise Library: picked " + Shelf.Name + ": " + Shelf.Options[index[shelf]].Label + " (saved to " + PicksPath + ")");
        }
        catch (Exception e) { Debug.LogWarning("Noise Library: couldn't save the picks: " + e.Message); }
    }

    // ---- the screen ----

    GUIStyle title, body, dim, row, rowOn, button, toggle;

    void Styles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.85f, 1f) } };
        body = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true, normal = { textColor = Color.white } };
        dim = new GUIStyle(body) { normal = { textColor = new Color(0.65f, 0.72f, 0.8f) } };
        button = new GUIStyle(GUI.skin.button) { fontSize = 18 };
        toggle = new GUIStyle(GUI.skin.toggle) { fontSize = 18, normal = { textColor = Color.white }, onNormal = { textColor = Color.white } };
        row = new GUIStyle(GUI.skin.button) { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 8, 4, 4) };
        rowOn = new GUIStyle(row) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.4f, 1f, 0.55f) }, hover = { textColor = new Color(0.4f, 1f, 0.55f) } };
    }

    void OnGUI()
    {
        if (shelves.Count == 0) { GUI.Label(new Rect(20, 20, 800, 40), "The Noise Library is empty: rebuild it with Stardust > Noise Library."); return; }
        Styles();
        Keys();
        float scale = Screen.height / 900f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float w = Screen.width / scale;

        GUILayout.BeginArea(new Rect(30, 20, w - 60, 860));
        GUILayout.Label("NOISE LIBRARY", title);
        GUILayout.Label("← → cycle    Space play / stop    R repeat    P pick    Tab next library", dim);
        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        ShelfList(740f);
        GUILayout.Space(16);
        // the list
        GUILayout.BeginVertical(GUILayout.Width(Mathf.Min(760f, w * 0.4f)));
        GUILayout.Label(Shelf.Name, new GUIStyle(body) { fontSize = 24, fontStyle = FontStyle.Bold });
        GUILayout.Label(Shelf.Hint, dim);
        GUILayout.Space(6);
        scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(560));
        int number = 0;
        for (int i = 0; i < Shelf.Options.Count; i++)
        {
            NoiseOption o = Shelf.Options[i];
            if (!o.Reference) number++;
            string tag = o.Reference ? "  ref" : number.ToString().PadLeft(4);
            string pick = picks.TryGetValue(Shelf.Kind, out int p) && p == i ? "★ " : "";
            string missing = o.Main == null && !o.Silent ? "  (missing)" : "";
            string length = o.Main != null ? $"  {o.Main.length:0.0} s" : "";
            if (GUILayout.Button($"{tag}.  {pick}{o.Label}{length}{missing}", i == index[shelf] ? rowOn : row, GUILayout.Height(32)) && i != index[shelf])
            {
                index[shelf] = i;
                Restart();
            }
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();

        GUILayout.Space(20);
        // the controls
        GUILayout.BeginVertical();
        NoiseOption cur = Shelf.Options.Count > 0 ? Shelf.Options[index[shelf]] : null;
        if (cur != null)
        {
            GUILayout.Label(cur.Label, new GUIStyle(body) { fontSize = 24, fontStyle = FontStyle.Bold });
            GUILayout.Label(cur.Source, dim);
        }
        GUILayout.Space(10);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("◀ Prev", button, GUILayout.Height(44))) Cycle(-1);
        if (GUILayout.Button(playing ? "■ Stop" : "▶ Play", button, GUILayout.Height(44))) { playing = !playing; Restart(); }
        if (GUILayout.Button("Next ▶", button, GUILayout.Height(44))) Cycle(1);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        bool r = GUILayout.Toggle(repeat, repeat ? "Repeat: on" : "Repeat: off", button, GUILayout.Height(40));
        if (r != repeat) { repeat = r; Restart(); }
        bool picked = picks.TryGetValue(Shelf.Kind, out int pk) && pk == index[shelf];
        if (GUILayout.Button(picked ? "★ Picked" : "☆ Pick this one", button, GUILayout.Height(40))) Pick();
        GUILayout.EndHorizontal();
        GUILayout.Space(12);
        GUILayout.Label(status, body);
        GUILayout.Space(8);
        if (ShelfLoops) ScrubBar();
        GUILayout.Space(12);

        if (Shelf.Stage != NoiseStage.Own) StageControls();
        else switch (Shelf.Kind)
        {
            case NoiseShelfKind.GrinderBite:
                autoDepth = GUILayout.Toggle(autoDepth, " Go deeper on its own (a pass through the rock)", toggle);
                GUILayout.Label($"How hard it bites: {Mathf.RoundToInt((autoDepth ? level : levelTarget) * 100f)}%", body);
                GUI.enabled = !autoDepth;
                levelTarget = GUILayout.HorizontalSlider(levelTarget, 0f, 1f);
                GUI.enabled = true;
                GUILayout.Label("Under it: the game's grinder loop (" + (SoundBank.Grinder != null ? SoundBank.Grinder.name : "none") + ").", dim);
                break;
            case NoiseShelfKind.BeamSplit:
                GUILayout.Label($"Rock {Mathf.RoundToInt(crackDistance)} m away", body);
                crackDistance = GUILayout.HorizontalSlider(crackDistance, 20f, 700f);
                GUILayout.Label("Around it: the beam's hum, then the game's crack at the rock (" + (SoundBank.SliceCrack != null ? SoundBank.SliceCrack.name : "none") + ").", dim);
                break;
            case NoiseShelfKind.DroneLaunch:
                GUILayout.Label($"Transport bay {Mathf.RoundToInt(bayDistance)} m away", body);
                bayDistance = GUILayout.HorizontalSlider(bayDistance, 8f, 200f);
                GUILayout.Label("The sound leaves with the drone, so it fades as it flies off. The game plays nothing today.", dim);
                break;
            case NoiseShelfKind.FusionConverter:
            case NoiseShelfKind.FissionConverter:
                float share = PowerShare(powerAt);
                autoPower = GUILayout.Toggle(autoPower, " Power up and down on its own", toggle);
                GUILayout.Label($"Power: {ConverterRules.PowerText(share * ConverterRules.FullPowerKW)}, converting {ConverterRules.RateText(share * ConverterRules.FullRate)}", body);
                GUI.enabled = !autoPower;
                powerAt = GUILayout.HorizontalSlider(powerAt, 0f, 1f);
                GUI.enabled = true;
                GUILayout.Label($"Played at the ship, 20 m from the camera: a soft, low murmur on a trickle, loud and higher at a gigawatt (volume {Mathf.RoundToInt(ConverterLevel(share) * 100f)}%, pitch {ConverterPitch(share):0.00}). The candidates are evened out in loudness.", dim);
                break;
            case NoiseShelfKind.Music:
                GUILayout.Label($"Music volume {Mathf.RoundToInt(musicVolume * 100f)}%", body);
                musicVolume = GUILayout.HorizontalSlider(musicVolume, 0f, 1f);
                break;
            case NoiseShelfKind.GasGiant:
                GUILayout.Label(giantDepth < 0.33f ? "Near the giant: the edge of its atmosphere" : giantDepth < 0.75f ? "In the haze, above the cloud tops" : "Deep in the clouds, near the soft floor", body);
                giantDepth = GUILayout.HorizontalSlider(giantDepth, 0f, 1f);
                GUILayout.Label($"Played the way the game would: quiet and muffled at the edge, loud and open deep down (volume {Mathf.RoundToInt(GiantLevel(giantDepth) * 100f)}%, muffled above {Mathf.RoundToInt(GiantCutoff(giantDepth))} Hz).", dim);
                GUILayout.Label($"Ambient volume {Mathf.RoundToInt(bedVolume * 100f)}%", body);
                bedVolume = GUILayout.HorizontalSlider(bedVolume, 0f, 1f);
                break;
            default:
                GUILayout.Label($"Ambient volume {Mathf.RoundToInt(bedVolume * 100f)}%", body);
                bedVolume = GUILayout.HorizontalSlider(bedVolume, 0f, 1f);
                break;
        }
        GUILayout.Space(12);
        GUILayout.Label($"Master volume {Mathf.RoundToInt(master * 100f)}%", body);
        master = GUILayout.HorizontalSlider(master, 0f, 1.5f);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    const float ConverterVolume = 1f; // the candidates are evened out downwards
    const float PowerSweep = 16f; // seconds from a trickle to full power and back

    /// <summary>A converter's share of full power at a place on the slider: 0.01% (100 kW) to all of it (1 GW).</summary>
    static float PowerShare(float at) => Mathf.Pow(10f, 4f * (Mathf.Clamp01(at) - 1f));

    /// <summary>How loud a converter runs by its share of full power: always just heard, and most of the way there by a few hundred MW.</summary>
    static float ConverterLevel(float share) => Mathf.Lerp(0.2f, 1f, Mathf.Pow(share, 0.4f));

    static float ConverterPitch(float share) => Mathf.Lerp(0.85f, 1.12f, Mathf.Pow(share, 0.4f));

    /// <summary>A gas giant bed's level by depth (0 the atmosphere's edge, 1 the soft floor).</summary>
    static float GiantLevel(float depth) => Mathf.Lerp(0.2f, 1f, depth);

    /// <summary>The bed is muffled far out (only the low roar carries) and opens up as you go in.</summary>
    static float GiantCutoff(float depth) => Mathf.Lerp(600f, 22000f, depth * depth);

    static void Muffle(AudioSource src, float cutoff)
    {
        if (!src.TryGetComponent(out AudioLowPassFilter f))
        {
            if (cutoff >= 21000f) return;
            f = src.gameObject.AddComponent<AudioLowPassFilter>();
        }
        f.cutoffFrequency = cutoff;
    }

    /// <summary>Where the playing track is, as a bar: click or drag on it to jump there (for the long music and ambient tracks).</summary>
    void ScrubBar()
    {
        AudioSource src = ambience;
        AudioClip clip = src != null ? src.clip : null;
        float length = clip != null ? clip.length : 0f;
        Rect bar = GUILayoutUtility.GetRect(100f, 30f, GUILayout.ExpandWidth(true));
        GUI.color = new Color(1f, 1f, 1f, 0.18f);
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        if (length > 0f)
        {
            float at = Mathf.Clamp01(src.time / length);
            GUI.color = new Color(0.4f, 1f, 0.55f, 0.75f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * at, bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bar.x + bar.width * at - 1.5f, bar.y - 3f, 3f, bar.height + 6f), Texture2D.whiteTexture);
            Event e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && bar.Contains(e.mousePosition))
            {
                float t = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width) * length;
                src.time = Mathf.Min(t, length - 0.05f);
                if (!src.isPlaying) src.Play();
                e.Use();
            }
        }
        GUI.color = Color.white;
        GUILayout.Label(length > 0f ? $"{Clock(src.time)} / {Clock(length)}    (click or drag the bar to jump)" : "Nothing playing", dim);
    }

    static string Clock(float seconds) => $"{Mathf.FloorToInt(seconds / 60f)}:{Mathf.FloorToInt(seconds % 60f):00}";

    void Keys()
    {
        Event e = Event.current;
        if (e.type != EventType.KeyDown) return;
        switch (e.keyCode)
        {
            case KeyCode.RightArrow: case KeyCode.DownArrow: Cycle(1); break;
            case KeyCode.LeftArrow: case KeyCode.UpArrow: Cycle(-1); break;
            case KeyCode.Space: playing = !playing; Restart(); break;
            case KeyCode.R: repeat = !repeat; Restart(); break;
            case KeyCode.P: Pick(); break;
            case KeyCode.Tab: SelectShelf(shelf + (e.shift ? -1 : 1)); break;
            default: return;
        }
        e.Use();
    }
}
