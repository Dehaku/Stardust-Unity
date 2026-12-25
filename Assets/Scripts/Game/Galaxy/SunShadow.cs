using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What stands between a place and a star (SunShade): planets, moons and gas giants shade it from the star's light and heat, and big rocks shelter it
/// from a flare as well. Everything is measured in galactic doubles from where things are now, so an origin shift changes nothing. Main thread only.
/// </summary>
public static class SunShadow
{
    const float LookSeconds = 0.25f;
    /// <summary>Rocks further than this can't cover the sun; smaller ones than this (or than the ship) are no shelter.</summary>
    const double RockReach = 1200.0;
    const float LeastRock = 10f;

    static readonly List<(GalacticPosition At, double Radius)> big = new List<(GalacticPosition, double)>();
    static readonly List<GasGiant> giants = new List<GasGiant>();
    static readonly List<StreamRock> rocks = new List<StreamRock>();
    static float lookedAt = float.NegativeInfinity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { big.Clear(); lookedAt = float.NegativeInfinity; }

    static void Look()
    {
        if (Time.unscaledTime >= lookedAt && Time.unscaledTime - lookedAt < LookSeconds) return;
        lookedAt = Time.unscaledTime;
        big.Clear();
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || !streamer.Initialised) return;
        streamer.BigBodiesInto(big);
        Transform focus = WorldOrigin.CurrentFocus;
        if (Envelopes.GasGiants == null || focus == null) return;
        giants.Clear();
        // (In a solar system a giant far out can still be bigger in the sky than the sun.)
        Envelopes.GasGiants.GiantsNear(WorldOrigin.ToGalactic(focus.position), Envelopes.GasGiants.HasSystems ? 200000.0 : 60000.0, giants);
        foreach (GasGiant g in giants) big.Add((g.Centre, g.Radius));
    }

    /// <summary>The share of a star's disc that planets, moons and gas giants hide from a place, 0 to 1.</summary>
    public static float Hidden(GalacticPosition at, GalacticPosition starAt, double starRadius)
    {
        Look();
        Double3 toStar = starAt - at;
        double open = 1.0;
        for (int i = 0; i < big.Count && open > 0.001; i++)
        {
            Double3 to = big[i].At - at;
            if (to.Dot(toStar) <= 0) continue;
            // Down in a valley or a dug hole the ground still only hides what is below the horizon.
            open *= 1.0 - SunShade.Hidden(toStar, starRadius, to, System.Math.Min(big[i].Radius, to.Length * 0.985));
        }
        return (float)(1.0 - open);
    }

    public static float Hidden(GalacticPosition at, Star star) => star == null ? 0f : Hidden(at, star.Centre, star.Radius);

    /// <summary>The same for a ship of this radius in a flare: big rocks near it count too, if they are as big as it is.</summary>
    public static float Sheltered(GalacticPosition at, Star star, float shipRadius)
    {
        if (star == null) return 0f;
        double open = 1.0 - Hidden(at, star);
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || open <= 0.001) return (float)(1.0 - open);
        streamer.RocksNear(at, RockReach, rocks);
        Double3 toStar = star.Centre - at;
        float least = Mathf.Max(LeastRock, shipRadius);
        foreach (StreamRock r in rocks)
        {
            if (r.Radius < least) continue;
            Double3 to = r.Position - at;
            if (to.Dot(toStar) <= 0) continue;
            open *= 1.0 - SunShade.Hidden(toStar, star.Radius, to, System.Math.Min(r.Radius * 0.9, to.Length * 0.985));
        }
        return (float)(1.0 - open);
    }
}
