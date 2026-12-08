using UnityEngine;

/// <summary>
/// A Mass cannon's slug: a fast physical projectile with a glowing tracer. It is moved by hand, each frame along its velocity, with a swept ray
/// from where it was to where it will be (so even a hitch of a tenth of a second at 300 m/s can't skip through a body), and the ray is the
/// same BodyRaycast the tools use (it finds voxel bodies by their voxels and everything else by collider, and looks through chips and the
/// firing ship). On the first hit it hands over to CannonImpact and is gone. It also goes after Max Range metres or Max Seconds.
///
/// Floating origin: the slug is a root object, so a shift moves it with everything else; it keeps no world position between frames (each step
/// starts from its own transform) and a trail renderer is shifted by WorldOrigin.
/// </summary>
public class CannonSlug : MonoBehaviour
{
    [Tooltip("The glow of the slug itself, scaled by its size (a child mesh).")]
    [SerializeField] Transform core;
    [SerializeField] TrailRenderer trail;
    [Tooltip("The farthest a slug goes before it is gone, in metres.")]
    [SerializeField, Min(10f)] float maxRange = 800f;

    Vector3 velocity;
    Rigidbody shooter;
    float travelled;
    CannonImpact.Shot shot;
    bool spent;

    /// <summary>
    /// Fires a slug from a muzzle: Velocity is its full speed in the world (the ship's own plus the muzzle speed), Shooter the ship's body (the
    /// ray looks through it).
    /// </summary>
    public static CannonSlug Launch(CannonSlug prefab, Vector3 position, Vector3 velocity, Rigidbody shooter, CannonImpact.Shot shot)
    {
        CannonSlug slug = prefab != null ? Instantiate(prefab, position, Quaternion.LookRotation(velocity)) : Plain(position, velocity);
        slug.velocity = velocity;
        slug.shooter = shooter;
        slug.shot = shot;
        if (slug.core != null) slug.core.localScale = Vector3.Scale(slug.core.localScale, Vector3.one * Mathf.Pow(Mathf.Max(1f, shot.Blocks), 1f / 3f));
        if (slug.trail != null) { slug.trail.Clear(); slug.trail.widthMultiplier *= Mathf.Pow(Mathf.Max(1f, shot.Blocks), 1f / 3f); }
        return slug;
    }

    static CannonSlug Plain(Vector3 position, Vector3 velocity)
    {
        var go = new GameObject("Slug");
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(velocity));
        return go.AddComponent<CannonSlug>();
    }

    void Update()
    {
        if (spent) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 from = transform.position;
        Vector3 step = velocity * dt;
        float length = step.magnitude;
        if (length < 1e-4f) return;

        if (BodyRaycast.Raycast(new Ray(from, step / length), length, shooter, out BodyHit hit))
        {
            spent = true;
            transform.position = hit.point;
            CannonImpact.Strike(hit, velocity, shot);
            // The trail is left to fade where the slug ended.
            if (trail != null && trail.transform != transform) { trail.transform.SetParent(null, true); Destroy(trail.gameObject, trail.time + 0.1f); }
            Destroy(gameObject);
            return;
        }

        transform.position = from + step;
        travelled += length;
        if (travelled >= maxRange) Destroy(gameObject);
    }
}
