using UnityEngine;

/// <summary>
/// The Charge launcher's world-space effects: shared particle systems for the dust, flashes and sparks of a blast (made the first time they are
/// used), a shockwave shell that swells and fades, and positional sounds. No textures: the puffs and flashes are the built-in sphere drawn with
/// an unlit material, the sparks are stretched quads, and the beeps are synthesised.
///
/// Floating origin (CLAUDE.md, rule 5): the particle systems simulate in world space, and WorldOrigin shifts the particles of world-space
/// systems itself; the shockwave and sound objects are root objects, which a shift moves. Nothing here keeps a position between frames.
/// </summary>
public static class ChargeFx
{
    /// <summary>An alpha-blended unlit particle material (dust). Its colour is the particle's.</summary>
    public static Material SoftMaterial;
    /// <summary>An additive unlit particle material (flashes, sparks, the shockwave).</summary>
    public static Material AdditiveMaterial;
    /// <summary>The sphere the puffs, flashes and shockwave are drawn as.</summary>
    public static Mesh SphereMesh;

    static ParticleSystem soft, glow, sparks;
    static AudioClip beep;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        SoftMaterial = AdditiveMaterial = null;
        SphereMesh = null;
        soft = glow = sparks = null;
        beep = null;
    }

    /// <summary>True when the materials are set, so effects can be drawn.</summary>
    public static bool Ready => SoftMaterial != null && AdditiveMaterial != null && SphereMesh != null;

    /// <summary>A puff of dust: it starts at Size metres across, swells as it fades out over Seconds, and drifts at Velocity.</summary>
    public static void Puff(Vector3 position, Vector3 velocity, float size, float seconds, Color colour)
    {
        if (!Ready) return;
        Emit(Get(ref soft, "Charge dust", SoftMaterial, 900, false, true), position, velocity, size, seconds, colour);
    }

    /// <summary>A hot flash: a bright sphere that shrinks and fades over Seconds.</summary>
    public static void Flash(Vector3 position, float size, float seconds, Color colour)
    {
        if (!Ready) return;
        Emit(Get(ref glow, "Charge flash", AdditiveMaterial, 64, false, false), position, Vector3.zero, size, seconds, colour);
    }

    /// <summary>Sparks thrown out along Direction (in a cone) at about Speed m/s, each a short bright streak.</summary>
    public static void Sparks(Vector3 position, Vector3 direction, float speed, int count, Color colour, float cone = 0.85f)
    {
        if (!Ready || count <= 0) return;
        ParticleSystem ps = Get(ref sparks, "Charge sparks", AdditiveMaterial, 1200, true, false);
        Quaternion aim = Quaternion.FromToRotation(Vector3.forward, direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.up);
        for (int i = 0; i < count; i++)
        {
            Vector2 around = Random.insideUnitCircle * cone;
            Vector3 d = aim * new Vector3(around.x, around.y, 1f).normalized;
            Emit(ps, position, d * (speed * Random.Range(0.4f, 1.2f)), Random.Range(0.06f, 0.14f), Random.Range(0.4f, 1.1f), colour);
        }
    }

    /// <summary>A shockwave: a see-through shell that swells to EndRadius metres over Seconds while it fades. Removes itself.</summary>
    public static void Shockwave(Vector3 position, float endRadius, float seconds, Color colour)
    {
        if (!Ready) return;
        var go = new GameObject("Charge shockwave");
        go.transform.position = position;
        var filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = SphereMesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = AdditiveMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        go.AddComponent<ChargeShockwave>().Begin(renderer, endRadius, seconds, colour);
    }

    /// <summary>Plays a clip at a place in the world: heard up to MaxDistance away, fading with distance. A temporary object that removes itself.</summary>
    public static void PlayAt(AudioClip clip, Vector3 point, float volume, float pitch = 1f, float minDistance = 40f, float maxDistance = 600f)
    {
        if (clip == null || volume <= 0f) return;
        var go = new GameObject("Charge sound");
        go.transform.position = point;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = pitch;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
        source.Play();
        Object.Destroy(go, SoundClips.Length(clip, SoundClips.OneShotFallback) / Mathf.Max(0.1f, pitch) + 0.2f);
    }

    /// <summary>
    /// The beep of a charge's fuse: a short pure tone with a soft attack and a quick decay, made once. Pitch it up as the fuse runs down.
    /// </summary>
    public static AudioClip Beep()
    {
        if (beep != null) return beep;
        const int rate = 44100;
        const float seconds = 0.09f, frequency = 1500f;
        int count = Mathf.RoundToInt(rate * seconds);
        var samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate, u = i / (float)count;
            float envelope = Mathf.Min(1f, u * 24f) * Mathf.Pow(1f - u, 1.6f);
            samples[i] = 0.6f * envelope * (Mathf.Sin(2f * Mathf.PI * frequency * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * frequency * 2f * t));
        }
        beep = AudioClip.Create("Charge beep", count, 1, rate, false);
        beep.SetData(samples, 0);
        return beep;
    }

    static void Emit(ParticleSystem ps, Vector3 position, Vector3 velocity, float size, float seconds, Color colour)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startSize = Mathf.Max(0.01f, size),
            startLifetime = Mathf.Max(0.05f, seconds),
            startColor = colour,
            applyShapeToPosition = false,
        };
        ps.Emit(p, 1);
    }

    static ParticleSystem Get(ref ParticleSystem slot, string name, Material material, int max, bool streaks, bool swells)
    {
        if (slot != null) return slot;
        var go = new GameObject(name);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // WorldOrigin shifts these particles itself
        main.maxParticles = max;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        // Dust slows as it goes; everything fades out over its life; the puffs swell, the flashes shrink.
        ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
        limit.enabled = swells;
        limit.dampen = 0.06f;
        limit.limit = 0.01f;
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(streaks ? 1f : 0.6f, 0.3f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, swells
            ? new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.2f))
            : new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, streaks ? 0.2f : 0.1f)));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (streaks)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2f;
            renderer.velocityScale = 0.04f;
        }
        else
        {
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = SphereMesh;
        }
        ps.Play();
        slot = ps;
        return ps;
    }
}

/// <summary>The shell of a blast's shockwave: swells, fades, and removes itself (see ChargeFx.Shockwave).</summary>
public class ChargeShockwave : MonoBehaviour
{
    Renderer shell;
    float endRadius, seconds, age;
    Color colour;
    MaterialPropertyBlock block;

    public void Begin(Renderer renderer, float end, float duration, Color tint)
    {
        shell = renderer;
        endRadius = end;
        seconds = Mathf.Max(0.05f, duration);
        colour = tint;
        block = new MaterialPropertyBlock();
        Apply(0f);
    }

    void Update()
    {
        age += Time.deltaTime;
        float u = age / seconds;
        if (u >= 1f) { Destroy(gameObject); return; }
        Apply(u);
    }

    void Apply(float u)
    {
        float eased = 1f - (1f - u) * (1f - u) * (1f - u); // fast at first, slowing as it spreads
        transform.localScale = Vector3.one * (2f * Mathf.Max(0.05f, endRadius * eased));
        Color c = colour;
        c.a = colour.a * (1f - u) * (1f - u);
        block.SetColor("_BaseColor", c);
        block.SetColor("_Color", c);
        shell.SetPropertyBlock(block);
    }
}
