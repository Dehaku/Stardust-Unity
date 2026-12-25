using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the hyperdrive looks and sounds like: the drive parts' glow building up while it spools and brightening with the speed, speed streaks
/// that rush past the ship along its line of travel, a widening of the camera's field of view, a faint rumble through the camera, and the
/// sounds (a rising loop that follows the field, a one-shot for spooling up, engaging and dropping out). Every clip is optional.
/// Put it on the ship, next to the Hyperdrive.
///
/// The streaks are a particle system under the ship that simulates in its own space (CLAUDE.md, rule 5): it is oriented along the direction
/// of travel and particles are born ahead and run back past the ship at a visual speed, so they ride along when the origin shifts. They are
/// emitted by code, a few hundred a second at full speed.
/// </summary>
[RequireComponent(typeof(Hyperdrive))]
public class HyperdriveFx : MonoBehaviour
{
    [Header("Streaks")]
    [Tooltip("An unlit additive material (the tether beam's) for the streaks.")]
    [SerializeField] Material streakMaterial;
    [SerializeField] Color streakColor = new Color(0.55f, 0.85f, 1f, 0.8f);
    [Tooltip("Streaks born per second at full speed.")]
    [SerializeField, Range(0f, 2000f)] float streakRate = 600f;
    [Tooltip("The speed streaks run back past the ship at, in m/s (a look: the ship's real speed is far higher).")]
    [SerializeField, Range(100f, 4000f)] float streakSpeed = 1800f;
    [Tooltip("Streaks are born within this distance of the line of travel, in metres: the nearest and the furthest.")]
    [SerializeField] Vector2 streakRadius = new Vector2(6f, 70f);
    [Tooltip("How far ahead of the ship streaks are born, in metres.")]
    [SerializeField, Range(50f, 1000f)] float streakAhead = 500f;
    [Tooltip("How long a streak is, in seconds of its own travel.")]
    [SerializeField, Range(0.02f, 0.2f)] float streakLength = 0.05f;

    [Header("Camera")]
    [Tooltip("Degrees the field of view widens by at the hyper speed of one block of drive.")]
    [SerializeField, Range(0f, 40f)] float fovKick = 16f;
    [Tooltip("How fast the field of view follows, per second.")]
    [SerializeField, Range(0.5f, 10f)] float fovSharpness = 3f;
    [Tooltip("The camera's shake while engaged, in metres at full speed.")]
    [SerializeField, Range(0f, 0.2f)] float rumble = 0.05f;

    [Header("Sounds")]
    [Tooltip("The loop that rises in pitch and volume with the field and the speed.")]
    [SerializeField] AudioClip fieldLoop;
    [Tooltip("The loop under it: a hum while the drive spools.")]
    [SerializeField] AudioClip humLoop;
    [SerializeField] AudioClip spoolClip;
    [SerializeField] AudioClip engageClip;
    [SerializeField] AudioClip dropClip;
    [Tooltip("The drive couldn't start, or it dropped out against its will (mass lock, no power, too hot).")]
    [SerializeField] AudioClip refuseClip;
    [SerializeField, Range(0f, 1f)] float volume = 0.6f;

    Hyperdrive drive;
    ShipAssembly assembly;
    Camera cam;
    ParticleSystem streaks;
    AudioSource loopSource, humSource, shotSource;
    float level, fovApplied, nextRumble;

    void Awake()
    {
        drive = GetComponent<Hyperdrive>();
        assembly = GetComponent<ShipAssembly>();
        loopSource = MakeSource("Hyper field loop", true);
        humSource = MakeSource("Hyper hum", true);
        shotSource = MakeSource("Hyper effects", false);
    }

