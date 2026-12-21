using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// The Warp Drive's numbers and rules. A warp folds space: the ship (and everything that goes with it) is moved to the arrival in an instant,
/// held still inside a green-and-black bubble for BubbleSeconds. Plain C#; the WarpDrive component in Game does the moving.
///
/// Range: a tier N drive reaches 25 km x 5^(N-1) (25, 125, 625, 3,125 km ...). The ship's range is its best working drive's tier.
/// Charge: the energy of a warp is EnergyPerStepKJ x steps x massFactor, where steps counts the 5x ranges the distance spans (25 km = 1,
/// 125 km = 2, 625 km = 3, in between continuous) and massFactor is the square root of the warped Mass over ReferenceMass. The drives fill it
/// from the ship's power at 1 MW x the sum of their tiers, so a tier N drive jumping its full range on a reference ship takes 6 s.
/// The Warp Brake (a warp of 0 km) costs BrakeEnergyKJ and takes BrakeChargeSeconds: it moves nothing, it just stops the ship dead.
/// Every warp turns GooShare of every matter in the warped ships' storage into Organic Goo (ConvertToGoo).
/// Distances are double metres and positions are GalacticPositions, so none of this depends on the floating origin.
/// </summary>
public static class WarpRules
{
    /// <summary>A tier 1 drive's reach, in metres.</summary>
    public const double BaseRangeMetres = 25000.0;
    /// <summary>Each tier reaches this many times further.</summary>
    public const double RangeFactor = 5.0;
    /// <summary>The Mass a warp's energy is quoted for (the same Mass units as ShipStats and PartDef).</summary>
    public const double ReferenceMass = 5000.0;
    /// <summary>The smallest mass factor: a tiny ship still pays this share of the reference energy.</summary>
    public const double MinMassFactor = 0.2;
    /// <summary>The energy of one 5x step on a reference ship, in kJ.</summary>
    public const double EnergyPerStepKJ = 6000.0;
    /// <summary>The Warp Brake's energy, in kJ.</summary>
    public const double BrakeEnergyKJ = 50.0;
    /// <summary>The Warp Brake's charge time, in seconds.</summary>
    public const float BrakeChargeSeconds = 1f;
    /// <summary>The bubble grows out of the drive for this long; the move happens the instant it is full.</summary>
    public const float GrowSeconds = 2f;
    /// <summary>The whole bubble, from first growth to gone, in seconds. Controls are locked and the ships held still for it.</summary>
    public const float BubbleSeconds = 10f;
    /// <summary>The bubble shrinks back into the drive for this long at the end.</summary>
    public const float ShrinkSeconds = 2f;
    /// <summary>The share of every matter in the storage bays that a warp turns into Organic Goo.</summary>
    public const float GooShare = 0.01f;
    /// <summary>How far past the edge of a lock zone an arrival is pulled back to, in metres.</summary>
    public const double ClearMargin = 10.0;

    /// <summary>The distances the drive's right-click panel offers, in km (0 is the Warp Brake).</summary>
    public static readonly double[] PanelKm = { 0, 25, 125, 625 };

    /// <summary>The reach of a tier in metres: 25 km x 5^(tier - 1), the tier clamped to 1..PartDef.TierCount.</summary>
    public static double RangeMetres(int tier)
    {
        tier = Math.Max(1, Math.Min(PartDef.TierCount, tier));
        return BaseRangeMetres * Math.Pow(RangeFactor, tier - 1);
    }

    /// <summary>The lowest tier whose range reaches the distance (1 for 25 km or less); PartDef.TierCount + 1 when no tier does.</summary>
    public static int TierFor(double metres)
    {
        for (int tier = 1; tier <= PartDef.TierCount; tier++)
            if (InRange(metres, tier)) return tier;
        return PartDef.TierCount + 1;
    }

    /// <summary>The distance is within a tier's range.</summary>
    public static bool InRange(double metres, int tier) => metres <= RangeMetres(tier) * (1.0 + 1e-9);

    /// <summary>How many 5x steps a warp spans: 0 for the Warp Brake (0 or less), else 1 + log5(distance / 25 km), at least 1 (60 km is about 1.54).</summary>
    public static double Steps(double metres)
    {
        if (!(metres > 0.0)) return 0.0;
        return 1.0 + Math.Max(0.0, Math.Log(metres / BaseRangeMetres) / Math.Log(RangeFactor));
    }

    /// <summary>The square root of the warped Mass over the reference Mass, at least MinMassFactor.</summary>
    public static double MassFactor(double mass) => Math.Max(MinMassFactor, Math.Sqrt(Math.Max(mass, 0.0) / ReferenceMass));

