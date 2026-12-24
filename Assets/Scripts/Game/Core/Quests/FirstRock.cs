using System;

/// <summary>
/// The rock every new First Hour game has near its start, so the goal that asks for one never sends the player searching: about 200 Mass (Clamp 1 moves it
/// easily, and it fits the grinder's mouth), about 300 m out, still, and made of what the field round the start is made of. The generator knows nothing of
/// it: it is a body record of the new world, saved and used up like any other body the player has touched.
/// </summary>
public static class FirstRock
{
    public const double Mass = 200.0, Distance = 300.0;
    /// <summary>Room kept to a station's middle and to the surface of any other asteroid, in metres.</summary>
    public const double StationRoom = 130.0, RockRoom = 45.0;
    /// <summary>A round shape: a lumpy one of this Mass could be wider than the grinder's mouth.</summary>
    const float Lumps = 0.12f, LumpFrequency = 1.5f;

    /// <summary>Directions to try, ahead of the start first (the ships face +Z), then round it.</summary>
    static readonly Double3[] directions =
    {
        new Double3(-0.25, -0.1, 1), new Double3(0.2, -0.25, 1), new Double3(-0.5, 0.1, 1), new Double3(-0.1, -0.5, 1), new Double3(-0.7, -0.4, 1),
        new Double3(0.4, -0.7, 1), new Double3(-0.8, 0.5, 0.8), new Double3(0.1, -1, 0.4), new Double3(-0.1, 1, 0.1), new Double3(0.8, -0.8, -0.2),
        new Double3(-0.3, 0.2, -1), new Double3(0.4, 0.3, -1), new Double3(0.2, -0.6, -1), new Double3(-0.6, 0.8, -0.6), new Double3(0.7, 0.7, -0.7),
    };

    /// <summary>Where to put it, or null when every place tried is taken. The start is at the middle of the home sector (galactic zero).</summary>
    public static GalacticPosition? Place(Func<GalacticPosition, double, bool> anyRockWithin)
    {
        for (int ring = 0; ring < 3; ring++)
            foreach (Double3 d in directions)
            {
                Double3 at = d * ((Distance + 40.0 * ring) / d.Length);
                if (NearStation(at)) continue;
                var place = new GalacticPosition(Long3.Zero, at);
                if (anyRockWithin == null || !anyRockWithin(place, RockRoom)) return place;
            }
        return null;
    }

    static bool NearStation(Double3 at)
    {
        foreach (Double3 s in GalaxyRules.HomeStations) if ((at - s).Length < StationRoom) return true;
        return false;
    }

    /// <summary>The rock's record for a new world, or null when it has no place or no field to take after. Id is the new body's id.</summary>
    public static BodyRecord Make(AsteroidGenerator generator, Func<Long3, BodyId> newId)
    {
        GalacticPosition? place = Place(generator.AnyWithin);
        if (place == null) return null;
        GeneratedAsteroid[] around = generator.Generate(Long3.Zero);
        if (around.Length == 0) return null;
        // Takes after the nearest asteroid of the field: its family, and its own mix of it.
        GeneratedAsteroid like = around[0];
        foreach (GeneratedAsteroid a in around)
            if (GalacticPosition.Distance(a.Position, place.Value) < GalacticPosition.Distance(like.Position, place.Value)) like = a;
        BodyId id = newId(place.Value.Sector);
        var rock = new GeneratedAsteroid(id, place.Value, Mass, 0f, (float)BodyResolution.SpacingFor(Mass), like.Family, like.ElementMask,
                                         SeedHash.Combine(like.ShapeSeed, 0x46495253), like.PaletteSeed, Lumps, LumpFrequency, Quat4.Identity, Double3.Zero);
        return new BodyRecord { Id = id, Position = place.Value, Rotation = Quat4.Identity, HasVoxels = false, Spec = rock.ToSpec() };
    }
}
