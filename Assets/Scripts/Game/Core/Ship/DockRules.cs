using System;
using System.Collections.Generic;

/// <summary>
/// Pure rules for docking arms. Two arms link face to face: ship B's frame sits in ship A's frame as pA = R * pB + T, where R is one of
/// the 4 Rot24 turns that make B's arm face opposite A's arm and T makes the two faces touch. Plain C#, tested in EditMode.
/// </summary>
public static class DockRules
{
    /// <summary>How far out of its face an arm looks for another arm at tier 1, in metres (plus ReachPerTier for each tier above).</summary>
    public const float ReachBase = 3f;
    public const float ReachPerTier = 1f;
    /// <summary>Lock when the faces are this close (metres), within LockAngleDeg of the snapped turn and LockSpeed (m/s) relative speed.</summary>
    public const float LockPosition = 0.15f;
    public const float LockAngleDeg = 5f;
    public const float LockSpeed = 0.4f;
    /// <summary>The gentle pull on the lighter ship while the arms line up: acceleration (m/s^2) and speed cap (m/s); turn acceleration (rad/s^2) and rate cap (rad/s).</summary>
    public const float PullAccel = 0.5f, PullMaxSpeed = 0.6f, TurnAccel = 0.4f, TurnMaxRate = 0.35f;
    /// <summary>The push apart on undock, in m/s.</summary>
    public const float SeparateSpeed = 0.3f;
    /// <summary>What an arm draws while engaged or linked, in kW (per tier block).</summary>
    public const float ArmPowerKW = 10f;
    /// <summary>The arm's facing must be this opposed to the other's (dot of the two facings) before it pulls.</summary>
    public const float MaxFacingDot = -0.5f;
    /// <summary>How far in front of the target arm a Dock order stops to line up, in metres.</summary>
    public const float StandOff = 2.5f;

    public static float Reach(int tier) => ReachBase + ReachPerTier * (Math.Max(1, tier) - 1);

    /// <summary>The 4 turns R (B frame to A frame) with R * facingB = -facingA.</summary>
    public static List<Rot24> Candidates(Int3 facingA, Int3 facingB)
    {
        var list = new List<Rot24>(4);
        Int3 want = new Int3(-facingA.X, -facingA.Y, -facingA.Z);
        for (int i = 0; i < Rot24.Count; i++)
            if (Rot24.FromIndex(i).Rotate(facingB) == want) list.Add(Rot24.FromIndex(i));
        return list;
    }

    /// <summary>The candidate nearest the current relative turn, given where B's axes (x, y, z) point now in A's frame (the sum of dot products: the nearest of the 4 rolls wins).</summary>
    public static Rot24 Nearest(Int3 facingA, Int3 facingB, Vec3 curX, Vec3 curY, Vec3 curZ)
    {
        Rot24 best = Rot24.Identity; float bestScore = float.NegativeInfinity;
        foreach (Rot24 r in Candidates(facingA, facingB))
        {
            float s = new Vec3(r.ColumnX).Dot(curX) + new Vec3(r.ColumnY).Dot(curY) + new Vec3(r.ColumnZ).Dot(curZ);
            if (s > bestScore) { bestScore = s; best = r; }
        }
        return best;
    }

    /// <summary>The middle of an arm's facing face in its ship's frame, in metres.</summary>
    public static Vec3 FaceCentre(ShipPart arm) => arm.Center + new Vec3(arm.Facing) * CargoGeometry.FaceDistance(arm);

    /// <summary>T in pA = R pB + T: B's arm face centre lands on A's arm face centre.</summary>
    public static Vec3 Offset(ShipPart armA, ShipPart armB, Rot24 r) => FaceCentre(armA) - r.Rotate(FaceCentre(armB));

    /// <summary>
    /// A new ship started on a free arm ("Build a new ship here"): a design of one Docking arm, and its pose in the arm's ship, face to face
    /// with the arm, its up kept as near the ship's up as the four turns allow.
    /// </summary>
    public static DockPose NewShipPose(ShipPart arm, out ShipDesign design)
    {
        design = new ShipDesign();
        ShipPart own = design.Place(PartKind.DockingArm, Rot24.Identity, new Int3(0, 0, 0));
        Rot24 best = Rot24.Identity;
        float bestUp = float.MinValue;
        foreach (Rot24 r in Candidates(arm.Facing, own.Facing))
        {
            float up = r.Rotate(new Vec3(0f, 1f, 0f)).Y;
            if (up > bestUp) { bestUp = up; best = r; }
        }
        return new DockPose(best, Offset(arm, own, best));
    }

