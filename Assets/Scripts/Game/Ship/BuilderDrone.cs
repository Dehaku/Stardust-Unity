using UnityEngine;

/// <summary>
/// The look of one Builder drone (a small primitive model made by Stardust/Build Game Scene): a body with a spinning rotor ring, an
/// emissive core and light, a thin beam and spark for when it works, and a small crate it carries a removed part home in. It has no
/// physics: BuilderDrones moves it. These fields are only what BuilderDrones needs to reach.
/// </summary>
public class BuilderDrone : MonoBehaviour
{
    [Tooltip("The ring that spins while the drone is out.")]
    [SerializeField] Transform rotor;
    [Tooltip("Drawn from the drone to the part it works on.")]
    [SerializeField] LineRenderer beam;
    [Tooltip("A glowing point where the beam meets the part.")]
    [SerializeField] Transform spark;
    [Tooltip("Hangs under the drone while it carries a removed part home.")]
    [SerializeField] Transform cargo;
    [SerializeField] Light glow;

    float glowIntensity;

    public Transform Rotor => rotor;
    public LineRenderer Beam => beam;
    public Transform Spark => spark;
    public Transform Cargo => cargo;

    void Awake() { if (glow != null) glowIntensity = glow.intensity; }

    /// <summary>Dims the glow when the drone is out of power.</summary>
    public void SetPowered(bool powered)
    {
        if (glow != null) glow.intensity = powered ? glowIntensity : glowIntensity * 0.15f;
    }
}
