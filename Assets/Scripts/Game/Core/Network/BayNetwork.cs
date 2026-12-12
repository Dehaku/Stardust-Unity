using System;
using System.Collections.Generic;

/// <summary>One storage bay of a network: which ship and part it is, what it holds, how much it can hold and where its centre is (in the frame the caller builds the network in).</summary>
public struct BayRef
{
    public int ShipId;
    public PartKey Key;
    public PartState State;
    public float Capacity;
    public Vec3 Centre;

    public BayRef(int shipId, PartKey key, PartState state, float capacity, Vec3 centre)
    { ShipId = shipId; Key = key; State = state; Capacity = Math.Max(0f, capacity); Centre = centre; }

    public float Used => State.Used;
    public float Free => Math.Max(0f, Capacity - Used);
}

/// <summary>
/// The storage bays of one network (a ship, or ships docked with crossfeed on), used as one hold. Deposits fill the bay nearest the
/// source first and spill over to the next nearest; takes empty the nearest bay holding the matter first. Capacity is a bay's own: lowering
/// it never deletes matter. Plain C#; rebuilt (Clear, Add) when the parts or the docking change, with no allocation after the lists are sized.
/// </summary>
public sealed class BayNetwork : IMatterStore
{
    readonly List<BayRef> bays = new List<BayRef>();
    readonly List<float> order = new List<float>(); // scratch: squared distance per bay
    readonly List<int> picks = new List<int>();     // scratch: bay indices, nearest first

    /// <summary>Where the network measures from when no position is given (the IHarvestSink members use it).</summary>
    public Vec3 DefaultFrom { get; set; }

    public int Count => bays.Count;
    public BayRef this[int i] => bays[i];
    public void Clear() => bays.Clear();
    public void Add(BayRef bay) { if (bay.State != null) bays.Add(bay); }
    public void Add(int shipId, PartKey key, PartState state, float capacity, Vec3 centre) => Add(new BayRef(shipId, key, state, capacity, centre));

    // ---- totals
    public float Capacity { get { float t = 0f; for (int i = 0; i < bays.Count; i++) t += bays[i].Capacity; return t; } }
    public float Used { get { float t = 0f; for (int i = 0; i < bays.Count; i++) t += bays[i].Used; return t; } }
    public float Free { get { float t = 0f; for (int i = 0; i < bays.Count; i++) t += bays[i].Free; return t; } }
    public bool IsFull => Free < ShipStorage.FullEpsilon;
    public bool IsEmpty => Used <= 0f;
    public float Fraction => Capacity > 0f ? Math.Min(1f, Used / Capacity) : 1f;
    public void Top(List<KeyValuePair<Matter, float>> into, int count)
    {
        into.Clear();
        for (int i = 0; i < ShipStorage.MatterCount; i++)
        {
            float a = Amount((Matter)i);
            if (a > 0f) into.Add(new KeyValuePair<Matter, float>((Matter)i, a));
        }
        into.Sort((a, b) => b.Value.CompareTo(a.Value));
        if (into.Count > count) into.RemoveRange(count, into.Count - count);
    }
    public float Amount(Matter m) { float t = 0f; for (int i = 0; i < bays.Count; i++) t += bays[i].State.Amount(m); return t; }

    // ---- IHarvestSink (measured from DefaultFrom)
    public float FreeCapacity => Free;
    public float Deposit(Matter matter, float amount) => Deposit(matter, amount, DefaultFrom);

    void SortNearest(Vec3 from)
    {
        picks.Clear(); order.Clear();
        for (int i = 0; i < bays.Count; i++)
        {
            order.Add((bays[i].Centre - from).SqrMagnitude);
            picks.Add(i);
        }
        // insertion sort, stable (list order breaks ties): bays are few and this allocates nothing
        for (int i = 1; i < picks.Count; i++)
        {
            int p = picks[i]; float d = order[p]; int j = i - 1;
            while (j >= 0 && order[picks[j]] > d) { picks[j + 1] = picks[j]; j--; }
            picks[j + 1] = p;
        }
    }

    /// <summary>Stores up to amount of the matter, nearest bay with room first, and returns how much fitted.</summary>
    public float Deposit(Matter matter, float amount, Vec3 from)
    {
        if (!(amount > 0f)) return 0f;
        SortNearest(from);
        float left = amount;
        for (int n = 0; n < picks.Count && left > 0f; n++)
        {
            BayRef b = bays[picks[n]];
            float room = b.Free;
            if (!(room > 0f)) continue;
            float put = Math.Min(room, left);
            if (b.State.Matter == null) b.State.Matter = new float[ShipStorage.MatterCount];
            b.State.Matter[(int)matter] += put;
            left -= put;
        }
        return amount - left;
    }

    /// <summary>Takes up to amount of the matter, from the bays nearest the position that hold it first; returns how much was taken.</summary>
    public float Take(Matter matter, float amount, Vec3 from)
    {
        if (!(amount > 0f)) return 0f;
        SortNearest(from);
        return TakeInPicks(matter, amount);
    }

    /// <summary>Takes up to amount of the matter in list order.</summary>
    public float Take(Matter matter, float amount)
    {
        if (!(amount > 0f)) return 0f;
        picks.Clear();
        for (int i = 0; i < bays.Count; i++) picks.Add(i);
        return TakeInPicks(matter, amount);
    }

    float TakeInPicks(Matter matter, float amount)
    {
        float left = amount;
        for (int n = 0; n < picks.Count && left > 0f; n++)
        {
            float[] m = bays[picks[n]].State.Matter;
            if (m == null) continue;
            float got = Math.Min(left, m[(int)matter]);
            if (got <= 0f) continue;
            m[(int)matter] -= got;
            if (m[(int)matter] < 1e-5f) m[(int)matter] = 0f;
            left -= got;
        }
        return amount - left;
    }
}
