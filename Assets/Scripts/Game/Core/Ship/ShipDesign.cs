using System;
using System.Collections.Generic;

/// <summary>
/// A ship as a set of parts on an integer grid (1 block = 1 m, local to the ship's root). Parts are cuboids covering one or more
/// cells, in any of the 24 orientations. The rules:
/// - a new part must touch an existing part face to face (corners and edges don't count) and must not overlap one;
/// - removing a part is refused if it is the last one or if it would split the ship in pieces (connectivity by face adjacency);
/// - the grinder and the tractor beam are one per ship.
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
    public bool CanPlace(PartKind kind, Rot24 rotation, Int3 origin, out string reason)
    {
        PartDef def = PartDef.Of(kind);
        if (def.Unique && CountOf(kind) > 0) { reason = $"Only one {def.Name.ToLowerInvariant()} per ship"; return false; }
        Int3 footprint = rotation.Footprint(def.Size);

        bool touching = false;
        for (int x = origin.X; x < origin.X + footprint.X; x++)
        for (int y = origin.Y; y < origin.Y + footprint.Y; y++)
        for (int z = origin.Z; z < origin.Z + footprint.Z; z++)
        {
            if (cells.TryGetValue(new Int3(x, y, z), out ShipPart other)) { reason = $"Overlaps the {other.Def.Name.ToLowerInvariant()}"; return false; }
        }
        if (parts.Count == 0) { reason = null; return true; }

        // Touching: a neighbouring cell of the box that is filled by a part. (No cell of the box is, so that part is outside it.)
        for (int x = origin.X; x < origin.X + footprint.X && !touching; x++)
        for (int y = origin.Y; y < origin.Y + footprint.Y && !touching; y++)
        for (int z = origin.Z; z < origin.Z + footprint.Z && !touching; z++)
            foreach (Int3 n in Neighbours)
                if (cells.ContainsKey(new Int3(x, y, z) + n)) { touching = true; break; }
        if (!touching) { reason = "Must touch a part face to face"; return false; }
        reason = null;
        return true;
    }

    /// <summary>Places a part if the rules allow it; null (with the reason) if not. The part starts built.</summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason)
    {
        if (!CanPlace(kind, rotation, origin, out reason)) return null;
        var part = new ShipPart(nextId++, kind, origin, rotation);
        parts.Add(part);
        foreach (Int3 c in part.Cells()) cells[c] = part;
        return part;
    }

    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin) => Place(kind, rotation, origin, out _);

    // ------------------------------------------------------------------ removing

    /// <summary>Whether a part could be removed: not the last one, and the rest must still be one piece.</summary>
    public bool CanRemove(ShipPart part, out string reason)
    {
        if (part == null || !parts.Contains(part)) { reason = "Nothing to remove"; return false; }
        if (parts.Count == 1) { reason = "Can't remove the last part"; return false; }
        if (!IsConnectedWithout(part)) { reason = $"Removing the {part.Def.Name.ToLowerInvariant()} would split the ship"; return false; }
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
    public bool IsConnected() => IsConnectedWithout(null);

    bool IsConnectedWithout(ShipPart skip)
    {
        int total = parts.Count - (skip != null ? 1 : 0);
        if (total <= 1) return true;
        ShipPart start = null;
        foreach (ShipPart p in parts) if (p != skip) { start = p; break; }

        var seen = new HashSet<ShipPart> { start };
        var queue = new Queue<ShipPart>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            ShipPart p = queue.Dequeue();
            foreach (Int3 c in p.Cells())
                foreach (Int3 n in Neighbours)
                    if (cells.TryGetValue(c + n, out ShipPart q) && q != skip && seen.Add(q)) queue.Enqueue(q);
        }
        return seen.Count == total;
    }

    // ------------------------------------------------------------------ saving

    /// <summary>The design as plain data (what is written to the save file). Scaffolds aren't saved: only parts that finished building.</summary>
    public ShipDesignData ToData()
    {
        var data = new ShipDesignData();
        foreach (ShipPart p in parts)
        {
            if (!p.Built) continue;
            data.parts.Add(new ShipPartData { kind = p.Kind.ToString(), x = p.Origin.X, y = p.Origin.Y, z = p.Origin.Z, rot = p.Rotation.Index });
        }
        return data;
    }

    /// <summary>
    /// Builds a design from saved data, checking every rule as it goes (parts that don't fit are an error, not skipped). Returns null with
    /// a reason when the data is no good: an unknown part, an overlap, a part with nothing to touch, a broken ship. Parts come out built.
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
                if (!Enum.TryParse(d.kind, out PartKind kind) || !Enum.IsDefined(typeof(PartKind), kind)) { error = $"Unknown part '{d.kind}'"; return null; }
                if (d.rot < 0 || d.rot >= Rot24.Count) { error = $"Bad orientation {d.rot}"; return null; }
                var origin = new Int3(d.x, d.y, d.z);
                Rot24 rot = Rot24.FromIndex(d.rot);
                if (!design.CanPlace(kind, rot, origin, out string why))
                {
                    if (why.StartsWith("Must touch")) continue; // maybe later, once its neighbour is in
                    error = why;
                    return null;
                }
                design.Place(kind, rot, origin);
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
    public int version = 1;
    public List<ShipPartData> parts = new List<ShipPartData>();
}

/// <summary>One saved part: the kind's name, the lowest corner of its box and its orientation index (0 to 23).</summary>
[Serializable]
public sealed class ShipPartData
{
    public string kind;
    public int x, y, z;
    public int rot;
}
