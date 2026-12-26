using System;
using System.Collections.Generic;

/// <summary>One part's box in a ship's frame, in metres.</summary>
public readonly struct HullBox
{
    public readonly Vec3 Min, Max;
    public HullBox(Vec3 min, Vec3 max) { Min = min; Max = max; }

    /// <summary>The two boxes share room when this one is grown by Grow on every side (a negative one: shrunk).</summary>
    public bool Meets(in HullBox o, float grow) =>
        Min.X - grow < o.Max.X && Max.X + grow > o.Min.X && Min.Y - grow < o.Max.Y && Max.Y + grow > o.Min.Y && Min.Z - grow < o.Max.Z && Max.Z + grow > o.Min.Z;

    public HullBox Grown(float by) => new HullBox(Min - new Vec3(by, by, by), Max + new Vec3(by, by, by));

    /// <summary>The box round both.</summary>
    public HullBox With(in HullBox o) => new HullBox(
        new Vec3(Math.Min(Min.X, o.Min.X), Math.Min(Min.Y, o.Min.Y), Math.Min(Min.Z, o.Min.Z)),
        new Vec3(Math.Max(Max.X, o.Max.X), Math.Max(Max.Y, o.Max.Y), Math.Max(Max.Z, o.Max.Z)));

    /// <summary>The room it takes up while it slides this far.</summary>
    public HullBox Swept(Vec3 by) => With(new HullBox(Min + by, Max + by));

    public bool Holds(Vec3 p) => p.X > Min.X && p.X < Max.X && p.Y > Min.Y && p.Y < Max.Y && p.Z > Min.Z && p.Z < Max.Z;

    /// <summary>The straight way from A to B goes through the box (its skin doesn't count).</summary>
    public bool Cuts(Vec3 a, Vec3 b)
    {
        const float skin = 0.01f;
        float from = 0f, to = 1f;
        for (int i = 0; i < 3; i++)
        {
            float lo = Min[i] + skin - a[i], hi = Max[i] - skin - a[i], way = b[i] - a[i];
            if (Math.Abs(way) < 1e-6f) { if (lo > 0f || hi < 0f) return false; continue; }
            float t0 = lo / way, t1 = hi / way;
            if (t0 > t1) { float t = t0; t0 = t1; t1 = t; }
            if (t0 > from) from = t0;
            if (t1 < to) to = t1;
            if (from >= to) return false;
        }
        return true;
    }
}

/// <summary>A docked group's hull as the boxes of its ships' parts, in one ship's frame: what must not overlap when two groups dock.</summary>
public static class DockHull
{
    /// <summary>Adds a ship's parts (scaffolds too: they fill their cells). Pose is the ship's in the frame the boxes are wanted in.</summary>
    public static void Add(ShipDesign design, in DockPose pose, List<HullBox> into)
    {
        if (design == null) return;
        IReadOnlyList<ShipPart> parts = design.Parts;
        for (int i = 0; i < parts.Count; i++) into.Add(Move(new HullBox(new Vec3(parts[i].Origin), new Vec3(parts[i].End)), pose));
    }

    public static HullBox Move(in HullBox box, in DockPose pose)
    {
        Vec3 a = pose.Apply(box.Min), b = pose.Apply(box.Max);
        return new HullBox(new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)), new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z)));
    }

    public static HullBox Bounds(List<HullBox> boxes)
    {
        if (boxes.Count == 0) return default;
        HullBox all = boxes[0];
        for (int i = 1; i < boxes.Count; i++) all = all.With(boxes[i]);
        return all;
    }

    /// <summary>How far the hull reaches from a point (its centre of mass), whichever way it is turned.</summary>
    public static float Reach(List<HullBox> boxes, Vec3 from)
    {
        float most = 0f;
        for (int i = 0; i < boxes.Count; i++)
        {
            Vec3 a = from - boxes[i].Min, b = boxes[i].Max - from;
            most = Math.Max(most, new Vec3(Math.Max(Math.Abs(a.X), Math.Abs(b.X)), Math.Max(Math.Abs(a.Y), Math.Abs(b.Y)), Math.Max(Math.Abs(a.Z), Math.Abs(b.Z))).SqrMagnitude);
        }
        return (float)Math.Sqrt(most);
    }
}
