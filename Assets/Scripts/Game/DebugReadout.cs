using UnityEngine;

/// <summary>
/// Whether the F3 debug readout is up. The debug overlays (the readout itself, the IMGUI help and status lines of the scene tools, the memory
/// report of the web build) draw or run only while it is. It is on when the game starts (so the start-up stats are caught); AsteroidStreamer
/// toggles it on F3.
/// </summary>
public static class DebugReadout
{
    static bool visible = true;

    /// <summary>The F3 readout is showing.</summary>
    public static bool Visible
    {
        get => visible;
        set
        {
            if (visible == value) return;
            visible = value;
            if (value) ShownAt = Time.unscaledTime;
        }
    }

    /// <summary>The unscaled time F3 last came up: a reader that wants a report at once compares it with what it last saw.</summary>
    public static float ShownAt { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { visible = true; ShownAt = 0f; }
}
