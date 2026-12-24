using System;

/// <summary>
/// How a body's Mass becomes voxels. One rule gives every body its voxel spacing from its Mass, so any system that makes a body (the
/// generator, the Charge launcher breaking chunks off, a split) uses the same one, and the voxel count stays bounded however big the body is.
///
/// Density is 10 Mass per cubic metre (BODIES.md), so a body shaped like a sphere has a radius of (Mass x 0.024) to the power of one third.
/// Spacing is 0.5 m for every asteroid (up to Mass 100,000, a sphere 13 m in radius), then grows in step with the radius so a body is
/// never more than about VoxelsPerRadius voxels from centre to surface: a moon of 100 million Mass gets about 5 m, a planet of 100 billion
/// about 50 m.
/// </summary>
public static class BodyResolution
{
    /// <summary>Mass of one cubic metre of solid rock.</summary>
    public const double MassPerCubicMetre = 10.0;
    /// <summary>The finest voxel spacing: every asteroid uses it.</summary>
    public const double AsteroidSpacing = 0.5;
    /// <summary>The most voxels from centre to surface a body's sphere gets before its spacing widens.</summary>
    public const double VoxelsPerRadius = 28.0;
    /// <summary>Most voxels along one side of a chunk (Asteroid Poly's Max Chunk Voxels): a bigger body is a grid of chunks.</summary>
    public const int MaxChunkVoxels = 64;
    /// <summary>The smallest body volume, in voxels along a side.</summary>
    public const int MinVoxelsAcross = 8;
    /// <summary>Noise layers in a generated shape. Each adds half the reach of the one before (the planet pass's gain).</summary>
    public const int DetailLayers = 3;
    /// <summary>How far past its radius the noise can push a shape, in units of its first layer's amplitude: 1 + 1/2 + 1/4.</summary>
    public const double NoiseReach = 1.75;
    /// <summary>How far the soft edge of the density reaches past the shape's radius, in voxels (the surface is drawn where the density falls to half).</summary>
    public const double SurfaceReachVoxels = 0.75;
    /// <summary>Voxels kept clear between the furthest the shape reaches and the edge of the body's volume.</summary>
    public const double EdgeVoxels = 2.0;
    /// <summary>
    /// The shape's radius is this many voxels smaller than a sphere of the Mass would have, because the soft edge of the density (the surface
    /// is drawn where it falls to half) adds about that much rock all round. Measured in Play: with it, the counted Mass of finished bodies is
    /// within a few percent of the Mass asked for; without it, 60 percent over at Mass 60 and 8 percent over at Mass 17,000.
    /// </summary>
    public const double SoftEdgeVoxels = 0.4;

    /// <summary>The radius of a sphere of this Mass, in metres.</summary>
    public static double RadiusOfMass(double mass) => Math.Cbrt(Math.Max(0.0, mass) * 3.0 / (4.0 * Math.PI * MassPerCubicMetre));

    /// <summary>The Mass of a sphere of this radius.</summary>
    public static double MassOfRadius(double radius) => 4.0 / 3.0 * Math.PI * radius * radius * radius * MassPerCubicMetre;

    /// <summary>The voxel spacing a body of this Mass is made at, in metres (see the class summary).</summary>
    public static double SpacingFor(double mass) => Quantize(Math.Max(AsteroidSpacing, RadiusOfMass(mass) / VoxelsPerRadius));

    /// <summary>The finest voxels a tool's dig gets on a body with wide ones, in metres (LocalDetail), and the most halvings to get there (a planet's 50 m).</summary>
    public const double FinestDug = 0.4;
    public const int MostHalvings = 6;

    /// <summary>How many times voxels this wide (metres) are halved where a tool digs: to between 0.4 and 0.8 m, about an asteroid's own. An asteroid's are not.</summary>
    public static int HalvingsFor(double spacing)
    {
        int halvings = 0;
        while (halvings < MostHalvings && spacing * 0.5 >= FinestDug * 0.99) { spacing *= 0.5; halvings++; }
        return halvings;
    }

    static double Quantize(double spacing)
    {
        if (spacing <= 2.0) return Math.Round(spacing / 0.05) * 0.05;
        if (spacing <= 10.0) return Math.Round(spacing / 0.1) * 0.1;
        if (spacing <= 100.0) return Math.Round(spacing / 0.5) * 0.5;
        return Math.Round(spacing);
    }

    /// <summary>
    /// The volume, shape and chunk grid for a body of this Mass at this spacing. lumpFraction is how far the noise pushes the surface in and
    /// out, as a fraction of the body's radius. The volume is the spacing times a power of two (Asteroid Poly snaps it), big enough for
    /// everything the shape can reach plus a margin.
    /// </summary>
    public static BodyLayout LayoutFor(double mass, double lumpFraction, double spacing)
    {
        double radius = Math.Max(RadiusOfMass(mass) - SoftEdgeVoxels * spacing, spacing);
        double amplitude = Math.Max(0.0, lumpFraction) * radius;
        double reach = radius + NoiseReach * amplitude + SurfaceReachVoxels * spacing;
        double needed = 2.0 * (reach + EdgeVoxels * spacing);
        int voxels = MinVoxelsAcross;
        while (voxels * spacing < needed && voxels < (1 << 14)) voxels *= 2;
        return new BodyLayout(spacing, voxels, radius, amplitude, reach);
    }
}

/// <summary>A body's voxel volume and shape, from BodyResolution.LayoutFor.</summary>
public readonly struct BodyLayout
{
    /// <summary>Metres between voxels.</summary>
    public readonly double Spacing;
    /// <summary>Voxels along one side of the whole body (a power of two).</summary>
    public readonly int VoxelsAcross;
    /// <summary>The shape's radius before noise, in metres.</summary>
    public readonly double Radius;
    /// <summary>How far the first noise layer pushes the surface in and out, in metres.</summary>
    public readonly double Amplitude;
    /// <summary>The furthest the shape can reach from its centre, in metres: its bounding radius.</summary>
    public readonly double BoundingRadius;

    public BodyLayout(double spacing, int voxelsAcross, double radius, double amplitude, double boundingRadius)
    {
        Spacing = spacing; VoxelsAcross = voxelsAcross; Radius = radius; Amplitude = amplitude; BoundingRadius = boundingRadius;
    }

    /// <summary>Width of the whole body's volume, in metres.</summary>
    public double BodySize => Spacing * VoxelsAcross;
    /// <summary>Chunks along each side: the body is split into a grid of chunks no wider than BodyResolution.MaxChunkVoxels.</summary>
    public int ChunksPerAxis => Math.Max(1, VoxelsAcross / BodyResolution.MaxChunkVoxels);
    /// <summary>The shape's radius as a fraction of the body's size (Body Shape's Radius).</summary>
    public double RadiusFraction => Radius / BodySize;
    /// <summary>The noise amplitude as a fraction of the body's size (Body Shape's Lumpiness).</summary>
    public double AmplitudeFraction => Amplitude / BodySize;
}
