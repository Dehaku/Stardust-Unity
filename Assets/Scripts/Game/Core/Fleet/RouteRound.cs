using System;
using System.Collections.Generic;

/// <summary>
/// The shortest way for a ship's centre from one point to another round a few boxes (each already grown by the ship's reach and a margin): straight when
/// nothing is in between, else by way of the boxes' corners. Made for docking: the target's hull and the ships near it. No garbage.
/// </summary>
public sealed class RouteRound
{
    /// <summary>The corners it goes round are this far outside the boxes, in metres.</summary>
    public const float CornerOut = 0.5f;
    const int MostBoxes = 8, MostNodes = 2 + MostBoxes * 8;

    readonly Vec3[] nodes = new Vec3[MostNodes];
    readonly float[] cost = new float[MostNodes];
    readonly int[] next = new int[MostNodes];
    readonly bool[] done = new bool[MostNodes];

    /// <summary>Metres of the way found.</summary>
    public float Length { get; private set; }

    /// <summary>
    /// The next point to fly to on the way from From to To, or false when there is none (one of them is inside a box, or the way is walled off).
    /// Last says that point is To itself.
    /// </summary>
    public bool Next(Vec3 from, Vec3 to, List<HullBox> boxes, out Vec3 point, out bool last)
    {
        point = to; last = true;
        Length = (to - from).Magnitude;
        if (Clear(from, to, boxes)) return true;
        last = false;
        // Worked out backward from the goal (node 0), so the answer is the first step from the ship (node 1).
        int count = 2;
        nodes[0] = to; nodes[1] = from;
        int most = Math.Min(boxes.Count, MostBoxes);
        for (int b = 0; b < most; b++)
        {
            HullBox o = boxes[b].Grown(CornerOut);
            for (int k = 0; k < 8; k++)
            {
                var c = new Vec3((k & 1) == 0 ? o.Min.X : o.Max.X, (k & 2) == 0 ? o.Min.Y : o.Max.Y, (k & 4) == 0 ? o.Min.Z : o.Max.Z);
                bool inside = false;
                for (int j = 0; j < boxes.Count && !inside; j++) inside = j != b && boxes[j].Holds(c);
                if (!inside) nodes[count++] = c;
            }
        }
        for (int i = 0; i < count; i++) { cost[i] = float.PositiveInfinity; next[i] = -1; done[i] = false; }
        cost[0] = 0f;
        for (int step = 0; step < count; step++)
        {
            int at = -1;
            for (int i = 0; i < count; i++) if (!done[i] && !float.IsInfinity(cost[i]) && (at < 0 || cost[i] < cost[at])) at = i;
            if (at < 0 || at == 1) break;
            done[at] = true;
            for (int i = 1; i < count; i++)
            {
                if (done[i]) continue;
                float c = cost[at] + (nodes[i] - nodes[at]).Magnitude;
                if (c >= cost[i] || !Clear(nodes[i], nodes[at], boxes)) continue;
                cost[i] = c; next[i] = at;
            }
        }
        if (next[1] < 0) { Length = float.PositiveInfinity; return false; }
        point = nodes[next[1]];
        last = next[1] == 0;
        Length = cost[1];
        return true;
    }

    static bool Clear(Vec3 a, Vec3 b, List<HullBox> boxes)
    {
        for (int i = 0; i < boxes.Count; i++) if (boxes[i].Cuts(a, b)) return false;
        return true;
    }
}