    /// <summary>Lock when close in place, angle and speed.</summary>
    public static bool CanLock(float positionError, float angleErrorDeg, float relativeSpeed) =>
        positionError <= LockPosition && angleErrorDeg <= LockAngleDeg && relativeSpeed <= LockSpeed;

    /// <summary>The arms' gentle pull on the ship that moves (an acceleration): Error is from its arm's face to where it belongs, Speed how fast that face moves against the other ship.</summary>
    public static Vec3 Pull(Vec3 error, Vec3 speed) =>
        AutopilotMath.CapSpeed((AutopilotMath.CapSpeed(error * 1.2f, PullMaxSpeed) - speed) * 2f, PullAccel);

    /// <summary>The arms' turning pull (rad/s2): Turn is the turn still to make as a rotation vector, Spin its spin against the other ship.</summary>
    public static Vec3 Twist(Vec3 turn, Vec3 spin) =>
        AutopilotMath.CapSpeed((AutopilotMath.CapSpeed(turn * 1.2f, TurnMaxRate) - spin) * 2f, TurnAccel);

    /// <summary>The spin (rad/s) between two ships under which their arms lock.</summary>
    public const float LockSpin = 0.15f;

    /// <summary>The share of the correction ship A takes, by Mass: the lighter ship moves more (A's share is massB / (massA + massB)).</summary>
    public static float ShareOfA(float massA, float massB) => massB / Math.Max(1e-3f, massA + massB);

    /// <summary>Total mass and centre of a set of masses at centres.</summary>
    public static void Combine(IReadOnlyList<float> masses, IReadOnlyList<Vec3> centres, out float mass, out Vec3 centre)
    {
        double m = 0, x = 0, y = 0, z = 0;
        for (int i = 0; i < masses.Count; i++) { m += masses[i]; x += masses[i] * centres[i].X; y += masses[i] * centres[i].Y; z += masses[i] * centres[i].Z; }
        mass = (float)m;
        centre = m > 0 ? new Vec3((float)(x / m), (float)(y / m), (float)(z / m)) : Vec3.Zero;
    }
}

/// <summary>A pose of one ship's frame in another's: pParent = Rotation * pChild + Translation (metres, grid frames).</summary>
public readonly struct DockPose
{
    public readonly Rot24 Rotation;
    public readonly Vec3 Translation;
    public DockPose(Rot24 rotation, Vec3 translation) { Rotation = rotation; Translation = translation; }
    public static DockPose Identity => new DockPose(Rot24.Identity, Vec3.Zero);

    public Vec3 Apply(Vec3 p) => Rotation.Rotate(p) + Translation;

    /// <summary>The pose of the parent in the child (pChild = Inverse(pParent)).</summary>
    public DockPose Inverse { get { Rot24 inv = Rotation.Inverse; return new DockPose(inv, -inv.Rotate(Translation)); } }

    /// <summary>this (child in parent) then inner (grandchild in child): the grandchild in the parent.</summary>
    public DockPose Then(DockPose inner) => new DockPose(inner.Rotation.Then(Rotation), Rotation.Rotate(inner.Translation) + Translation);
}

/// <summary>One link between two ships' docking arms: ship B in ship A's frame.</summary>
public sealed class DockLink
{
    public int ShipA, ShipB;
    /// <summary>The origin cell of each ship's arm in its own grid (a part's id isn't kept across a save, its place is).</summary>
    public Int3 CellA, CellB;
    public DockPose Pose;
    public bool Involves(int ship) => ShipA == ship || ShipB == ship;
    public int Other(int ship) => ShipA == ship ? ShipB : ShipA;
    public Int3 CellOf(int ship) => ShipA == ship ? CellA : CellB;
    /// <summary>The pose of ship `child` in the frame of ship `parent` (one of the two ends).</summary>
    public DockPose Of(int child) => child == ShipB ? Pose : Pose.Inverse;
}

/// <summary>The links between ships: who is held to whom, and where. Ids are the roster's real ids (never Me).</summary>
public sealed class DockGraph
{
    readonly List<DockLink> links = new List<DockLink>();
    public IReadOnlyList<DockLink> Links => links;
    public int Revision { get; private set; }

