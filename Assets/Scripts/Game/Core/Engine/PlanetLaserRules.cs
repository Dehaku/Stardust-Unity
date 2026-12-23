using System;

/// <summary>
/// The planet laser's rules (ENDGAME.md): the big laser of the Celestial Engine's site, called down at any range by a ship's Laser cutter used as a beacon.
/// It cuts along the beacon's plane, or dices: four planes along the beam, two each way, so a body comes apart into up to nine long pieces. Plain C#.
/// </summary>
public static class PlanetLaserRules
{
    /// <summary>How far a beacon can mark a body from, in metres (the ship's own beam reaches 80).</summary>
    public const float BeaconRange = 1500f;
    /// <summary>Seconds before it can be called again, after a cut and after dicing.</summary>
    public const float CutRecharge = 8f, DiceRecharge = 30f;
    /// <summary>Square metres it burns through a second, and the least and most seconds a cut takes.</summary>
    public const float AreaRate = 4000f, LeastSeconds = 1.2f, MostSeconds = 5f;

    public static float SecondsFor(float area) => Math.Max(LeastSeconds, Math.Min(MostSeconds, area / AreaRate));

    /// <summary>How far the rock of a section reaches along a direction in its plane (a unit vector in the section's own coordinates); false with no rock.</summary>
    public static bool Spread(LaserSection section, float x, float y, out float least, out float most)
    {
        least = float.MaxValue; most = float.MinValue;
        if (section == null) return false;
        for (int j = 0; j < section.Height; j++)
            for (int i = 0; i < section.Width; i++)
            {
                if (!section.IsRock(i, j)) continue;
                float d = (section.X0 + (i + 0.5f) * section.Cell) * x + (section.Y0 + (j + 0.5f) * section.Cell) * y;
                if (d < least) least = d;
                if (d > most) most = d;
            }
        return most >= least;
    }

    /// <summary>Where the two cuts of one direction go: at the thirds.</summary>
    public static (float first, float second) Thirds(float least, float most) => (least + (most - least) / 3f, most - (most - least) / 3f);
}
