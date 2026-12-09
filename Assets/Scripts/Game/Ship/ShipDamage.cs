using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Collision damage. A hard hit destroys whole parts, never single blocks: a contact whose relative speed along its normal is over
/// Destroy Speed destroys the part that contact is on (found through the part's collider, else the grid cell under the contact point).
/// The part is lost with no refund and bursts into sparks. If the ship is in pieces afterwards the heaviest piece (the one with the cockpit on a tie) stays the ship and the others
/// break off as loose bodies (ShipAssembly.DestroyPart). The last part is never destroyed. Hits by your own loose pieces in the first
/// second after they broke off, and by the body you are towing, don't count; nor do those of a body a cargo bay or clamp has just let go
/// of, which is still settling. Reinforced hull is never destroyed (ShipDamageRules): a hit on it does nothing, so it can ram and be rammed.
/// Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipDamage : MonoBehaviour
{
    [Tooltip("A contact destroys a part when the two bodies close on each other faster than this along the contact normal, in m/s.")]
    [SerializeField, Min(0.5f)] float destroySpeed = 6f;
    [Tooltip("Seconds after a piece breaks off, or a body is let go by a cargo bay or clamp, in which its contacts with the ship are ignored.")]
    [SerializeField, Min(0f)] float looseGraceSeconds = 1f;
    [Tooltip("Ignore the body the towing tether is towing (it is reeled into the grinder on purpose).")]
    [SerializeField] bool ignoreTowedBody = true;
    [Tooltip("The sparks and debris shown where a part is destroyed (made by Stardust/Build Game Scene).")]
    [SerializeField] BurstEffect burstPrefab;

    ShipAssembly assembly;
    TowingTether tractor;
    readonly List<ShipPart> hit = new List<ShipPart>();
    readonly List<LooseBody> made = new List<LooseBody>();

    /// <summary>The closing speed along the contact normal that destroys a part, in m/s.</summary>
    public float DestroySpeed => destroySpeed;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        tractor = GetComponent<TowingTether>();
    }

    void OnCollisionEnter(Collision collision)
    {
        Rigidbody other = collision.rigidbody;
        if (other != null)
        {
            LooseBody piece = other.GetComponent<LooseBody>();
            if (piece != null && piece.Age < looseGraceSeconds) return;
        }
        AsteroidBody hitBody = collision.collider.GetComponentInParent<AsteroidBody>();
        if (ignoreTowedBody && tractor != null && tractor.Latched && hitBody == tractor.LatchedBody) return;
        if (BodyWeld.ReleasedWithin(hitBody, looseGraceSeconds)) return;

        hit.Clear();
        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            if (Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)) < destroySpeed) continue;
            ShipPart part = PartAt(contact);
            if (part != null && ShipDamageRules.CanBeDestroyed(part.Kind) && !hit.Contains(part)) hit.Add(part);
        }
        if (hit.Count == 0) return;

        Vector3 velocity = other != null ? other.linearVelocity : Vector3.zero;
        foreach (ShipPart part in hit)
        {
            Vector3 where = transform.TransformPoint(part.Center.ToVector3());
            Vector3 size = part.Footprint.ToVector3();
            if (!assembly.DestroyPart(part, made)) continue;
            if (burstPrefab != null) BurstEffect.Spawn(burstPrefab, where, Mathf.Max(size.x, Mathf.Max(size.y, size.z)), velocity);
        }
        made.Clear();
    }

    /// <summary>The part a contact is on: the one whose collider it is, or else the one in the grid cell just inside the contact point.</summary>
    ShipPart PartAt(ContactPoint contact)
    {
        PartView view = contact.thisCollider != null ? contact.thisCollider.GetComponentInParent<PartView>() : null;
        if (view != null && view.Part != null && assembly.ViewOf(view.Part) == view) return view.Part;
        Vector3 local = transform.InverseTransformPoint(contact.point - contact.normal * 0.05f);
        return assembly.Design.PartAt(new Int3(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y), Mathf.FloorToInt(local.z)));
    }
}
