using System;
using System.Collections.Generic;

/// <summary>
/// Which way a ship should be turned for its solar generators to make the most: the ship-local direction that should point at the star, and the turn
/// that brings it there. A panel makes output x cos(angle to the star) on its face (its other side too when it is two-sided), so the best direction is the
/// sum of the lit panels' normals, each weighted by its output, for the set of panels that direction lights. Plain C#, tested in EditMode.
/// </summary>
public static class SolarFacing
{
    /// <summary>One panel: the way its face looks (ship-local), what it makes square on, and whether its back works too.</summary>
    public readonly struct Panel
    {
        public readonly Vec3 Normal;
        public readonly float Output;
        public readonly bool TwoSided;
        public Panel(Vec3 normal, float output, bool twoSided = false) { Normal = normal.Normalized; Output = output; TwoSided = twoSided; }
    }

    /// <summary>A ship-local direction that could point at the star, and what the panels make then (at starlight 1).</summary>
    public readonly struct Way
    {
        public readonly Vec3 Toward;
        public readonly float Output;
        public Way(Vec3 toward, float output) { Toward = toward; Output = output; }
    }

    /// <summary>Directions within this share of the best are as good as it: the one that takes the smallest turn is used.</summary>
    public const float AsGood = 0.99f;

    /// <summary>What the panels make with the star this way (a ship-local direction), at starlight 1, with nothing shading them.</summary>
    public static float Output(IReadOnlyList<Panel> panels, Vec3 toward)
    {
        Vec3 d = toward.Normalized;
        float sum = 0f;
        for (int i = 0; i < panels.Count; i++)
        {
            float cosine = panels[i].Normal.Dot(d);
            if (panels[i].TwoSided) cosine = Math.Abs(cosine);
            if (cosine > 0f && panels[i].Output > 0f) sum += panels[i].Output * cosine;
        }
        return sum;
    }

    /// <summary>
    /// The ship-local direction that should point at the star for the most power, nothing shading the panels. Of several as good, the one nearest Present
    /// (where the star is now in the ship's frame). Zero, and output 0, with no working panel.
    /// </summary>
    public static Vec3 Best(IReadOnlyList<Panel> panels, Vec3 present, out float output)
    {
        var ways = new List<Way>();
        Candidates(panels, ways);
        Way best = Nearest(ways, present);
        output = best.Output;
        return best.Toward;
    }

    /// <summary>
    /// The best directions for a ship's own panels, counting what its other parts shade (ShipExposure): every one within AsGood of the best goes into Into
    /// (cleared first; empty when no panel can make anything). Costs a few rays a panel: keep the result until the parts change.
    /// </summary>
    public static void Ways(ShipDesign design, IReadOnlyList<ShipPart> working, List<Way> into)
    {
        into.Clear();
        if (design == null || working.Count == 0) return;
        var panels = new List<Panel>();
        for (int i = 0; i < working.Count; i++) Add(panels, new Vec3(working[i].Facing), working[i].PowerOutput);
        var clear = new List<Way>();
        Candidates(panels, clear);
        // Unshaded output is the most a direction can give, so once the next one can't come near the best found, the rest needn't be looked at.
        float best = 0f;
        for (int i = 0; i < clear.Count && clear[i].Output >= best * AsGood; i++)
        {
            float made = 0f;
            for (int p = 0; p < working.Count; p++) made += ShipExposure.SolarOutput(design, working[p], clear[i].Toward);
            if (!(made > 0f)) continue;
            into.Add(new Way(clear[i].Toward, made));
            best = Math.Max(best, made);
        }
        for (int i = into.Count - 1; i >= 0; i--) if (into[i].Output < best * AsGood) into.RemoveAt(i);
    }

    /// <summary>Of the ways as good as the best, the one nearest Present (a ship-local direction; zero: the best itself). A default Way with none.</summary>
    public static Way Nearest(IReadOnlyList<Way> ways, Vec3 present)
    {
        float most = 0f;
        for (int i = 0; i < ways.Count; i++) most = Math.Max(most, ways[i].Output);
        Vec3 now = present.Normalized;
        Way best = default;
        float nearest = float.NegativeInfinity;
        for (int i = 0; i < ways.Count; i++)
        {
            if (ways[i].Output < most * AsGood) continue;
            float near = ways[i].Toward.Dot(now);
            if (near <= nearest) continue;
            nearest = near;
            best = ways[i];
        }
        return best;
    }

