using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What happens when a charge goes off. Charges whose blasts overlap on one body go off together (ChargeChains): their shapes combine into one
/// crater, which BodyRefill cuts and throws out as one chunk. Then, for every charge in the group: the flash, shockwave, dust in the colours of
/// the rock, sparks and a deep boom; the camera shake (CameraShake.KickFrom); the ship shoved away, by distance from the blast's edge
/// (ChargeRules.KnockSpeed); and every ship part inside the blast, or within PartReach of its edge, destroyed (ShipAssembly.DestroyPart,
/// except the parts ShipDamageRules makes immune). A blast on something that isn't a voxel body (a station, a loose piece) has the same
/// effects and dangers but cuts nothing.
///
/// Floating origin: everything here is worked out from this frame's transforms and used the same frame; the effects it makes are root
/// objects or world-space particles, which a shift moves.
/// </summary>
public static class ChargeBlast
{
    /// <summary>The feel numbers and sounds (set by the ChargeLauncher when it wakes).</summary>
    public static ChargeTuning Tuning = new ChargeTuning();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Tuning = new ChargeTuning();

    static readonly List<ChainNode> nodes = new List<ChainNode>();
    static readonly List<Charge> group = new List<Charge>();
    static readonly List<PlacedBlast> placed = new List<PlacedBlast>();
    static readonly List<PlacedBlast> ownBlasts = new List<PlacedBlast>();
    static readonly List<ShipPart> doomed = new List<ShipPart>();
    static readonly List<LooseBody> loose = new List<LooseBody>();

    /// <summary>
    /// Sets off the charge and every charge its blast chains to. False when the body they are on can't be cut this frame (nothing has
    /// happened; ask again next frame).
    /// </summary>
    public static bool TryDetonate(Charge start)
    {
        if (start == null || start.State != Charge.Stage.Stuck) return true;
        if (start.Kind != ChargeKind.Blast) return VeinBlast.TryDetonate(start); // each goes off on its own
        CollectGroup(start);
        if (group.Count == 0) return true;

        AsteroidBody host = start.HostBody;
        RefillResult result = null;
        if (host != null)
        {
            float spacing = LocalDetail.DigSpacing(host);
            if (spacing <= 0f) return false; // not generated yet
            placed.Clear();
            ownBlasts.Clear();
            bool coarse = false;
            ulong seed = 0x517CC1B727220A95UL;
            foreach (Charge c in group)
            {
                // The crater is at least a voxel and a half wide; on a body coarse enough for that to be bigger than the charge's own blast, the
                // chunk is made from the charge's own blast and the rest of the crater is dust.
                float radius = ChargeRules.EffectiveRadius(c.NominalRadius, spacing);
                coarse |= ChargeRules.IsCoarse(c.NominalRadius, spacing);
                Pose3 pose = Pose3.Facing(host.transform.InverseTransformPoint(c.transform.position).ToVec3(),
                                          host.transform.InverseTransformDirection(c.Normal).normalized.ToVec3());
                placed.Add(new PlacedBlast(new BlastShape(c.Seed, radius), pose));
                ownBlasts.Add(new PlacedBlast(new BlastShape(c.Seed, c.NominalRadius), pose));
                seed = SeedHash.Combine(seed, unchecked((long)c.Seed));
            }
            result = BodyRefill.Detonate(host, placed, start.transform.position, start.Normal, seed, Tuning.chipSpeed, coarse ? ownBlasts : null);
            if (result.Outcome == RefillOutcome.Busy) return false;
        }

        Color dust = DustColour(result);
        var charges = new List<Charge>(group);
        try
        {
            foreach (Charge c in charges)
            {
                if (c == null) continue;
                Explode(c.transform.position, c.Normal, RadiusOf(c, host), dust);
            }
            Hurt(charges, host);
        }
        finally { foreach (Charge c in charges) if (c != null) c.Spend(); } // the rock is cut: whatever goes wrong after, they must not go off again next frame
        return true;
    }

    /// <summary>A charge that could not go off (its body never settled): a weak pop, and it is gone.</summary>
    public static void Fizzle(Charge charge)
    {
        if (charge == null) return;
        Fizzles(charge.transform.position, charge.Normal, new Color(0.6f, 0.58f, 0.55f));
        charge.Spend();
    }

