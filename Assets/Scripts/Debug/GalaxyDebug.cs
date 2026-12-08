using UnityEngine;

/// <summary>Debug helpers for checking generation in Play (not part of the game). Call them from a script eval.</summary>
public static class GalaxyDebug
{
    /// <summary>
    /// Moves the player's ship next to the densest bit of field found within Radius sectors of home: Distance metres from the asteroid with
    /// the most neighbours within 300 m, stopped and facing it. The origin follows at the next physics step. Returns what it did.
    /// </summary>
    public static string JumpToField(int radius = 3, float distance = 120f)
    {
        PlayerShip ship = PlayerShip.Active;
        if (ship == null || ship.State == null || ship.State.GalaxySeed == 0) return "no ship or no galaxy yet";
        var generator = new AsteroidGenerator(ship.State.GalaxySeed);
        var all = new System.Collections.Generic.List<GeneratedAsteroid>();
        for (long x = -radius; x <= radius; x++)
            for (long y = -radius; y <= radius; y++)
                for (long z = -radius; z <= radius; z++)
                    all.AddRange(generator.Generate(new Long3(x, y, z)));
        if (all.Count == 0) return "no asteroids within " + radius + " sectors";

        int best = -1, bestCount = -1;
        for (int i = 0; i < all.Count; i++)
        {
            int count = 0;
            foreach (GeneratedAsteroid other in all)
                if (GalacticPosition.Distance(all[i].Position, other.Position) < 300) count++;
            if (count > bestCount) { bestCount = count; best = i; }
        }
        GeneratedAsteroid target = all[best];
        GalacticPosition shipAt = target.Position + new Double3(0, 0, -(distance + target.BoundingRadius));
        Rigidbody body = ship.GetComponent<Rigidbody>();
        Vector3 at = WorldOrigin.ToUnity(shipAt);
        body.position = at;
        ship.transform.position = at;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        Quaternion facing = Quaternion.LookRotation(Vector3.forward, Vector3.up);
        body.rotation = facing;
        ship.transform.rotation = facing;
        return $"{all.Count} asteroids within {radius} sectors; jumped beside {target.Id} ({target.Mass:0} Mass, {bestCount - 1} neighbours " +
               $"within 300 m) at {target.Position}, {GalacticPosition.Distance(target.Position, GalacticPosition.Zero):0} m from home";
    }
}
