using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The Keys page of the settings menu: a reference of every control, read from the Input Actions asset as it is now (so a rebind shows at once), plus the small
// "Esc settings and keys" reminder in a corner of the HUD that replaces the old bottom hint bar.
public sealed partial class SettingsMenu
{
    // A spec is a list of tokens joined by spaces: "Map.Action" (the action's current keys), "~text" (shown as written; use _ for a space), or "=text" (the whole line).
    // A leading '=' makes the entire spec literal.
    static readonly string[][] KeyGroups =
    {
        new[] { "FLIGHT",
            "Move|Ship.Move",
            "Up / down|Ship.Vertical",
            "Roll|Ship.Roll",
            "Turn with the keys|Ship.Turn",
            "Steer|~Hold Ship.LookHold ~and_move_the_mouse",
            "Look around the ship|~Hold Ship.LookAround ~and_move_the_mouse",
            "Zoom the camera|=Mouse wheel",
            "Boost|Ship.Boost",
            "Brake|Ship.Brake",
            "Flight assist on / off|Ship.FlightAssist",
            "Camera mode|Ship.CameraMode",
            "Reset the camera view|Ship.ResetView" },
        new[] { "SHIP",
            "Tractor beam or tether: grip / let go|Ship.Tractor",
            "Pull in / push away|Ship.Reel",
            "Cargo, deliver, talk, dock|Ship.Interact",
            "Dock with a nearby ship|Ship.Dock",
            "Radiators on / off|Ship.Radiators",
            "Heat view|Ship.HeatOverlay",
            "Cargo doors|Ship.CargoDoors",
            "Clamps|Ship.Clamp",
            "Hyperdrive|Ship.Hyperdrive",
            "Tools 1 to 6|Ship.Tool1 ~to Ship.Tool6",
            "Use the tool|Ship.Fire" },
        new[] { "WINDOWS",
            "Build mode|Ship.BuildMode",
            "Operations window|Hud.Crafting ~or_tap Hud.Arrange",
            "Close a window|Hud.CloseWindow",
            "Fleet window|Hud.Fleet",
            "Hold drawer|Hud.Hold",
            "Region map|Hud.Map",
            "Settings and keys (this menu)|=Esc",
            "Changelog and messages|=F1",
            "Quicksave|=F5",
            "Arrange the HUD panels|~Hold Hud.Arrange ~then_drag_/_scroll_to_scale" },
        new[] { "BUILD MODE",
            "Tier|Build.TierPrev Build.TierNext",
            "Place|Build.Place",
            "Remove (hold: selection, or part and attached)|Build.Remove",
            "Turn|Build.Rotate",
            "Tip over|Build.Tip",
            "Nudge a part|Build.NudgeLeft Build.NudgeRight Build.NudgeForward Build.NudgeBack Build.NudgeUp Build.NudgeDown",
            "Grow the selection|Build.SelectModifier ~+_click",
            "Copy / paste|Build.Copy ~/ Build.Paste",
            "Undo / redo|Build.Undo ~/ Build.Redo",
            "Mirror|Build.Mirror",
            "Confirm a move|Build.Confirm",
            "Creative mode|Build.Creative",
            "New game (press twice)|Build.Reset",
            "Leave build mode|Build.Exit" },
        new[] { "REGION MAP",
            "Fly|Map.Fly",
            "Up / down|Map.Depth",
            "Fly fast|Map.Fast",
            "Turn the map|~Hold Map.OrbitRight ~and_move_the_mouse",
            "Select|Map.Select",
            "Centre / home|Map.Centre ~/ Map.Home",
            "Align|Map.Align",
            "Close|Map.Close" },
    };

    // Actions that need no line of their own: pointers, scrolls, the pieces named above, and Build's part and page keys, which do nothing now.
    static readonly HashSet<string> KeysCovered = new HashSet<string>
    {
        "Hud.Point", "Hud.Drag", "Hud.Scale", "Map.Point", "Map.Look", "Map.Zoom", "Map.RollKey", "Map.OrbitMiddle", "Build.Point",
        "Ship.Look", "Ship.Zoom", "Build.Select1", "Build.Select10", "Build.PalettePrev", "Build.PaletteNext", "Build.Select2", "Build.Select3", "Build.Select4", "Build.Select5", "Build.Select6", "Build.Select7", "Build.Select8", "Build.Select9",
        "Ship.Tool2", "Ship.Tool3", "Ship.Tool4", "Ship.Tool5",
    };

