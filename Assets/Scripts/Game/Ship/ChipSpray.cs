using UnityEngine;

/// <summary>
/// Chips: small loose pieces of a body knocked off by the Mass cannon and the Charge launcher. Each chip carries Mass and the makeup of the body
/// it came from, drifts under physics, can be towed with the tractor beam, and is collected into the cargo when it touches the Grinder.
///
/// Contract shared by the mining tools: the CANNON work implements it; the CHARGE work calls Burst for the debris of a blast.
/// </summary>
public static class ChipSpray
{
    /// <summary>
    /// Throws off chips adding up to TotalMass from Source (the body their matter comes from), out of the surface at WorldPoint along
    /// WorldNormal, spreading in a cone, at about Speed m/s (plus Source's own velocity at that point). Source may be null (then the chips are
    /// plain regolith). Returns how many chips it made.
    /// </summary>
    public static int Burst(AsteroidBody source, Vector3 worldPoint, Vector3 worldNormal, float totalMass, float speed)
    {
        // CANNON implements this.
        return 0;
    }
}
