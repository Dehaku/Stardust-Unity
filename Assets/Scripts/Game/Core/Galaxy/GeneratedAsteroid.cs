using System;

/// <summary>A rotation as a quaternion, in floats (Core has no Unity types).</summary>
public readonly struct Quat4
{
    public readonly float X, Y, Z, W;
    public Quat4(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
    public static readonly Quat4 Identity = new Quat4(0f, 0f, 0f, 1f);
}

/// <summary>
/// One asteroid the generator made: where it is, how big, what it is made of and how it is shaped. Everything here follows from the galaxy
/// seed and the asteroid's own cell, so the same seed always gives the same asteroid with the same BodyId.
/// </summary>
public readonly struct GeneratedAsteroid
{
    public readonly BodyId Id;
    public readonly GalacticPosition Position;
    /// <summary>The Mass it is meant to have (the counted Mass of the finished body comes out near it).</summary>
    public readonly double Mass;
    /// <summary>The furthest its shape reaches from its centre, in metres. Surfaces are always at least GalaxyRules.MinGap apart by this.</summary>
    public readonly float BoundingRadius;
    /// <summary>Voxel spacing in metres (BodyResolution.SpacingFor).</summary>
    public readonly float Spacing;
    /// <summary>The field's family: shared by every asteroid of the field.</summary>
    public readonly AsteroidFamily Family;
    /// <summary>Which of the family's elements this asteroid has (bit i is the family's element i).</summary>
    public readonly byte ElementMask;
    /// <summary>Seeds for the shape's noise and the makeup's variation.</summary>
    public readonly ulong ShapeSeed, PaletteSeed;
    /// <summary>How far the noise pushes the surface, as a fraction of the radius, and how many lumps fit around it.</summary>
    public readonly float LumpFraction, LumpFrequency;
    public readonly Quat4 Rotation;
    /// <summary>Spin in degrees a second about each axis. Zero for the nine in ten that sit still.</summary>
    public readonly Double3 Spin;

    public GeneratedAsteroid(BodyId id, GalacticPosition position, double mass, float boundingRadius, float spacing, AsteroidFamily family, byte elementMask,
                             ulong shapeSeed, ulong paletteSeed, float lumpFraction, float lumpFrequency, Quat4 rotation, Double3 spin)
    {
        Id = id; Position = position; Mass = mass; BoundingRadius = boundingRadius; Spacing = spacing; Family = family; ElementMask = elementMask;
        ShapeSeed = shapeSeed; PaletteSeed = paletteSeed; LumpFraction = lumpFraction; LumpFrequency = lumpFrequency; Rotation = rotation; Spin = spin;
    }

    public bool Spins => Spin.SqrLength > 0.0;

    /// <summary>The voxel volume and shape this asteroid is made with.</summary>
    public BodyLayout Layout => BodyResolution.LayoutFor(Mass, LumpFraction, Spacing);

    /// <summary>What it is made of.</summary>
    public AsteroidMakeup Makeup() => Family.MakeupFor(PaletteSeed);

    /// <summary>Everything needed to build the body, so it can be built again later without the generator (see BodySpec).</summary>
    public BodySpec ToSpec()
    {
        BodyLayout layout = Layout;
        AsteroidMakeup makeup = Makeup();
        Matter[] palette = makeup.Palette();
        var matter = new int[palette.Length];
        for (int i = 0; i < matter.Length; i++) matter[i] = (int)palette[i];
        return new BodySpec
        {
            mass = (float)Mass,
            spacing = (float)Spacing,
            bodySize = (float)layout.BodySize,
            radiusFraction = (float)layout.RadiusFraction,
            lumpiness = (float)layout.AmplitudeFraction,
            lumpFrequency = LumpFrequency,
            detailLayers = GalaxyRules.DetailLayersFor(LumpFraction),
            palette = matter,
            richness = makeup.PaletteRichness(),
            worldSeed = "gen-" + ShapeSeed.ToString("x16"),
        };
    }
}

/// <summary>
/// Everything needed to build a body's voxels again: its volume and shape, its palette with each matter's richness, and the seed its noise is
/// made from. A generated asteroid has one, and a saved one carries its own, so a body loads the same way it was generated even if the
/// generator's rules change later. Serializable so it can go in a save file.
/// </summary>
[Serializable]
public sealed class BodySpec
{
    /// <summary>The Mass it was meant to have.</summary>
    public float mass;
    /// <summary>Voxel spacing, metres.</summary>
    public float spacing;
    /// <summary>Width of the whole body's volume, metres.</summary>
    public float bodySize;
    /// <summary>Body Shape's Radius and Lumpiness (fractions of bodySize), Lump Frequency and Detail Layers.</summary>
    public float radiusFraction, lumpiness, lumpFrequency;
    public int detailLayers;
    /// <summary>Matter per palette slot (slot 0 is the natural material) and each slot's richness (1 is the ore's usual share).</summary>
    public int[] palette;
    public float[] richness;
    /// <summary>The World Generator's seed: the same text gives the same shape and the same ore veins.</summary>
    public string worldSeed;

    /// <summary>A body can be made from this: a size, a voxel size and at least one material (a damaged save may lack them).</summary>
    public bool Usable => bodySize > 0f && !float.IsInfinity(bodySize) && spacing > 0f && !float.IsInfinity(spacing) && palette != null && palette.Length > 0;

    /// <summary>The furthest the shape reaches from the body's centre, in metres (the rule BodyLayout.BoundingRadius follows).</summary>
    public float BoundingRadius => (radiusFraction + (float)BodyResolution.NoiseReach * lumpiness) * bodySize + (float)BodyResolution.SurfaceReachVoxels * spacing;
    /// <summary>The shape's own radius before noise, in metres.</summary>
    public float Radius => radiusFraction * bodySize;
}