    AudioSource MakeSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        ShipSound.Make3D(source);
        source.volume = 0f;
        return source;
    }

    void OnEnable()
    {
        drive.StateChanged += OnState;
        drive.Notice += OnNotice;
    }

    void OnDisable()
    {
        drive.StateChanged -= OnState;
        drive.Notice -= OnNotice;
        SetFov(0f);
        foreach (ShipPart p in assembly.Design.Parts) if (p.Kind == PartKind.Hyperdrive) assembly.ViewOf(p)?.SetFlame(0f);
    }

    void Start() => cam = Camera.main;

    void OnState(HyperState from, HyperState to)
    {
        if (to == HyperState.Spooling) Shot(spoolClip, 1f);
        else if (to == HyperState.Engaged && from == HyperState.Spooling) { Shot(engageClip, 1f); CameraShake.Kick(0.2f, 0.5f); Juice.Jump(GetComponent<Ship>(), false); }
        else if (to == HyperState.Dropping) { Shot(dropClip, 1f); if (from == HyperState.Engaged) { CameraShake.Kick(0.12f, 0.4f); Juice.Jump(GetComponent<Ship>(), true); } }
    }

    void OnNotice(string text) => Shot(refuseClip, 0.8f);

    void Shot(AudioClip clip, float scale)
    {
        if (clip != null) shotSource.PlayOneShot(clip, volume * scale);
    }

    void Update()
    {
        if (TryGetComponent<ShowShip>(out _)) { UpdateShow(); return; }
        float spool = drive.Spool;
        float speed = Mathf.Clamp01(drive.SpeedFraction);
        // The field's strength: building while it spools (to half), then following the speed.
        float target = drive.State == HyperState.Spooling ? spool * 0.5f : drive.State == HyperState.Off ? spool * 0.5f : 0.5f + 0.5f * speed;
        level = Mathf.MoveTowards(level, target, Time.deltaTime * 2.5f);
        if (drive.State == HyperState.Off && spool <= 0f && level <= 0.001f) level = 0f;
        float shown = level;

        Drive(loopSource, fieldLoop, shown, Mathf.Lerp(0.6f, 1.7f, shown), volume * 0.8f);
        Drive(humSource, humLoop, drive.State == HyperState.Off ? 0f : 0.5f + 0.5f * (1f - speed), Mathf.Lerp(0.8f, 1.4f, spool), volume * 0.5f);

        GlowParts(shown);
        if (rumble > 0f && speed > 0.05f && Time.time >= nextRumble)
        {
            nextRumble = Time.time + 0.2f;
            CameraShake.Kick(rumble * speed, 0.15f);
        }
    }

    bool showWasLit, showWasFull;

    /// <summary>A menu vignette's ship: the drive isn't running, the script only lights the parts' glow (ShowShip.Glow), and the sounds follow that glow.</summary>
    void UpdateShow()
    {
        float glow = 0f;
        if (assembly != null && assembly.Design != null)
        {
            IReadOnlyList<ShipPart> parts = assembly.Design.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].Kind != PartKind.Hyperdrive) continue;
                PartView view = assembly.ViewOf(parts[i]);
                if (view != null) glow = Mathf.Max(glow, view.FlameLevel);
            }
        }
        level = Mathf.MoveTowards(level, glow, Time.deltaTime * 2.5f);
        bool lit = glow > 0.05f, full = glow > 0.95f;
        if (lit && !showWasLit) Shot(spoolClip, 1f);
        if (full && !showWasFull) Shot(engageClip, 1f);
        showWasLit = lit; showWasFull = full;
        Drive(loopSource, fieldLoop, level, Mathf.Lerp(0.6f, 1.7f, level), volume * 0.8f);
        Drive(humSource, humLoop, level > 0.01f ? 0.5f + 0.5f * (1f - level) : 0f, Mathf.Lerp(0.8f, 1.4f, level), volume * 0.5f);
    }

    void LateUpdate()
    {
        if (TryGetComponent<ShowShip>(out _)) return;
        SetFov(fovKick * Mathf.Min(drive.SpeedFraction, 1.4f));
        EmitStreaks();
    }

    static void Drive(AudioSource source, AudioClip clip, float level, float pitch, float volume)
    {
        if (source == null) return;
        if (clip == null) { if (source.isPlaying) source.Stop(); return; }
        if (source.clip != clip) { source.Stop(); source.clip = clip; }
        source.volume = Mathf.Clamp01(level) * volume;
        source.pitch = pitch;
        if (level > 0.01f) { if (!source.isPlaying) source.Play(); }
        else if (source.isPlaying) source.Pause();
    }

    /// <summary>Lights each drive's field projector (its "flame": a glowing cone out of its front face) with the field's strength.</summary>
    void GlowParts(float strength)
    {
        if (assembly == null || assembly.Design == null) return;
        IReadOnlyList<ShipPart> parts = assembly.Design.Parts;
        for (int i = 0; i < parts.Count; i++) // an index loop: foreach boxed the list's enumerator every frame
        {
            ShipPart p = parts[i];
            if (p.Kind != PartKind.Hyperdrive) continue;
            PartView view = assembly.ViewOf(p);
            if (view != null) view.SetFlame(p.Built ? strength : 0f);
        }
    }

    /// <summary>Widens the camera's field of view by an extra amount of degrees over whatever else sets it.</summary>
    void SetFov(float extra)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        float baseFov = cam.fieldOfView - fovApplied;
        fovApplied = Mathf.Lerp(fovApplied, extra, 1f - Mathf.Exp(-fovSharpness * Time.deltaTime));
        if (Mathf.Abs(fovApplied) < 0.01f && extra == 0f) fovApplied = 0f;
        cam.fieldOfView = baseFov + fovApplied;
    }

    void EmitStreaks()
    {
        if (streakMaterial == null) return;
        float strength = Mathf.Clamp01(drive.Speed / HyperRules.TopSpeedPerBlock);
        if (streaks == null) streaks = MakeStreaks();
        if (strength < 0.02f) return;

        // The system sits on the ship and looks along the direction of travel; particles are born ahead and run back past it.
        Transform t = streaks.transform;
        t.SetPositionAndRotation(transform.position, Quaternion.LookRotation(drive.Direction, transform.up));
        int count = Mathf.RoundToInt(streakRate * strength * Time.deltaTime + Random.value);
        var emit = new ParticleSystem.EmitParams { startColor = streakColor };
        for (int i = 0; i < count; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * Mathf.Lerp(streakRadius.x, streakRadius.y, Mathf.Sqrt(Random.value));
            float run = streakSpeed * Random.Range(0.7f, 1.3f);
            emit.position = new Vector3(ring.x, ring.y, streakAhead * Random.Range(0.5f, 1f));
            emit.velocity = new Vector3(0f, 0f, -run);
            emit.startSize = Random.Range(0.08f, 0.2f) * Mathf.Lerp(1f, 2.5f, (ring.magnitude - streakRadius.x) / Mathf.Max(1f, streakRadius.y - streakRadius.x));
            emit.startLifetime = (streakAhead + 150f) / run;
            streaks.Emit(emit, 1);
        }
    }

    ParticleSystem MakeStreaks()
    {
        var go = new GameObject("Hyper streaks");
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 2000;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        main.scalingMode = ParticleSystemScalingMode.Local;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = streakMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1f;
        renderer.velocityScale = streakLength;
        renderer.maxParticleSize = 0.5f;
        ps.Play();
        return ps;
    }
}
