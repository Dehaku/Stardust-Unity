using System.Collections.Generic;

/// <summary>What X did to a part.</summary>
public enum RemoveOutcome
{
    /// <summary>Refused (the reason says why).</summary>
    Refused,
    /// <summary>A scaffold was cancelled and went back to the Supply.</summary>
    Cancelled,
    /// <summary>A drone is queued to take the built part off; it stays and works until then.</summary>
    Queued,
}

/// <summary>
/// What the player does to a ship's design, with the Supply and the Builder bays in the loop: placing and pasting take parts from the
/// Supply and leave scaffolds for drones to build, cancelling a scaffold gives its part back, removing a built part queues a drone to
/// take it off and gives it back when the drone docks (many at once: outermost first, see ShipRemoval), and a destroyed part is simply lost. With no Supply (null) parts are free and
/// unlimited. Plain C#, so the rules are tested in EditMode; ShipAssembly makes the looks.
/// </summary>
public sealed class ShipBuilder
{
    public ShipDesign Design { get; }
    public BuilderQueue Queue { get; }
    /// <summary>Where placed parts come from and removed parts go. Null: free and unlimited.</summary>
    public IPartSupply Supply { get; set; }

    public ShipBuilder(ShipDesign design, IPartSupply supply = null)
    {
        Design = design;
        Supply = supply;
        Queue = new BuilderQueue(design);
        Queue.Delivered += job => Supply?.Give(job.Part.Kind);
    }

    /// <summary>Queues a drone for every part that is still a scaffold (a design that was loaded from a save).</summary>
    public void QueueScaffolds()
    {
        foreach (ShipPart p in Design.Parts) if (!p.Built && Queue.JobFor(p) == null) Queue.QueueBuild(p);
    }

    /// <summary>Whether a part could be placed: the grid rules, and the Supply must hold one.</summary>
    public bool CanPlace(PartKind kind, Rot24 rotation, Int3 origin, out string reason)
    {
        if (!Design.CanPlace(kind, rotation, origin, out reason)) return false;
        if (Supply != null && Supply.Count(kind) < 1) { reason = "None owned: buy at a Trade station"; return false; }
        return true;
    }

    /// <summary>Places a part as a scaffold, taking one from the Supply, and queues a drone to build it. Null (with the reason) if refused.</summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason)
    {
        if (!CanPlace(kind, rotation, origin, out reason)) return null;
        if (Supply != null && !Supply.TryTake(kind)) { reason = "None owned: buy at a Trade station"; return null; }
        ShipPart part = Design.Place(kind, rotation, origin, out reason);
        if (part == null) { Supply?.Give(kind); return null; }
        part.Built = false;
        Queue.QueueBuild(part);
        return part;
    }

    public bool CanPaste(PartGroup group, Int3 origin, out string reason) => group.CanPlace(Design, Supply, origin, out reason);

    /// <summary>Pastes a group as scaffolds (every part taken from the Supply, a drone queued for each). Null, with the reason, if it can't be.</summary>
    public List<ShipPart> Paste(PartGroup group, Int3 origin, out string reason)
    {
        if (!group.CanPlace(Design, Supply, origin, out reason)) return null;
        if (Supply != null)
        {
            var taken = new List<PartKind>();
            foreach (PartDef def in PartDef.All)
            {
                int need = group.CountOf(def.Kind);
                if (need == 0) continue;
                if (!Supply.TryTake(def.Kind, need))
                {
                    foreach (PartKind k in taken) Supply.Give(k, group.CountOf(k));
                    reason = $"Need {need} {def.Name}";
                    return null;
                }
                taken.Add(def.Kind);
            }
        }
        var placed = new List<ShipPart>();
        foreach (GroupPart g in group.PlacementOrder(Design, origin))
        {
            ShipPart part = Design.Place(g.Kind, g.Rotation, g.Origin, out _);
            if (part == null) { Supply?.Give(g.Kind); continue; } // not after CanPlace
            part.Built = false;
            Queue.QueueBuild(part);
            placed.Add(part);
        }
        return placed;
    }

    /// <summary>
    /// X on a part. A scaffold is cancelled and its part goes back to the Supply at once; a built part is queued for a drone to take off
    /// (it stays in place until then). Refused if it is already queued, is the last part, or removing it (with everything already queued)
    /// would split the ship.
    /// </summary>
    public RemoveOutcome Remove(ShipPart part, out string reason)
    {
        if (part != null && Queue.IsRemovalQueued(part)) { reason = "Already queued for removal"; return RemoveOutcome.Refused; }
        if (!Design.CanRemove(part, Queue.QueuedRemovals(), out reason)) return RemoveOutcome.Refused;
        if (part.Built)
        {
            Queue.QueueRemoval(part);
            return RemoveOutcome.Queued;
        }
        Queue.Drop(part);
        Design.Remove(part, out _);
        Supply?.Give(part.Kind);
        return RemoveOutcome.Cancelled;
    }

    /// <summary>The plan for taking off the picked parts (a box selection) with what is already queued counted in. See ShipRemoval.ForSelection.</summary>
    public RemovalPlan PlanRemoval(IEnumerable<ShipPart> picked) => ShipRemoval.ForSelection(Design, picked, Queue.QueuedRemovals());

    /// <summary>The plan for taking off a part and everything that would be cut off from the anchor without it. See ShipRemoval.WithDependents.</summary>
    public RemovalPlan PlanRemovalWithDependents(ShipPart part) => ShipRemoval.WithDependents(Design, part, Queue.QueuedRemovals());

    /// <summary>
    /// Carries out a plan made just before: built parts are queued for drones in the plan's order (outermost first); a scaffold is cancelled
    /// at once and its part goes back to the Supply, and goes into Cancelled so the caller can drop its look. A scaffold that is holding
    /// parts of the batch on (cancelling it now would cut them off) has a drone take it off like a built part. Returns how many are queued.
    /// </summary>
    public int Remove(RemovalPlan plan, List<ShipPart> cancelled)
    {
        int queued = 0;
        foreach (ShipPart part in plan.Parts)
        {
            if (!part.Built && Design.CanRemove(part, out _))
            {
                Queue.Drop(part);
                Design.Remove(part, out _);
                Supply?.Give(part.Kind);
                cancelled?.Add(part);
                continue;
            }
            Queue.Drop(part); // a scaffold's own building job
            if (Queue.QueueRemoval(part) != null) queued++;
        }
        return queued;
    }

    /// <summary>
    /// A part destroyed by damage: lost, with no refund. If that breaks the ship in pieces, the anchor (the heaviest piece; the one with the cockpit on a tie) stays the design and each other piece
    /// is taken out of it as a design of its own (the same parts, on the same grid). Null if refused: it never destroys the last part.
    /// </summary>
    public List<ShipDesign> Destroy(ShipPart part)
    {
        if (part == null || Design.Count <= 1 || Design.PartAt(part.Origin) != part) return null;
        Queue.Drop(part);
        Design.RemoveParts(new[] { part });
        var pieces = new List<ShipDesign>();
        List<List<ShipPart>> groups = Design.ConnectedGroups();
        for (int i = 1; i < groups.Count; i++)
        {
            foreach (ShipPart p in groups[i]) Queue.Drop(p);
            pieces.Add(Design.Extract(groups[i]));
        }
        return pieces;
    }
}
