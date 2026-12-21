using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The mass lock's look at what is solid in the scene right now (the part the generator's data can't tell: stations, the home area's bodies,
/// anything live). Three sphere casts along the way (one as wide as a station's safe distance, one as wide as a moon's, a narrow one for
/// live asteroids, one as wide as a planet's, one about a ship wide for moons) and an overlap for what is already close. Each collider is read
/// for what it belongs to: a Station keeps StationSafe clear, an asteroid body LiveRockSafe (and only if the path really aims at it: the generator's
/// asteroids are AsteroidScan's), a planet PlanetSafe and a moon MoonSafe (none: only its real ground). The ship's own colliders, whatever is welded or parented to it, the body on its tether, and small loose things
/// (chips, slugs, broken-off pieces) don't count.
/// Physics lives in the bubble around Unity's origin, which is where everything solid is, so these casts are cheap (CLAUDE.md, rule 7).
/// </summary>
public static class HyperPhysicsLook
{
    static readonly RaycastHit[] hits = new RaycastHit[1024];
    static readonly Collider[] near = new Collider[256];

    /// <summary>What a collider is to the mass lock, kept for a second (a planet has thousands of them and the look runs every physics step).</summary>
    struct Info
    {
        public bool Counts;
        public LockKind Kind;
        public AsteroidBody Asteroid;
    }

    static readonly Dictionary<Collider, Info> known = new Dictionary<Collider, Info>();
    static float forgetAt;
    /// <summary>The most colliders kept between the once-a-second clears (it holds destroyed colliders alive until then).</summary>
    const int MaxKnown = 2048;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        known.Clear();
        forgetAt = 0f;
    }

    /// <summary>The nearest solid ahead, as a verdict whose Distance is metres along the way to its zone's edge (0 if already inside).</summary>
    public static LockVerdict Look(Rigidbody ship, ShipAssembly assembly, TowingTether tractor, Vector3 direction, double lookahead)
    {
        Vector3 origin = ship.worldCenterOfMass;
        float reach = (float)lookahead;
        AsteroidBody towed = tractor != null && tractor.Latched ? tractor.LatchedBody : null;
        LockVerdict best = LockVerdict.Clear;
        if (Time.unscaledTime >= forgetAt || known.Count > MaxKnown) { known.Clear(); forgetAt = Time.unscaledTime + 1f; }

        // Already inside a zone (or about to be): everything within the widest safe distance, each judged by its own.
        int count = Physics.OverlapSphereNonAlloc(origin, (float)OverlapRadius, near, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = near[i];
            if (!Counts(c, ship, towed, out LockKind kind)) continue;
            bool rock = kind == LockKind.Asteroid;
            double safe = rock ? MassLock.LiveRockSafe * AsteroidScan.InnerShare : MassLock.SafeFor(kind);
            Vector3 closest = c.ClosestPoint(origin);
            double gap = DistanceTo(c, origin);
            if (gap >= safe) continue;
            // A rock beside or behind the ship isn't in the way: only one the path aims at.
            if (rock && Vector3.Dot(closest - origin, direction) <= 0f) continue;
            best = Nearer(best, new LockVerdict(0.0, gap, kind));
        }

        // Along the way: a cast as wide as each kind's safe distance (a moon's: about a ship wide, so its ground doesn't brush the hull).
        best = Nearer(best, Cast(ship, towed, origin, direction, reach, (float)MassLock.StationSafe, CastFor.Objects));
        best = Nearer(best, Cast(ship, towed, origin, direction, reach, (float)MassLock.LiveRockSafe, CastFor.Rocks));
        best = Nearer(best, Cast(ship, towed, origin, direction, reach, (float)MassLock.PlanetSafe, CastFor.Planets));
        best = Nearer(best, Cast(ship, towed, origin, direction, reach, (float)Mathf.Max(ShipWidth, (float)MassLock.MoonSafe), CastFor.Moons));
        return best;
    }

    /// <summary>How wide the moon cast is, in metres: about a ship's half width, so the ground a moon has no safe distance for still doesn't graze the hull.</summary>
    const float ShipWidth = 10f;
    /// <summary>The overlap's radius: the widest safe distance there is, and a margin.</summary>
    static double OverlapRadius => System.Math.Max(MassLock.StationSafe, System.Math.Max(MassLock.PlanetSafe, MassLock.LiveRockSafe)) + 100.0;

    enum CastFor { Objects, Rocks, Moons, Planets }

    static bool Wanted(LockKind kind, CastFor what)
    {
        switch (what)
        {
            case CastFor.Rocks: return kind == LockKind.Asteroid;
            case CastFor.Moons: return kind == LockKind.Moon;
            case CastFor.Planets: return kind == LockKind.Planet;
            default: return kind != LockKind.Asteroid && kind != LockKind.Moon && kind != LockKind.Planet;
        }
    }

    static LockVerdict Cast(Rigidbody ship, AsteroidBody towed, Vector3 origin, Vector3 direction, float reach, float radius, CastFor what)
    {
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, reach, ~0, QueryTriggerInteraction.Ignore);
        LockVerdict best = LockVerdict.Clear;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.distance <= 0f) continue; // a hit at distance 0 started inside: the overlap has it
            if (!Counts(h.collider, ship, towed, out LockKind kind)) continue;
            if (!Wanted(kind, what)) continue;
            best = Nearer(best, new LockVerdict(h.distance, h.distance + radius, kind));
        }
        return best;
    }

    /// <summary>Whether a collider is something the mass lock keeps clear of, and what.</summary>
    static bool Counts(Collider c, Rigidbody ship, AsteroidBody towed, out LockKind kind)
    {
        kind = LockKind.Object;
        if (c == null || c.isTrigger) return false;
        if (c.attachedRigidbody == ship || c.transform.IsChildOf(ship.transform)) return false;
        if (!known.TryGetValue(c, out Info info)) known[c] = info = Classify(c);
        kind = info.Kind;
        return info.Counts && (info.Asteroid == null || info.Asteroid != towed);
    }

    static Info Classify(Collider c)
    {
        var info = new Info { Kind = LockKind.Object };
        Rigidbody rb = c.attachedRigidbody;
        if (c.GetComponentInParent<ChipBody>() != null || c.GetComponentInParent<LooseBody>() != null) return info;
        if (c.GetComponentInParent<Station>() != null) { info.Counts = true; info.Kind = LockKind.Station; return info; }
        AsteroidBody asteroid = c.GetComponentInParent<AsteroidBody>();
        if (asteroid != null)
        {
            float mass = asteroid.HasComposition ? asteroid.VisibleMass : (rb != null ? rb.mass : 0f);
            info.Counts = true;
            info.Asteroid = asteroid;
            info.Kind = mass >= BigBodyLayout.PlanetMinMass ? LockKind.Planet : mass >= BigBodyLayout.MoonMinMass ? LockKind.Moon : LockKind.Asteroid;
            return info;
        }
        info.Counts = rb == null; // other moving things (a slug, a charge) are not a mass; static scenery is
        return info;
    }

    /// <summary>Metres from a point to a collider's surface: exact for convex shapes, the box round it for the rest.</summary>
    static double DistanceTo(Collider c, Vector3 point)
    {
        bool convex = !(c is MeshCollider mesh) || mesh.convex;
        if (convex && !(c is TerrainCollider)) return Vector3.Distance(c.ClosestPoint(point), point);
        return Mathf.Sqrt(c.bounds.SqrDistance(point));
    }

    static LockVerdict Nearer(LockVerdict a, LockVerdict b) => !b.Locked ? a : !a.Locked || b.Distance < a.Distance ? b : a;
}
