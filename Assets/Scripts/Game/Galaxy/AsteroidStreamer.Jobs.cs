using System.Collections.Generic;
using UnityEngine;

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

    /// <summary>The generator of this galaxy's asteroids, for looking at sectors that aren't loaded. Safe on a worker thread.</summary>
    public AsteroidGenerator Generator => generator;

    /// <summary>
    /// Takes an asteroid nobody has changed out of the world for good, without loading it (the engine site's tractor array): false when it is loaded as a
    /// body, wanted by a ship, changed or already used up.
    /// </summary>
    public bool TakeRock(BodyId id)
    {
        if (!initialised || records.Replaced(id)) return false;
        if (rocks.TryGetValue(id, out Rock rock))
        {
            if (rock.IsLive || rock.Big || targetScratch.Contains(id)) return false;
            RemoveRock(rock);
        }
        records.Consume(id);
        MarkWorldChanged();
        return true;
    }

    /// <summary>The body of a known asteroid, moon or planet while it is loaded, else null.</summary>
    public AsteroidBody LiveBodyOf(BodyId id)
    {
        if (!initialised) return null;
        if (rocks.TryGetValue(id, out Rock rock)) return rock.IsLive ? rock.Body : null;
        foreach (Rock big in bigRocks) if (big.IsLive && big.Id.Equals(id)) return big.Body;
        return null;
    }

    /// <summary>Draws a rock the way the far asteroids are drawn, for this frame: one that isn't in the world but is still seen (TakeRock).</summary>
    public void DrawRock(GalacticPosition at, Quaternion rotation, float radius, int variant, AsteroidMakeup makeup)
    {
        Camera cam = Camera.main;
        if (cam == null || (WorldOrigin.ToUnity(at) - cam.transform.position).sqrMagnitude > cam.farClipPlane * cam.farClipPlane) return;
        standIns ??= new StandInSet(standInMaterial);
        StandInLook.Colour(makeup, out float r, out float g, out float b);
        MaterialPropertyBlock block = standIns.BigBlock;
        block.SetVector(StandInSet.ColourId, new Vector4(r, g, b, 1f));
        var parameters = new RenderParams(standIns.Rock) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, layer = 0, matProps = block };
        Graphics.RenderMesh(parameters, standIns.MeshOf(Mathf.Abs(variant) % StandInSet.Variants), 0, Matrix4x4.TRS(WorldOrigin.ToUnity(at), rotation, Vector3.one * (radius * StandInScale)));
    }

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
