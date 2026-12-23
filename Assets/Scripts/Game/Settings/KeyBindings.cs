using System;
using System.Collections.Generic;
using Kamgam.SettingsGenerator;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

/// <summary>
/// One key of the Ship, Hud or Build action map: a single-key action, or one part of a composite (WASD is four rows: KAMGAM can't rebind a whole composite). A
/// chord (Ctrl+C) is one row: its button is rebound and its modifier stays. A Fixed row (Esc in build mode) is shown but can't be changed.
/// </summary>
public sealed class KeyRow
{
    public string Map, ActionName, Label;
    public InputAction Action;
    /// <summary>The binding's index within its action (what the rebind operation takes).</summary>
    public int BindingIndex;
    /// <summary>The index of the modifier binding of a chord, or -1.</summary>
    public int ModifierIndex = -1;
    public SettingString Setting;
    /// <summary>No setting: shown for reference only.</summary>
    public bool Fixed => Setting == null;

    /// <summary>The control path now (an override, or the shipped one).</summary>
    public string Path => Setting != null ? Setting.GetValue() : Action.bindings[BindingIndex].effectivePath;
    public string ModifierPath => ModifierIndex >= 0 ? Action.bindings[ModifierIndex].effectivePath : null;
    /// <summary>The chord's modifier as the player reads it ("Ctrl"), or null.</summary>
    public string Modifier => ModifierIndex >= 0 ? KeyBindings.ModifierName(ModifierPath) : null;
    public string DefaultPath => Action.bindings[BindingIndex].path;
    public bool IsDefault => Fixed || string.Equals(Path, DefaultPath, StringComparison.OrdinalIgnoreCase);
    public string Display => ModifierIndex >= 0 ? Modifier + " + " + KeyBindings.Readable(Path) : KeyBindings.ModifierName(Path);
    public KeyUse Use => new KeyUse(Map, ActionName, Path, ModifierPath);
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
    public static readonly string[] Maps = { "Ship", "Hud", "Build" };
    public static string MapTitle(string map) => map == "Hud" ? "Windows and map" : map == "Build" ? "Build mode" : map;

    /// <summary>
    /// Actions of those maps with no row: the pointer's (not a key's), and the build map's part and page keys, which no longer do anything (the catalog picks parts).
    /// </summary>
    static readonly HashSet<string> NotKeys = new HashSet<string>
    {
        "Drag", "Place", "PalettePrev", "PaletteNext",
        "Select1", "Select2", "Select3", "Select4", "Select5", "Select6", "Select7", "Select8", "Select9", "Select10",
    };

    /// <summary>Rows whose action name alone doesn't say what they do.</summary>
    static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
    {
        { "Hud.Arrange", "Operations (tap), arrange HUD (hold)" },
        { "Hud.CloseWindow", "Close window" },
        { "Build.Remove", "Remove (hold: selection, attached)" },
        { "Build.Rotate", "Turn part" },
        { "Build.Tip", "Tip part over" },
        { "Build.Exit", "Leave build mode" },
        { "Build.Reset", "New game (press twice)" },
        { "Build.SelectModifier", "Select parts (hold and click)" },
        { "Build.Mirror", "Mirror the paste" },
        { "Build.Confirm", "Place / paste" },
        { "Build.Creative", "Creative mode" },
        { "Build.TierPrev", "Tier down" },
        { "Build.TierNext", "Tier up" },
    };

    public static readonly List<KeyRow> Rows = new List<KeyRow>();

    /// <summary>The row waiting for a key (null when none).</summary>
    public static KeyRow Capturing { get; private set; }
    /// <summary>Goes up whenever the keys may have changed: texts that name keys are made again when it does.</summary>
    public static int Version { get; private set; }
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
        Version++;
    }

    /// <summary>Makes the rows from the asset's Ship, Hud and Build maps, each (but the fixed ones) a setting of Settings.</summary>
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
                int single = 0, modifier = -1;
                if (!Labels.TryGetValue(mapName + "." + action.name, out string named)) named = SettingsMath.Humanise(action.name);
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding b = action.bindings[i];
                    if (b.isComposite) { modifier = -1; continue; }
                    if (b.isPartOfComposite && b.name == "modifier") { modifier = i; continue; } // a chord's modifier stays as shipped
                    string label;
                    if (b.isPartOfComposite) label = b.name == "binding" ? named : SettingsMath.PartLabel(action.name, b.name);
                    else
                    {
                        modifier = -1;
                        if (action.type != InputActionType.Button) break; // Look, Zoom, Point, Scale: the mouse, not a key
                        // Escape in build mode also cancels a paste or a selection, and can't be captured: it is shown, not changed.
                        if (mapName == "Build" && action.name == "Exit" && b.path == "<Keyboard>/escape")
                        {
                            Rows.Add(new KeyRow { Map = mapName, ActionName = action.name, Label = "Cancel, then leave build mode", Action = action, BindingIndex = i });
                            continue;
                        }
                        label = named + (single++ > 0 ? " (alt)" : "");
                    }
                    var connection = new InputBindingConnection();
                    connection.SetBindingId(b.id.ToString());
                    connection.SetInputActionAsset(asset);
                    SettingString setting = settings.GetOrCreateString($"key.{mapName}.{action.name}.{i}", b.path, groups, connection, provider);
                    Rows.Add(new KeyRow { Map = mapName, ActionName = action.name, Label = label, Action = action, BindingIndex = i, ModifierIndex = b.name == "binding" ? modifier : -1, Setting = setting });
                }
            }
        }
    }

    /// <summary>Hands the asset's overrides to every live ShipControls copy.</summary>
    public static void Sync()
    {
        Version++;
        ShipControls.SyncBindingOverrides(GameSettings.Controls);
    }

    /// <summary>The first row of an action (null when it has none).</summary>
    public static KeyRow RowOf(string map, string action)
    {
        foreach (KeyRow row in Rows)
            if (row.Map == map && row.ActionName == action) return row;
        return null;
    }

    /// <summary>The key an action is on now ("Ctrl + C"), or Fallback when it has no row.</summary>
    public static string KeyText(string map, string action, string fallback) => RowOf(map, action)?.Display ?? fallback;

    /// <summary>A control path as read, with the either-side modifiers short ("Ctrl").</summary>
    public static string ModifierName(string path) => path == "<Keyboard>/ctrl" ? "Ctrl" : Readable(path);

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

    /// <summary>The other rows that clash with Row (KeyClash: the same key, live at the same time); empty when none.</summary>
    public static List<KeyRow> ConflictsOf(KeyRow row)
    {
        var found = new List<KeyRow>();
        if (row.Fixed) return found;
        KeyUse mine = row.Use;
        foreach (KeyRow other in Rows)
            if (other != row && KeyClash.Clash(mine, other.Use)) found.Add(other);
        return found;
    }

    /// <summary>Waits for the next key (or mouse button, for a single-key row) to bind to Row. Escape cancels; so does 15 seconds of nothing.</summary>
    public static void Begin(KeyRow row)
    {
        if (row == null || row.Action == null || row.Fixed) return;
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
        if (row.ModifierIndex >= 0) // the modifier is held already: the key to go with it is what is wanted
            o.WithControlsExcluding("<Keyboard>/ctrl").WithControlsExcluding("<Keyboard>/leftCtrl").WithControlsExcluding("<Keyboard>/rightCtrl");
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