    /// <summary>The charge and the charges its blast chains to, in group.</summary>
    static void CollectGroup(Charge start)
    {
        group.Clear();
        nodes.Clear();
        IReadOnlyList<Charge> armed = Charge.Armed;
        int index = -1;
        for (int i = 0; i < armed.Count; i++)
        {
            Charge c = armed[i];
            if (c == start) index = i;
            if (c.Kind != ChargeKind.Blast && c != start) { nodes.Add(new ChainNode(-1 - i, Vec3.Zero, 0f)); continue; } // never chained
            Transform host = c.Host;
            Vector3 where = host != null ? host.InverseTransformPoint(c.transform.position) : c.transform.position;
            nodes.Add(new ChainNode(host != null ? host.GetEntityId().GetHashCode() : 0, where.ToVec3(), c.NominalRadius));
        }
        if (index < 0) return;
        foreach (int i in ChargeChains.Group(nodes, index)) group.Add(armed[i]);
    }

    static float RadiusOf(Charge c, AsteroidBody host)
    {
        if (host == null) return c.NominalRadius;
        return ChargeRules.EffectiveRadius(c.NominalRadius, LocalDetail.DigSpacing(host));
    }

    // ------------------------------------------------------------------ effects

    static Color DustColour(RefillResult result)
    {
        var grey = new Color(0.6f, 0.58f, 0.55f);
        if (result == null || result.Makeup == null) return grey;
        Color rock = AsteroidOres.UiColor(result.Makeup.Dominant);
        return Color.Lerp(new Color(rock.r, rock.g, rock.b), grey, 0.45f); // the rock's colour, dulled
    }

    /// <summary>The flash, shockwave, dust, sparks, boom and shake of a blast of this radius at Point, blowing out along Normal.</summary>
    public static void Explode(Vector3 point, Vector3 normal, float radius, Color dust)
    {
        float scale = Tuning.effectScale;
        float r = radius * scale;
        Vector3 centre = point + normal * (radius * 0.3f);

        ChargeFx.Flash(centre, 3.4f * r, 0.24f, new Color(1f, 0.85f, 0.55f, 1f));
        ChargeFx.Flash(centre, 1.8f * r, 0.12f, new Color(1f, 1f, 0.9f, 1f));
        ChargeFx.Shockwave(centre, 5.5f * r, 0.55f, new Color(1f, 0.8f, 0.5f, 0.5f));

        int puffs = Mathf.RoundToInt((16f + 8f * radius) * scale);
        for (int i = 0; i < puffs; i++)
        {
            Vector3 push = (normal * 0.8f + Random.onUnitSphere).normalized * (radius * Random.Range(1.2f, 3.5f));
            ChargeFx.Puff(centre + Random.insideUnitSphere * (radius * 0.4f), push, r * Random.Range(0.5f, 1.1f), Random.Range(2f, 4.2f),
                          new Color(dust.r, dust.g, dust.b, 0.6f));
        }
        ChargeFx.Sparks(centre, normal, 10f + 3f * radius, Mathf.RoundToInt((30f + 12f * radius) * scale), new Color(1f, 0.8f, 0.45f, 1f), 1.4f);

        float pitch = Mathf.Clamp(Tuning.boomPitch * Mathf.Pow(ChargeRules.TierOneRadius / Mathf.Max(0.5f, radius), 0.2f), 0.3f, 1.5f);
        ChargeFx.PlayAt(Tuning.boom, point, Tuning.boomVolume, pitch * Random.Range(0.96f, 1.04f), 60f * Mathf.Max(1f, radius * 0.5f), 900f);
        CameraShake.KickFrom(point, ChargeRules.ShakeFor(radius) * Tuning.shakeScale, 0.8f, radius * 3f, 160f);
    }

    static void Fizzles(Vector3 point, Vector3 normal, Color dust)
    {
        for (int i = 0; i < 5; i++)
        {
            Vector3 push = (normal + Random.insideUnitSphere * 0.6f).normalized * Random.Range(0.8f, 2.2f);
            ChargeFx.Puff(point + normal * 0.1f, push, Random.Range(0.3f, 0.6f), Random.Range(1f, 1.8f), new Color(dust.r, dust.g, dust.b, 0.5f));
        }
        ChargeFx.Sparks(point + normal * 0.1f, normal, 4f, 8, new Color(1f, 0.7f, 0.4f, 1f));
        ChargeFx.PlayAt(Tuning.dryClick != null ? Tuning.dryClick : Tuning.stick, point, 0.6f, 0.7f, 20f, 200f);
    }

