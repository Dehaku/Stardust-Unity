using System;
using System.Collections.Generic;

/// <summary>A pair of free docking arms and the turn that joins them, and the straight way in: what a Dock order flies.</summary>
public struct DockChoice
{
    public ShipPart Mine, Theirs;
    /// <summary>The docking ship in the target's frame once docked.</summary>
    public DockPose Pose;
    /// <summary>The way out from the target's arm (target's frame, a unit axis). The ship comes in against it.</summary>
    public Vec3 Out;
    /// <summary>Metres out from the docked place where the straight way in begins (the gate): the ship's whole reach clears the target there.</summary>
    public float RunIn;
    /// <summary>Where the ship's centre of mass is when docked, and at the gate (target's frame).</summary>
    public Vec3 Docked, Gate;
    /// <summary>Metres to fly, with what is held against the pair counted as metres.</summary>
    public float Score;
}

/// <summary>Another ship near the target, as a ball in the target's frame.</summary>
public readonly struct DockObstacle
{
    public readonly Vec3 Centre;
    public readonly float Radius;
    public readonly string Name;
    public DockObstacle(Vec3 centre, float radius, string name) { Centre = centre; Radius = radius; Name = name; }
}

/// <summary>
/// Picks the arms and the turn for a Dock order. A pair counts only when the docked ships don't overlap and the ship can slide straight in to it, checked
/// with every part's box; of those the shortest way round wins, with something in hand for a place that keeps both ships level and nose with nose
/// (a Clamp ship's jaws belong ahead of the grinder's face) and for one with room to spare. Everything is in the target ship's frame. Plain C#.
/// </summary>
public sealed class DockPlanner
{
    /// <summary>Metres kept between the ship's furthest reach and the target's box on the way round.</summary>
    public const float RoundMargin = 2f;
    /// <summary>How far the parts are drawn in for the overlap check: docked ships' parts touch.</summary>
    const float Touch = -0.1f;
    /// <summary>Room to the sides a comfortable way in has, in metres.</summary>
    const float Comfort = 0.35f;
    /// <summary>What a pair is marked down by, in metres of flight: noses not in line (at right angles; twice for opposite), tops likewise, a tight way in.</summary>
    const float NoseCost = 40f, TopCost = 20f, TightCost = 15f;
    /// <summary>Another pair must be this many metres better before a ship on its way changes its mind.</summary>
    const float KeepGain = 15f;

    readonly RouteRound route = new RouteRound();
    readonly List<HullBox> around = new List<HullBox>(), moved = new List<HullBox>();
    readonly List<Rot24> turns = new List<Rot24>();
    HullBox keepOut;
    float reach;

    /// <summary>The boxes the last way round was worked out with (the target's hull first), for the flight to go round.</summary>
    public List<HullBox> Around => around;

