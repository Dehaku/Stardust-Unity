using UnityEngine;

/// <summary>
/// A ship clamps an asteroid and flings it. The Clamper flies up to a small rock and its three Mooring clamps (the real MooringClamps, with
/// the real weld) take hold at about 5 seconds; it then spins on the spot with the rock held out in front of it, faster and faster, and at 10 seconds
/// the clamps let go (MooringClamps.ReleaseEveryClamp) and the rock flies off along the way it was going: the speed of the point it was held at.
/// The ship is moved by script (kinematic) so the spin is exact.
/// </summary>
public class ClampVignette : Vignette
{
    const float EngageAt = 0.3f, SpinStart = 5.2f, SpinEaseEnd = 9.7f, ReleaseAt = 10f;
    /// <summary>How fast it spins at most, in radians a second (a fling of about 10 m/s at the rock's distance).</summary>
    const float SpinRate = 1.5f;
    /// <summary>The ship turns exactly one full turn by the release, so the rock leaves toward the right of the screen; its fling speed is held to this many m/s.</summary>
    const float MaxFling = 9f;
    /// <summary>Where the rock sits on the stage axis, its Mass and how far away the ship starts (metres along Z).</summary>
    const float RockDistance = 18f, RockMass = 520f, StartGap = 22f;
    /// <summary>The gap left between the ship's nose and the rock's surface when it stops, in metres (the clamps reach 0.75).</summary>
    const float StopGap = 0.15f;

    ShowShip ship;
    AsteroidBody rock;
    Rigidbody rockBody;
    Vector3 baseOrigin, pivotWorld;
    float startZ, grabZ, angle, rate, spinStart, spinK, grabbedAt;
    bool engaged, released, grabbed;
    float releasedAt = -1f;
    Vector3 flingVelocity, flingSpin;

    public override string Caption => "Clamp, spin and throw asteroids";
    protected override bool NeedsCounted => true;

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(14f, 8f, -12f), new Vector3(0f, 0f, 9f), 48f),
        new ShotKey(4.5f, new Vector3(10f, 12f, -8f), new Vector3(0f, 0f, 11f), 46f),
        new ShotKey(6f, new Vector3(4f, 20f, -10f), new Vector3(0f, 0f, 11f), 46f),
        new ShotKey(10f, new Vector3(4f, 20f, -10f), new Vector3(0f, 0f, 11f), 46f),
        new ShotKey(15f, new Vector3(8f, 24f, -4f), new Vector3(14f, 0f, 14f), 54f),
    };

    protected override void OnPrepare()
    {
        // The ship's grid axis runs through (0.5, 0.5) of its frame: it is put so that axis is the stage's Z axis, and the rock sits on it.
        startZ = RockDistance - StartGap;
        ship = Kit.SpawnShip(ShowShips.Clamper(), "Clamper", W(-0.5f, -0.5f, startZ), Quaternion.identity);
        rock = Kit.SpawnBody(ShowBodies.Rock(RockMass, "clamp"), "Rock", W(0f, 0f, RockDistance), Random.rotation, Vector3.zero, new Vector3(0f, 9f, 3f), false);
        rockBody = rock != null ? rock.GetComponent<Rigidbody>() : null;
    }

    public override void Begin()
    {
        // Where the nose stops: the rock's near surface along the axis, found by a ray from beyond the nose (the rock is whole by now).
        grabZ = RockDistance - 3.2f;
        Vector3 from = W(0f, 0f, startZ + 6f);
        if (rock != null && Physics.Raycast(from, Vector3.forward, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<AsteroidBody>() == rock)
            grabZ = hit.point.z - Stage.z - 3f - StopGap; // the nose is 3 m from the ship's origin along Z
        baseOrigin = ship.transform.position;
        engaged = released = grabbed = false;
        angle = 0f;
        rate = 0f;
        spinStart = 0f;
    }

    public override void Tick(float t)
    {
        Quaternion rot = Quaternion.identity;
        if (ship == null) return;
        MooringClamps clamps = ship.Ship.Clamps;

        if (!engaged && t >= EngageAt) { engaged = true; clamps.EngageAll(); }
        if (!grabbed && clamps.Holding > 0) { grabbed = true; grabbedAt = t; pivotWorld = ship.Body.worldCenterOfMass; baseOrigin = ship.transform.position; }

        if (!grabbed)
        {
            // The approach: from far out to the stop, slowing into it. Past 4.6 s it creeps on, so a clamp that has not quite touched still finds the rock.
            float u = VignetteTimeline.Between(t, 0.5f, 4.6f);
            float z = Mathf.Lerp(startZ, grabZ, 1f - (1f - u) * (1f - u)) + (t > 4.6f ? 0.25f * (t - 4.6f) : 0f);
            baseOrigin = W(-0.5f, -0.5f, z);
            ship.PlaceAt(baseOrigin, rot);
            ship.Thrust(u < 0.5f ? Vector3.forward : u < 0.98f ? Vector3.back : Vector3.zero, Mathf.Sin(u * Mathf.PI));
            return;
        }

        // Spinning on the spot about the ship's centre (one full turn by the release, whatever the frame rate), then letting go.
        if (spinStart <= 0f) { spinStart = Mathf.Max(SpinStart, grabbedAt + 0.2f); spinK = Mathf.PI * 2f / SpinIntegral(spinStart); }
        if (t < ReleaseAt)
        {
            rate = spinK * SpinEnvelope(t, spinStart);
            angle = spinK * SpinIntegralTo(t, spinStart);
        }
        else
        {
            rate = Mathf.Max(0f, rate - 2.2f * Time.deltaTime);
            angle += rate * Time.deltaTime;
        }
        Quaternion spin = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.up);
        ship.PlaceAt(pivotWorld + spin * (baseOrigin - pivotWorld), spin);
        ship.Thrust(Vector3.right, 0.4f * Mathf.Clamp01(rate / SpinRate)); // the side thrusters that turn it

        if (!released && t >= ReleaseAt)
        {
            released = true;
            releasedAt = t;
            Vector3 arm = rockBody.worldCenterOfMass - pivotWorld;
            flingSpin = new Vector3(0f, rate, 0f);
            flingVelocity = Vector3.Cross(flingSpin, arm);
            if (flingVelocity.magnitude > MaxFling) flingVelocity = flingVelocity.normalized * MaxFling;
            clamps.ReleaseEveryClamp();
            Fling();
        }
        else if (released && t < releasedAt + 0.3f) Fling(); // the release lands over a step: say it again until it has
    }

    /// <summary>The spin's speed as a share of its top speed: easing up from the start to SpinEaseEnd, then steady to the release.</summary>
    static float SpinEnvelope(float t, float start) => VignetteTimeline.Ease(VignetteTimeline.Between(t, start, SpinEaseEnd));

    /// <summary>The area under the envelope from the start to the time (a sum of small steps).</summary>
    static float SpinIntegralTo(float t, float start)
    {
        const int steps = 120;
        float span = Mathf.Max(0f, t - start), sum = 0f;
        for (int i = 0; i < steps; i++) sum += SpinEnvelope(start + (i + 0.5f) / steps * span, start);
        return sum * span / steps;
    }

    static float SpinIntegral(float start) => SpinIntegralTo(ReleaseAt, start);

    void Fling()
    {
        if (rockBody == null || rockBody.isKinematic) return;
        rockBody.linearVelocity = flingVelocity;
        rockBody.angularVelocity = flingSpin;
    }
}
