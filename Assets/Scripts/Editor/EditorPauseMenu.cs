using UnityEditor;
using UnityEngine;

/// <summary>Menu toggle for <see cref="EditorPause"/>.</summary>
public static class EditorPauseMenu
{
    const string Path = "Stardust/Pause Editor Generation";

    [MenuItem(Path)]
    static void Toggle()
    {
        EditorPause.Enabled = !EditorPause.Enabled;
        Debug.Log(EditorPause.Enabled ? "[Stardust] Editor generation paused." : "[Stardust] Editor generation resumed.");
        if (EditorPause.Enabled) return;
        foreach (AsteroidPoly poly in Object.FindObjectsByType<AsteroidPoly>()) poly.ApplyNow(); // catch the editor view up
    }

    [MenuItem(Path, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(Path, EditorPause.Enabled);
        return true;
    }
}
