using System;
using UnityEngine;

/// <summary>What the map and the flight view's right-click menu say of an asteroid, or of a moon or planet that is no longer where the galaxy put it.</summary>
public sealed class RockFacts
{
    public BodyId Id;
    /// <summary>"Asteroid", "Moon" or "Planet".</summary>
    public string Name;
    public double Radius;
    /// <summary>-1 when it isn't known (a worked one that isn't loaded).</summary>
    public double Mass;
    /// <summary>What it is made of, or null when that isn't known.</summary>
    public AsteroidMakeup Makeup;
}

/// <summary>The streamer's half of pointing at a body in the flight view: every asteroid, moon and planet it knows, loaded or drawn as a far stand-in.</summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>
    /// Offers every known body to a pick, by its place in the sky from the eye. A loaded one is looked at by its voxels when the ray passes near, so the pointer
    /// goes through a hole or past a hollow side. True when one of them is the winner: a moon or planet still in its place, else (Kept false) facts of a rock.
    /// </summary>
    public bool PickBody(ref SkyPick pick, Ray ray, GalacticPosition eye, out bool kept, out GeneratedAsteroid body, out RockFacts facts)
    {
        kept = false; body = default; facts = null;
        if (!initialised || records == null) return false;
        Rock best = null;
        foreach (Rock rock in rocks.Values)
        {
            if (records.IsConsumed(rock.Id)) continue;
            bool real = rock.IsLive && rock.Ready && rock.Body != null;
            Double3 to = PlaceOf(rock) - eye;
            if (real && Passes(ray, to, rock.Radius) && BodyRaycast.RaycastBody(rock.Body, ray, (float)(to.Length + rock.Radius), out float distance))
            {
                if (pick.OfferHit(distance)) best = rock;
            }
            else if (pick.Offer(to, SeenRadius(rock), !real)) best = rock;
        }
        if (best == null) return false;
        kept = best.Big && best.HasSource && GalacticPosition.Distance(PlaceOf(best), best.Source.Position) < best.Source.BoundingRadius;
        if (kept) body = best.Source;
        else facts = FactsOf(best);
        return true;
    }

    static GalacticPosition PlaceOf(Rock rock) => rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position;

    /// <summary>What its stand-in is drawn at.</summary>
    static float SeenRadius(Rock rock) => rock.MeanRadius > 0f ? rock.MeanRadius : rock.Radius;

    /// <summary>The ray comes within a sphere (its centre from the ray's start).</summary>
    static bool Passes(Ray ray, Double3 to, float radius)
    {
        Double3 way = WorldOrigin.ToDouble3(ray.direction);
        double along = Math.Max(0.0, way.Dot(to));
        return (to - way * along).SqrLength <= (double)radius * radius;
    }

    static RockFacts FactsOf(Rock rock)
    {
        BodySpec spec = rock.Record?.Spec;
        double first = spec != null ? spec.mass : rock.HasSource ? rock.Source.Mass : 0.0;
        return new RockFacts
        {
            Id = rock.Id, Radius = SeenRadius(rock), Mass = MassNow(rock), Makeup = MakeupOf(rock, spec),
            Name = !rock.Big ? "Asteroid" : BigBodyLayout.KindOf(first) == BigBodyKind.Planet ? "Planet" : "Moon",
        };
    }

    static AsteroidMakeup MakeupOf(Rock rock, BodySpec spec)
    {
        if (spec?.palette != null && spec.palette.Length > 0)
        {
            var elements = new Matter[spec.palette.Length - 1];
            var richness = new float[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                elements[i] = (Matter)spec.palette[i + 1];
                richness[i] = spec.richness != null && i + 1 < spec.richness.Length ? spec.richness[i + 1] : 1f;
            }
            return new AsteroidMakeup((Matter)spec.palette[0], elements, richness);
        }
        if (!rock.HasSource) return null;
        return rock.ScanMakeup ?? (rock.ScanMakeup = rock.Source.Makeup());
    }
}
