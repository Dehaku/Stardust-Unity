using UnityEngine;

/// <summary>
/// The smoke and dust that comes off rock while a tool works it: the drill, the laser cutter (at the beam's end, and out of the whole cut when a body
/// parts), the grinder and the Celestial Engine's ground grinder. The Mass cannon, the charges and the Ooze beam make their own (CannonEffects, ChargeFx).
/// One shared particle system, in the rock's own dulled colour: soft cloudy puffs that face the camera, turning as they thin out (the texture is made here).
///
/// Floating origin: the system simulates in world space, and WorldOrigin shifts the particles of world-space systems itself. Nothing here keeps a position.
/// </summary>
public static class DigSmoke
{
    const int Most = 700;
    /// <summary>Further from the camera than this times its size, a puff is too small to be worth drawing.</summary>
    const float SeenFor = 500f;
    static readonly Color Grey = new Color(0.6f, 0.58f, 0.55f);

    static ParticleSystem smoke;
    static Material material;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { smoke = null; material = null; }

    /// <summary>Puffs in the air now (for tests).</summary>
    public static int Count => smoke != null ? smoke.particleCount : 0;

    /// <summary>The dust of a matter: its own colour, dulled.</summary>
    public static Color Of(Matter matter)
    {
        Color rock = AsteroidOres.UiColor(matter);
        return Color.Lerp(new Color(rock.r, rock.g, rock.b), Grey, 0.6f);
    }

    /// <summary>The dust of the rock around a point of a body (it reads voxels: ask now and then, not every frame).</summary>
    public static Color Of(AsteroidBody body, Vector3 worldPoint) => body == null ? Grey : Of(CannonSampling.Makeup(body, worldPoint, 0.5f).Dominant);

    /// <summary>How fast a body is moving at a point: its smoke starts out with it.</summary>
    public static Vector3 DriftOf(Component body, Vector3 worldPoint)
    {
        Rigidbody rb = body != null ? body.GetComponentInParent<Rigidbody>() : null;
        return rb != null ? rb.GetPointVelocity(worldPoint) : Vector3.zero;
    }

    /// <summary>How many puffs are due this frame at Rate a second; Owed carries the rest over.</summary>
    public static int Due(ref float owed, float rate, float seconds)
    {
        owed = Mathf.Min(owed + rate * seconds, 6f);
        int n = Mathf.FloorToInt(owed);
        owed -= n;
        return n;
    }

    /// <summary>Puffs out of a surface: from within Spread metres of Point, leaving along Normal in a wide cone at about Speed m/s on top of Drift.</summary>
    public static void Puff(int count, Vector3 point, Vector3 normal, float spread, float speed, float size, Color dust, float alpha, Vector3 drift)
    {
        if (count <= 0 || !Seen(point, size)) return;
        for (int i = 0; i < count; i++)
            Emit(point + normal * (size * 0.3f) + Random.insideUnitSphere * spread, drift + (normal + Random.insideUnitSphere * 0.8f).normalized * (speed * Random.Range(0.4f, 1.3f)), size, dust, alpha);
    }

    /// <summary>A body parting along a plane: smoke out of the whole cut, most of it from the rim, where it shows.</summary>
    public static void Cut(AsteroidBody body, Vector3 point, Vector3 normal, float area)
    {
        float radius = Mathf.Sqrt(Mathf.Max(0.5f, area) / Mathf.PI);
        float size = Mathf.Clamp(radius * 0.35f, 0.5f, 12f);
        if (!Seen(point, size)) return;
        normal.Normalize();
        Vector3 a = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(normal, a);
        Color dust = Of(body, point);
        Vector3 drift = DriftOf(body, point);
        int count = Mathf.RoundToInt(Mathf.Clamp(14f + radius * 6f, 18f, 90f));
        for (int i = 0; i < count; i++)
        {
            float turn = Random.value * 2f * Mathf.PI, out01 = Mathf.Sqrt(Random.Range(0.35f, 1.1f));
            Vector3 outward = a * Mathf.Cos(turn) + b * Mathf.Sin(turn);
            Emit(point + outward * (radius * out01), drift + (outward * 0.8f + normal * Random.Range(-0.5f, 0.5f)) * (0.6f + radius * 0.25f) * Random.Range(0.5f, 1.4f), size, dust, 0.75f);
        }
    }

    static bool Seen(Vector3 point, float size)
    {
        if (CannonEffects.SoftMaterial == null) return false;
        Camera camera = Camera.main;
        float far = SeenFor * Mathf.Max(0.3f, size);
        return camera != null && (camera.transform.position - point).sqrMagnitude < far * far;
    }

    static void Emit(Vector3 position, Vector3 velocity, float size, Color dust, float alpha)
    {
        if (smoke == null) smoke = Make();
        float shade = Random.Range(0.8f, 1.1f);
        smoke.Emit(new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startSize = size * Random.Range(1.3f, 2.6f), // the puff's edge fades out well inside its square
            rotation = Random.Range(0f, 360f),
            angularVelocity = Random.Range(-25f, 25f),
            startLifetime = Random.Range(1.2f, 2.6f) * Mathf.Clamp(Mathf.Sqrt(size), 0.8f, 2.5f),
            startColor = new Color(dust.r * shade, dust.g * shade, dust.b * shade, alpha),
            applyShapeToPosition = false,
        }, 1);
    }

    static ParticleSystem Make()
    {
        var go = new GameObject("Dig smoke");
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // WorldOrigin shifts these particles itself
        main.maxParticles = Most;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        // It swells as it thins out.
        ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.45f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 2f)));
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        if (material == null) material = new Material(CannonEffects.SoftMaterial) { name = "Dig smoke", mainTexture = PuffTexture(), hideFlags = HideFlags.DontSave };
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.maxParticleSize = 2f;
        ps.Play();
        return ps;
    }

    /// <summary>A white cloudy blob, solid in the middle and ragged and see-through at its edge.</summary>
    static Texture2D PuffTexture()
    {
        const int n = 64;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float cloud = Mathf.PerlinNoise(x * 0.07f + 3f, y * 0.07f + 7f) * 0.6f + Mathf.PerlinNoise(x * 0.16f + 11f, y * 0.16f + 5f) * 0.4f;
                float edge = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge * 2.6f * (0.35f + cloud)));
                byte shade = (byte)(205 + 50 * cloud);
                pixels[y * n + x] = new Color32(shade, shade, shade, (byte)(255 * a));
            }
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Dig smoke puff", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        t.SetPixels32(pixels);
        t.Apply(true, true);
        return t;
    }
}
