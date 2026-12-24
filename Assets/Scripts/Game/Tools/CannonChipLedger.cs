using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the Mass cannon from making rock out of nothing. A shot's chips are thrown at once with the crater's nominal Mass, but a sphere edit
/// about a voxel wide removes a different amount (much less below about 1.3 voxels of radius, and it varies with the surface). So each struck
/// body's chips wait here until the body's recount is in, then are scaled to the Mass the body really lost (at most MaxOver times nominal,
/// so an unrelated change to the body, such as grinding, can't be paid out as chips). Shots on a body while its recount is pending
/// join the same group, measured from the Mass it had before the first of them.
///
/// A body that is gone (split, unloaded) before its recount, or a recount that takes over Timeout seconds, leaves its chips as they are.
/// </summary>
public static class CannonChipLedger
{
    const float Timeout = 5f;
    const float MaxOver = 3f;

    sealed class Group
    {
        public AsteroidBody Body;
        public float Before, Nominal, Started;
        public int Frame;
        public readonly List<ChipBody> Chips = new List<ChipBody>();
    }

    static readonly List<Group> groups = new List<Group>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetStatics() => groups.Clear();

    /// <summary>Notes a shot's chips: Before is the body's Mass just before the cut, Nominal the Mass the chips were thrown with.</summary>
    public static void Add(AsteroidBody body, float before, float nominal, List<ChipBody> chips)
    {
        if (body == null || nominal <= 0f || chips.Count == 0) return;
        Group group = null;
        foreach (Group g in groups) if (g.Body == body) { group = g; break; }
        if (group == null)
        {
            group = new Group { Body = body, Before = before, Started = Time.time };
            groups.Add(group);
        }
        group.Nominal += nominal;
        group.Frame = Time.frameCount;
        group.Chips.AddRange(chips);
    }

    /// <summary>Settles every group whose body has been recounted since its last shot. The Mass cannon calls it each frame.</summary>
    public static void Tick()
    {
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            Group g = groups[i];
            if (g.Body == null || Time.time - g.Started > Timeout) { groups.RemoveAt(i); continue; }
            if (g.Body.Recounting || Time.frameCount <= g.Frame) continue;
            float lost = Mathf.Clamp(g.Before - g.Body.VisibleMass, 0f, g.Nominal * MaxOver);
            float factor = lost / g.Nominal;
            if (Mathf.Abs(factor - 1f) > 0.001f)
                foreach (ChipBody chip in g.Chips) if (chip != null) chip.Rescale(factor);
            groups.RemoveAt(i);
        }
    }
}
