using System;
using System.Collections.Generic;

/// <summary>
/// What a body does to a ship that comes near it, by altitude (metres above its surface): the heat of the space around it, extra
/// starlight for Solar generators, and how much a Scoop gathers and of what. A star has one; a gas giant will have one too (cold, no
/// light, rich scooping), so every approach mechanic is written once, here, against this. Plain C#, tested in EditMode.
///
/// Heat: the space around the body is EnvironmentC, from SurfaceC at the surface down to ambient, falling off exponentially so that it is
/// HardC (where unprotected parts start shutting down) at HardAltitude. A part's sun-facing faces are pulled toward that temperature (see
/// EnvelopeRules.SunKWPerCPerSquareMetre), so the danger is a gradual limit, not a wall.
/// Light: a Solar generator facing the body makes SolarMultiplier times its usual output: 1 far away, 1 + LightBoost at the surface. That is the
/// old single-star model; the game now adds up every star in view (EnvelopeRules.Starlight) using Starlight, which is the same as SolarMultiplier
/// within LightRange of the centre and keeps falling as the inverse square of the distance beyond it (so a far star still lights a panel, a little).
/// Scooping: a Scoop gathers ScoopRate Mass a second (ScoopMax at the surface, falling off over ScoopFalloff), split by Mix.
/// </summary>
public sealed class BodyEnvelope
{
    /// <summary>The environment temperature at HardAltitude: about where unprotected parts start to shut down.</summary>
    public const double HardC = 500.0;
    /// <summary>Below this many degrees over ambient (or this fraction of ScoopMax) the envelope is treated as gone (see Reach).</summary>
    public const double NegligibleC = 0.5, NegligibleScoop = 0.001;

    /// <summary>The environment temperature at the surface, in °C. At or below ambient the body gives no heat (a gas giant).</summary>
    public readonly double SurfaceC;
    /// <summary>The altitude where the environment reaches HardC (only meaningful when SurfaceC is above HardC).</summary>
    public readonly double HardAltitude;
    /// <summary>A Solar generator makes 1 + LightBoost times its output at the surface (0: the body gives no light).</summary>
    public readonly double LightBoost;
    /// <summary>Mass a second one fully exposed Scoop gathers at the surface.</summary>
    public readonly double ScoopMax;
    /// <summary>
    /// Within this many metres of the body's centre its light's base (the "1" of SolarMultiplier) is a full 1; past it the base falls as the inverse
    /// square of the distance. Brighter stars reach further. The default is for bodies that do not say.
    /// </summary>
    public readonly double LightRange;
    /// <summary>LightRange when a body does not give one.</summary>
    public const double DefaultLightRange = 50000.0;
    /// <summary>The scooping rate falls by a factor of e every this many metres up.</summary>
    public readonly double ScoopFalloff;
    /// <summary>What scooping gathers, as fractions adding up to 1.</summary>
    public readonly IReadOnlyList<KeyValuePair<Matter, float>> Mix;

    /// <summary>The heat falls by a factor of e every this many metres up (0 when the body gives no heat).</summary>
    public readonly double HeatFalloff;
    /// <summary>Past this altitude nothing here is noticeable (heat, light or scooping): a cheap cut-off for searches.</summary>
    public readonly double Reach;

    /// <summary>
    /// The dying sun (DyingSun): its light is that of the star it was (lightOf) at the same place, times lightShare, whatever its own size and heat are
    /// now. Grown is how much larger its radius is than that star's, in metres.
    /// </summary>
    readonly BodyEnvelope lightOf;
    readonly double grown, lightShare;