    // ------------------------------------------------------------------ danger

    static readonly List<Ship> hurtShips = new List<Ship>();

    /// <summary>The parts of every ship (flown or not) in the blasts are destroyed, and each ship is shoved away from them.</summary>
    static void Hurt(List<Charge> charges, AsteroidBody host)
    {
        hurtShips.Clear();
        hurtShips.AddRange(Ship.All);
        foreach (Ship ship in hurtShips) HurtShip(ship, charges, host);
        hurtShips.Clear();
    }

    /// <summary>
    /// A round blast (the Vein and Seam charges): every ship part within PartReach of the sphere is destroyed, and every ship shoved away from
    /// it by how far it is from its edge.
    /// </summary>
    public static void HurtSphere(Vector3 centre, float radius)
    {
        hurtShips.Clear();
        hurtShips.AddRange(Ship.All);
        float reach = Tuning.partReach;
        foreach (Ship ship in hurtShips)
        {
            if (ship == null || ship.Assembly == null || ship.Body == null) continue;
            ShipAssembly assembly = ship.Assembly;
            doomed.Clear();
            foreach (ShipPart part in assembly.Design.Parts)
            {
                if (!part.Built || !ShipDamageRules.CanBeDestroyed(part.Kind)) continue;
                Vector3 at = assembly.transform.TransformPoint(part.Center.ToVector3());
                Vector3 size = part.Footprint.ToVector3();
                float half = 0.5f * Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                if ((at - centre).magnitude - radius - half <= reach) doomed.Add(part);
            }
            foreach (ShipPart part in doomed)
            {
                loose.Clear();
                assembly.DestroyPart(part, loose);
            }
            Rigidbody body = ship.Body;
            Vector3 com = body.worldCenterOfMass;
            float distance = Mathf.Max(0f, (com - centre).magnitude - radius);
            float speed = ChargeRules.KnockSpeed(distance, radius) * Tuning.knockScale;
            if (speed > 0f && !body.isKinematic) body.AddForce((com - centre).normalized * speed, ForceMode.VelocityChange);
        }
        hurtShips.Clear();
    }

    static void HurtShip(Ship ship, List<Charge> charges, AsteroidBody host)
    {
        if (ship == null || ship.Assembly == null || ship.Body == null) return;
        ShipAssembly assembly = ship.Assembly;
        Rigidbody body = ship.Body;

        // The parts: a part is hit when its box comes within PartReach of the edge of any lobe of any blast.
        doomed.Clear();
        float reach = Tuning.partReach;
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (!part.Built || !ShipDamageRules.CanBeDestroyed(part.Kind)) continue;
            Vector3 centre = assembly.transform.TransformPoint(part.Center.ToVector3());
            Vector3 size = part.Footprint.ToVector3();
            float half = 0.5f * Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            foreach (Charge c in charges)
            {
                if (c == null) continue;
                float radius = RadiusOf(c, host);
                if (DistanceToBlast(c, radius, centre) - half > reach) continue;
                doomed.Add(part);
                break;
            }
        }
        foreach (ShipPart part in doomed)
        {
            loose.Clear();
            assembly.DestroyPart(part, loose);
        }

        // The shove: away from the nearest blast, by how far the ship is from its edge.
        Vector3 away = Vector3.zero;
        Vector3 com = body.worldCenterOfMass;
        foreach (Charge c in charges)
        {
            if (c == null) continue;
            float radius = RadiusOf(c, host);
            Vector3 centre = c.transform.position - c.Normal * (radius * BlastShape.Sink);
            float distance = Mathf.Max(0f, (com - centre).magnitude - radius);
            float speed = ChargeRules.KnockSpeed(distance, radius) * Tuning.knockScale;
            if (speed > 0f) away += (com - centre).normalized * speed;
        }
        if (away.sqrMagnitude > 1e-6f && !body.isKinematic) body.AddForce(away, ForceMode.VelocityChange);
    }

    /// <summary>How far a world point is from the edge of the charge's blast (negative inside), by the bare cluster of spheres.</summary>
    static float DistanceToBlast(Charge c, float radius, Vector3 world)
    {
        var shape = new BlastShape(c.Seed, radius);
        Pose3 pose = Pose3.Facing(c.transform.position.ToVec3(), c.Normal.ToVec3());
        return shape.Distance(pose.ToLocal(world.ToVec3()));
    }
}
