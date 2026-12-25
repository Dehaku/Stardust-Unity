using UnityEngine;

/// <summary>
/// The sounds of a ship's machinery at work, on every ship, each loop at the part that makes it: the Ooze beam melting, the tractor beam, Scoops taking in gas,
/// crafting machines, the Fusion and Fission converters (louder and higher the more power they get); and two one-shots, a grinder jamming and a part
/// finished by a Factory. A loop's source is made when it is first needed. Added by ShipAudio.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShipWorkSounds : MonoBehaviour
{
    enum Loop { Ooze, Beam, Scoop, Machines, Fusion, Fission }
    static readonly string[] clips = { GameSounds.OozeBeam, GameSounds.TractorBeam, GameSounds.Scoop, GameSounds.MachineLoop, GameSounds.FusionConverter, GameSounds.FissionConverter };
    static readonly string[] names = { "Ooze beam", "Tractor beam", "Scoops", "Machines", "Fusion converter", "Fission converter" };

    const float LookEvery = 0.2f, Follow = 6f, JamGap = 4f;

    readonly AudioSource[] sources = new AudioSource[6];
    readonly float[] want = new float[6], level = new float[6];
    readonly Vector3[] at = new Vector3[6];
    Ship ship;
    ShipCrafting crafting;
    ShipConverters converters;
    ShipScoops scoops;
    OozeBeam ooze;
    float nextLook, jammedAt = -100f;
    bool jammed;

    void Start()
    {
        ship = GetComponent<Ship>();
        nextLook = Time.time + Random.value * LookEvery; // ships look on different frames
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipWorkSounds.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (ship == null) return;
        float now = Time.time;
        if (now >= nextLook || nextLook > now + 1f) { nextLook = now + LookEvery; Look(now); }
        float t = 1f - Mathf.Exp(-Follow * Time.deltaTime);
        for (int i = 0; i < sources.Length; i++)
        {
            level[i] = Mathf.Lerp(level[i], want[i], t);
            if (level[i] < 0.005f) { if (sources[i] != null && sources[i].isPlaying) sources[i].Pause(); continue; }
            AudioClip clip = GameSounds.Clip(clips[i]);
            if (clip == null) continue;
            AudioSource s = sources[i];
            if (s == null) s = sources[i] = Make(i, clip);
            s.transform.localPosition = at[i];
            bool converter = i >= (int)Loop.Fusion;
            s.volume = (converter ? level[i] : level[i] * Mathf.Lerp(0.4f, 1f, level[i])) * SoundLevels.Of(clip);
            s.pitch = converter ? Mathf.Lerp(0.85f, 1.12f, level[i]) : Mathf.Lerp(0.9f, 1.12f, level[i]);
            if (!s.isPlaying) s.Play();
        }
    }

    AudioSource Make(int i, AudioClip clip)
    {
        var go = new GameObject(names[i] + " sound");
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = true;
        s.clip = clip;
        ShipSound.Make3D(s);
        return s;
    }

    /// <summary>What is running now, and how hard.</summary>
    void Look(float now)
    {
        if (ooze == null) TryGetComponent(out ooze);
        if (scoops == null) TryGetComponent(out scoops);
        if (crafting == null) TryGetComponent(out crafting);
        if (converters == null) TryGetComponent(out converters);

        want[(int)Loop.Ooze] = ooze != null && ooze.isActiveAndEnabled && ooze.MeltingAt(out at[(int)Loop.Ooze]) ? 1f : 0f;

        TractorGrip beam = ship.Beam;
        want[(int)Loop.Beam] = beam != null && beam.Holding && beam.Powered ? 0.35f + 0.65f * beam.Effort : 0f;

        // A trickle of gas far from any star or giant is silent.
        float gas = scoops != null && scoops.isActiveAndEnabled && scoops.TotalRate > 0f ? scoops.RatePerScoop : 0f;
        want[(int)Loop.Scoop] = gas > 0.01f ? Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(Mathf.Clamp01(gas / 0.5f))) : 0f;

        int working = 0;
        if (crafting != null)
        {
            var machines = crafting.Bay.Machines;
            for (int i = 0; i < machines.Count; i++)
            {
                if (machines[i].Status != MachineStatus.Working) continue;
                if (working++ == 0) at[(int)Loop.Machines] = machines[i].Part.Center.ToVector3();
            }
        }
        want[(int)Loop.Machines] = working == 0 ? 0f : Mathf.Min(1f, 0.6f + 0.1f * working);

        want[(int)Loop.Fusion] = want[(int)Loop.Fission] = 0f;
        if (converters != null)
        {
            Converter(PartKind.FusionConverter, (int)Loop.Fusion);
            Converter(PartKind.FissionConverter, (int)Loop.Fission);
        }

        Grinder grinder = ship.Grinder;
        bool jam = grinder != null && grinder.isActiveAndEnabled && grinder.ContactState == GrindState.Jammed;
        if (jam && !jammed && now - jammedAt > JamGap) { jammedAt = now; GameSounds.At(GameSounds.GrinderJam, grinder.transform.position); }
        jammed = jam;
    }

    void Converter(PartKind kind, int loop)
    {
        float share = converters.HardestRun(kind, out Vector3 centre);
        if (share <= 0f) return;
        want[loop] = Mathf.Lerp(0.2f, 1f, Mathf.Pow(share, 0.4f));
        at[loop] = centre;
    }
}
