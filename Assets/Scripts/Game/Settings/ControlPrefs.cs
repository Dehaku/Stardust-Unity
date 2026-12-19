using UnityEngine;

/// <summary>
/// The mouse feel the settings menu sets (Controls page), read by the scripts that turn the mouse into motion: steering the ship (ShipFlight), the chase camera
/// (OrbitCamera) and the region map's orbit (MapScreen). Multipliers of each one's own feel (1 = as made), so the serialized tuning values stay where they are.
/// SettingsMenu's settings write them through GameSettings (KAMGAM saves them); until those load they hold the defaults.
/// </summary>
public static class ControlPrefs
{
    /// <summary>Mouse steering of the ship (hold the look button): 1 as made, 2 turns twice as fast.</summary>
    public static float Steer = 1f;
    /// <summary>The chase camera's look-around.</summary>
    public static float Orbit = 1f;
    /// <summary>The region map's orbit.</summary>
    public static float MapOrbit = 1f;
    /// <summary>Mouse up looks down (steering, the chase camera and the map).</summary>
    public static bool InvertY;

    /// <summary>+1, or -1 when the mouse's up and down are swapped: multiply the vertical mouse movement by it.</summary>
    public static float YSign => InvertY ? -1f : 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Steer = 1f; Orbit = 1f; MapOrbit = 1f; InvertY = false; }
}
