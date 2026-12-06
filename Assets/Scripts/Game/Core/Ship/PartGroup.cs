using System;
using System.Collections.Generic;

/// <summary>One part of a PartGroup: its kind, how it is turned and the lowest corner of its box, relative to the group's own corner.</summary>
public readonly struct GroupPart
{
    public readonly PartKind Kind;
    public readonly Rot24 Rotation;
    public readonly Int3 Origin;
    public readonly Int3 Footprint;

    public GroupPart(PartKind kind, Rot24 rotation, Int3 origin)
    {
        Kind = kind; Rotation = rotation; Origin = origin; Footprint = rotation.Footprint(PartDef.Of(kind).Size);
    }

    public PartDef Def => PartDef.Of(Kind);
    public Int3 End => Origin + Footprint;

    public IEnumerable<Int3> Cells()
    {
        for (int x = Origin.X; x < End.X; x++)
        for (int y = Origin.Y; y < End.Y; y++)
        for (int z = Origin.Z; z < End.Z; z++)
            yield return new Int3(x, y, z);
    }
}

/// <summary>
/// A copied set of parts, free of the ship it came from: each part with its turn and its place relative to the group's lowest corner.
/// It can be turned in 90° steps and laid onto a ship's face (paste). Plain C#, tested in EditMode.
/// </summary>
public sealed class PartGroup
{
    static readonly Int3[] Neighbours =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };

    readonly List<GroupPart> parts;

    public IReadOnlyList<GroupPart> Parts => parts;
    public int Count => parts.Count;
    /// <summary>The size of the box that holds the group, in cells.</summary>
    public Int3 Size { get; }

    PartGroup(List<GroupPart> list)
    {
        parts = list;
        Int3 min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue), max = new Int3(int.MinValue, int.MinValue, int.MinValue);
        foreach (GroupPart p in list) { min = Int3.Min(min, p.Origin); max = Int3.Max(max, p.End); }
        Size = list.Count == 0 ? Int3.Zero : max - min;
    }

    /// <summary>A group from ship parts (their turns kept, their places made relative to the lowest corner of them all).</summary>
    public static PartGroup FromParts(IEnumerable<ShipPart> source)
    {
        var picked = new List<ShipPart>(source);
        var min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (ShipPart p in picked) min = Int3.Min(min, p.Origin);
        var list = new List<GroupPart>(picked.Count);
        foreach (ShipPart p in picked) list.Add(new GroupPart(p.Kind, p.Rotation, p.Origin - min));
        return new PartGroup(list);
    }

    public int CountOf(PartKind kind)
    {
        int n = 0;
        foreach (GroupPart p in parts) if (p.Kind == kind) n++;
        return n;
    }

    /// <summary>
    /// The group turned about a ship axis, as the whole of it: every part's box and turn move with it, and the result is shifted so its
    /// lowest corner is at zero again (R and T turn the paste ghost this way).
    /// </summary>
    public PartGroup Turned(Rot24 turn)
    {
        var turned = new List<GroupPart>(parts.Count);
        var min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (GroupPart p in parts)
        {
            Int3 a = turn.Rotate(p.Origin), b = turn.Rotate(p.End);
            Int3 low = Int3.Min(a, b);
            turned.Add(new GroupPart(p.Kind, p.Rotation.Then(turn), low));
            min = Int3.Min(min, low);
        }
        for (int i = 0; i < turned.Count; i++) turned[i] = new GroupPart(turned[i].Kind, turned[i].Rotation, turned[i].Origin - min);
        return new PartGroup(turned);
    }

    /// <summary>Whether the group could be pasted with its lowest corner at Origin. When not, Reason says why.</summary>
    public bool CanPlace(ShipDesign design, IPartSupply supply, Int3 origin, out string reason)
    {
        // Only one grinder or tractor beam per ship.
        foreach (GroupPart p in parts)
            if (p.Def.Unique && design.CountOf(p.Kind) > 0) { reason = $"Only one {p.Def.Name.ToLowerInvariant()} per ship"; return false; }

        foreach (GroupPart p in parts)
            foreach (Int3 c in p.Cells())
            {
                ShipPart other = design.PartAt(c + origin);
                if (other != null) { reason = $"Overlaps the {other.Def.Name.ToLowerInvariant()}"; return false; }
            }

        if (design.Count > 0 && PlacementOrder(design, origin).Count < parts.Count)
        {
            reason = TouchesShip(design, origin) ? "Part of the group would float free of the ship" : "Must touch a part face to face";
            return false;
        }

        if (supply != null)
        {
            foreach (PartDef def in PartDef.All)
            {
                int need = CountOf(def.Kind);
                int have = supply.Count(def.Kind);
                if (need > have) { reason = have > 0 ? $"Need {need} {def.Name} (own {have})" : $"Need {need} {def.Name}"; return false; }
            }
        }
        reason = null;
        return true;
    }

    bool TouchesShip(ShipDesign design, Int3 origin)
    {
        foreach (GroupPart p in parts)
            foreach (Int3 c in p.Cells())
                foreach (Int3 n in Neighbours)
                    if (design.IsOccupied(c + origin + n)) return true;
        return false;
    }

    /// <summary>
    /// The parts in an order they can be placed one after another (each touches the ship or a part placed before it), with Origin turned
    /// into ship cells. Shorter than the group when some part could never touch the ship.
    /// </summary>
    public List<GroupPart> PlacementOrder(ShipDesign design, Int3 origin)
    {
        var owner = new Dictionary<Int3, int>();
        for (int i = 0; i < parts.Count; i++) foreach (Int3 c in parts[i].Cells()) owner[c] = i;

        var order = new List<int>();
        var queued = new bool[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            bool touches = design.Count == 0 && i == 0;
            foreach (Int3 c in parts[i].Cells())
            {
                if (touches) break;
                foreach (Int3 n in Neighbours) if (design.IsOccupied(c + origin + n)) { touches = true; break; }
            }
            if (touches) { queued[i] = true; order.Add(i); }
        }
        for (int k = 0; k < order.Count; k++)
            foreach (Int3 c in parts[order[k]].Cells())
                foreach (Int3 n in Neighbours)
                    if (owner.TryGetValue(c + n, out int j) && !queued[j]) { queued[j] = true; order.Add(j); }

        var placed = new List<GroupPart>(order.Count);
        foreach (int i in order) placed.Add(new GroupPart(parts[i].Kind, parts[i].Rotation, parts[i].Origin + origin));
        return placed;
    }
}
