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
        Ship ship = Pilot.Ship;
        Player player = Player.Active;
        if (ship == null || player == null || player.State.GalaxySeed == 0) return "no ship or no galaxy yet";
        var generator = new AsteroidGenerator(player.State.GalaxySeed);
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

    /// <summary>
    /// Moves the player's ship to Gap metres from the surface of the Nth nearest (or, if Heaviest, Nth heaviest) moon (or planet, if Planet), stopped and facing it: a place
    /// to look at a body from, or to fly into its load range from. Returns what it did.
    /// </summary>
    public static string JumpToBigBody(bool planet, float gap = 2500f, int nth = 0, bool heaviest = false)
    {
        Ship ship = Pilot.Ship;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (ship == null || streamer == null || streamer.BigBodies == null) return "no ship or no galaxy yet";
        GalacticPosition from = WorldOrigin.ToGalactic(ship.transform.position);
        Long3 home = GalaxyLayout.CellOf(from.Sector);
        var found = new System.Collections.Generic.List<(double surface, GeneratedAsteroid body)>();
        for (long x = -2; x <= 2; x++)
            for (long y = -2; y <= 2; y++)
                for (long z = -2; z <= 2; z++)
                    foreach (GeneratedAsteroid body in streamer.BigBodies.BodiesOfCell(home + new Long3(x, y, z)))
                        if ((BigBodyLayout.KindOf(body.Mass) == BigBodyKind.Planet) == planet && !streamer.Records.IsConsumed(body.Id))
                            found.Add(((body.Position - from).Length - BodyResolution.RadiusOfMass(body.Mass), body));
        if (found.Count == 0) return "no " + (planet ? "planet" : "moon") + " within two cells";
        if (heaviest) found.Sort((a, b) => b.body.Mass.CompareTo(a.body.Mass)); // else nearest first
        else found.Sort((a, b) => a.surface.CompareTo(b.surface));
        GeneratedAsteroid target = found[System.Math.Min(nth, found.Count - 1)].body;
        GalacticPosition shipAt = target.Position + new Double3(0, 0, -(gap + BodyResolution.RadiusOfMass(target.Mass)));
        Rigidbody rb = ship.GetComponent<Rigidbody>();
        Vector3 at = WorldOrigin.ToUnity(shipAt);
        rb.position = at;
        ship.transform.position = at;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        Quaternion facing = Quaternion.LookRotation(Vector3.forward, Vector3.up);
        rb.rotation = facing;
        ship.transform.rotation = facing;
        return $"jumped {gap:0} m from the surface of {target.Id} ({BigBodyLayout.KindOf(target.Mass)}, {target.Mass:0} Mass, radius {BodyResolution.RadiusOfMass(target.Mass):0} m, " +
               $"bound {target.BoundingRadius:0} m, spacing {target.Spacing}) at {target.Position}; {found.Count} like it in range";
    }
}
