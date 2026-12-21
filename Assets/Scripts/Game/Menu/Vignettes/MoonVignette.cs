using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A ship flies into a moon and breaks apart. The moon is a real voxel body built like the game's (a scaled-down one: about 15 m of radius, where
/// the game's start at 100,000 Mass). The Hauler speeds up toward it (its velocity is set each step, like an engine burn, until it touches) and hits at
/// about 6.5 seconds at about 9 m/s; the game's own collision damage (ShipDamage: a hit faster than 6 m/s closing destroys the part it is on, and a ship in
/// pieces breaks into loose bodies) does the rest. If it leaves the ship mostly whole, the scene breaks the parts nearest the impact off one by one with
/// the same call (ShipAssembly.DestroyPart) and pushes the pieces away from the point of impact.
/// </summary>
public class MoonVignette : Vignette
{
    /// <summary>The moon's Mass (about 15 m of radius) and the ship's start.</summary>
    const float MoonMass = 150000f;
    static readonly Vector3 ShipStart = new Vector3(3.5f, 4f, -55f);
    const float StartTime = 0.3f;
    /// <summary>The speed the ship has, in m/s, at its start and how much it gains each second.</summary>
    const float Speed0 = 2.5f, Accel = 1.2f;
    /// <summary>Parts broken off by script when the collision itself breaks too few, and the gap between them, in seconds.</summary>
    const int MinBroken = 7;
    const float BreakGap = 0.12f, BreakDelay = 0.35f;

    ShowShip ship;
    float radius;
    bool launched, touched;
    float launchedAt, touchedAt, lastBreak;
    int partsAtStart;
    Vector3 impact;
    readonly List<LooseBody> pieces = new List<LooseBody>();
    BurstEffect burst;

    /// <summary>
    /// The game's rule gives a Mass 150,000 body 0.55 m voxels in a 128-across volume (8 chunks, about 2 million voxels to fill, mesh and collide), which
    /// is what made the moon slow to appear. The camera sits 20 m or more away and the moon is a backdrop for a crash, so the vignette's moon is made at
    /// 1.3 m voxels: the volume is 32 across, one chunk of about 33,000 voxels (roughly 60 times less work), and the same 15 m of radius. One noise
    /// layer fewer, since the finest layer is smaller than a voxel at this spacing.
    /// </summary>
    static BodySpec CoarseMoon()
    {
        BodySpec spec = ShowBodies.Moon(MoonMass, "moon");
        const double spacing = 1.3;
        BodyLayout layout = BodyResolution.LayoutFor(MoonMass, 0.07, spacing);
        spec.spacing = (float)spacing;
        // Twice the volume the layout asks for, the shape unchanged (its fractions halved): at this coarse spacing the layout's margin is under
        // a metre, and the bigger lumps ran into the volume's edge and were cut flat (a cap sticking out of the moon).
        spec.bodySize = (float)layout.BodySize * 2f;
        spec.radiusFraction = (float)layout.RadiusFraction * 0.5f;
        spec.lumpiness = (float)layout.AmplitudeFraction * 0.5f;
        spec.detailLayers = Mathf.Min(spec.detailLayers, 2);
        return spec;
    }

    public override string Caption => "Crash into moons";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(58f, 14f, -24f), new Vector3(0f, 0f, -24f), 42f),
        new ShotKey(4.5f, new Vector3(42f, 9f, -20f), new Vector3(0f, 0f, -17f), 42f),
        new ShotKey(6.2f, new Vector3(32f, 5f, -22f), new Vector3(0f, 1f, -17f), 42f),
        new ShotKey(15f, new Vector3(40f, 8f, -24f), new Vector3(0f, 0f, -20f), 46f),
    };

    protected override void OnPrepare()
    {
        radius = Mathf.Pow(MoonMass * 3f / (40f * Mathf.PI), 1f / 3f);
        Kit.SpawnBody(CoarseMoon(), "Moon", W(0f, 0f, 0f), Quaternion.Euler(10f, 80f, 0f), Vector3.zero, Vector3.zero, true);
        ship = Kit.SpawnShip(ShowShips.Hauler(), "Hauler", W(ShipStart), Quaternion.identity, false);
        partsAtStart = ship.Assembly.Design.Parts.Count;
        ShipDamage damage = ship.Ship.GetComponent<ShipDamage>();
        if (damage != null) burst = typeof(ShipDamage).GetField("burstPrefab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(damage) as BurstEffect;
    }

    public override void Tick(float t)
    {
        if (ship == null) return;
        Vector3 moon = Stage;
        if (!launched && t >= StartTime)
        {
            launched = true;
            launchedAt = t;
            ship.Body.angularVelocity = new Vector3(0.03f, 0.04f, 0.1f);
        }
        if (launched && !touched)
        {
            float age = t - launchedAt;
            ship.Body.linearVelocity = Vector3.forward * (Speed0 + Accel * age);
            if ((ship.Centre - moon).magnitude < radius + 5f) { touched = true; touchedAt = t; lastBreak = t + BreakDelay; impact = ship.Centre + Vector3.forward * 3f; }
        }
        ship.Thrust(Vector3.forward, launched && !touched ? 0.8f : 0f);
        if (touched && t > touchedAt + BreakDelay) BreakMore(t);
    }

    /// <summary>The collision breaks parts by itself; if it breaks fewer than a few, this finishes the job from the impact end, one part at a time.</summary>
    void BreakMore(float t)
    {
        if (ship.Assembly == null || t - lastBreak < BreakGap) return;
        int lost = partsAtStart - ship.Assembly.Design.Parts.Count;
        if (lost >= MinBroken) return;
        ShipPart nearest = null;
        float best = float.MaxValue;
        foreach (ShipPart p in ship.Assembly.Design.Parts)
        {
            if (p.Kind == PartKind.Cockpit) continue;
            float d = (ship.transform.TransformPoint(p.Center.ToVector3()) - impact).sqrMagnitude;
            if (d < best) { best = d; nearest = p; }
        }
        if (nearest == null) return;
        lastBreak = t;
        Vector3 where = ship.transform.TransformPoint(nearest.Center.ToVector3());
        pieces.Clear();
        if (!ship.Assembly.DestroyPart(nearest, pieces)) return;
        if (burst != null) BurstEffect.Spawn(burst, where, 2f, Vector3.zero);
        foreach (LooseBody piece in pieces)
        {
            if (piece == null || !piece.TryGetComponent(out Rigidbody rb)) continue;
            Vector3 away = (rb.worldCenterOfMass - Stage).normalized + Random.insideUnitSphere * 0.5f; // up off the moon's face, spread
            rb.AddForce(away.normalized * Random.Range(1.5f, 3.5f), ForceMode.VelocityChange);
            rb.AddTorque(Random.onUnitSphere * 1.5f, ForceMode.VelocityChange);
        }
        pieces.Clear();
    }
}
