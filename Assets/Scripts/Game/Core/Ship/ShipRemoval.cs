using System.Collections.Generic;

/// <summary>
/// Taking several parts off at once (build mode: hold X with a selection, or on a part to take it and everything hanging off it). Parts
/// is the order the drones are queued in; Reason says why not when nothing may be removed.
/// </summary>
public sealed class RemovalPlan
{
    /// <summary>The parts to take off, outermost first (see ShipRemoval.OutermostFirst). Empty when the plan is refused.</summary>
    public IReadOnlyList<ShipPart> Parts { get; }
    /// <summary>Why it can't be done; null when it can.</summary>
    public string Reason { get; }
    public bool Allowed => Reason == null;
    public int Count => Parts.Count;

    public RemovalPlan(IReadOnlyList<ShipPart> parts, string reason) { Parts = parts; Reason = reason; }

    public static RemovalPlan Refuse(string reason) => new RemovalPlan(new List<ShipPart>(), reason);
}

/// <summary>
/// The rules for removing many parts at once. Drones take parts off one at a time, so a batch must never split the ship partway:
/// the parts are queued outermost first (furthest from what stays, through the graph of parts touching face to face), which makes each
/// one a leaf at the moment it comes off. What stays is the ship's anchor: the heaviest piece (the one with the cockpit on a tie).
/// Plain C#, tested in EditMode.
/// </summary>
public static class ShipRemoval
{
    /// <summary>
    /// A plan for the picked parts (a box selection). Parts already queued for removal are left out of it. Refused when nothing is
    /// left to do, when it would remove every part, or when what stays would be in pieces. Queued is what is already waiting to go.
    /// </summary>
    public static RemovalPlan ForSelection(ShipDesign design, IEnumerable<ShipPart> picked, ICollection<ShipPart> queued)
    {
        var batch = new List<ShipPart>();
        bool any = false;
        foreach (ShipPart p in picked)
        {
            if (p == null || design.PartAt(p.Origin) != p) continue;
            any = true;
            if (queued != null && queued.Contains(p)) continue;
            if (!batch.Contains(p)) batch.Add(p);
        }
        if (batch.Count == 0) return RemovalPlan.Refuse(any ? "Already queued for removal" : "Nothing to remove");
        return Plan(design, batch, queued, "Removing these would split the ship");
    }

    /// <summary>
    /// A plan for a part and every part that would be cut off from the anchor if it were gone (so an inner part of an arm takes everything
    /// outboard of it). The anchor is the heaviest piece left (the one with the cockpit on a tie).
    /// </summary>
    public static RemovalPlan WithDependents(ShipDesign design, ShipPart part, ICollection<ShipPart> queued)
    {
        if (part == null || design.PartAt(part.Origin) != part) return RemovalPlan.Refuse("Nothing to remove");
        if (queued != null && queued.Contains(part)) return RemovalPlan.Refuse("Already queued for removal");

        var gone = new HashSet<ShipPart>();
        if (queued != null) foreach (ShipPart q in queued) gone.Add(q);
        gone.Add(part);
        List<List<ShipPart>> pieces = design.ConnectedGroupsWithout(gone);
        if (pieces.Count == 0) return RemovalPlan.Refuse("Can't remove every part");

        var batch = new List<ShipPart> { part };
        for (int i = 1; i < pieces.Count; i++) foreach (ShipPart p in pieces[i]) batch.Add(p);
        return Plan(design, batch, queued, "Removing the " + part.Def.Name.ToLowerInvariant() + " would split the ship");
    }

    static RemovalPlan Plan(ShipDesign design, List<ShipPart> batch, ICollection<ShipPart> queued, string splitReason)
    {
        var gone = new HashSet<ShipPart>(batch);
        if (queued != null) foreach (ShipPart q in queued) gone.Add(q);
        if (gone.Count >= design.Count) return RemovalPlan.Refuse("Can't remove every part");
        if (!design.IsOnePieceWithout(gone)) return RemovalPlan.Refuse(splitReason);
        return new RemovalPlan(OutermostFirst(design, batch, queued), null);
    }

    /// <summary>
    /// The batch in the order to take it off: furthest first from the parts that stay (the design's parts that are neither in the batch nor
    /// already queued), counting steps through parts that touch face to face. Parts equally far go by id. Taken in this order, every part
    /// still has a path to what stays through parts that come off later, so the ship is never split partway.
    /// </summary>
    public static List<ShipPart> OutermostFirst(ShipDesign design, ICollection<ShipPart> batch, ICollection<ShipPart> queued)
    {
        var distance = new Dictionary<ShipPart, int>();
        var front = new Queue<ShipPart>();
        foreach (ShipPart p in design.Parts)
        {
            if (batch.Contains(p) || (queued != null && queued.Contains(p))) continue;
            distance[p] = 0;
            front.Enqueue(p);
        }
        var next = new List<ShipPart>();
        while (front.Count > 0)
        {
            ShipPart p = front.Dequeue();
            next.Clear();
            design.AdjacentParts(p, next);
            foreach (ShipPart q in next)
            {
                if (distance.ContainsKey(q)) continue;
                distance[q] = distance[p] + 1;
                front.Enqueue(q);
            }
        }

        var ordered = new List<ShipPart>(batch);
        ordered.Sort((a, b) =>
        {
            int da = distance.TryGetValue(a, out int x) ? x : int.MaxValue, db = distance.TryGetValue(b, out int y) ? y : int.MaxValue;
            return da != db ? db.CompareTo(da) : a.Id.CompareTo(b.Id);
        });
        return ordered;
    }
}
