using UnityEngine;

/// <summary>
/// The Mass cannon's world-space effects: puffs of smoke and dust, hot flashes and streaks of sparks. Three shared particle systems (made the
/// first time they are used) that every shot and hit emits into, so a busy cannon costs no objects. They need no texture: the puffs and flashes
/// are the built-in sphere mesh drawn with an unlit material, the sparks are stretched quads. The materials and mesh are set by MassCannon.
///
/// The systems simulate in world space; WorldOrigin shifts the particles of world-space systems itself (CLAUDE.md, rule 5), so a shift
/// moves the smoke with everything else. Nothing here keeps a position between frames.
/// </summary>
public static class CannonEffects
{
    /// <summary>An alpha-blended unlit particle material (smoke and dust). Its colour is the particle's.</summary>
    public static Material SoftMaterial;
    /// <summary>An additive unlit particle material (flashes and sparks).</summary>
    public static Material AdditiveMaterial;
    /// <summary>The sphere the puffs and flashes are drawn as.</summary>
    public static Mesh SphereMesh;

    static ParticleSystem soft, glow, sparks;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        SoftMaterial = AdditiveMaterial = null;
        SphereMesh = null;
        soft = glow = sparks = null;
    }

    /// <summary>True when the materials are set, so effects can be drawn.</summary>
    public static bool Ready => SoftMaterial != null && AdditiveMaterial != null && SphereMesh != null;

    /// <summary>A puff of smoke or dust: it starts at Size metres across, swells as it fades out over Seconds, and drifts at Velocity.</summary>
    public static void Puff(Vector3 position, Vector3 velocity, float size, float seconds, Color colour)
    {
        if (!Ready) return;
        Emit(Get(ref soft, "Cannon smoke", SoftMaterial, 400, false, true), position, velocity, size, seconds, colour);
    }

    /// <summary>A hot flash: a bright sphere that shrinks and fades over Seconds.</summary>
    public static void Flash(Vector3 position, float size, float seconds, Color colour)
    {
        if (!Ready) return;
        Emit(Get(ref glow, "Cannon flash", AdditiveMaterial, 64, false, false), position, Vector3.zero, size, seconds, colour);
    }

    /// <summary>Sparks thrown out along Direction (in a cone of about 40 degrees) at about Speed m/s, each a short bright streak.</summary>
    public static void Sparks(Vector3 position, Vector3 direction, float speed, int count, Color colour)
    {
        if (!Ready || count <= 0) return;
        ParticleSystem ps = Get(ref sparks, "Cannon sparks", AdditiveMaterial, 600, true, false);
        Quaternion aim = Quaternion.FromToRotation(Vector3.forward, direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.up);
        for (int i = 0; i < count; i++)
        {
            Vector2 around = Random.insideUnitCircle * 0.85f;
            Vector3 d = aim * new Vector3(around.x, around.y, 1f).normalized;
            Emit(ps, position, d * (speed * Random.Range(0.4f, 1.2f)), Random.Range(0.05f, 0.11f), Random.Range(0.25f, 0.6f), colour);
        }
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
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        // Fades out over its life; the puffs swell, the flashes shrink.
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(streaks ? 1f : 0.6f, 0.3f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, swells
            ? new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.8f))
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
