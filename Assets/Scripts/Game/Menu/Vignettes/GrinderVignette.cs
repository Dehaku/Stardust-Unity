using UnityEngine;

/// <summary>
/// A grinder ship eats an asteroid. The 5 x 5 x 5 Grinder (the real one: it melts the rock in its zone into the ship's storage bay, with the
/// glow and the matter streaming in) is flown slowly into a small rock, fast to begin with and slower once the rock is in its mouth.
/// </summary>
public class GrinderVignette : Vignette
{
    const float RockMass = 450f, RockZ = 9f;
    /// <summary>Speeds in m/s: open space, and once the rock is in the mouth.</summary>
    const float FastSpeed = 2.4f, GrindSpeed = 0.7f;
    /// <summary>The ship's origin Z, in stage space, at which its mouth reaches the rock (the mouth is 5 m from the origin).</summary>
    const float MouthAt = 3.5f;

    ShowShip ship;
    float z = -7f;

    public override string Caption => "Grind asteroids into cargo";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(28f, 10f, -12f), new Vector3(0f, 0f, 1f), 44f),
        new ShotKey(8f, new Vector3(25f, 8f, 12f), new Vector3(0f, 0f, 8f), 46f),
        new ShotKey(15f, new Vector3(25f, 10f, 20f), new Vector3(0f, 0f, 11f), 48f),
    };

    protected override void OnPrepare()
    {
        ship = Kit.SpawnShip(ShowShips.Grinder(), "Grinder ship", W(-2.5f, -2.5f, z), Quaternion.identity);
        Kit.SpawnBody(ShowBodies.Rock(RockMass, "grind"), "Rock", W(0f, 0f, RockZ), Random.rotation, Vector3.zero, new Vector3(0f, 6f, 2f), true);
    }

    public override void Begin() { z = -7f; }

    public override void Tick(float t)
    {
        if (ship == null) return;
        if (t > 0.5f && t < 14f) z += (z < MouthAt ? FastSpeed : GrindSpeed) * Time.deltaTime;
        ship.PlaceAt(W(-2.5f, -2.5f, z), Quaternion.identity);
        ship.Thrust(Vector3.forward, t > 0.5f ? (z < MouthAt ? 0.5f : 0.2f) : 0f);
    }
}
