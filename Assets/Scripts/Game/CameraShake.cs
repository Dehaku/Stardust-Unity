using UnityEngine;

/// <summary>
/// Camera shake for impacts, shots and blasts. Call CameraShake.Kick(strength, seconds) from anywhere: strength is the largest offset in metres
/// (0.05 is a light thump, 0.3 a big blast nearby). Kicks add up and fade out over their seconds.
///
/// It sits on the main camera (added on first use) and runs after every camera script: it offsets the camera after they have placed it, and
/// takes the offset back off at the start of the next frame, so camera smoothing never sees it and it never builds up. The offset is relative,
/// so a floating origin shift doesn't disturb it.
/// </summary>
[DefaultExecutionOrder(9000)]
public class CameraShake : MonoBehaviour
{
    /// <summary>The largest total offset, however many kicks overlap, in metres.</summary>
    const float MaxStrength = 0.6f;
    /// <summary>How fast the shake wobbles, in cycles per second.</summary>
    const float Frequency = 22f;

    static CameraShake instance;
    float strength, fade;
    Vector3 applied;
    float seed;

    /// <summary>Shakes the main camera by up to Strength metres, fading out over Seconds.</summary>
    public static void Kick(float strength, float seconds)
    {
        strength *= Juice.Shake; // Settings > Graphics > Camera shake
        if (strength <= 0f) return;
        if (instance == null)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            if (!cam.TryGetComponent(out instance)) instance = cam.gameObject.AddComponent<CameraShake>();
        }
        instance.strength = Mathf.Min(MaxStrength, instance.strength + strength);
        instance.fade = Mathf.Max(instance.fade, strength / Mathf.Max(0.05f, seconds));
    }

    /// <summary>How hard it shakes now, in metres (JuiceCamera turns the view with it).</summary>
    public static float Strength => instance != null ? instance.strength : 0f;

    /// <summary>A kick that falls off with distance: full within Near metres, nothing beyond Far.</summary>
    public static void KickFrom(Vector3 worldPoint, float strength, float seconds, float near = 5f, float far = 60f)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        float d = Vector3.Distance(cam.transform.position, worldPoint);
        Kick(strength * (1f - Mathf.InverseLerp(near, far, d)), seconds);
    }

    void Awake()
    {
        instance = this;
        seed = Random.value * 100f;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // Early in the frame (Update runs before the camera scripts' LateUpdate): take last frame's offset back off.
    void Update()
    {
        transform.position -= applied;
        applied = Vector3.zero;
    }

    void LateUpdate()
    {
        if (strength <= 0f) return;
        strength = Mathf.Max(0f, strength - fade * Time.deltaTime);
        float t = Time.time * Frequency;
        var wobble = new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 7f, t) - 0.5f, Mathf.PerlinNoise(seed + 13f, t) - 0.5f);
        applied = wobble * (2f * strength);
        transform.position += applied;
    }
}
