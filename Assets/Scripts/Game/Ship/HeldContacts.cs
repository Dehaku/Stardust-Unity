using UnityEngine;

/// <summary>
/// On a body while a ship holds it (BodyWeld adds it and takes it off): the body is kinematic, so whatever hits it (another ship, a rock) is pushed
/// back as if by a wall and the holding ship would feel nothing. This passes the same push on to the ship that carries the body (the root of its
/// docked group), at the point of contact, so ramming a held rock into something moves the ship holding it too. The holder's own group never touches
/// the body (HeldLayers), so this is never the ship pushing itself.
/// </summary>
public sealed class HeldContacts : MonoBehaviour
{
    /// <summary>A push bigger than this (N s) in one step is cut down to it: a body that appears inside another (a weld made in a crowd) is pushed out hard, and the holder needn't be flung.</summary>
    const float MaxImpulse = 2000f;

    internal BodyWeld Weld;

    void OnCollisionEnter(Collision collision) => Push(collision);
    void OnCollisionStay(Collision collision) => Push(collision);

    void Push(Collision collision)
    {
        if (Weld == null) return;
        Rigidbody carrier = Weld.Carrier;
        if (carrier == null || collision.rigidbody == carrier) return;
        Vector3 impulse = collision.impulse;
        float size = impulse.magnitude;
        if (size < 1e-4f || collision.contactCount == 0) return;
        // The push on the held body is along the contact normals (they point from the other collider towards this body).
        Vector3 normal = Vector3.zero, point = Vector3.zero;
        int n = collision.contactCount;
        for (int i = 0; i < n; i++)
        {
            ContactPoint c = collision.GetContact(i);
            normal += c.normal;
            point += c.point;
        }
        if (normal.sqrMagnitude < 1e-8f) return;
        carrier.AddForceAtPosition(normal.normalized * Mathf.Min(size, MaxImpulse), point / n, ForceMode.Impulse);
    }
}
