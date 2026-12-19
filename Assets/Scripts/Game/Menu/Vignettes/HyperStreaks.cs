using UnityEngine;

/// <summary>
/// The speed streaks of a hyperdrive jump (the look of HyperdriveFx, made for the menu where the drive itself isn't running): thin bright lines that
/// rush back past the ships along the line of travel. A world-space particle system, emitted by code a few hundred a second at full strength.
/// Nothing here moves a body: the ships are moved by the scene, and the menu stays inside the floating origin's bubble.
/// </summary>
public class HyperStreaks : MonoBehaviour
{
    ParticleSystem streaks;
    readonly Color color = new Color(0.55f, 0.85f, 1f, 0.8f);

    /// <summary>Makes the streak system (hidden until Emit is called).</summary>
    public static HyperStreaks Make(Transform parent)
    {
        var go = new GameObject("Hyper streaks");
        go.transform.SetParent(parent, false);
        return go.AddComponent<HyperStreaks>();
    }

    static Material material;

    static Material StreakMaterial()
    {
        if (material != null) return material;
        foreach (string name in new[] { "Universal Render Pipeline/Particles/Unlit", "Sprites/Default", "Particles/Standard Unlit" })
        {
            Shader shader = Shader.Find(name);
            if (shader == null) continue;
            material = new Material(shader) { name = "Menu hyper streaks", hideFlags = HideFlags.DontSave };
            if (material.HasProperty("_Surface")) { material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 2f); material.renderQueue = 3000; } // transparent, additive
            return material;
        }
        return null;
    }

    void Awake()
    {
        streaks = gameObject.AddComponent<ParticleSystem>();
        streaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = streaks.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        ParticleSystem.EmissionModule emission = streaks.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = streaks.shape;
        shape.enabled = false;
        ParticleSystem.ColorOverLifetimeModule colour = streaks.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = StreakMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1f;
        renderer.velocityScale = 0.05f;
        renderer.maxParticleSize = 0.5f;
        streaks.Play();
    }

    /// <summary>Emits this frame's streaks round a point on the line of travel: Strength 0 to 1 sets how many. Direction is the way the ships go.</summary>
    public void Emit(Vector3 around, Vector3 direction, float strength)
    {
        if (streaks == null || strength < 0.02f) return;
        direction.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, direction);
        if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(direction, right);
        int count = Mathf.RoundToInt(600f * strength * Time.deltaTime + Random.value);
        var emit = new ParticleSystem.EmitParams { startColor = color };
        for (int i = 0; i < count; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * Mathf.Lerp(4f, 40f, Mathf.Sqrt(Random.value));
            float run = 900f * Random.Range(0.7f, 1.3f);
            float ahead = Random.Range(0f, 260f);
            emit.position = around + direction * ahead + right * ring.x + up * ring.y;
            emit.velocity = -direction * run;
            emit.startSize = Random.Range(0.06f, 0.16f) * Mathf.Lerp(1f, 2.5f, ring.magnitude / 40f);
            emit.startLifetime = (ahead + 200f) / run;
            streaks.Emit(emit, 1);
        }
    }
}
