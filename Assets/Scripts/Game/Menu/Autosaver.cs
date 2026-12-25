using System;
using System.Diagnostics;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

/// <summary>
/// Makes the autosaves (every few minutes of play: Settings > General) and the quicksaves (F5). Each is a whole copy of the game in a slot of its own (SaveSlots).
/// The work is spread over many frames: first every dug or moved body is written to the game's own save a chunk at a time, then the player, ships and world files
/// are written in one frame, so they agree with each other, and then the copy is packed a file at a time.
/// </summary>
public sealed class Autosaver : MonoBehaviour
{
    /// <summary>The settings (GameSettings keeps them).</summary>
    public static bool Enabled = true;
    public static float EveryMinutes = 5f;
    public const float MinMinutes = 1f, MaxMinutes = 60f;

    /// <summary>How long the bodies may take before the copy is made with what is saved: one being dug all the while can't be written.</summary>
    const float BodySeconds = 20f;
    /// <summary>Milliseconds of work a frame.</summary>
    const double Budget = 3.0;

    enum Stage { Idle, Bodies, Copy }

    static Autosaver active;
    Stage stage;
    SlotKind kind;
    bool quickWanted;
    float played, stageSince;
    int frames, number;
    long sequence;
    double longest;
    SaveSlots.Writer writer;
    AsteroidStreamer streamer; // the one whose files are being copied

    /// <summary>What the last one did, for tests and the console.</summary>
    public static string LastResult { get; private set; } = "";
    public static bool Working => active != null && active.stage != Stage.Idle;
    /// <summary>Seconds of play since the last autosave.</summary>
    public static float Played => active != null ? active.played : 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { active = null; Enabled = true; EveryMinutes = 5f; LastResult = ""; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        LoadingStage.Say("Setting up autosaves");
        var go = new GameObject("Autosaver");
        DontDestroyOnLoad(go);
        active = go.AddComponent<Autosaver>();
    }

    static bool InGame => Player.Active != null && FleetManager.Active != null && FleetManager.Active.Started;

    void Update()
    {
        SaveHealth.Watch();
        if (!InGame)
        {
            if (stage != Stage.Idle) Stop();
            played = 0f;
            quickWanted = false;
            return;
        }
        if (Time.timeScale > 0f) played += Mathf.Min(Time.unscaledDeltaTime, 1f);
        if (QuickKey()) quickWanted = true;
        if (stage == Stage.Idle)
        {
            if (quickWanted) { quickWanted = false; Begin(SlotKind.Quick); }
            else if (Enabled && played >= Mathf.Clamp(EveryMinutes, MinMinutes, MaxMinutes) * 60f) Begin(SlotKind.Auto);
            return; // opening the slots was this frame's work
        }
        Work();
    }

    static bool QuickKey()
    {
        Keyboard k = Keyboard.current;
        if (k == null || !k.f5Key.wasPressedThisFrame || k.ctrlKey.isPressed || k.altKey.isPressed || KeyBindings.Capturing != null) return false;
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected == null || !selected.TryGetComponent(out TMP_InputField field) || !field.isFocused;
    }

    /// <summary>Asks for a quicksave, as F5 does.</summary>
    public static void Quicksave() { if (active != null) active.quickWanted = true; }

    /// <summary>
    /// Writes the whole game to its own save now, in one frame (a hitch where much was dug): every changed body, the world, the player and the ships. For a "Save now"
    /// button, or before exporting the game being played. No slot is used (Quicksave does that). False when something couldn't be written (the player is told why).
    /// </summary>
    public static bool SaveGameNow()
    {
        if (!InGame) return false;
        AsteroidStreamer world = AsteroidStreamer.Active;
        if (world != null) world.SaveAll();
        bool saved = Player.Active.SaveNow();
        saved &= FleetManager.Active.Save();
        if (world != null) saved &= world.SaveWorldNow();
        Profiles.Flush();
        return saved;
    }

    void Begin(SlotKind wanted)
    {
        kind = wanted;
        if (kind == SlotKind.Auto) played = 0f;
        stage = Stage.Bodies;
        stageSince = Time.unscaledTime;
        frames = 0;
        longest = 0.0;
        number = Profiles.Slots.Next(kind, out sequence);
        streamer = AsteroidStreamer.Active;
        if (streamer != null) streamer.BeginSnapshot();
    }

    void Work()
    {
        frames++;
        var clock = Stopwatch.StartNew();
        try
        {
            HitchLog.Tag(kind == SlotKind.Auto ? "autosave" : "quicksave");
            if (stage == Stage.Bodies)
            {
                bool done = streamer == null || streamer.SnapshotStep(Budget);
                if (done || Time.unscaledTime - stageSince >= BodySeconds) Capture();
            }
            else
            {
                while (!writer.Step())
                    if (clock.Elapsed.TotalMilliseconds >= Budget) return;
                Finished();
            }
        }
        catch (Exception e) { Fail(e); }
        finally { longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds); }
    }

    /// <summary>Writes the three files of the game's own save in this one frame, and starts the copy from exactly those.</summary>
    void Capture()
    {
        bool saved = Player.Active.SaveNow();
        saved &= FleetManager.Active.Save();
        if (streamer != null) { saved &= streamer.SaveWorldNow(); streamer.KeepVoxels(true); }
        if (!saved) { Stop(); return; } // SaveHealth has told the player
        Profiles.Flush();
        writer = Profiles.Slots.Begin(kind, number, sequence, Profiles.CurrentId, Application.version, DateTime.UtcNow);
        stage = Stage.Copy;
    }

    void Finished()
    {
        SaveHealth.Fine("autosave");
        LastResult = $"{writer.Name} ({SaveArchive.SizeText(writer.Bytes)}, {frames} frames, longest {longest:0.0} ms)";
        Debug.Log("[Stardust] Saved " + LastResult);
        if (Player.Active != null) Player.Active.Say(kind == SlotKind.Auto ? "Autosaved" : "Quicksaved (slot " + writer.Number + ")");
        if (kind == SlotKind.Quick) played = 0f; // no autosave right behind it
        Stop();
    }

    void Fail(Exception e)
    {
        LastResult = "failed: " + e.Message;
        SaveHealth.Failed("autosave", e);
        Stop();
    }

    /// <summary>Drops what isn't finished: the slot keeps the save it had.</summary>
    void Stop()
    {
        writer?.Abandon();
        writer = null;
        if (streamer != null) streamer.KeepVoxels(false);
        streamer = null;
        stage = Stage.Idle;
    }

    /// <summary>The player leaves the game, whose save has just been written: a quicksave asked for, or a copy under way, is finished now.</summary>
    public static void FinishNow()
    {
        if (active == null || !InGame) return;
        try
        {
            if (active.stage == Stage.Idle && active.quickWanted) { active.quickWanted = false; active.Begin(SlotKind.Quick); }
            if (active.stage == Stage.Bodies) active.Capture();
            if (active.stage != Stage.Copy) return;
            while (!active.writer.Step()) { }
            active.Finished();
        }
        catch (Exception e) { active.Fail(e); }
    }

    void OnApplicationQuit() => Stop();
}
