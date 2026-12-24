using System.Collections.Generic;
using UnityEngine;

/// <summary>Something besides the player's focus that asteroids load around: a fleet vessel that is harvesting.</summary>
public interface IStreamFocus
{
    /// <summary>Where it is, when it is a live body that should have asteroids loaded around it.</summary>
    bool TryGetStreamFocus(out GalacticPosition at);
}

/// <summary>Something that wants one asteroid loaded, wherever it is in the bubble: a fleet vessel harvesting it. Only that rock loads.</summary>
public interface IStreamTarget
{
    /// <summary>The rock it wants loaded, when it has one and is live.</summary>
    bool TryGetStreamTarget(out BodyId id);
}

/// <summary>One asteroid the streamer knows (loaded as a real body or not), for the harvest order to choose from.</summary>
public struct StreamRock
{
    public BodyId Id;
    public GalacticPosition Position;
    public float Radius;
    /// <summary>Mass left, or negative when it isn't loaded and so isn't counted.</summary>
    public float Mass;
    public bool Live;
    public AsteroidBody Body;
    /// <summary>A piece cut from another body (not one the generator made).</summary>
    public bool Piece;
}

public sealed partial class AsteroidStreamer
{
    /// <summary>Nothing physical loads more than this from Unity's origin (the physics bubble), whoever the focus is.</summary>
    public const double BubbleLoadLimit = 2800.0;

    static readonly List<IStreamFocus> extraFoci = new List<IStreamFocus>();
    static readonly List<IStreamTarget> targeters = new List<IStreamTarget>();
    readonly List<GalacticPosition> focusScratch = new List<GalacticPosition>();
    readonly HashSet<BodyId> targetScratch = new HashSet<BodyId>();

    public static void AddFocus(IStreamFocus focus) { if (focus != null && !extraFoci.Contains(focus)) extraFoci.Add(focus); }
    public static void RemoveFocus(IStreamFocus focus) => extraFoci.Remove(focus);
    public static void AddTarget(IStreamTarget t) { if (t != null && !targeters.Contains(t)) targeters.Add(t); }
    public static void RemoveTarget(IStreamTarget t) => targeters.Remove(t);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetFoci() { extraFoci.Clear(); targeters.Clear(); }

    /// <summary>The live extra foci and wanted rocks this scan (a vessel that has frozen or been switched off has none).</summary>
    void CollectExtraFoci()
    {
        focusScratch.Clear();
        for (int i = 0; i < extraFoci.Count; i++)
            if (extraFoci[i] != null && extraFoci[i].TryGetStreamFocus(out GalacticPosition at)) focusScratch.Add(at);
        targetScratch.Clear();
        for (int i = 0; i < targeters.Count; i++)
            if (targeters[i] != null && targeters[i].TryGetStreamTarget(out BodyId id)) targetScratch.Add(id);
    }

    /// <summary>The nearest of the extra foci to a rock's surface, in metres (infinity when there are none).</summary>
    double GapToExtraFoci(GalacticPosition rockAt, float radius)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < focusScratch.Count; i++) best = System.Math.Min(best, (rockAt - focusScratch[i]).Length - radius);
        return best;
    }

    /// <summary>A rock's surface is inside the physics bubble, so it may be loaded.</summary>
    static bool InBubble(GalacticPosition at, float radius) => (at - WorldOrigin.Origin).Length - radius <= BubbleLoadLimit;

    /// <summary>
    /// The asteroids (pieces too, no moons or planets) whose surface is within Within metres of a point, nearest first not guaranteed, from
    /// every sector the streamer knows (loaded as bodies or not). A vessel that flies far from the player freezes on the way; that's allowed.
    /// </summary>
    public void RocksNear(GalacticPosition from, double within, List<StreamRock> into)
    {
        into.Clear();
        if (!initialised) return;
        foreach (Rock rock in rocks.Values)
        {
            if (rock.Big) continue;
            GalacticPosition at = rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position;
            if ((at - from).Length - rock.Radius > within) continue;
            into.Add(new StreamRock
            {
                Id = rock.Id, Position = at, Radius = rock.Radius, Live = rock.IsLive, Body = rock.IsLive ? rock.Body : null,
                Mass = MassNow(rock),
                Piece = !rock.Id.IsGenerated,
            });
        }
    }

    /// <summary>A rock's Mass: measured while it is loaded, else what it was generated or saved with (so no ship flies out to one it can't tow), or -1 when that isn't known (a worked rock's record has only its first Mass).</summary>
    static float MassNow(Rock rock)
    {
        if (rock.IsLive && rock.Body != null && rock.Body.HasComposition) return rock.Body.VisibleMass;
        if (rock.Record != null && rock.Record.HasVoxels) return -1f;
        double mass = rock.Record != null && rock.Record.Spec != null ? rock.Record.Spec.mass : rock.HasSource ? rock.Source.Mass : 0.0;
        return mass > 0.0 ? (float)mass : -1f;
    }

    /// <summary>One asteroid by id: false when it is gone (used up, or in a sector that isn't loaded).</summary>
    public bool TryGetRock(BodyId id, out StreamRock found)
    {
        found = default;
        if (!rocks.TryGetValue(id, out Rock rock) || rock.Big) return false;
        GalacticPosition at = rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position;
        found = new StreamRock
        {
            Id = rock.Id, Position = at, Radius = rock.Radius, Live = rock.IsLive, Body = rock.IsLive ? rock.Body : null,
            Mass = MassNow(rock),
            Piece = !rock.Id.IsGenerated,
        };
        return true;
    }
}
