using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A piece of the ship that broke off in a collision: a new body with its own Rigidbody (Mass, centre of mass and inertia from its
/// built parts), carrying the part looks it took with it. It starts with the ship's velocity at its position plus a gentle push away,
/// does nothing (no thrust, no abilities) and drifts away. ShipDamage ignores a hit by one for its first second so the break doesn't
/// trigger another. Reclaiming pieces is not part of the game yet, so one is cleared after Lifetime seconds.
/// </summary>
public class LooseBody : MonoBehaviour
{
    /// <summary>Seconds a loose piece lasts before it is cleared away.</summary>
    public const float Lifetime = 600f;
    /// <summary>How fast a piece is pushed away from the ship when it breaks off, in m/s.</summary>
    public const float SeparationSpeed = 1.5f;

    float born;

    /// <summary>The parts it holds, on the ship's grid (its own copy of the design they came from).</summary>
    public ShipDesign Design { get; private set; }
    public Rigidbody Body { get; private set; }
    /// <summary>Seconds since it broke off.</summary>
    public float Age => Time.time - born;

    /// <summary>
    /// Makes a loose body for a piece of the design that broke off, moving the part looks onto it. Null (the looks are cleared) when
    /// the piece has nothing built in it, so it would weigh nothing.
    /// </summary>
    public static LooseBody Spawn(ShipAssembly ship, Rigidbody shipBody, ShipDesign piece, List<PartView> views)
    {
        ShipStats stats = ShipStats.Compute(piece);
        if (stats.PartCount == 0)
        {
            foreach (PartView v in views) if (v != null) Destroy(v.gameObject);
            return null;
        }

        var go = new GameObject("Loose pieces");
        go.transform.SetPositionAndRotation(ship.transform.position, ship.transform.rotation); // the same grid as the ship
        foreach (PartView v in views)
        {
            if (v == null) continue;
            v.transform.SetParent(go.transform, true);
            v.SetFlame(0f);
            v.SetVisible(true);
        }

        var rb = go.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate; // like the ship: the camera follows the interpolated ship, so an uninterpolated piece jitters
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.mass = Mathf.Max(1f, stats.Mass);
        rb.centerOfMass = stats.Com.ToVector3();
        Vec3 m = stats.PrincipalMoments;
        rb.inertiaTensor = new Vector3(Mathf.Max(0.01f, m.X), Mathf.Max(0.01f, m.Y), Mathf.Max(0.01f, m.Z));
        rb.inertiaTensorRotation = Quaternion.LookRotation(stats.PrincipalAxisZ.ToVector3(), stats.PrincipalAxisY.ToVector3());

        Vector3 centre = go.transform.TransformPoint(stats.Com.ToVector3());
        Vector3 away = centre - shipBody.worldCenterOfMass;
        away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.onUnitSphere;
        rb.linearVelocity = shipBody.GetPointVelocity(centre) + away * SeparationSpeed;
        rb.angularVelocity = shipBody.angularVelocity;

        var loose = go.AddComponent<LooseBody>();
        loose.Design = piece;
        loose.Body = rb;
        loose.born = Time.time;
        Destroy(go, Lifetime);
        return loose;
    }
}
