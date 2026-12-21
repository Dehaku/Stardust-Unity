using System;
using System.Collections.Generic;
using Kamgam.SettingsGenerator;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

/// <summary>One rebindable key of the Ship or Hud action map: a single-key action, or one part of a composite (WASD is four rows: KAMGAM can't rebind a whole composite).</summary>
public sealed class KeyRow
{
    public string Map, ActionName, Label;
    public InputAction Action;
    /// <summary>The binding's index within its action (what the rebind operation takes).</summary>
    public int BindingIndex;
    public SettingString Setting;

    /// <summary>The control path now (an override, or the shipped one).</summary>
    public string Path => Setting != null ? Setting.GetValue() : null;
    public string DefaultPath => Action.bindings[BindingIndex].path;
    public bool IsDefault => string.Equals(Path, DefaultPath, StringComparison.OrdinalIgnoreCase);
    public string Display => KeyBindings.Readable(Path);
    public void ResetToDefault() { if (Setting != null) Setting.ResetToDefault(); }
}

/// <summary>
/// Key rebinding for the settings menu. Each row is a KAMGAM setting (a string holding the control path) with an InputBindingConnection, which writes the override to the
/// Input Actions asset itself; ShipControls keeps its own copy of the asset per script, so Sync then hands the overrides to every live copy (and the ones made later start
/// with them). KAMGAM's own "apply to all instances" is turned off (GameSettings) so nothing is applied twice and nothing scans every asset per binding. Capture waits for
/// one key (or mouse button) with Unity's interactive rebinding, Escape cancelling; while it waits every key of the game is off (ShipControls.RebindBlock).
/// </summary>
public static class KeyBindings
{
    /// <summary>The maps with rows, in the order the menu lists them, and what the menu calls them.</summary>
    public static readonly string[] Maps = { "Ship", "Hud" };
    public static string MapTitle(string map) => map == "Hud" ? "Windows and map" : map;

    /// <summary>Actions of those maps that are the pointer's, not a key's.</summary>
    static readonly HashSet<string> NotKeys = new HashSet<string> { "Drag" };

    public static readonly List<KeyRow> Rows = new List<KeyRow>();

    /// <summary>The row waiting for a key (null when none).</summary>
    public static KeyRow Capturing { get; private set; }
    /// <summary>The frame a capture last ended on (a finished or cancelled one used that frame's Escape).</summary>
    public static int EndedFrame { get; private set; } = -1;
    /// <summary>A capture ended: the row, and whether it got a key.</summary>
    public static event Action<KeyRow, bool> Ended;

    static InputActionRebindingExtensions.RebindingOperation op;

    internal static void ResetStatics()
    {
        Rows.Clear();
        op?.Dispose();
        op = null; Capturing = null; EndedFrame = -1; Ended = null;
    }

    /// <summary>Makes the rows from the asset's Ship and Hud maps, each a setting of Settings.</summary>
    internal static void Define(Settings settings, SettingsProvider provider, InputActionAsset asset, List<string> groups)
    {
        Rows.Clear();
        if (asset == null) return;
        foreach (string mapName in Maps)
        {
            InputActionMap map = asset.FindActionMap(mapName, false);
            if (map == null) continue;
            foreach (InputAction action in map.actions)
            {
                if (NotKeys.Contains(action.name)) continue;
                int single = 0;
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding b = action.bindings[i];
                    if (b.isComposite) continue;
                    string label;
                    if (b.isPartOfComposite) label = SettingsMath.PartLabel(action.name, b.name);
                    else
                    {
                        if (action.type != InputActionType.Button) break; // Look, Zoom, Point, Scale: the mouse, not a key
                        label = SettingsMath.Humanise(action.name) + (single++ > 0 ? " (alt)" : "");
                    }
                    var connection = new InputBindingConnection();
                    connection.SetBindingId(b.id.ToString());
                    connection.SetInputActionAsset(asset);
                    SettingString setting = settings.GetOrCreateString($"key.{mapName}.{action.name}.{i}", b.path, groups, connection, provider);
                    Rows.Add(new KeyRow { Map = mapName, ActionName = action.name, Label = label, Action = action, BindingIndex = i, Setting = setting });
                }
            }
        }
    }

    /// <summary>Hands the asset's overrides to every live ShipControls copy.</summary>
    public static void Sync() => ShipControls.SyncBindingOverrides(GameSettings.Controls);

    /// <summary>A control path as the player reads it ("Left Shift", "Left Button").</summary>
    public static string Readable(string path)
    {
        if (string.IsNullOrEmpty(path)) return "-";
        // Cached: making the readable name allocates a lot, and HUD hints ask for it several times a second.
        if (!readable.TryGetValue(path, out string name))
        {
            name = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            readable[path] = name;
        }
        return name;
    }
    static readonly Dictionary<string, string> readable = new Dictionary<string, string>();

    /// <summary>The other rows on the same key as Row (empty when none).</summary>
    public static List<KeyRow> ConflictsOf(KeyRow row)
    {
        var paths = new List<string>(Rows.Count);
        foreach (KeyRow r in Rows) paths.Add(r.Path);
        var found = new List<KeyRow>();
        foreach (int i in SettingsMath.SameKey(paths, Rows.IndexOf(row))) found.Add(Rows[i]);
        return found;
    }

    /// <summary>Waits for the next key (or mouse button, for a single-key row) to bind to Row. Escape cancels; so does 15 seconds of nothing.</summary>
    public static void Begin(KeyRow row)
    {
        if (row == null || row.Action == null) return;
        Cancel();
        bool part = row.Action.bindings[row.BindingIndex].isPartOfComposite;
        Capturing = row;
        ShipControls.RebindBlock = true;
        var o = row.Action.PerformInteractiveRebinding(row.BindingIndex)
            .WithCancelingThrough("<Keyboard>/escape")
            .WithControlsHavingToMatchPath("<Keyboard>")
            .WithControlsExcluding("<Keyboard>/anyKey")
            .WithControlsExcluding("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.05f)
            .WithTimeout(15f)
            .WithMatchingEventsBeingSuppressed()
            .OnComplete(_ => Finish(true))
            .OnCancel(_ => Finish(false));
        if (!part)
        {
            o.WithControlsHavingToMatchPath("<Mouse>/leftButton").WithControlsHavingToMatchPath("<Mouse>/rightButton")
             .WithControlsHavingToMatchPath("<Mouse>/middleButton").WithControlsHavingToMatchPath("<Mouse>/backButton")
             .WithControlsHavingToMatchPath("<Mouse>/forwardButton");
        }
        op = o;
        o.Start();
    }

    /// <summary>Stops waiting for a key, leaving the binding as it was.</summary>
    public static void Cancel()
    {
        if (op == null) return;
        op.Cancel(); // raises OnCancel, which Finish handles
        if (op != null) Finish(false);
    }

    static void Finish(bool got)
    {
        KeyRow row = Capturing;
        string path = got && row != null ? row.Action.bindings[row.BindingIndex].effectivePath : null;
        InputActionRebindingExtensions.RebindingOperation done = op;
        op = null; Capturing = null;
        EndedFrame = Time.frameCount;
        ShipControls.RebindBlock = false;
        done?.Dispose();
        if (got && row != null && !string.IsNullOrEmpty(path))
        {
            row.Setting.SetValue(path); // KAMGAM keeps and saves it, and writes the override again (the same one)
            Sync();
        }
        Ended?.Invoke(row, got);
    }
}
