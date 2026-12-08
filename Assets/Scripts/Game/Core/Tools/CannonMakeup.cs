using System;
using System.Collections.Generic;

/// <summary>
/// What a burst of chips is made of: kinds of matter and the share of each (adding up to 1, largest first). Every chip of a burst points at
/// the same one, and a collected chip pays its Mass into the cargo according to it. Immutable once made. Plain C#.
/// </summary>
public sealed class CannonMakeup
{
    readonly Matter[] kinds;
    readonly float[] shares;

    /// <summary>Plain regolith: what a chip is made of when nothing is known about where it came from.</summary>
    public static readonly CannonMakeup Regolith = new CannonMakeup(new[] { Matter.Regolith }, new[] { 1f });

    CannonMakeup(Matter[] kinds, float[] shares)
    {
        this.kinds = kinds;
        this.shares = shares;
    }

    public int Count => kinds.Length;
    public Matter Kind(int index) => kinds[index];
    public float Share(int index) => shares[index];
    /// <summary>The kind there is most of.</summary>
    public Matter Dominant => kinds[0];

    /// <summary>
    /// The makeup of amounts (parallel to kinds, in any unit): the same kind twice is added together, empty and negative amounts are dropped,
    /// and the rest are scaled to add up to 1, largest first. With nothing left it is plain regolith.
    /// </summary>
    public static CannonMakeup FromAmounts(IReadOnlyList<Matter> kinds, IReadOnlyList<float> amounts)
    {
        var sums = new Dictionary<Matter, float>();
        float total = 0f;
        int n = Math.Min(kinds.Count, amounts.Count);
        for (int i = 0; i < n; i++)
        {
            float a = amounts[i];
            if (!(a > 0f)) continue;
            sums.TryGetValue(kinds[i], out float have);
            sums[kinds[i]] = have + a;
            total += a;
        }
        if (total <= 0f) return Regolith;

        var list = new List<KeyValuePair<Matter, float>>(sums);
        list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : ((int)a.Key).CompareTo((int)b.Key));
        var k = new Matter[list.Count];
        var s = new float[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            k[i] = list[i].Key;
            s[i] = list[i].Value / total;
        }
        return new CannonMakeup(k, s);
    }

    /// <summary>
    /// The makeup of a body from the Mass of each palette slot, when nothing better is known: natural materials (regolith, basalt, ice) count
    /// NaturalBias times as much, because chips come off the outside first and the outside is mostly the natural material.
    /// </summary>
    public static CannonMakeup FromLedger(IReadOnlyList<Matter> kinds, IReadOnlyList<float> slotMass, float naturalBias)
    {
        var weighted = new float[Math.Min(kinds.Count, slotMass.Count)];
        for (int i = 0; i < weighted.Length; i++) weighted[i] = slotMass[i] * (MatterInfo.IsNatural(kinds[i]) ? Math.Max(1f, naturalBias) : 1f);
        return FromAmounts(kinds, weighted);
    }

    /// <summary>The kind at a position U (0 up to 1) along the shares: pick one for a chip by rolling U.</summary>
    public Matter Pick(float u)
    {
        float edge = 0f;
        for (int i = 0; i < kinds.Length; i++)
        {
            edge += shares[i];
            if (u < edge) return kinds[i];
        }
        return kinds[kinds.Length - 1];
    }
}
