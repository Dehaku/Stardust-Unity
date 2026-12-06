using UnityEngine;

/// <summary>
/// A short burst of sparks and debris where a part was destroyed: each child of the prefab (small emissive cubes) flies off in its own
/// direction, spins and shrinks away, then the whole thing removes itself. Needs no particle material, so nothing is imported.
/// </summary>
public class BurstEffect : MonoBehaviour
{
    [Tooltip("Seconds the burst lasts.")]
    [SerializeField, Min(0.1f)] float lifetime = 1.4f;
    [Tooltip("How fast the debris flies at the start, in m/s, for a one metre part (bigger parts fly faster).")]
    [SerializeField, Min(0f)] float speed = 5f;

    Transform[] bits;
    Vector3[] velocity, spin, startScale;
    float age, sizeScale = 1f;
    Vector3 drift;

    /// <summary>Starts a burst at a point; Size is the part's biggest dimension in metres, Drift the velocity it carries (the other body's).</summary>
    public static BurstEffect Spawn(BurstEffect prefab, Vector3 position, float size, Vector3 drift)
    {
        BurstEffect burst = Instantiate(prefab, position, Random.rotation);
        burst.sizeScale = Mathf.Clamp(size * 0.5f, 1f, 4f);
        burst.drift = drift;
        burst.Launch();
        return burst;
    }

    void Launch()
    {
        int count = transform.childCount;
        bits = new Transform[count];
        velocity = new Vector3[count];
        spin = new Vector3[count];
        startScale = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            bits[i] = transform.GetChild(i);
            startScale[i] = bits[i].localScale * sizeScale;
            bits[i].localScale = startScale[i];
            velocity[i] = Random.onUnitSphere * speed * Random.Range(0.4f, 1.2f) * Mathf.Sqrt(sizeScale);
            spin[i] = Random.insideUnitSphere * 540f;
        }
    }

    void Update()
    {
        age += Time.deltaTime;
        if (age >= lifetime) { Destroy(gameObject); return; }
        float left = 1f - age / lifetime;
        float dt = Time.deltaTime;
        transform.position += drift * dt;
        for (int i = 0; i < bits.Length; i++)
        {
            bits[i].position += velocity[i] * dt;
            bits[i].Rotate(spin[i] * dt, Space.Self);
            bits[i].localScale = startScale[i] * (left * left);
            velocity[i] *= 1f - 1.5f * dt;
        }
    }
}
