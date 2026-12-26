using System;
using System.Collections.Generic;

/// <summary>
/// Room for a new part beside docked ships. ShipDesign only knows its own ship's cells; this asks the rest: a new part must not overlap a part of
/// any other ship of the docked group, nor stand on the face of a docking arm (this ship's or another's), where the partner sits or would dock.
/// The other ships and their poses come from the queue's DronePool (null when the ship isn't docked: then only its own arms count). Boxes are compared, not
/// cells, so a big part costs no more than a small one and a dock whose grids are half a cell apart still works. Plain C#, tested in EditMode.
/// </summary>
public static class DockedRoom
{
    /// <summary>Boxes nearer than this only touch (metres): the poses are floats.</summary>
    const float Slack = 0.01f;

    /// <summary>A box in metres, and whether only its shell (one cell thick) is filled.</summary>
    readonly struct Box
    {
        public readonly Vec3 Min, Max;
        public readonly bool Hollow;

        public Box(Vec3 min, Vec3 max, bool hollow) { Min = min; Max = max; Hollow = hollow; }

        public static Box Of(ShipPart p) => new Box(new Vec3(p.Origin), new Vec3(p.End), p.Def.Hollow);

        /// <summary>The same box in another ship's frame (a quarter turn keeps a box a box).</summary>
        public Box In(DockPose there)
        {
            Vec3 a = there.Apply(Min), b = there.Apply(Max);
            return new Box(new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)),
                           new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z)), Hollow);
        }

        /// <summary>The other box lies wholly in this one's empty inside.</summary>
        bool Encloses(Box o)
        {
            if (!Hollow) return false;
            for (int a = 0; a < 3; a++)
                if (o.Min[a] < Min[a] + 1f - Slack || o.Max[a] > Max[a] - 1f + Slack) return false;
            return true;
        }

        public bool Overlaps(Box o)
        {
            for (int a = 0; a < 3; a++)
                if (o.Max[a] - Min[a] < Slack || Max[a] - o.Min[a] < Slack) return false;
            return !Encloses(o) && !o.Encloses(this);
        }
    }

    /// <summary>Whether a part placed on the queue's ship keeps clear of the ships docked to it and of every docking arm's face. When not, Reason says what is in the way.</summary>
    public static bool IsClear(BuilderQueue ship, PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        PartDef def = PartDef.Of(kind);
        var part = new Box(new Vec3(origin), new Vec3(origin + rotation.Footprint(def.SizeAt(tier))), def.Hollow);
        DronePool pool = ship.Pool;
        if (pool != null)
            for (int i = 0; i < pool.Count; i++)
            {
                DronePool.Member other = pool[i];
                if (other.Queue == ship) continue;
                Box there = part.In(pool.Between(ship.SelfId, other.ShipId));
                IReadOnlyList<ShipPart> parts = other.Queue.Design.Parts;
                for (int k = 0; k < parts.Count; k++)
                    if (there.Overlaps(Box.Of(parts[k]))) { reason = $"Overlaps {Whose(other)} {parts[k].Def.Name.ToLowerInvariant()}"; return false; }
                if (OnAnArm(there, parts)) { reason = $"Covers the face of {Whose(other)} docking arm"; return false; }
            }
        if (OnAnArm(part, ship.Design.Parts)) { reason = "Covers a docking arm's face"; return false; }
        reason = null;
        return true;
    }

    static string Whose(DronePool.Member ship) => string.IsNullOrEmpty(ship.Name) ? "the docked ship's" : ship.Name + "'s";

    /// <summary>The box stands in the cells right in front of one of these docking arms.</summary>
    static bool OnAnArm(Box box, IReadOnlyList<ShipPart> parts)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            ShipPart arm = parts[i];
            if (arm.Kind != PartKind.DockingArm) continue;
            Int3 f = arm.Facing, low = arm.Origin, high = arm.End;
            for (int a = 0; a < 3; a++)
            {
                if (f[a] > 0) { low = low.With(a, arm.End[a]); high = high.With(a, arm.End[a] + 1); }
                else if (f[a] < 0) { high = high.With(a, arm.Origin[a]); low = low.With(a, arm.Origin[a] - 1); }
            }
            if (box.Overlaps(new Box(new Vec3(low), new Vec3(high), false))) return true;
        }
        return false;
    }
}
