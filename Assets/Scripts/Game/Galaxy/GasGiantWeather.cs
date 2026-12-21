using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The weather of the gas giants: every physics step, every ship (all ships simulate, never only the player's) and every loose voxel body inside a
/// giant's atmosphere feels GasGiantAtmosphere.Acceleration (drag toward the wind, plus the soft floor below the cloud tops), applied as an
/// acceleration so mass does not matter. No damage. A little camera shake from the turbulence while the piloted ship is deep in the wind.
///
/// Floating origin: positions are asked as GalacticPosition from the body's Unity position (WorldOrigin.ToGalactic) at the moment of the step, the
/// giants as galactic doubles, and velocities come from the Rigidbody; nothing is kept across frames. Only the giants near the focus are looked at
/// (refreshed a few times a second), and nothing here allocates per step.
/// </summary>
[DisallowMultipleComponent]
public sealed class GasGiantWeather : MonoBehaviour
{
    /// <summary>Giants whose cloud tops are within this of the focus are checked (the atmosphere is 4 km deep, bodies are only loaded a few km away).</summary>
    const double LookRange = 25000.0;
    const float RefreshSeconds = 0.25f;
    /// <summary>A body this far outside a giant's atmosphere is skipped without exact maths, in metres.</summary>
    const float CullMargin = 300f;

    public static GasGiantWeather Ensure(GameObject host) => host.TryGetComponent(out GasGiantWeather own) ? own : host.AddComponent<GasGiantWeather>();

    readonly List<GasGiant> near = new List<GasGiant>();
    GasGiantLayout layout;
    float refreshStamp = float.NegativeInfinity;

    void FixedUpdate()
    {
        GasGiantLayout giants = Envelopes.GasGiants;
        if (giants == null) { near.Clear(); layout = null; return; }
        if (giants != layout || Time.unscaledTime - refreshStamp >= RefreshSeconds)
        {
            layout = giants;
            refreshStamp = Time.unscaledTime;
            near.Clear();
            Transform focus = WorldOrigin.CurrentFocus;
            if (focus != null) giants.GiantsNear(WorldOrigin.ToGalactic(focus.position), LookRange, near);
        }
        if (near.Count == 0) return;

        double time = Time.fixedTimeAsDouble;
        for (int k = 0; k < near.Count; k++)
        {
            GasGiant g = near[k];
            Vector3 centre = WorldOrigin.ToUnity(g.Centre); // coarse (a float at tens of km): only for skipping far bodies
            float reach = (float)g.AtmosphereRadius + CullMargin;
            float reachSqr = reach * reach;

            IReadOnlyList<Ship> ships = Ship.All;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship ship = ships[i];
                if (ship == null || ship.Body == null) continue;
                if (ship.Hyper != null && ship.Hyper.Running) continue; // the hyperdrive moves the origin, not the body
                if (ship.Warp != null && ship.Warp.Active) continue;
                Push(g, centre, reachSqr, ship.Body, time, ship == Pilot.Ship);
            }

            IReadOnlyList<StreamedBody> loose = StreamedBody.All;
            for (int i = 0; i < loose.Count; i++)
            {
                StreamedBody body = loose[i];
                if (body == null || body.Unloading) continue;
                if (!body.TryGetComponent(out Rigidbody rb)) continue;
                Push(g, centre, reachSqr, rb, time, false);
            }
        }
    }

    static void Push(GasGiant g, Vector3 centre, float reachSqr, Rigidbody body, double time, bool shake)
    {
        if (body.isKinematic) return;
        Vector3 p = body.worldCenterOfMass;
        if ((p - centre).sqrMagnitude > reachSqr) return;
        Double3 offset = WorldOrigin.ToGalactic(p) - g.Centre; // exact: both are galactic
        if (!GasGiantAtmosphere.InAtmosphere(g, offset)) return;
        Double3 velocity = WorldOrigin.ToDouble3(body.linearVelocity); // the giant does not move
        Double3 a = GasGiantAtmosphere.Acceleration(g, offset, velocity, time);
        body.AddForce(WorldOrigin.ToVector3(a), ForceMode.Acceleration);
        if (shake) Shake(g, offset, velocity, time);
    }

    /// <summary>A light rattle from the turbulence while deep in the wind: more with density and with speed against the wind.</summary>
    static void Shake(GasGiant g, Double3 offset, Double3 velocity, double time)
    {
        double density = GasGiantAtmosphere.Density(GasGiantAtmosphere.Altitude(g, offset));
        if (density < 0.3) return;
        double relative = (velocity - GasGiantAtmosphere.Wind(g, offset, time)).Length;
        float strength = (float)(density * density * System.Math.Min(1.0, relative / 80.0) * GasGiantAtmosphere.Gust(g, offset.Normalized, time));
        CameraShake.Kick(0.004f * strength, 0.2f);
    }
}
