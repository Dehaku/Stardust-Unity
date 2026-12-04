using UnityEngine;

/// <summary>
/// A physical shot. On its first hit it knocks the target with its momentum and,
/// if the target is a voxel asteroid, removes a sphere of rock around the impact.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AsteroidProjectile : MonoBehaviour
{
    public float CutRadius = 30f;
    public float Lifetime = 8f;

    bool spent;

    void Start() => Destroy(gameObject, Lifetime);

    void OnCollisionEnter(Collision collision)
    {
        if (spent) return;
        spent = true;

        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        AsteroidCutter.Cut(collision.collider, point, CutRadius);
        Destroy(gameObject);
    }
}