    void BuildKeys(RectTransform list, List<Action> r)
    {
        var used = new HashSet<string>();
        var lines = new List<(TMP_Text text, string spec)>();
        foreach (string[] group in KeyGroups)
        {
            Header(list, group[0]);
            for (int i = 1; i < group.Length; i++)
            {
                int bar = group[i].IndexOf('|');
                string label = group[i].Substring(0, bar), spec = group[i].Substring(bar + 1);
                foreach (string tok in spec.Split(' '))
                    if (tok.Length > 0 && tok[0] != '~' && tok[0] != '=' && tok.IndexOf('.') > 0) used.Add(tok);
                lines.Add((KeyLine(list, label), spec));
            }
        }
        // Anything in the asset that no line names (a key added later): listed so the page is never behind.
        InputActionAsset asset = GameSettings.Controls;
        bool header = false;
        if (asset != null)
        {
            foreach (string mapName in new[] { "Ship", "Hud", "Build", "Map" })
            {
                InputActionMap map = asset.FindActionMap(mapName, false);
                if (map == null) continue;
                foreach (InputAction a in map.actions)
                {
                    string id = mapName + "." + a.name;
                    if (a.type != InputActionType.Button || used.Contains(id) || KeysCovered.Contains(id)) continue;
                    if (!header) { Header(list, "OTHER"); header = true; }
                    lines.Add((KeyLine(list, mapName + ": " + SettingsMath.Humanise(a.name)), id));
                }
            }
        }
        Ui.Note(list, "Change keys on the Controls page.");
        r.Add(() => { foreach (var (text, spec) in lines) text.text = KeysText(spec); });
    }

    static TMP_Text KeyLine(RectTransform list, string label)
    {
        RectTransform row = Ui.Row(list, 44f, RowFill, RowEdge);
        TMP_Text name = Ui.Label(row, label, 18f, Ui.Text, UiWeight.SemiBold);
        name.rectTransform.Anchors(new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(18f, 0f), Vector2.zero);
        TMP_Text keys = Ui.Label(row, "", 18f, Ui.Accent, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        keys.rectTransform.Anchors(new Vector2(0.5f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-18f, 0f));
        return keys;
    }

    static string KeysText(string spec)
    {
        if (spec.Length > 0 && spec[0] == '=') return spec.Substring(1);
        var sb = new StringBuilder();
        foreach (string tok in spec.Split(' '))
        {
            if (tok.Length == 0) continue;
            string piece = tok[0] == '~' ? tok.Substring(1).Replace('_', ' ') : tok.IndexOf('.') > 0 && char.IsUpper(tok[0]) ? ActionKeys(tok) : tok;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(piece);
        }
        return sb.ToString();
    }

    /// <summary>The current keys of "Map.Action": a composite's parts (W A S D, Ctrl + C), alternatives apart by " or ".</summary>
    static string ActionKeys(string id)
    {
        int dot = id.IndexOf('.');
        InputAction a = GameSettings.Controls != null ? GameSettings.Controls.FindActionMap(id.Substring(0, dot), false)?.FindAction(id.Substring(dot + 1), false) : null;
        if (a == null) return "-";
        var alts = new List<string>();
        for (int i = 0; i < a.bindings.Count; i++)
        {
            InputBinding b = a.bindings[i];
            if (b.isPartOfComposite) continue;
            if (!b.isComposite) { alts.Add(KeyBindings.Readable(b.effectivePath)); continue; }
            var parts = new Dictionary<string, string>();
            for (int j = i + 1; j < a.bindings.Count && a.bindings[j].isPartOfComposite; j++)
                parts[a.bindings[j].name] = KeyBindings.Readable(a.bindings[j].effectivePath);
            string P(string n) => parts.TryGetValue(n, out string v) ? v : "-";
            if (parts.ContainsKey("up")) alts.Add(P("up") + " " + P("left") + " " + P("down") + " " + P("right"));
            else if (parts.ContainsKey("positive")) alts.Add(P("positive") + " / " + P("negative"));
            else if (parts.ContainsKey("modifier")) alts.Add(P("modifier") + " + " + P("binding"));
            else alts.Add(string.Join(" ", parts.Values));
        }
        return alts.Count == 0 ? "-" : string.Join("  or  ", alts);
    }

    // ------------------------------------------------------------------ the corner reminder

    const float HintShow = 12f, HintFade = 8f; // seconds of play: full, then fading out
    TMP_Text hint;
    GameObject hintRoot;

    void BuildHint()
    {
        hintRoot = new GameObject("Settings Hint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hintRoot.transform.SetParent(transform, false);
        var c = hintRoot.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 5;
        var scaler = hintRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        hint = Ui.Label(hintRoot.transform, "Esc   settings and keys", 18f, new Color(0.6f, 0.7f, 0.78f, 0.6f), UiWeight.Medium, TextAlignmentOptions.BottomRight);
        hint.raycastTarget = false;
        RectTransform hr = hint.rectTransform;
        hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(1f, 0f);
        hr.anchoredPosition = new Vector2(-24f, 16f);
        hr.sizeDelta = new Vector2(420f, 30f);
    }

    void UpdateHint()
    {
        if (hintRoot == null) return;
        // Time.unscaledTime counts from the start of the game; the reminder is for the first seconds only, and never over the menu itself.
        float t = Time.unscaledTime;
        bool show = !open && t < HintShow + HintFade;
        if (hintRoot.activeSelf != show) hintRoot.SetActive(show);
        if (!show) return;
        // Not under the HUD bar when that is at the bottom.
        float y = HudStrip.AtBottom ? 16f + HudStrip.BarHeight + 6f : 16f;
        if (!Mathf.Approximately(hint.rectTransform.anchoredPosition.y, y)) hint.rectTransform.anchoredPosition = new Vector2(-24f, y);
        Color col = hint.color;
        col.a = 0.6f * Mathf.Clamp01((HintShow + HintFade - t) / HintFade);
        hint.color = col;
    }
}