    public DockLink Add(int a, Int3 cellA, int b, Int3 cellB, DockPose bInA)
    {
        if (a == b || IsPartLinked(a, cellA) || IsPartLinked(b, cellB) || SameGroup(a, b)) return null;
        var l = new DockLink { ShipA = a, ShipB = b, CellA = cellA, CellB = cellB, Pose = bInA };
        links.Add(l); Revision++;
        return l;
    }

    public bool Remove(DockLink link) { bool r = links.Remove(link); if (r) Revision++; return r; }

    /// <summary>Removes every link of a ship; returns how many.</summary>
    public int RemoveAllOf(int ship, List<DockLink> removed = null)
    {
        int n = 0;
        for (int i = links.Count - 1; i >= 0; i--) if (links[i].Involves(ship)) { removed?.Add(links[i]); links.RemoveAt(i); n++; }
        if (n > 0) Revision++;
        return n;
    }

    public void Clear() { if (links.Count > 0) Revision++; links.Clear(); }

    public bool IsPartLinked(int ship, Int3 cell)
    {
        foreach (DockLink l in links) if ((l.ShipA == ship && l.CellA == cell) || (l.ShipB == ship && l.CellB == cell)) return true;
        return false;
    }

    public bool IsDocked(int ship) { foreach (DockLink l in links) if (l.Involves(ship)) return true; return false; }

    public bool SameGroup(int a, int b)
    {
        var g = new List<int>(); Group(a, g);
        return g.Contains(b);
    }

    /// <summary>Every ship held together with this one (itself first; just itself when it is alone).</summary>
    public void Group(int ship, List<int> into)
    {
        into.Clear(); into.Add(ship);
        for (int i = 0; i < into.Count; i++)
            foreach (DockLink l in links)
                if (l.Involves(into[i]) && !into.Contains(l.Other(into[i]))) into.Add(l.Other(into[i]));
    }

    /// <summary>The pose of each member of the root's group in the root's frame (the root's is the identity). Chains and trees both work.</summary>
    public void Poses(int root, Dictionary<int, DockPose> into)
    {
        into.Clear(); into[root] = DockPose.Identity;
        var queue = new List<int> { root };
        for (int i = 0; i < queue.Count; i++)
            foreach (DockLink l in links)
            {
                if (!l.Involves(queue[i])) continue;
                int other = l.Other(queue[i]);
                if (into.ContainsKey(other)) continue;
                into[other] = into[queue[i]].Then(l.Of(other));
                queue.Add(other);
            }
    }

    /// <summary>The root of a group: the preferred ship when it is in it, else the lowest id.</summary>
    public static int ChooseRoot(IReadOnlyList<int> group, int preferred)
    {
        int best = int.MaxValue;
        foreach (int id in group) { if (id == preferred) return id; if (id < best) best = id; }
        return best;
    }

    // ---- save ----
    public List<DockLinkData> ToData()
    {
        var list = new List<DockLinkData>();
        foreach (DockLink l in links)
            list.Add(new DockLinkData { vesselA = l.ShipA, vesselB = l.ShipB, ax = l.CellA.X, ay = l.CellA.Y, az = l.CellA.Z, bx = l.CellB.X, by = l.CellB.Y, bz = l.CellB.Z, rot = l.Pose.Rotation.Index, tx = l.Pose.Translation.X, ty = l.Pose.Translation.Y, tz = l.Pose.Translation.Z });
        return list;
    }

    /// <summary>Loads saved links; those that are broken (NaN, loops, the same arm twice) are dropped.</summary>
    public void Load(IEnumerable<DockLinkData> data)
    {
        links.Clear(); Revision++;
        if (data == null) return;
        foreach (DockLinkData d in data)
        {
            if (d == null || float.IsNaN(d.tx + d.ty + d.tz) || float.IsInfinity(d.tx + d.ty + d.tz)) continue;
            Add(d.vesselA, new Int3(d.ax, d.ay, d.az), d.vesselB, new Int3(d.bx, d.by, d.bz), new DockPose(Rot24.FromIndex(d.rot), new Vec3(d.tx, d.ty, d.tz)));
        }
    }
}

/// <summary>One saved link (fleet.json "links"): ids are roster ids. Pose: pA = Rot24(rot) pB + (tx, ty, tz).</summary>
[Serializable]
public class DockLinkData
{
    public int vesselA, vesselB;
    public int ax, ay, az, bx, by, bz;   // the arms' origin cells in their ships
    public int rot;
    public float tx, ty, tz;
}
