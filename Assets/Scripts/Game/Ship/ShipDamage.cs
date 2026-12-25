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
    readonly List<(ShipAssembly ship, ShipPart part)> hit = new List<(ShipAssembly, ShipPart)>();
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
        if (ignoreTowedBody && hitBody != null && TryGetComponent(out Ship me) && me.Beam != null && me.Beam.HeldBody == hitBody) return;
        if (BodyWeld.ReleasedWithin(hitBody, looseGraceSeconds)) return;
        PlayCrash(collision, hitBody != null);

        hit.Clear();
        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            if (Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)) < destroySpeed) continue;
            // A stand-in collider of a docked ship (DockGroups) reports the hit to that ship, with the same rules as a direct hit.
            ShipAssembly owner = assembly;
            ShipPart part;
            if (contact.thisCollider != null && contact.thisCollider.TryGetComponent(out DockStandIn standIn))
            {
                owner = standIn.Owner;
                part = owner != null && standIn.View != null && standIn.View.Part != null && owner.ViewOf(standIn.View.Part) == standIn.View ? standIn.View.Part : null;
            }
            else part = PartAt(contact);
            if (owner != null && !TakesHits(owner)) continue;
            if (owner != null && part != null && ShipDamageRules.CanBeDestroyed(part.Kind) && !hit.Contains((owner, part))) hit.Add((owner, part));
        }
        if (hit.Count == 0) return;
        if (FirstHourRunner.ProtectsShips) { SaySpared(collision.relativeVelocity.magnitude); return; }

        Vector3 velocity = other != null ? other.linearVelocity : Vector3.zero;
        foreach ((ShipAssembly owner, ShipPart part) in hit)
        {
            Vector3 where = owner.transform.TransformPoint(part.Center.ToVector3());
            Vector3 size = part.Footprint.ToVector3();
            if (!owner.DestroyPart(part, made)) continue;
            if (burstPrefab != null) BurstEffect.Spawn(burstPrefab, where, Mathf.Max(size.x, Mathf.Max(size.y, size.z)), velocity);
            GameSounds.At(GameSounds.PartLost, where, 1f, Random.Range(0.92f, 1.06f));
            Juice.PartLost(owner, where);
            made.Clear();
        }
    }

    /// <summary>False for a ship flying itself on the Harvest order (ShipDamageRules.TakesCollisionDamage): its hits are ignored.</summary>
    static bool TakesHits(ShipAssembly ship)
    {
        HarvestRunner runner = ship.GetComponent<HarvestRunner>();
        return ShipDamageRules.TakesCollisionDamage(runner != null && runner.IsHarvesting, true);
    }

    static float sparedSaid = -100f;

    /// <summary>In the First Hour no hit breaks a part (the user, 2026-12-25): it says what would have happened instead, not more than every few seconds.</summary>
    void SaySpared(float speed)
    {
        float now = Time.unscaledTime;
        if (now >= sparedSaid && now - sparedSaid < 6f) return;
        sparedSaid = now;
        if (HudStrip.Instance == null) return;
        HudStrip.Instance.Toast("HARD HIT  ·  " + speed.ToString("0.0", Ui.Culture) + " m/s",
                                "Hits over " + destroySpeed.ToString("0.#", Ui.Culture) + " m/s break ship parts. Your ships are protected during the First Hour.", Ui.Amber, 6f);
    }

    float nextCrash;
    static float lastCrashAnywhere = -10f;

    /// <summary>
    /// A crunch where the ship hit something, by how hard (the closing speed): rock on rock, or metal for another ship or a station. Slow contact and scraping
    /// stay quiet, and a cooldown (per ship, and across ships so a collision of two isn't doubled) stops it machine-gunning. Heard in 3D at the contact.
    /// </summary>
    void PlayCrash(Collision collision, bool rock)
    {
        float speed = collision.relativeVelocity.magnitude;
        if (speed < CrashMinSpeed || collision.contactCount == 0) return;
        float now = Time.time;
        if (lastCrashAnywhere > now) lastCrashAnywhere = -10f;
        if (now < nextCrash || now - lastCrashAnywhere < 0.1f) return;
        nextCrash = now + 0.35f;
        lastCrashAnywhere = now;
        float strength = Mathf.Clamp01((speed - CrashMinSpeed) / 18f);
        float volume = 0.35f + 0.65f * strength;
        Vector3 point = collision.GetContact(0).point;
        float pitch = Mathf.Lerp(1.12f, 0.88f, strength) * Random.Range(0.95f, 1.05f);
        WorldSound.Play(rock ? SoundBank.CrashRock : SoundBank.CrashMetal, point, volume, pitch, 40f, 600f);
        if (rock && strength > 0.35f) WorldSound.Play(SoundBank.CrashMetal, point, volume * 0.5f, pitch * 1.1f, 40f, 600f); // the hull takes it too
        Juice.Crash(point, strength, collision.relativeVelocity);
    }

    const float CrashMinSpeed = 2.5f;

    /// <summary>The part a contact is on: the one whose collider it is, or else the one in the grid cell just inside the contact point.</summary>
    ShipPart PartAt(ContactPoint contact)
    {
        PartView view = contact.thisCollider != null ? contact.thisCollider.GetComponentInParent<PartView>() : null;
        if (view != null && view.Part != null && assembly.ViewOf(view.Part) == view) return view.Part;
        Vector3 local = transform.InverseTransformPoint(contact.point - contact.normal * 0.05f);
        return assembly.Design.PartAt(new Int3(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y), Mathf.FloorToInt(local.z)));
    }
}

/// <summary>On the stand-in colliders DockGroups puts on a group's root body for a docked ship: which ship and which part view it stands for.</summary>
public class DockStandIn : MonoBehaviour
{
    public ShipAssembly Owner;
    public PartView View;
}
