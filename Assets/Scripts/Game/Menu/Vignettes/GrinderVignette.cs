using UnityEngine;

/// <summary>
/// A grinder ship eats an asteroid. The 5 x 5 x 5 Grinder (the real one: it melts the rock in its zone into the ship's storage bay, with the
/// glow and the matter streaming in) is flown slowly into a rock bigger than its mouth, fast to begin with and slower once the rock is in its mouth.
/// </summary>
public class GrinderVignette : Vignette
{
    const float RockMass = 11000f, RockZ = 13f; // ~13 m across, wider than the 5 m mouth, so the grinder visibly carves into it
    /// <summary>
    /// Speeds in m/s: open space, and once the rock is in the mouth. The real grinder melts a full voxel in 10 seconds at tier 1 and holds each
    /// voxel in its 2 m deep zone for (depth / speed) seconds, so it only eats the rock if the ship goes in at no more than about 0.25 m/s
    /// (the old 0.7 m/s drove through before anything had melted). The game's grinder is untouched: the scene just pushes in at its pace.
    /// </summary>
    const float FastSpeed = 2.4f, GrindSpeed = 0.2f;
    /// <summary>The ship's origin Z, in stage space, at which its mouth reaches the rock (the mouth is 5 m from the origin).</summary>
    const float MouthAt = 1.5f;

    ShowShip ship;
    float z = -5f;

    public override string Caption => "Grind asteroids into cargo";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(30f, 10f, -14f), new Vector3(0f, 0f, 3f), 46f),
        new ShotKey(8f, new Vector3(31f, 9f, -2f), new Vector3(0f, 0f, 6f), 46f),
        new ShotKey(15f, new Vector3(29f, 11f, 3f), new Vector3(0f, 0f, 7f), 48f),
    };

    protected override void OnPrepare()
    {
        ship = Kit.SpawnShip(ShowShips.Grinder(), "Grinder ship", W(-2.5f, -2.5f, z), Quaternion.identity);
        Kit.SpawnBody(ShowBodies.Rock(RockMass, "grind"), "Rock", W(0f, 0f, RockZ), Random.rotation, Vector3.zero, new Vector3(0f, 6f, 2f), true);
    }

    public override void Begin() { z = -5f; }

    public override void Tick(float t)
    {
        if (ship == null) return;
        if (t > 0.5f) z += (z < MouthAt ? FastSpeed : GrindSpeed) * Time.deltaTime;
        ship.PlaceAt(W(-2.5f, -2.5f, z), Quaternion.identity);
        ship.Thrust(Vector3.forward, t > 0.5f ? (z < MouthAt ? 0.5f : 0.12f) : 0f);
    }
}
