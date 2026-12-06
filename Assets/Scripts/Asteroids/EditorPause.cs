#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Editor-wide switch that stops edit-mode voxel generation, so scenes aren't marked modified behind a script's back. Toggled from Stardust/Pause Editor Generation.</summary>
public static class EditorPause
{
    const string Key = "Stardust.PauseEditorGeneration";
    static int cached = -1; // -1: not read yet

    /// <summary>The saved switch (on by default); survives script reloads and editor restarts.</summary>
    public static bool Enabled
    {
        get
        {
            if (cached < 0) cached = EditorPrefs.GetBool(Key, true) ? 1 : 0;
            return cached == 1;
        }
        set
        {
            cached = value ? 1 : 0;
            EditorPrefs.SetBool(Key, value);
        }
    }

    /// <summary>True while edit-mode generation, upkeep and auto-saves should do nothing. Never true in Play.</summary>
    public static bool Paused => Enabled && !Application.isPlaying;
}
#endif
