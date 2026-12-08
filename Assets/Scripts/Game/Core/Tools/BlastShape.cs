using System;
using System.Collections.Generic;

/// <summary>One sphere of a blast's cluster, in the blast's own frame.</summary>
public readonly struct BlastLobe
{
    public readonly Vec3 Centre;
    public readonly float Radius;
    public BlastLobe(Vec3 centre, float radius) { Centre = centre; Radius = radius; }
}

/// <summary>
/// The rough shape a Charge blast carves: a cluster of overlapping spheres (a big middle one and several seeded lobes round it) with noise on
/// the edge, so a crater is never a clean ball. It is made in its own frame: the origin is where the charge sticks, +Y is the surface normal
/// (out of the body), and the middle of the cluster sits a little below the origin, inside the rock. Field gives the signed distance to the
/// edge (negative inside) and is the one function the crater and the thrown-out chunk are both made from, so they fit together.
///
/// The noise is made of octaves, each half the wavelength of the one before. An octave only counts as far as the voxels that sample the field
/// can show it (Field's spacing argument): a body with coarse voxels gets the big lumps, and the finer chunk made from it also gets the small ones.
/// </summary>
public sealed class BlastShape
{
    /// <summary>Noise octaves.</summary>
    public const int Octaves = 4;
    /// <summary>The first octave's wavelength and amplitude, as fractions of the blast's radius, and how much smaller each next octave's amplitude is.</summary>
    public const float FirstWavelength = 1.4f, FirstAmplitude = 0.16f, AmplitudeFalloff = 0.55f;
    /// <summary>How far down the middle sphere sits, as a fraction of the radius.</summary>
    public const float Sink = 0.35f;
    const int MinLobes = 5, MaxLobes = 7;

    readonly BlastLobe[] lobes;
    readonly uint noiseSeed;

    /// <summary>The seed the shape was made from (the same seed and radius always give the same shape).</summary>
    public ulong Seed { get; }
    /// <summary>The radius the shape is scaled by, in metres.</summary>
    public float Radius { get; }
    public IReadOnlyList<BlastLobe> Lobes => lobes;
    /// <summary>The furthest the shape can reach from its origin, in metres: the lobes' far edges plus the most the noise can add.</summary>
    public float Reach { get; }

    public BlastShape(ulong seed, float radius)
    {
        Seed = seed;
        Radius = Math.Max(0.01f, radius);
        noiseSeed = BlastNoise.Fold(seed ^ 0x6E01DEu);
        var rng = new Rng(SeedHash.Mix(seed ^ 0xB1A57EDu));

        int count = rng.Range(MinLobes, MaxLobes + 1);
        lobes = new BlastLobe[count + 1];
        var middle = new Vec3(0f, -Sink * Radius, 0f);
        lobes[0] = new BlastLobe(middle, 0.95f * Radius);
        for (int i = 1; i <= count; i++)
        {
            Double3 d = rng.Direction();
            // Lean the lobes down into the rock: half of what is above the surface would only be air.
            var dir = new Vec3((float)d.X, (float)d.Y * 0.7f - 0.25f, (float)d.Z).Normalized;
            float distance = (float)rng.Range(0.5, 0.9) * Radius;
            float radiusOf = (float)rng.Range(0.42, 0.7) * Radius;
            lobes[i] = new BlastLobe(middle + dir * distance, radiusOf);
        }

        float reach = 0f;
        foreach (BlastLobe lobe in lobes) reach = Math.Max(reach, lobe.Centre.Magnitude + lobe.Radius);
        Reach = reach + NoiseReach(Radius);
    }

    /// <summary>The most the noise can move the edge, in metres, for a radius.</summary>
    public static float NoiseReach(float radius)
    {
        float sum = 0f, a = FirstAmplitude;
        for (int k = 0; k < Octaves; k++) { sum += a; a *= AmplitudeFalloff; }
        return sum * radius;
    }

    /// <summary>The signed distance to the edge of the bare cluster (no noise), in metres: negative inside any lobe.</summary>
    public float Distance(Vec3 local)
    {
        float best = float.MaxValue;
        for (int i = 0; i < lobes.Length; i++)
        {
            float d = (local - lobes[i].Centre).Magnitude - lobes[i].Radius;
            if (d < best) best = d;
        }
        return best;
    }

