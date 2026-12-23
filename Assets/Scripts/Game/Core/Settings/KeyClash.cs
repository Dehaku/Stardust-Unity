using System;
using System.Collections.Generic;

/// <summary>One key as bound: its action map and action, the control path, and the path of a chord's modifier (null for a plain key).</summary>
public readonly struct KeyUse
{
    public readonly string Map, Action, Path, Modifier;

    public KeyUse(string map, string action, string path, string modifier = null)
    {
        Map = map; Action = action; Path = path; Modifier = modifier;
    }
}

/// <summary>
/// Which two keys get in each other's way, so the Keys page only warns about those (pure, tested in EditMode). They must be the same key and live at the same
/// time: the flight controls and the build controls never are, while the windows' keys (Hud) and a few of the ship's are live in both. Escape is never a clash
/// (every thing it closes takes it in turn).
/// </summary>
public static class KeyClash
{
    public const string ShipMap = "Ship", BuildMap = "Build";

    /// <summary>
    /// The Ship map's actions that do nothing while build mode is on (the flight, tether, tool and station keys are not read then; BuildMode only turns it on,
    /// and Build's Exit turns it off). The rest of the Ship map (the camera's look, zoom and reset, radiators, heat view, doors, clamps, docking) still works.
    /// </summary>
    static readonly HashSet<string> FlightOnly = new HashSet<string>
    {
        "Move", "Vertical", "Roll", "Turn", "Boost", "Brake", "FlightAssist", "Tractor", "Reel", "Interact", "BuildMode", "CameraMode", "Hyperdrive",
        "Tool1", "Tool2", "Tool3", "Tool4", "Tool5", "Tool6", "Fire",
    };

    static bool IsFlightOnly(in KeyUse k) => k.Map == ShipMap && FlightOnly.Contains(k.Action);

    public static bool Clash(in KeyUse a, in KeyUse b)
    {
        if (!Bound(a.Path) || !Bound(b.Path) || !SameControl(a.Path, b.Path)) return false;
        if ((a.Map == BuildMap && IsFlightOnly(b)) || (b.Map == BuildMap && IsFlightOnly(a))) return false;
        bool chordA = !string.IsNullOrEmpty(a.Modifier), chordB = !string.IsNullOrEmpty(b.Modifier);
        if (chordA && chordB) return SameControl(a.Modifier, b.Modifier);
        // A chord against a plain key: within build mode the plain key would act on the chord too. Against a key of another map they are told apart.
        if (chordA || chordB) return a.Map == BuildMap && b.Map == BuildMap;
        return true;
    }

    static bool Bound(string path) =>
        !string.IsNullOrEmpty(path) && path.IndexOf("anyKey", StringComparison.Ordinal) < 0 && !Is(path, "<Keyboard>/escape");

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The same control, "ctrl", "shift" and "alt" taking either side's key.</summary>
    static bool SameControl(string a, string b) => Is(a, b) || EitherSide(a, b) || EitherSide(b, a);

    static bool EitherSide(string either, string side) =>
        (Is(either, "<Keyboard>/ctrl") && (Is(side, "<Keyboard>/leftCtrl") || Is(side, "<Keyboard>/rightCtrl")))
        || (Is(either, "<Keyboard>/shift") && (Is(side, "<Keyboard>/leftShift") || Is(side, "<Keyboard>/rightShift")))
        || (Is(either, "<Keyboard>/alt") && (Is(side, "<Keyboard>/leftAlt") || Is(side, "<Keyboard>/rightAlt")));
}
