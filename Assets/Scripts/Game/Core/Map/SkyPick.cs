using System;

/// <summary>
/// Which body the pointer is on in the flight view, from directions alone: bodies are drawn anywhere from true to squeezed close (far stand-ins, stars),
/// but always the right way off and the right size in the sky. The nearest one the pointer is really on wins; with none, the one it misses by least, if
/// that is only a few pixels (a far moon is a dot).
/// </summary>
public struct SkyPick
{
    /// <summary>How far off the edge of a body the pointer may be, and the least a body must look across to be pointed at, in pixels.</summary>
    public const double SlackPixels = 7.0, LeastPixels = 0.7;

    readonly Double3 way;
    readonly double radiansPerPixel;
    /// <summary>How far off the winner's surface is (infinite with none yet).</summary>
    public double Distance;
    bool on;
    double miss;

    /// <summary>Way: from the eye through the pointer (any length). RadiansPerPixel: at the middle of the view.</summary>
    public SkyPick(Double3 way, double radiansPerPixel)
    {
        this.way = way.Normalized; this.radiansPerPixel = Math.Max(1e-9, radiansPerPixel);
        Distance = double.PositiveInfinity; on = false; miss = double.PositiveInfinity;
    }

    /// <summary>The pointer is really on the winner, not just beside it.</summary>
    public bool On => on;

    /// <summary>Something solid the pointer is on, found exactly some other way (a raycast), this many metres off. True when it is the winner so far.</summary>
    public bool OfferHit(double distance)
    {
        if (on && distance >= Distance) return false;
        on = true; miss = 0.0; Distance = distance;
        return true;
    }

    /// <summary>
    /// A round body: its centre from the eye, and its radius, in metres. Exact false for a sphere that is only about where the body is (a rock whose real
    /// shape a raycast has already missed): it can only be the one missed by least. True when it is the winner so far.
    /// </summary>
    public bool Offer(Double3 toCentre, double radius, bool exact = true)
    {
        double far = toCentre.Length;
        if (far <= radius || far <= 0.0) return false; // the eye is inside it
        double size = Math.Asin(Math.Min(1.0, radius / far));
        if (2.0 * size < LeastPixels * radiansPerPixel) return false; // too small to be seen
        double along = way.Dot(toCentre), across = Math.Sqrt(Math.Max(0.0, far * far - along * along));
        double off = Math.Atan2(across, along) - size, gap = far - radius;
        if (off <= 0.0 && exact) return OfferHit(gap);
        off = Math.Max(0.0, off);
        if (on || off > SlackPixels * radiansPerPixel || off > miss || (off == miss && gap >= Distance)) return false;
        miss = off; Distance = gap;
        return true;
    }
}
