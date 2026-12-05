using System;
using System.Collections.Generic;

/// <summary>
/// What a whole body is made of: Mass of each kind of matter. Built from a body's ledger (AsteroidBody's slots) by
/// the game, or by hand in tests. Plain C#, no scene references.
/// </summary>
public sealed class BodyContents
{
    readonly float[] masses = new float[ShipStorage.MatterCount];

    /// <summary>Sum of the Mass of every kind of matter.</summary>
    public float TotalMass { get; private set; }

    /// <summary>Forgets everything, so the object can be filled again.</summary>
    public void Clear()
    {
        Array.Clear(masses, 0, masses.Length);
        TotalMass = 0f;
    }

    /// <summary>Adds Mass of a kind of matter (a kind that's added twice adds up). Zero, negative and NaN amounts are ignored.</summary>
    public void Add(Matter matter, float mass)
    {
        if (!(mass > 0f) || float.IsInfinity(mass)) return;
        masses[(int)matter] += mass;
        TotalMass += mass;
    }

    public float Mass(Matter matter) => masses[(int)matter];

    /// <summary>True when the body holds at least Threshold Mass of the matter.</summary>
    public bool Contains(Matter matter, float threshold) => masses[(int)matter] > 0f && masses[(int)matter] >= threshold;

    /// <summary>The body's value: every kind's Mass times its base price, natural materials included, no markup.</summary>
    public float Value
    {
        get
        {
            float total = 0f;
            for (int i = 0; i < masses.Length; i++)
                if (masses[i] > 0f) total += masses[i] * Economy.BasePrice((Matter)i);
            return total;
        }
    }

    /// <summary>Fills Into with each kind of matter present and its Mass, the most valuable first.</summary>
    public void Lines(List<KeyValuePair<Matter, float>> into)
    {
        into.Clear();
        for (int i = 0; i < masses.Length; i++)
            if (masses[i] > 0f) into.Add(new KeyValuePair<Matter, float>((Matter)i, masses[i]));
        into.Sort((a, b) => (b.Value * Economy.BasePrice(b.Key)).CompareTo(a.Value * Economy.BasePrice(a.Key)));
    }

    public void CopyFrom(BodyContents other)
    {
        Array.Copy(other.masses, masses, masses.Length);
        TotalMass = other.TotalMass;
    }
}