    /// <summary>
    /// The best pair, or false with Why ("no room" or the name of what is in the way). Mine and Theirs are the hulls' boxes, each in its own ship's frame;
    /// Centre is my centre of mass in my frame, Here where it is now in the target's. Blocked (may be null) names what else is at a point near the target.
    /// LoadReach: how far a rock in my clamps reaches from Centre. Keep: the pair it is flying to now, if any.
    /// </summary>
    public bool Choose(List<HullBox> mine, Vec3 centre, List<ShipPart> myArms, Vec3 here, List<HullBox> theirs, List<ShipPart> theirArms,
                       List<DockObstacle> others, Func<Vec3, string> blocked, out DockChoice best, out string why, float loadReach = 0f, DockChoice? keep = null)
    {
        best = default; best.Score = float.PositiveInfinity;
        why = null;
        reach = Math.Max(DockHull.Reach(mine, centre), loadReach);
        keepOut = DockHull.Bounds(theirs).Grown(reach + RoundMargin);
        Surround(others);
        string inTheWay = null;
        foreach (ShipPart arm in theirArms)
            foreach (ShipPart own in myArms)
            {
                turns.Clear();
                turns.AddRange(DockRules.Candidates(arm.Facing, own.Facing));
                foreach (Rot24 r in turns)
                {
                    var c = new DockChoice { Mine = own, Theirs = arm, Pose = new DockPose(r, DockRules.Offset(arm, own, r)), Out = new Vec3(arm.Facing) };
                    c.Docked = c.Pose.Apply(centre);
                    float skin = Math.Max(keepOut.Max.Dot(c.Out), keepOut.Min.Dot(c.Out)); // the keep-out's face on that side
                    c.RunIn = Math.Max(DockRules.StandOff, skin - c.Docked.Dot(c.Out) + 1f);
                    c.Gate = c.Docked + c.Out * c.RunIn;
                    if (!SlidesIn(mine, theirs, c, Touch)) continue;
                    string by = InTheWay(c, reach, others) ?? blocked?.Invoke(c.Gate) ?? blocked?.Invoke(c.Docked + c.Out * (c.RunIn * 0.5f));
                    if (by != null) { inTheWay = by; continue; }
                    bool tight = !SlidesIn(mine, theirs, c, Comfort);
                    float way = Way(here, c.Gate);
                    c.Score = way + (1f - new Vec3(r.ColumnZ).Z) * NoseCost + (1f - new Vec3(r.ColumnY).Y) * TopCost + (tight ? TightCost : 0f);
                    if (keep.HasValue && keep.Value.Mine == own && keep.Value.Theirs == arm && keep.Value.Pose.Rotation == r) c.Score -= KeepGain;
                    if (c.Score < best.Score) best = c;
                }
            }
        if (!float.IsInfinity(best.Score)) return true;
        why = inTheWay;
        return false;
    }

    /// <summary>The keep-out boxes (Around) with the other ships where they are now: the target's, as Choose worked it out, and one round each of them.</summary>
    public void Surround(List<DockObstacle> others)
    {
        around.Clear();
        around.Add(keepOut);
        if (others == null) return;
        for (int i = 0; i < others.Count; i++)
        {
            float r = others[i].Radius + reach + RoundMargin;
            around.Add(new HullBox(others[i].Centre - new Vec3(r, r, r), others[i].Centre + new Vec3(r, r, r)));
        }
    }

    float Way(Vec3 here, Vec3 gate) => route.Next(here, gate, around, out _, out _) ? route.Length : (gate - here).Magnitude * 1.5f;

    static string InTheWay(in DockChoice c, float reach, List<DockObstacle> others)
    {
        if (others == null) return null;
        for (int i = 0; i < others.Count; i++)
        {
            Vec3 from = others[i].Centre - c.Docked;
            float along = Math.Max(0f, Math.Min(c.RunIn, from.Dot(c.Out)));
            if ((from - c.Out * along).Magnitude < others[i].Radius + reach) return others[i].Name;
        }
        return null;
    }

    /// <summary>My hull slides from the gate to its docked place without meeting the target's. Grow widens it to the sides (not along the way in, where the arms' faces meet).</summary>
    bool SlidesIn(List<HullBox> mine, List<HullBox> theirs, in DockChoice c, float grow)
    {
        moved.Clear();
        HullBox all = default;
        var wide = new Vec3(c.Out.X != 0f ? Touch : grow, c.Out.Y != 0f ? Touch : grow, c.Out.Z != 0f ? Touch : grow);
        for (int i = 0; i < mine.Count; i++)
        {
            HullBox b = DockHull.Move(mine[i], c.Pose).Swept(c.Out * c.RunIn);
            b = new HullBox(b.Min - wide, b.Max + wide);
            all = i == 0 ? b : all.With(b);
            moved.Add(b);
        }
        for (int i = 0; i < theirs.Count; i++)
        {
            HullBox o = theirs[i];
            if (!all.Meets(o, 0f)) continue;
            for (int k = 0; k < moved.Count; k++) if (moved[k].Meets(o, 0f)) return false;
        }
        return true;
    }
}
