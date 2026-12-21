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

    AudioSource workSound;
    float pitchJitter;

    /// <summary>A soft techy whir and chirp loop, 3D on the drone, while it works on a part. Fairly quiet (0.14), so many drones don't drown the rest.</summary>
    public void SetWorking(bool working)
    {
        if (workSound == null)
        {
            if (!working) return;
            workSound = ShipSound.Make3D(gameObject.AddComponent<AudioSource>());
            workSound.playOnAwake = false;
            workSound.loop = true;
            workSound.clip = ProceduralSounds.DroneLoop;
            workSound.volume = 0.14f;
            pitchJitter = Random.Range(0.9f, 1.15f); // so drones working together don't beat in phase
            workSound.pitch = pitchJitter;
            float length = SoundClips.Length(workSound.clip, 0f); // 0 until the web build has decoded it (asking warns)
            if (length > 0.2f) workSound.time = Random.value * (length - 0.1f);
        }
        if (working) { if (!workSound.isPlaying) workSound.Play(); }
        else if (workSound.isPlaying) workSound.Stop();
    }

    void Awake() { if (glow != null) glowIntensity = glow.intensity; }

    /// <summary>Dims the glow when the drone is out of power.</summary>
    public void SetPowered(bool powered)
    {
        if (glow != null) glow.intensity = powered ? glowIntensity : glowIntensity * 0.15f;
    }
}