    /// <summary>The energy a warp of this distance takes for this much Mass, in kJ (the Warp Brake: BrakeEnergyKJ).</summary>
    public static double ChargeEnergyKJ(double metres, double mass)
    {
        if (!(metres > 0.0)) return BrakeEnergyKJ;
        return EnergyPerStepKJ * Steps(metres) * MassFactor(mass);
    }

    /// <summary>How fast the drives fill their charge, in kW: 1 MW x the sum of the working drives' tiers (at least one tier).</summary>
    public static float ChargeRateKW(int tierSum) => PartDef.WarpDrivePowerUse * Math.Max(1, tierSum);

    /// <summary>Seconds the charge takes at full power (the Warp Brake: BrakeChargeSeconds).</summary>
    public static double ChargeSeconds(double metres, double mass, int tierSum)
    {
        if (!(metres > 0.0)) return BrakeChargeSeconds;
        return ChargeEnergyKJ(metres, mass) / ChargeRateKW(tierSum);
    }

    /// <summary>The heat a drive of this tier makes while it charges, in kW (the same as PartHeat.WorkKW for it: a High part, by tier).</summary>
    public static float HeatKW(int tier) => PartHeat.HighKW * Math.Max(1, Math.Min(PartDef.TierCount, tier));

    /// <summary>
    /// Turns GooShare of every matter in the store (Propellant included; Organic Goo itself is left alone) into the same Mass of Organic Goo.
    /// Returns the Goo made. The Mass in the store doesn't change.
    /// </summary>
    public static float ConvertToGoo(IMatterStore store)
    {
        if (store == null) return 0f;
        float made = 0f;
        int count = Enum.GetValues(typeof(Matter)).Length;
        for (int i = 0; i < count; i++)
        {
            var m = (Matter)i;
            if (m == Matter.OrganicGoo) continue;
            float have = store.Amount(m);
            if (!(have > 0f)) continue;
            float taken = store.Take(m, have * GooShare);
            if (taken > 0f) made += taken;
        }
        if (!(made > 0f)) return 0f;
        float stored = store.Deposit(Matter.OrganicGoo, made);
        return stored;
    }

    /// <summary>The point <paramref name="standoff"/> metres short of the target on the line from <paramref name="from"/> to it (from itself when it is already closer than that).</summary>
    public static GalacticPosition StandOff(GalacticPosition from, GalacticPosition target, double standoff)
    {
        Double3 toTarget = target - from;
        double length = toTarget.Length;
        if (length <= standoff || length <= 0.0) return from;
        return target - toTarget / length * standoff;
    }

    /// <summary>
    /// Pulls an arrival back toward <paramref name="from"/> until it is outside every lock zone (plus ClearMargin), so a warp never lands a
    /// ship inside a mass lock zone. Returns <paramref name="from"/> if it comes all the way back.
    /// </summary>
    public static GalacticPosition ClearOf(GalacticPosition arrival, GalacticPosition from, IReadOnlyList<LockZone> zones)
    {
        if (zones == null || zones.Count == 0) return arrival;
        GalacticPosition pos = arrival;
        for (int pass = 0; pass < 16; pass++)
        {
            bool moved = false;
            for (int z = 0; z < zones.Count; z++)
            {
                LockZone zone = zones[z];
                if (zone.Gap(pos) >= 0.0) continue;
                Double3 back = from - pos;
                double backLength = back.Length;
                if (backLength <= 0.0) return from;
                Double3 u = back / backLength;
                // Where the ray pos + u t leaves the sphere (centre c, radius R): t = -b + sqrt(b^2 - (|pos - c|^2 - R^2)).
                double radius = zone.Reach + zone.Safe;
                Double3 rel = pos - zone.Centre;
                double b = u.Dot(rel);
                double disc = b * b - (rel.SqrLength - radius * radius);
                double t = disc > 0.0 ? -b + Math.Sqrt(disc) : 0.0;
                t += ClearMargin;
                if (t >= backLength) return from;
                pos = pos + u * t;
                moved = true;
            }
            if (!moved) break;
        }
        return pos;
    }

    /// <summary>A distance for people, in km: "0 km", "25 km", "3,125 km", "1.2 km".</summary>
    public static string Describe(double metres)
    {
        double km = Math.Max(0.0, metres) / 1000.0;
        string f = km >= 100.0 ? "N0" : "#,0.#";
        return km.ToString(f, CultureInfo.InvariantCulture) + " km";
    }
}