    /// <summary>
    /// The noise added to the distance, in metres (positive pulls the edge in). Spacing is how far apart the voxels that sample it are: an octave
    /// with a wavelength under 2 spacings is left out, one over 4 is whole, and the ones between fade in.
    /// </summary>
    public float Noise(Vec3 local, float spacing)
    {
        float wavelength = FirstWavelength * Radius, amplitude = FirstAmplitude * Radius, sum = 0f;
        float s = Math.Max(1e-4f, spacing);
        for (int k = 0; k < Octaves; k++)
        {
            float weight = Math.Min(1f, Math.Max(0f, (wavelength / s - 2f) * 0.5f));
            if (weight <= 0f) break;
            float inv = 1f / wavelength;
            sum += amplitude * weight * BlastNoise.Value(noiseSeed + (uint)k * 7919u, local.X * inv, local.Y * inv, local.Z * inv);
            wavelength *= 0.5f;
            amplitude *= AmplitudeFalloff;
        }
        return sum;
    }

    /// <summary>The signed distance to the rough edge: negative inside the blast. Spacing is the sampling voxels' spacing (see Noise).</summary>
    public float Field(Vec3 local, float spacing) => Distance(local) + Noise(local, spacing);
}

/// <summary>A blast shape put somewhere: its pose in the body's frame.</summary>
public sealed class PlacedBlast
{
    public BlastShape Shape { get; }
    public Pose3 Pose { get; }

    public PlacedBlast(BlastShape shape, Pose3 pose) { Shape = shape; Pose = pose; }

    /// <summary>Where the charge is, in the body's frame.</summary>
    public Vec3 Origin => Pose.Origin;

    public float Field(Vec3 frame, float spacing) => Shape.Field(Pose.ToLocal(frame), spacing);

    /// <summary>The box round the whole shape, in the body's frame.</summary>
    public void Bounds(ref Vec3 min, ref Vec3 max, bool first)
    {
        float noise = BlastShape.NoiseReach(Shape.Radius);
        foreach (BlastLobe lobe in Shape.Lobes)
        {
            Vec3 c = Pose.ToOuter(lobe.Centre);
            float r = lobe.Radius + noise;
            var lo = new Vec3(c.X - r, c.Y - r, c.Z - r);
            var hi = new Vec3(c.X + r, c.Y + r, c.Z + r);
            if (first) { min = lo; max = hi; first = false; continue; }
            min = new Vec3(Math.Min(min.X, lo.X), Math.Min(min.Y, lo.Y), Math.Min(min.Z, lo.Z));
            max = new Vec3(Math.Max(max.X, hi.X), Math.Max(max.Y, hi.Y), Math.Max(max.Z, hi.Z));
        }
    }
}

/// <summary>
/// One or more blasts that go off together (charges whose blasts overlap): the region is the union of their shapes. This is what a crater is
/// carved by, what the chunk is made from, and what the ship's parts are tested against.
/// </summary>
public sealed class BlastField
{
    readonly PlacedBlast[] blasts;

    public IReadOnlyList<PlacedBlast> Blasts => blasts;

    public BlastField(IEnumerable<PlacedBlast> placed)
    {
        blasts = new List<PlacedBlast>(placed).ToArray();
        if (blasts.Length == 0) throw new ArgumentException("A blast field needs at least one blast.");
    }

    public BlastField(PlacedBlast blast) : this(new[] { blast }) { }

    /// <summary>The signed distance to the union's edge (the nearest blast's), negative inside.</summary>
    public float Field(Vec3 frame, float spacing)
    {
        float best = float.MaxValue;
        for (int i = 0; i < blasts.Length; i++)
        {
            float f = blasts[i].Field(frame, spacing);
            if (f < best) best = f;
        }
        return best;
    }

    /// <summary>The box that holds every blast, in the body's frame.</summary>
    public void Bounds(out Vec3 min, out Vec3 max)
    {
        min = max = Vec3.Zero;
        for (int i = 0; i < blasts.Length; i++) blasts[i].Bounds(ref min, ref max, i == 0);
    }
}

