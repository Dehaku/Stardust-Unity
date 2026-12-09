using System;
using System.Collections.Generic;

/// <summary>
/// A ship as a set of parts on an integer grid (1 block = 1 m, local to the ship's root). Parts are cuboids covering one or more
/// cells, in any of the 24 orientations. The rules:
/// - a new part must touch an existing part face to face (corners and edges don't count) and must not overlap one;
/// - removing a part is refused if it is the last one or if it would split the ship in pieces (connectivity by face adjacency);
///   damage ignores that rule: RemoveParts takes parts out and ConnectedGroups and Extract split what is left into pieces;
/// - the grinder, the tractor beam and the cockpit are one per ship.
/// Plain C#, no Unity types, so the rules are tested in EditMode.
/// </summary>
public sealed class ShipDesign
{
    static readonly Int3[] Neighbours =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };

    readonly List<ShipPart> parts = new List<ShipPart>();
    readonly Dictionary<Int3, ShipPart> cells = new Dictionary<Int3, ShipPart>();
    int nextId = 1;

    public IReadOnlyList<ShipPart> Parts => parts;
    public int Count => parts.Count;

    /// <summary>The part filling a cell, or null.</summary>
    public ShipPart PartAt(Int3 cell) => cells.TryGetValue(cell, out ShipPart part) ? part : null;
    public bool IsOccupied(Int3 cell) => cells.ContainsKey(cell);

    /// <summary>The first part of this kind, or null.</summary>
    public ShipPart Find(PartKind kind)
    {
        foreach (ShipPart p in parts) if (p.Kind == kind) return p;
        return null;
    }

    public int CountOf(PartKind kind)
    {
        int n = 0;
        foreach (ShipPart p in parts) if (p.Kind == kind) n++;
        return n;
    }

    public void Clear()
    {
        parts.Clear();
        cells.Clear();
        nextId = 1;
    }

    // ------------------------------------------------------------------ placing

    /// <summary>
    /// The lowest corner for a part of this footprint to sit on the face of the cell Hit, whose outward normal is Normal (a unit
    /// vector along an axis): the box lies on the outside of the face, and on the face's own plane it is centred on the hit cell.
    /// </summary>
    public static Int3 OriginOnFace(Int3 footprint, Int3 hit, Int3 normal)
    {
        int[] o = new int[3];
        for (int a = 0; a < 3; a++)
        {
            if (normal[a] > 0) o[a] = hit[a] + 1;
            else if (normal[a] < 0) o[a] = hit[a] - footprint[a];
            else o[a] = hit[a] - footprint[a] / 2;
        }
        return new Int3(o[0], o[1], o[2]);
    }

    /// <summary>
    /// Whether a part of this kind could be placed, turned by Rotation with the lowest corner of its box at Origin. When not, Reason says
    /// why (overlap, nothing to touch, a second grinder or tractor).
    /// </summary>
    public bool CanPlace(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => CanPlace(kind, 1, rotation, origin, out reason);

    /// <summary>Whether a part of this kind and tier could be placed (see the tier 1 overload).</summary>
    public bool CanPlace(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        PartDef def = PartDef.Of(kind);
        if (def.Unique && CountOf(kind) > 0) { reason = $"Only one {def.Name.ToLowerInvariant()} per ship"; return false; }
        Int3 footprint = rotation.Footprint(def.SizeAt(tier));

        // A hollow part's inside is empty: parts may stand there.
        foreach (Int3 cell in ShipPart.ShellCells(origin, footprint, def.Hollow))
            if (cells.TryGetValue(cell, out ShipPart other)) { reason = $"Overlaps the {other.Def.Name.ToLowerInvariant()}"; return false; }
        if (parts.Count == 0) { reason = null; return true; }

        // Touching: a neighbouring cell of the box that is filled by a part. (No cell of the box is, so that part is outside it.)
        bool touching = false;
        foreach (Int3 cell in ShipPart.ShellCells(origin, footprint, def.Hollow))
        {
            foreach (Int3 n in Neighbours)
                if (cells.ContainsKey(cell + n)) { touching = true; break; }
            if (touching) break;
        }
        if (!touching) { reason = "Must touch a part face to face"; return false; }
        reason = null;
        return true;
    }

    /// <summary>Places a part if the rules allow it; null (with the reason) if not. The part starts built.</summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => Place(kind, 1, rotation, origin, out reason);

    /// <summary>Places a part of a tier if the rules allow it; null (with the reason) if not. The part starts built.</summary>
    public ShipPart Place(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        if (!CanPlace(kind, tier, rotation, origin, out reason)) return null;
        var part = new ShipPart(nextId++, kind, origin, rotation, tier);
        parts.Add(part);
        foreach (Int3 c in part.Cells()) cells[c] = part;
        return part;
    }

    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin) => Place(kind, 1, rotation, origin, out _);

    // ------------------------------------------------------------------ removing

    /// <summary>Whether a part could be removed: not the last one, and the rest must still be one piece.</summary>
    public bool CanRemove(ShipPart part, out string reason) => CanRemove(part, null, out reason);

    /// <summary>
    /// Whether a part could be removed once the parts in AlsoGone (already queued for removal) are gone too: something must be left,
    /// and what is left must be one piece.
    /// </summary>
    public bool CanRemove(ShipPart part, ICollection<ShipPart> alsoGone, out string reason)
    {
        if (part == null || !parts.Contains(part)) { reason = "Nothing to remove"; return false; }
        int gone = 1;
        if (alsoGone != null) foreach (ShipPart p in alsoGone) if (p != part && parts.Contains(p)) gone++;
        if (parts.Count - gone < 1) { reason = "Can't remove the last part"; return false; }
        if (!IsConnectedWithout(part, alsoGone)) { reason = $"Removing the {part.Def.Name.ToLowerInvariant()} would split the ship"; return false; }
        reason = null;
        return true;
    }

    /// <summary>Removes a part if the rules allow it.</summary>
    public bool Remove(ShipPart part, out string reason)
    {
        if (!CanRemove(part, out reason)) return false;
        parts.Remove(part);
        foreach (Int3 c in part.Cells()) cells.Remove(c);
        return true;
    }

    /// <summary>Whether every part can be reached from every other through shared faces.</summary>
    public bool IsConnected() => IsConnectedWithout(null, null);

    /// <summary>Whether the parts left would be one piece (and at least one part) once the parts in Gone are taken out.</summary>
    public bool IsOnePieceWithout(ICollection<ShipPart> gone)
    {
        foreach (ShipPart p in parts) if (gone == null || !gone.Contains(p)) return IsConnectedWithout(null, gone);
        return false;
    }

    /// <summary>The parts that share a face with this one, each once, added to Into.</summary>
    public void AdjacentParts(ShipPart part, List<ShipPart> into)
    {
        foreach (Int3 c in part.Cells())
            foreach (Int3 n in Neighbours)
                if (cells.TryGetValue(c + n, out ShipPart q) && q != part && !into.Contains(q)) into.Add(q);
    }

    bool IsConnectedWithout(ShipPart skip, ICollection<ShipPart> alsoSkip)
    {
        bool Skipped(ShipPart p) => p == skip || (alsoSkip != null && alsoSkip.Contains(p));
        int total = 0;
        ShipPart start = null;
        foreach (ShipPart p in parts) if (!Skipped(p)) { total++; if (start == null) start = p; }
        if (total <= 1) return true;

        var seen = new HashSet<ShipPart> { start };
        var queue = new Queue<ShipPart>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            ShipPart p = queue.Dequeue();
            foreach (Int3 c in p.Cells())
                foreach (Int3 n in Neighbours)
                    if (cells.TryGetValue(c + n, out ShipPart q) && !Skipped(q) && seen.Add(q)) queue.Enqueue(q);
        }
        return seen.Count == total;
    }

    // ------------------------------------------------------------------ damage

    /// <summary>Takes parts out with no rules about it (they were destroyed, or moved to another design). Parts that aren't here are ignored.</summary>
    public void RemoveParts(IEnumerable<ShipPart> gone)
    {
        foreach (ShipPart part in gone)
        {
            if (!parts.Remove(part)) continue;
            foreach (Int3 c in part.Cells()) cells.Remove(c);
        }
    }

    /// <summary>
    /// The pieces the design is in, each a group of parts joined face to face. The first is the one that stays the ship (the anchor): the
    /// heaviest piece (built Mass; on a tie the one with the cockpit, then more parts, then the part with the lowest id); the rest
    /// follow, heaviest first. A design that is whole gives one group.
    /// </summary>
    public List<List<ShipPart>> ConnectedGroups() => ConnectedGroupsWithout(null);

    /// <summary>The pieces the design would be in, in the order of ConnectedGroups, once the parts in Gone are taken out (the design itself is left as it is).</summary>
    public List<List<ShipPart>> ConnectedGroupsWithout(ICollection<ShipPart> gone)
    {
        var groups = new List<List<ShipPart>>();
        var seen = new HashSet<ShipPart>();
        foreach (ShipPart start in parts)
        {
            if ((gone != null && gone.Contains(start)) || !seen.Add(start)) continue;
            var group = new List<ShipPart> { start };
            for (int i = 0; i < group.Count; i++)
                foreach (Int3 c in group[i].Cells())
                    foreach (Int3 n in Neighbours)
                        if (cells.TryGetValue(c + n, out ShipPart q) && (gone == null || !gone.Contains(q)) && seen.Add(q)) group.Add(q);
            groups.Add(group);
        }
        groups.Sort((a, b) =>
        {
            int byMass = GroupMass(b).CompareTo(GroupMass(a));
            if (byMass != 0) return byMass;
            int byCockpit = HasCockpit(b).CompareTo(HasCockpit(a));
            if (byCockpit != 0) return byCockpit;
            int byCount = b.Count.CompareTo(a.Count);
            return byCount != 0 ? byCount : LowestId(a).CompareTo(LowestId(b));
        });
        return groups;
    }

    /// <summary>The Mass of a group's built parts.</summary>
    public static float GroupMass(IEnumerable<ShipPart> group)
    {
        float mass = 0f;
        foreach (ShipPart p in group) if (p.Built) mass += p.Mass;
        return mass;
    }

    static bool HasCockpit(List<ShipPart> group)
    {
        foreach (ShipPart p in group) if (p.Kind == PartKind.Cockpit) return true;
        return false;
    }

    static int LowestId(List<ShipPart> group)
    {
        int id = int.MaxValue;
        foreach (ShipPart p in group) if (p.Id < id) id = p.Id;
        return id;
    }

    /// <summary>
    /// Moves a group's parts out of this design into a new one (the same parts, same cells, same ids), for a piece that broke off. The
    /// new design keeps the ship's grid, so its parts stay where they were.
    /// </summary>
    public ShipDesign Extract(IReadOnlyCollection<ShipPart> group)
    {
        var piece = new ShipDesign();
        foreach (ShipPart p in group)
        {
            if (!parts.Remove(p)) continue;
            piece.parts.Add(p);
            foreach (Int3 c in p.Cells()) { cells.Remove(c); piece.cells[c] = p; }
            piece.nextId = Math.Max(piece.nextId, p.Id + 1);
        }
        return piece;
    }

    // ------------------------------------------------------------------ saving

    /// <summary>The design as plain data (what is written to the save file). Scaffolds are saved as scaffolds: they go on building after a load.</summary>
    public ShipDesignData ToData()
    {
        var data = new ShipDesignData();
        foreach (ShipPart p in parts)
        {
            data.parts.Add(new ShipPartData { kind = p.Kind.ToString(), x = p.Origin.X, y = p.Origin.Y, z = p.Origin.Z, rot = p.Rotation.Index, scaffold = !p.Built, tier = p.Tier });
        }
        return data;
    }

    /// <summary>
    /// Builds a design from saved data, checking every rule as it goes (parts that don't fit are an error, not skipped). Returns null with
    /// a reason when the data is no good: an unknown part, an overlap, a part with nothing to touch, a broken ship. Parts come out built, except
    /// those saved as scaffolds.
    /// </summary>
    public static ShipDesign FromData(ShipDesignData data, out string error)
    {
        error = null;
        if (data == null || data.parts == null || data.parts.Count == 0) { error = "The design has no parts"; return null; }
        var design = new ShipDesign();
        // Saved parts are in placement order, but be lenient: place whatever touches what is there until nothing more fits.
        var left = new List<ShipPartData>(data.parts);
        bool progress = true;
        while (left.Count > 0 && progress)
        {
            progress = false;
            for (int i = 0; i < left.Count; i++)
            {
                ShipPartData d = left[i];
                if (!PartKindNames.TryParse(d.kind, out PartKind kind) || !Enum.IsDefined(typeof(PartKind), kind)) { error = $"Unknown part '{d.kind}'"; return null; }
                if (d.rot < 0 || d.rot >= Rot24.Count) { error = $"Bad orientation {d.rot}"; return null; }
                var origin = new Int3(d.x, d.y, d.z);
                Rot24 rot = Rot24.FromIndex(d.rot);
                int tier = PartDef.Of(kind).ClampTier(d.tier); // saves from before tiers have none (0): tier 1
                if (!design.CanPlace(kind, tier, rot, origin, out string why))
                {
                    if (why.StartsWith("Must touch")) continue; // maybe later, once its neighbour is in
                    error = why;
                    return null;
                }
                ShipPart placed = design.Place(kind, tier, rot, origin, out _);
                placed.Built = !d.scaffold;
                left.RemoveAt(i);
                i--;
                progress = true;
            }
        }
        if (left.Count > 0) { error = "A part has nothing to touch"; return null; }
        return design;
    }
}

/// <summary>A design as plain serializable data (JsonUtility reads and writes it).</summary>
[Serializable]
public sealed class ShipDesignData
{
    /// <summary>1: built parts only. 2: scaffolds too, and the starter ship has a Builder bay. 3: parts have tiers.</summary>
    public int version = 3;
    public List<ShipPartData> parts = new List<ShipPartData>();
}

/// <summary>One saved part: the kind's name, its tier, the lowest corner of its box, its orientation index (0 to 23) and whether it is still a scaffold. A save from before tiers has no tier (0): it loads as tier 1.</summary>
[Serializable]
public sealed class ShipPartData
{
    public string kind;
    public int x, y, z;
    public int rot;
    public bool scaffold;
    public int tier;
}
