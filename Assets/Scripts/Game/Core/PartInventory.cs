using System;

/// <summary>
/// The parts the player owns but hasn't built into the ship: a count per PartKind. Placing a part takes one, cancelling or removing
/// one gives it back, buying adds one and selling takes one. Plain C# so it is tested and saved with the rest of PlayerState.
/// </summary>
public sealed class PartInventory : IPartSupply
{
    static readonly int KindCount = Enum.GetValues(typeof(PartKind)).Length;

    readonly int[] counts = new int[KindCount];

    /// <summary>Raised whenever a count changes.</summary>
    public event Action Changed;

    public int Count(PartKind kind) => counts[(int)kind];

    /// <summary>Total number of parts held.</summary>
    public int Total { get { int t = 0; for (int i = 0; i < counts.Length; i++) t += counts[i]; return t; } }

    public bool TryTake(PartKind kind, int count = 1)
    {
        if (count < 0 || counts[(int)kind] < count) return false;
        if (count == 0) return true;
        counts[(int)kind] -= count;
        Changed?.Invoke();
        return true;
    }

    public void Give(PartKind kind, int count = 1)
    {
        if (count <= 0) return;
        counts[(int)kind] += count;
        Changed?.Invoke();
    }

    /// <summary>The counts in PartKind order (a copy, for saving).</summary>
    public int[] ToArray() => (int[])counts.Clone();

    /// <summary>Replaces the counts from a saved array (extra entries are ignored, missing ones are 0, negatives are 0).</summary>
    public void Load(int[] saved)
    {
        for (int i = 0; i < counts.Length; i++) counts[i] = saved != null && i < saved.Length ? Math.Max(0, saved[i]) : 0;
        Changed?.Invoke();
    }
}
