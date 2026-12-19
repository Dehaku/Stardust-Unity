using System;
using System.Collections.Generic;

/// <summary>
/// What the envelope bodies near a position (BodyEnvelope, usually found with StarLayout.Near) add up to there: the hottest environment
/// and which way it is, the strongest light and which way, and what one Scoop gathers each second. Directions are galactic (unit Double3s
/// from the position toward the body's centre); turn them into a ship's frame before measuring exposure. Plain C#, tested in EditMode.
///
/// Starlight is the sum of every star in view lighting a panel: each star adds BodyEnvelope.Starlight at its distance (the old close-in
/// value inside its LightRange, inverse square beyond), faded out over the last StarlightFade of StarlightRange so a star leaving view does not
/// make the power jump, in its own direction, so panels facing different stars add up. Typical numbers (Yellow, LightRange 60 km): 1.0 base
/// within 60 km, 0.25 at 120 km, 0.09 at 200 km; the start (a yellow star 20 to 40 km from the surface) is the same as the single-star model
/// plus whatever other stars add (a few tenths at most).
/// </summary>
public static class EnvelopeRules
{
    /// <summary>How strongly a sun-facing face is pulled toward the environment's temperature: kW per °C per square metre of exposed, square-on face.</summary>
    public const float SunKWPerCPerSquareMetre = 0.1f;
    /// <summary>What a fully exposed Scoop gathers anywhere in open space, Mass a second (TraceMix).</summary>
    public const double TraceScoopRate = 0.002;
    /// <summary>Open space's trace matter.</summary>
    public static readonly KeyValuePair<Matter, float>[] TraceMix =
        { new KeyValuePair<Matter, float>(Matter.Hydrogen, 0.75f), new KeyValuePair<Matter, float>(Matter.Helium, 0.25f) };

    /// <summary>How far a star must be (its surface from the ship) to count as light: the same as the sun view (SunView.ViewRange).</summary>
    public const double StarlightRange = 200000.0;
    /// <summary>A star's light fades to nothing over this last stretch of StarlightRange.</summary>
    public const double StarlightFade = 50000.0;
    /// <summary>A star lighting less than this (times a panel's output) is dropped.</summary>
    public const double MinStarlight = 0.002;
    /// <summary>The most stars Starlight keeps (the strongest ones), so exposure stays cheap.</summary>
    public const int MaxLights = 12;

    /// <summary>One star's light at a position: which star, the unit galactic direction toward it, and how strong (a multiplier of a panel's output).</summary>
    public readonly struct StarLight
    {
        public readonly long Id;
        public readonly Double3 Toward;
        public readonly double Strength, Distance;
        public StarLight(long id, Double3 toward, double strength, double distance) { Id = id; Toward = toward; Strength = strength; Distance = distance; }
    }

    static readonly Comparison<StarLight> Strongest = (a, b) => b.Strength.CompareTo(a.Strength);

    /// <summary>
    /// Every light-giving body in range lit up at a position: into (cleared first) goes each one's direction and strength, strongest first, at most
    /// max of them (and none weaker than MinStarlight). Returns the total strength of those kept: what a panel facing each star square on would
    /// make, as a multiple of its output, when added up. 0 when nothing is in range. Positions are galactic, so far stars are exact.
    /// </summary>
    public static double Starlight(GalacticPosition at, IReadOnlyList<EnvelopeBody> bodies, List<StarLight> into, int max = MaxLights)
    {
        into.Clear();
        for (int i = 0; i < bodies.Count; i++)
        {
            EnvelopeBody b = bodies[i];
            if (b.Envelope.LightBoost <= 0) continue;
            double d = GalacticPosition.Distance(at, b.Centre);
            double altitude = d - b.Radius;
            if (altitude >= StarlightRange || d < 1e-3) continue;
            double s = b.Envelope.Starlight(d, altitude);
            if (altitude > StarlightRange - StarlightFade) s *= (StarlightRange - altitude) / StarlightFade;
            if (s < MinStarlight) continue;
            into.Add(new StarLight(b.Id, (b.Centre - at).Normalized, s, d));
        }
        into.Sort(Strongest);
        if (into.Count > max) into.RemoveRange(max, into.Count - max);
        double total = 0;
        for (int i = 0; i < into.Count; i++) total += into[i].Strength;
        return total;
    }

