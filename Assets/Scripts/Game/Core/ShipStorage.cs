using System;
using System.Collections.Generic;

/// <summary>
/// The ship's storage bay: Mass of each kind of matter, up to a capacity. Plain C# so it can be tested and
/// saved later.
/// </summary>
public sealed class ShipStorage : IMatterStore
{
    /// <summary>Default capacity in Mass. A placeholder: the design doesn't give a storage size yet.</summary>
    public const float DefaultCapacity = 500f;
    /// <summary>Free room under this counts as full. The grinder takes a fraction of the room left each step, so without it the last scraps would trickle in forever.</summary>
    public const float FullEpsilon = 0.25f;

    public static readonly int MatterCount = Enum.GetValues(typeof(Matter)).Length;

    readonly float[] amounts = new float[MatterCount];
    float capacity;

    public ShipStorage(float capacity = DefaultCapacity) { this.capacity = Math.Max(0f, capacity); }

    /// <summary>Largest total Mass the bay holds. Lowering it below what's stored doesn't remove anything (Free is then 0).</summary>
    public float Capacity { get => capacity; set => capacity = Math.Max(0f, value); }
    /// <summary>Total Mass stored.</summary>
    public float Used { get { float t = 0f; for (int i = 0; i < amounts.Length; i++) t += amounts[i]; return t; } }
    public float Free => Math.Max(0f, capacity - Used);
    public float FreeCapacity => Free;
    /// <summary>Used / Capacity, 0 to 1.</summary>
    public float Fraction => capacity > 0f ? Math.Min(1f, Used / capacity) : 1f;
    public bool IsFull => Free < FullEpsilon;
    public bool IsEmpty => Used <= 0f;
    public float Take(Matter matter, float amount, Vec3 from) => Take(matter, amount);
    public float Deposit(Matter matter, float amount, Vec3 from) => Add(matter, amount);
    /// <summary>Mass that was offered beyond the capacity and refused (it should stay 0 with a grinder that checks FreeCapacity first).</summary>
    public float Rejected { get; private set; }

    public float Amount(Matter matter) => amounts[(int)matter];

    /// <summary>Stores up to Amount of the matter and returns how much fitted. Never exceeds the capacity.</summary>
    public float Add(Matter matter, float amount)
    {
        if (!(amount > 0f)) return 0f; // also rejects NaN
        float accepted = Math.Min(amount, Free);
        if (accepted > 0f) amounts[(int)matter] += accepted;
        Rejected += amount - accepted;
        return accepted;
    }

    public float Deposit(Matter matter, float amount) => Add(matter, amount);

    /// <summary>Takes up to Amount of the matter out and returns how much was taken (no more than is held).</summary>
    public float Take(Matter matter, float amount)
    {
        if (!(amount > 0f)) return 0f;
        float taken = Math.Min(amount, amounts[(int)matter]);
        amounts[(int)matter] -= taken;
        if (amounts[(int)matter] < 1e-5f) amounts[(int)matter] = 0f;
        return taken;
    }

    /// <summary>Empties the bay.</summary>
    public void Clear() => Array.Clear(amounts, 0, amounts.Length);

    /// <summary>Makes the held amounts exactly those of another bay (the capacity stays; the amounts are kept even when over it, as a loaded save is).</summary>
    public void CopyFrom(ShipStorage other)
    {
        if (other == null || ReferenceEquals(other, this)) return;
        Array.Copy(other.amounts, amounts, amounts.Length);
    }

    /// <summary>Fills Into with the Count kinds of matter held in the largest amounts, largest first.</summary>
    public void Top(List<KeyValuePair<Matter, float>> into, int count)
    {
        into.Clear();
        for (int i = 0; i < amounts.Length; i++)
            if (amounts[i] > 0f) into.Add(new KeyValuePair<Matter, float>((Matter)i, amounts[i]));
        into.Sort((a, b) => b.Value.CompareTo(a.Value));
        if (into.Count > count) into.RemoveRange(count, into.Count - count);
    }
}
