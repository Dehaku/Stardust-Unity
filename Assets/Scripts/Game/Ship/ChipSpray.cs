using UnityEngine;

/// <summary>
/// Chips: small loose pieces of a body knocked off by the Mass cannon and the Charge launcher. Each chip (ChipBody) carries Mass and the makeup of
/// the body it came from, drifts under physics, can be towed with the tractor beam (ChipTow), and is collected into the cargo when it comes into
/// the Grinder's reach (ChipCollector). They are not saved, last four minutes at most, and at most 160 exist at once.
///
/// Contract shared by the mining tools: the Mass cannon calls it for each shot, and the Charge launcher calls Burst for the debris of a blast.
/// </summary>
public static class ChipSpray
{
    /// <summary>The look chips are made from (a prefab with a Rigidbody, a collider and a child mesh). The ship's MassCannon sets it; null makes plain cubes.</summary>
    public static ChipBody Template;

    /// <summary>The widest the cone chips spray in is from the surface normal, in degrees.</summary>
    const float ConeDegrees = 55f;
    /// <summary>How far in front of the surface chips start, as a multiple of the chip's own size (so none starts inside the rock).</summary>
    const float LiftFactor = 0.8f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Template = null;

    /// <summary>
    /// Throws off chips adding up to TotalMass from Source (the body their matter comes from), out of the surface at WorldPoint along
    /// WorldNormal, spreading in a cone, at about Speed m/s (plus Source's own velocity at that point). Source may be null (then the chips are
    /// plain regolith). Returns how many chips it made.
    /// </summary>
    public static int Burst(AsteroidBody source, Vector3 worldPoint, Vector3 worldNormal, float totalMass, float speed)
    {
        CannonMakeup makeup = source != null ? CannonSampling.Makeup(source, worldPoint - worldNormal.normalized * 0.4f, 0.5f) : CannonMakeup.Regolith;
        return Burst(source, worldPoint, worldNormal, totalMass, speed, makeup);
    }

    /// <summary>As Burst, with the makeup already read (the Mass cannon reads it before it cuts, so the crater's own rock is what comes out).</summary>
    public static int Burst(AsteroidBody source, Vector3 worldPoint, Vector3 worldNormal, float totalMass, float speed, CannonMakeup makeup)
        => Burst(source, worldPoint, worldNormal, totalMass, speed, makeup, null);

    /// <summary>As Burst, adding the chips it makes to Made (when given).</summary>
    public static int Burst(AsteroidBody source, Vector3 worldPoint, Vector3 worldNormal, float totalMass, float speed, CannonMakeup makeup,
                            System.Collections.Generic.List<ChipBody> made)
    {
        int count = CannonChips.CountFor(totalMass);
        if (count == 0) return 0;
        worldNormal = worldNormal.sqrMagnitude > 1e-6f ? worldNormal.normalized : Vector3.up;
        makeup ??= CannonMakeup.Regolith;

        Rigidbody sourceBody = source != null ? source.GetComponent<Rigidbody>() : null;
        Vector3 inherited = sourceBody != null ? sourceBody.GetPointVelocity(worldPoint) : Vector3.zero;
        var random = new System.Random(Random.Range(int.MinValue, int.MaxValue)); // for shares, not for anything that depends on a position (CLAUDE.md rule 4)
        var masses = new float[count];
        CannonChips.Split(totalMass, masses, () => (float)random.NextDouble());
        Quaternion toNormal = Quaternion.FromToRotation(Vector3.forward, worldNormal);

        for (int i = 0; i < count; i++)
        {
            Vector2 around = Random.insideUnitCircle * Mathf.Tan(ConeDegrees * Mathf.Deg2Rad);
            Vector3 direction = (toNormal * new Vector3(around.x, around.y, 1f)).normalized;
            float chipSpeed = speed * Random.Range(0.5f, 1.4f);
            float size = CannonChips.SizeOf(masses[i]);
            Vector3 start = worldPoint + worldNormal * (size * LiftFactor) + Random.insideUnitSphere * (size * 0.3f);
            Matter colour = makeup.Pick(Random.value);
            ChipBody chip = ChipBody.Spawn(Template, start, inherited + direction * chipSpeed, masses[i], makeup, colour, random);
            made?.Add(chip);
        }
        return count;
    }
}
