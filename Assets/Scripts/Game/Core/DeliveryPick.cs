using System;
using System.Collections.Generic;

/// <summary>A body inside a station's dock radius that could be handed in: who it is (the caller's own index), whether the ship holds it, and how far it is.</summary>
public struct DeliveryCandidate
{
    /// <summary>The caller's index for the body (a place in its own list); breaks ties so the order never wobbles.</summary>
    public int Id;
    /// <summary>The ship holds it: the tractor has it latched, a clamp has it, or it is welded in a cargo bay.</summary>
    public bool Held;
    /// <summary>How far the body's centre is from the ship, in metres.</summary>
    public float Distance;
}

/// <summary>
/// Which body to hand in when several are inside the dock radius: one the ship holds first, then the nearest to the ship. The caller
/// walks the sorted list, taking the first one the station accepts. Plain C#, tested in EditMode.
/// </summary>
public static class DeliveryPick
{
    static readonly Comparison<DeliveryCandidate> byPreference = Compare;

    /// <summary>Negative when a should be tried before b: held before loose, then nearer before farther, then the lower Id.</summary>
    public static int Compare(DeliveryCandidate a, DeliveryCandidate b)
    {
        if (a.Held != b.Held) return a.Held ? -1 : 1;
        int byDistance = a.Distance.CompareTo(b.Distance);
        return byDistance != 0 ? byDistance : a.Id.CompareTo(b.Id);
    }

    /// <summary>Sorts the candidates in place, most preferred first. Doesn't allocate.</summary>
    public static void Order(List<DeliveryCandidate> candidates) => candidates.Sort(byPreference);
}