    public BodyEnvelope(double surfaceC, double hardAltitude, double lightBoost, double scoopMax, double scoopFalloff,
                        IReadOnlyList<KeyValuePair<Matter, float>> mix, double lightRange = DefaultLightRange,
                        BodyEnvelope lightOf = null, double grown = 0, double lightShare = 1)
    {
        this.lightOf = lightOf; this.grown = grown; this.lightShare = Math.Max(0.0, lightShare);
        LightRange = Math.Max(1.0, lightRange);
        SurfaceC = surfaceC;
        HardAltitude = Math.Max(1.0, hardAltitude);
        LightBoost = Math.Max(0.0, lightBoost);
        ScoopMax = Math.Max(0.0, scoopMax);
        ScoopFalloff = Math.Max(1.0, scoopFalloff);
        Mix = mix ?? Array.Empty<KeyValuePair<Matter, float>>();
        double over = SurfaceC - PartHeat.AmbientC, hardOver = HardC - PartHeat.AmbientC;
        HeatFalloff = over > hardOver ? HardAltitude / Math.Log(over / hardOver) : over > 0 ? HardAltitude : 0.0;
        double heatReach = over > NegligibleC && HeatFalloff > 0 ? HeatFalloff * Math.Log(over / NegligibleC) : 0.0;
        double scoopReach = ScoopMax > 0 ? ScoopFalloff * Math.Log(1.0 / NegligibleScoop) : 0.0;
        Reach = Math.Max(heatReach, scoopReach);
    }

    /// <summary>How much of the surface's heat reaches this altitude, 1 at (or inside) the surface down to 0 far away.</summary>
    public double HeatFraction(double altitude) => HeatFalloff > 0 ? Math.Exp(-Math.Max(0.0, altitude) / HeatFalloff) : 0.0;

    /// <summary>The temperature of the space at this altitude, in °C (ambient when the body gives no heat).</summary>
    public double EnvironmentC(double altitude) =>
        SurfaceC > PartHeat.AmbientC ? PartHeat.AmbientC + (SurfaceC - PartHeat.AmbientC) * HeatFraction(altitude) : PartHeat.AmbientC;

    /// <summary>How many times its usual output a Solar generator facing this body makes at this altitude (1 when it gives no light).</summary>
    public double SolarMultiplier(double altitude) =>
        lightOf != null ? lightOf.SolarMultiplier(altitude + grown) * lightShare : 1.0 + LightBoost * Math.Sqrt(HeatFraction(altitude));

    /// <summary>
    /// How strongly this body lights a panel square on to it, from a distance to its centre and an altitude (0 when it gives no light): the old
    /// multiplier's close-in part, LightBoost x sqrt(HeatFraction), plus a base of 1 within LightRange of the centre that falls as (LightRange /
    /// distance)^2 beyond. Inside LightRange this equals SolarMultiplier(altitude) exactly, so close-in values did not change.
    /// </summary>
    public double Starlight(double distance, double altitude)
    {
        if (lightOf != null) return lightOf.Starlight(distance, altitude + grown) * lightShare;
        if (LightBoost <= 0) return 0.0;
        double d = Math.Max(distance, 1.0);
        double basis = d <= LightRange ? 1.0 : (LightRange / d) * (LightRange / d);
        return basis + LightBoost * Math.Sqrt(HeatFraction(altitude));
    }

    /// <summary>Mass a second one fully exposed Scoop gathers here at this altitude.</summary>
    public double ScoopRate(double altitude) => ScoopMax * Math.Exp(-Math.Max(0.0, altitude) / ScoopFalloff);
}

/// <summary>A body with an envelope, found near a position: where it is, how big, and its envelope. Stars now; gas giants later.</summary>
public readonly struct EnvelopeBody
{
    /// <summary>The body's id (a star's from StarLayout, a gas giant's its body id).</summary>
    public readonly long Id;
    public readonly GalacticPosition Centre;
    /// <summary>The surface's radius in metres: altitude is distance from Centre minus this.</summary>
    public readonly double Radius;
    public readonly BodyEnvelope Envelope;
    /// <summary>Its name for the HUD ("Yellow star").</summary>
    public readonly string Name;

    public EnvelopeBody(long id, GalacticPosition centre, double radius, BodyEnvelope envelope, string name)
    {
        Id = id; Centre = centre; Radius = radius; Envelope = envelope; Name = name;
    }

    /// <summary>Metres above the surface (negative inside it).</summary>
    public double Altitude(GalacticPosition at) => GalacticPosition.Distance(at, Centre) - Radius;
}

/// <summary>Anything that knows where envelope bodies are (StarLayout; later the gas giants): adds those whose Reach covers a position.</summary>
public interface IEnvelopeSource
{
    void Near(GalacticPosition at, List<EnvelopeBody> into);
}