    /// <summary>The rotation a ship should have so that Local (its own direction) points along Toward (a world direction): the smallest turn from the present one.</summary>
    public static Quat4 Turn(Quat4 present, Vec3 local, Vec3 toward)
    {
        Vec3 from = Rotate(present, local).Normalized, to = toward.Normalized;
        if (from == Vec3.Zero || to == Vec3.Zero) return present;
        float dot = from.Dot(to);
        Quat4 turn;
        if (dot < -0.99999f)
        {
            // Exactly the other way: half a turn about any axis across it.
            Vec3 axis = from.Cross(Math.Abs(from.X) < 0.7f ? new Vec3(1f, 0f, 0f) : new Vec3(0f, 1f, 0f)).Normalized;
            turn = new Quat4(axis.X, axis.Y, axis.Z, 0f);
        }
        else
        {
            Vec3 c = from.Cross(to);
            turn = Unit(new Quat4(c.X, c.Y, c.Z, 1f + dot));
        }
        return Unit(Times(turn, present));
    }

    /// <summary>A vector turned by a rotation.</summary>
    public static Vec3 Rotate(Quat4 q, Vec3 v)
    {
        var u = new Vec3(q.X, q.Y, q.Z);
        Vec3 t = u.Cross(v) * 2f;
        return v + t * q.W + u.Cross(t);
    }

    static Quat4 Times(Quat4 a, Quat4 b) => new Quat4(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    static Quat4 Unit(Quat4 q)
    {
        float m = (float)Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
        return m > 1e-9f ? new Quat4(q.X / m, q.Y / m, q.Z / m, q.W / m) : Quat4.Identity;
    }

    /// <summary>Panels looking the same way count as one.</summary>
    static void Add(List<Panel> panels, Vec3 normal, float output)
    {
        for (int i = 0; i < panels.Count; i++)
            if (!panels[i].TwoSided && panels[i].Normal.Dot(normal) > 0.9999f) { panels[i] = new Panel(normal, panels[i].Output + output); return; }
        panels.Add(new Panel(normal, output));
    }

    /// <summary>Directions worth trying, best first: from each of the 26 grid directions and each panel's own normal, both as it is and climbed to the best one near it.</summary>
    static void Candidates(IReadOnlyList<Panel> panels, List<Way> into)
    {
        into.Clear();
        void Try(Vec3 seed)
        {
            Keep(panels, seed.Normalized, into);
            Keep(panels, Climb(panels, seed.Normalized), into);
        }
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
            if (x != 0 || y != 0 || z != 0) Try(new Vec3(x, y, z));
        for (int i = 0; i < panels.Count; i++) { Try(panels[i].Normal); if (panels[i].TwoSided) Try(-panels[i].Normal); }
        into.Sort((a, b) => b.Output.CompareTo(a.Output));
    }

    static void Keep(IReadOnlyList<Panel> panels, Vec3 toward, List<Way> into)
    {
        for (int i = 0; i < into.Count; i++) if (into[i].Toward.Dot(toward) > 0.99999f) return;
        float output = Output(panels, toward);
        if (output > 0f) into.Add(new Way(toward, output));
    }

    /// <summary>From a direction, toward the summed normals of the panels it lights, until that changes nothing. Each step makes at least as much as the last.</summary>
    static Vec3 Climb(IReadOnlyList<Panel> panels, Vec3 from)
    {
        Vec3 d = from;
        for (int step = 0; step < 12; step++)
        {
            Vec3 sum = Vec3.Zero;
            for (int i = 0; i < panels.Count; i++)
            {
                if (!(panels[i].Output > 0f)) continue;
                float cosine = panels[i].Normal.Dot(d);
                if (cosine > -1e-4f) sum += panels[i].Normal * panels[i].Output; // edge on counts: leaning towards it only gains
                else if (panels[i].TwoSided) sum -= panels[i].Normal * panels[i].Output;
            }
            Vec3 next = sum.Normalized;
            if (next == Vec3.Zero || next.Dot(d) > 0.999999f) return d;
            d = next;
        }
        return d;
    }
}