    /// <summary>The hottest environment among the bodies (ambient, with no direction, when none gives heat).</summary>
    public static double EnvironmentC(GalacticPosition at, IReadOnlyList<EnvelopeBody> bodies, out Double3 toward, out int index)
    {
        double best = PartHeat.AmbientC;
        toward = Double3.Zero;
        index = -1;
        for (int i = 0; i < bodies.Count; i++)
        {
            double c = bodies[i].Envelope.EnvironmentC(bodies[i].Altitude(at));
            if (c > best + 1e-9) { best = c; index = i; toward = (bodies[i].Centre - at).Normalized; }
        }
        return best;
    }

    /// <summary>The strongest light among the bodies: its Solar multiplier (1 when none gives light) and the way to it.</summary>
    public static double SolarMultiplier(GalacticPosition at, IReadOnlyList<EnvelopeBody> bodies, out Double3 toward, out int index)
    {
        double best = 1.0;
        toward = Double3.Zero;
        index = -1;
        for (int i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Envelope.LightBoost <= 0) continue;
            double m = bodies[i].Envelope.SolarMultiplier(bodies[i].Altitude(at));
            if (m > best + 1e-9) { best = m; index = i; toward = (bodies[i].Centre - at).Normalized; }
        }
        return best;
    }

    /// <summary>
    /// What one fully exposed Scoop gathers each second here, by matter, into PerSecond (indexed by (int)Matter, at least MatterInfo.Count
    /// long; cleared first): open space's trace plus every body's ScoopRate split by its Mix. Returns the total.
    /// </summary>
    public static double ScoopPerSecond(GalacticPosition at, IReadOnlyList<EnvelopeBody> bodies, float[] perSecond)
    {
        Array.Clear(perSecond, 0, perSecond.Length);
        double total = 0;
        Add(perSecond, TraceMix, TraceScoopRate, ref total);
        for (int i = 0; i < bodies.Count; i++)
        {
            double rate = bodies[i].Envelope.ScoopRate(bodies[i].Altitude(at));
            if (rate > 0) Add(perSecond, bodies[i].Envelope.Mix, rate, ref total);
        }
        return total;
    }

    static void Add(float[] into, IReadOnlyList<KeyValuePair<Matter, float>> mix, double rate, ref double total)
    {
        foreach (var kv in mix)
        {
            float add = (float)(rate * kv.Value);
            into[(int)kv.Key] += add;
            total += add;
        }
    }

    /// <summary>
    /// How strongly the environment pulls on one part, in kW per °C: for each face that looks toward the heat (Toward, in the ship's frame),
    /// its area x its exposure that way (ShipExposure.OfFace) x how square-on it is x SunKWPerCPerSquareMetre. 0 when Toward is zero.
    /// </summary>
    public static float SunCoupling(ShipDesign design, ShipPart part, Vec3 toward)
    {
        if (toward.Dot(toward) < 1e-12f) return 0f;
        Vec3 dir = toward.Normalized;
        Int3 size = part.Footprint;
        float g = 0f;
        for (int axis = 0; axis < 3; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Int3 normal = new Int3(0, 0, 0).With(axis, sign);
                float cosine = dir.Dot(new Vec3(normal));
                if (cosine <= 1e-4f) continue;
                float area = size[(axis + 1) % 3] * size[(axis + 2) % 3];
                g += area * cosine * ShipExposure.OfFace(design, part, normal, dir);
            }
        return g * SunKWPerCPerSquareMetre;
    }
}
