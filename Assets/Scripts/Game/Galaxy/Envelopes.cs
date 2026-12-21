using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The game's way to the envelope bodies (BodyEnvelope): the stars of the galaxy being played (a StarLayout for AsteroidStreamer's seed),
/// and later the gas giants. Ship heat, solar power, Scoops, the sun view and the HUD all ask here. Main thread only (StarLayout caches);
/// generators off the main thread use StarLayout's static, cache-free queries instead.
/// </summary>
public static class Envelopes
{
    static StarLayout stars;
    static long starsSeed;

    /// <summary>The stars of the galaxy being played, or null before the galaxy's seed is known.</summary>
    public static StarLayout Stars
    {
        get
        {
            AsteroidStreamer streamer = AsteroidStreamer.Active;
            if (streamer == null || streamer.Seed == 0) return null;
            if (stars == null || starsSeed != streamer.Seed) { stars = new StarLayout(streamer.Seed); starsSeed = streamer.Seed; }
            return stars;
        }
    }

    static GasGiantLayout giants;
    static long giantsSeed;

    /// <summary>The gas giants of the galaxy being played (same seed as the stars), or null before the galaxy's seed is known. Main thread only.</summary>
    public static GasGiantLayout GasGiants
    {
        get
        {
            AsteroidStreamer streamer = AsteroidStreamer.Active;
            if (streamer == null || streamer.Seed == 0) return null;
            if (giants == null || giantsSeed != streamer.Seed) { giants = new GasGiantLayout(streamer.Seed); giantsSeed = streamer.Seed; }
            return giants;
        }
    }

    /// <summary>Every envelope body (stars and gas giants) whose reach covers a galactic position, into a list (cleared first).</summary>
    public static void Near(GalacticPosition at, List<EnvelopeBody> into)
    {
        into.Clear();
        Stars?.Near(at, into);
        GasGiants?.Near(at, into);
    }

    /// <summary>Every envelope body whose reach covers a Unity world position.</summary>
    public static void Near(Vector3 world, List<EnvelopeBody> into) => Near(WorldOrigin.ToGalactic(world), into);

    /// <summary>The nearest star to a galactic position (in the star cells around it), or null.</summary>
    public static Star NearestStar(GalacticPosition at) => Stars?.Nearest(at);

    /// <summary>The nearest gas giant (by cloud tops) to a galactic position, in the star cells around it, or null.</summary>
    public static GasGiant NearestGasGiant(GalacticPosition at) => GasGiants?.Nearest(at);
}
