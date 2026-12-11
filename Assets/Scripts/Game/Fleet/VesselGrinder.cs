using UnityEngine;

/// <summary>
/// The sound of a fleet vessel's grinder (the player's ship has ShipAudio for that): a quiet motor loop heard where the vessel is, while the grinder
/// really harvests (Grinder.Working), fading in and out. The grinder itself, its power, heat and hold are the same as on the player's ship (ShipPower,
/// ShipAssembly and FleetVessel give it the vessel's own hold as its sink). Put it on the vessel next to its Grinder.
/// </summary>
[RequireComponent(typeof(Grinder))]
public class VesselGrinder : MonoBehaviour
{
    [Tooltip("Looped while the grinder harvests. Empty: silent.")]
    [SerializeField] AudioClip loop;
    [SerializeField, Range(0f, 1f)] float volume = 0.25f;
    [Tooltip("How far the grinder can be heard, in metres.")]
    [SerializeField, Min(5f)] float hearingRange = 80f;

    Grinder grinder;
    AudioSource source;
    float level;

    void Awake()
    {
        grinder = GetComponent<Grinder>();
        var go = new GameObject("Grinder loop");
        go.transform.SetParent(transform, false);
        source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.volume = 0f;
        source.spatialBlend = 1f;
        source.maxDistance = hearingRange;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.clip = loop;
    }

    void Update()
    {
        bool on = grinder != null && grinder.enabled && grinder.Working;
        level = Mathf.MoveTowards(level, on ? 1f : 0f, Time.deltaTime * 4f);
        if (loop == null) return;
        if (level > 0.001f && !source.isPlaying) source.Play();
        else if (level <= 0.001f && source.isPlaying) source.Stop();
        source.volume = level * volume;
    }
}
