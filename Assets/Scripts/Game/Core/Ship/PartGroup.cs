using System;
using System.Collections.Generic;

/// <summary>One part of a PartGroup: its kind and tier, how it is turned and the lowest corner of its box, relative to the group's own corner.</summary>
public readonly struct GroupPart
{
    public readonly PartKind Kind;
    public readonly int Tier;
    public readonly Rot24 Rotation;
    public readonly Int3 Origin;
    public readonly Int3 Footprint;

    public GroupPart(PartKind kind, Rot24 rotation, Int3 origin, int tier = 1)
    {
        Kind = kind; Rotation = rotation; Origin = origin;
        Tier = PartDef.Of(kind).ClampTier(tier);
        Footprint = rotation.Footprint(PartDef.Of(kind).SizeAt(Tier));
    }

    public PartDef Def => PartDef.Of(Kind);
    public Int3 End => Origin + Footprint;

    /// <summary>The cells it fills: its box, or only the shell of a hollow part.</summary>
    public IEnumerable<Int3> Cells() => ShipPart.ShellCells(Origin, Footprint, Def.Hollow);
}

/// <summary>
/// A copied set of parts, free of the ship it came from: each part with its turn and its place relative to the group's lowest corner.
/// One part is the anchor, the part the copy was grabbed by: turning keeps its cell where it is, and it is the part that is set on a face
/// when the group is placed by clicking. The group can be turned in 90° steps, mirrored left to right and laid onto a ship. Plain C#,
/// tested in EditMode.
/// </summary>
public sealed class PartGroup
{
    static readonly Int3[] Neighbours =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };

    readonly List<GroupPart> parts;
    readonly int anchorIndex;

    public IReadOnlyList<GroupPart> Parts => parts;
    public int Count => parts.Count;
    /// <summary>The size of the box that holds the group, in cells.</summary>
    public Int3 Size { get; }
    /// <summary>The part the group is held by (the one grabbed when it was copied). Only for a group that has parts.</summary>
    public GroupPart Anchor => parts[anchorIndex];
    /// <summary>
    /// The cell that stays put when the group is turned: a cell of the anchor part, relative to the group's lowest corner (the anchor part's
    /// own lowest cell when copied). At paste origin O it lies on ship cell O + AnchorCell.
    /// </summary>
    public Int3 AnchorCell { get; }

    PartGroup(List<GroupPart> list, int anchor, Int3 anchorCell)
    {
        parts = list;
        anchorIndex = anchor;
        AnchorCell = anchorCell;
        Int3 min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue), max = new Int3(int.MinValue, int.MinValue, int.MinValue);
        foreach (GroupPart p in list) { min = Int3.Min(min, p.Origin); max = Int3.Max(max, p.End); }
        Size = list.Count == 0 ? Int3.Zero : max - min;
    }

    /// <summary>A group from ship parts, held by the one lying lowest (see the other overload).</summary>
    public static PartGroup FromParts(IEnumerable<ShipPart> source) => FromParts(source, null, out _);

    /// <summary>
    /// A group from ship parts (their turns kept, their places made relative to the lowest corner of them all), held by Anchor (the part
    /// that lies lowest when that is null or isn't one of them). LowestCorner is that corner on the ship they came from.
    /// </summary>
    public static PartGroup FromParts(IEnumerable<ShipPart> source, ShipPart anchor, out Int3 lowestCorner)
    {
        var picked = new List<ShipPart>(source);
        var min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (ShipPart p in picked) min = Int3.Min(min, p.Origin);
        var list = new List<GroupPart>(picked.Count);
        foreach (ShipPart p in picked) list.Add(new GroupPart(p.Kind, p.Rotation, p.Origin - min, p.Tier));
        int held = picked.IndexOf(anchor);
        if (held < 0) held = picked.IndexOf(ShipSelection.Lowest(picked));
        lowestCorner = picked.Count == 0 ? Int3.Zero : min;
        return new PartGroup(list, Math.Max(held, 0), held < 0 ? Int3.Zero : picked[held].Origin - min);
    }

    /// <summary>How many parts of this kind the group has, of any tier.</summary>
    public int CountOf(PartKind kind)
    {
        int n = 0;
        foreach (GroupPart p in parts) if (p.Kind == kind) n++;
        return n;
    }

    /// <summary>How many parts of this kind and tier the group has.</summary>
    public int CountOf(PartKind kind, int tier)
    {
        int n = 0;
        foreach (GroupPart p in parts) if (p.Kind == kind && p.Tier == tier) n++;
        return n;
    }

    /// <summary>
    /// The group turned about a ship axis, as the whole of it: every part's box and turn move with it, and the result is shifted so its
    /// lowest corner is at zero again (R and T turn the paste ghost this way). To keep the anchor cell where it was on the ship, paste the
    /// result at <see cref="OriginKeepingAnchor"/>.
    /// </summary>
    public PartGroup Turned(Rot24 turn)
    {
        var turned = new List<GroupPart>(parts.Count);
        var min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (GroupPart p in parts)
        {
            Int3 a = turn.Rotate(p.Origin), b = turn.Rotate(p.End);
            Int3 low = Int3.Min(a, b);
            turned.Add(new GroupPart(p.Kind, p.Rotation.Then(turn), low, p.Tier));
            min = Int3.Min(min, low);
        }
        for (int i = 0; i < turned.Count; i++) turned[i] = new GroupPart(turned[i].Kind, turned[i].Rotation, turned[i].Origin - min, turned[i].Tier);
        Int3 cellLow = Int3.Min(turn.Rotate(AnchorCell), turn.Rotate(AnchorCell + Int3.One)); // the anchor cell is a unit box too
        return new PartGroup(turned, anchorIndex, cellLow - min);
    }

    /// <summary>
    /// Where to paste <paramref name="next"/> (this group turned or mirrored) so its anchor cell lies on the ship cell this group's does
    /// when pasted at <paramref name="origin"/>.
    /// </summary>
    public Int3 OriginKeepingAnchor(Int3 origin, PartGroup next) => origin + AnchorCell - next.AnchorCell;

    /// <summary>
    /// The group mirrored across the ship's left-right plane (X becomes -X), each part's box and orientation flipped (Rot24.Mirrored), the
    /// result's lowest corner at zero. The anchor is the same part. Mirroring twice gives the group back.
    /// </summary>
    public PartGroup Mirrored()
    {
        var flipped = new List<GroupPart>(parts.Count);
        foreach (GroupPart p in parts)
            flipped.Add(new GroupPart(p.Kind, p.Rotation.Mirrored(), new Int3(Size.X - p.End.X, p.Origin.Y, p.Origin.Z), p.Tier));
        return new PartGroup(flipped, anchorIndex, new Int3(Size.X - 1 - AnchorCell.X, AnchorCell.Y, AnchorCell.Z));
    }

    /// <summary>
    /// Where the mirrored group goes so it is the reflection of this one pasted at <paramref name="origin"/>: across the plane halfway
    /// between rangeMin and rangeMax, the ship's cells along X (rangeMax one past the last, as a box's end).
    /// </summary>
    public Int3 MirroredOrigin(Int3 origin, int rangeMin, int rangeMax) => new Int3(rangeMin + rangeMax - origin.X - Size.X, origin.Y, origin.Z);

    /// <summary>Where to paste so the anchor part's box has its lowest corner at <paramref name="anchorBox"/> (placing the group by its anchor).</summary>
    public Int3 OriginForAnchorBox(Int3 anchorBox) => anchorBox - Anchor.Origin;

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
                for (int tier = 1; tier <= def.MaxTier; tier++)
                {
                    int need = CountOf(def.Kind, tier);
                    if (need == 0) continue;
                    int have = supply.Count(def.Kind, tier);
                    string name = def.NameAt(tier);
                    if (need > have)
                    {
                        reason = have > 0 ? $"Need {need} {name} (own {have})" : $"Need {need} {name}";
                        if (supply.Source is string source) reason += " in " + source;
                        return false;
                    }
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
        foreach (int i in order) placed.Add(new GroupPart(parts[i].Kind, parts[i].Rotation, parts[i].Origin + origin, parts[i].Tier));
        return placed;
    }
}
