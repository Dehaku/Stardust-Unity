using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a lost storage bay does with its matter: it spills as chips (ChipBody, the same loose pieces the Mass cannon knocks off a rock) at the bay,
/// a few per kind of matter, their Masses adding up to what the bay held (MatterSpill). They leave with the ship's velocity at that point and a
/// small scatter, outward from the ship's centre so none starts inside the hull, and any ship's grinder can collect them again (ChipCollector).
/// </summary>
public static class PartSpill
{
    static readonly List<MatterSpill.Chip> chips = new List<MatterSpill.Chip>();

    /// <summary>The Mass of chips spilled since play started (for checks).</summary>
    public static float TotalSpilled { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => TotalSpilled = 0f;

    /// <summary>Spills the matter (Mass per Matter, in enum order) at a world point of the ship. Returns the Mass the chips carry.</summary>
    public static float Spill(Ship ship, float[] matter, Vector3 world)
    {
        if (matter == null) return 0f;
        var random = new System.Random(Random.Range(int.MinValue, int.MaxValue)); // shares and scatter only, nothing that depends on a position (CLAUDE.md rule 4)
        MatterSpill.Chips(matter, chips, () => (float)random.NextDouble());
        float total = 0f;
        foreach (MatterSpill.Chip c in chips) { SpawnChip(ship, c, world, random, 0f); total += c.Mass; }
        TotalSpilled += total;
        chips.Clear();
        return total;
    }

    /// <summary>The chips Matter makes (as Spill would throw them), for a caller that throws them one at a time (Player's eject).</summary>
    public static List<MatterSpill.Chip> ChipsOf(float[] matter)
    {
        var random = new System.Random(Random.Range(int.MinValue, int.MaxValue));
        var list = new List<MatterSpill.Chip>();
        MatterSpill.Chips(matter, list, () => (float)random.NextDouble());
        return list;
    }

    /// <summary>
    /// Throws one chip from a world point of the ship: outward from its centre with a small scatter and the ship's velocity there. With
    /// IgnoreShipSeconds above 0 it passes through the ship's own colliders that long (and until it is clear of them).
    /// </summary>
    public static ChipBody SpawnChip(Ship ship, MatterSpill.Chip c, Vector3 world, System.Random random, float ignoreShipSeconds)
    {
        Rigidbody body = ship != null ? ship.Body : null;
        Vector3 outward = body != null ? world - body.worldCenterOfMass : Vector3.up;
        outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.up;
        Vector3 inherited = body != null ? body.GetPointVelocity(world) : Vector3.zero;
        Vector3 direction = (outward + Random.insideUnitSphere * 0.8f).normalized;
        float size = CannonChips.SizeOf(c.Mass);
        Vector3 start = world + direction * (size * 0.8f + 0.5f);
        Vector3 velocity = inherited + direction * Random.Range(0.5f, 2f);
        CannonMakeup makeup = CannonMakeup.FromAmounts(new[] { c.Matter }, new[] { 1f });
        ChipBody chip = ChipBody.Spawn(ChipSpray.Template, start, velocity, c.Mass, makeup, c.Matter, random ?? new System.Random(Random.Range(int.MinValue, int.MaxValue)));
        if (chip != null && ignoreShipSeconds > 0f) chip.IgnoreShip(body, ignoreShipSeconds);
        return chip;
    }

    /// <summary>Counts Mass spilled one chip at a time (SpawnChip) toward TotalSpilled.</summary>
    public static void CountSpilled(float mass) => TotalSpilled += mass;
}
