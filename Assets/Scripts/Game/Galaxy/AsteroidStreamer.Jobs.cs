using System.Collections.Generic;

/// <summary>
/// The streamer's half of the Clearing jobs: which known asteroids are nearest a place, and whether one is used up for good. Bodies are
/// named by their BodyId, so a job survives the bodies unloading, the origin shifting and a save.
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>An asteroid a job can name: its id and how far it is from the place asked about.</summary>
    public struct NearAsteroid
    {
        public BodyId Id;
        public GalacticPosition At;
        public double Distance;
    }

    static readonly List<NearAsteroid> nearScratch = new List<NearAsteroid>();

    /// <summary>
    /// Fills Into with up to Count of the known asteroids nearest From, nearest first: asteroids as the generator made them (never a moon, a
    /// planet or a piece cut off while playing, which have no stable name) that are not used up and that Skip does not refuse. Only the bodies
    /// the streamer knows about are counted (those in the sectors it has loaded).
    /// </summary>
    public void NearestAsteroids(GalacticPosition from, int count, System.Func<BodyId, bool> skip, List<NearAsteroid> into)
    {
        into.Clear();
        if (!initialised || records == null || count <= 0) return;
        nearScratch.Clear();
        foreach (Rock rock in rocks.Values)
        {
            if (rock.Big || !rock.Id.IsGenerated || records.IsConsumed(rock.Id)) continue;
            double mass = rock.HasSource ? rock.Source.Mass : rock.Record != null && rock.Record.Spec != null ? rock.Record.Spec.mass : 0.0;
            if (mass > QuestGenerator.MaxBodyMass) continue;
            if (skip != null && skip(rock.Id)) continue;
            nearScratch.Add(new NearAsteroid { Id = rock.Id, At = rock.Position, Distance = GalacticPosition.Distance(from, rock.Position) });
        }
        nearScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (int i = 0; i < nearScratch.Count && i < count; i++) into.Add(nearScratch[i]);
        nearScratch.Clear();
    }

    /// <summary>The body is used up for good (ground away, harvested, delivered): the world file lists it as consumed.</summary>
    public bool IsBodyGone(BodyId id) => initialised && records != null && records.IsConsumed(id);

    /// <summary>Where a known body is now (false when it isn't one of the bodies the streamer knows).</summary>
    public bool TryGetBodyPosition(BodyId id, out GalacticPosition at)
    {
        at = default;
        if (!initialised || !rocks.TryGetValue(id, out Rock rock)) return false;
        at = rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position;
        return true;
    }

    /// <summary>
    /// Where a known body is now and how big it is (a radius in metres), for drawing a marker round it. Read it every frame; never keep the position (the
    /// origin shifts). False when it isn't one of the bodies the streamer knows, or when it is used up.
    /// </summary>
    public bool TryGetBodyMarker(BodyId id, out GalacticPosition at, out float radius)
    {
        at = default; radius = 0f;
        if (!initialised || !rocks.TryGetValue(id, out Rock rock)) return false;
        if (records != null && records.IsConsumed(id)) return false;
        at = rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position;
        radius = rock.Radius > 0f ? rock.Radius : rock.MeanRadius;
        return true;
    }
}
