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
/// unlimited. In Instant mode (creative) there are no drones: a placed part is built at once and a removed one is gone at once. What the
/// player places and removes is recorded in History, which can undo and redo it. Plain C#, so the rules are tested in EditMode; ShipAssembly makes the looks.
/// </summary>
public sealed class ShipBuilder
{
    public ShipDesign Design { get; }
    public BuilderQueue Queue { get; }
    /// <summary>The player's placements and removals, which Undo and Redo reverse.</summary>
    public BuildHistory History { get; }
    /// <summary>Where placed parts come from and removed parts go. Null: free and unlimited.</summary>
    public IPartSupply Supply { get; set; }
    /// <summary>
    /// Creative: no drones. A placed or pasted part is built at once and a removed built part goes at once, without going to the Supply.
    /// Scaffolds already waiting for a drone stay that way.
    /// </summary>
    public bool Instant { get; set; }

    public ShipBuilder(ShipDesign design, IPartSupply supply = null)
    {
        Design = design;
        Supply = supply;
        Queue = new BuilderQueue(design);
        History = new BuildHistory(this);
        Queue.Delivered += job => Supply?.Give(job.Part.Kind, 1, job.Part.Tier);
    }

    /// <summary>Queues a drone for every part that is still a scaffold (a design that was loaded from a save).</summary>
    public void QueueScaffolds()
    {
        foreach (ShipPart p in Design.Parts) if (!p.Built && Queue.JobFor(p) == null) Queue.QueueBuild(p);
    }

    /// <summary>Whether a part could be placed: the grid rules, and the Supply must hold one.</summary>
    public bool CanPlace(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => CanPlace(kind, 1, rotation, origin, out reason);

    /// <summary>
    /// Whether a part of a tier could be placed: the grid rules, room beside the ships docked to this one (DockedRoom), and the Supply must hold
    /// one of that tier.
    /// </summary>
    public bool CanPlace(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        if (!Design.CanPlace(kind, tier, rotation, origin, out reason)) return false;
        if (!DockedRoom.IsClear(Queue, kind, tier, rotation, origin, out reason)) return false;
        if (Supply != null && Supply.Count(kind, PartDef.Of(kind).ClampTier(tier)) < 1) { reason = NoneOwned(kind, tier); return false; }
        return true;
    }

    /// <summary>The refusal for a part the Supply holds none of (the tier is named above the first).</summary>
    string NoneOwned(PartKind kind, int tier) =>
        Supply != null && Supply.Source is string source ? $"No {PartDef.Of(kind).NameAt(tier)} in {source}" :
        tier > 1 ? $"No {PartDef.Of(kind).NameAt(tier)} owned: buy at a Trade station" : "None owned: buy at a Trade station";

    /// <summary>
    /// Places a part as a scaffold, taking one from the Supply, and queues a drone to build it (Instant: built at once). Null (with the
    /// reason) if refused.
    /// </summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason) => Place(kind, 1, rotation, origin, out reason);

    /// <summary>Places a part of a tier as a scaffold, taking one of that tier from the Supply (see the tier 1 overload).</summary>
    public ShipPart Place(PartKind kind, int tier, Rot24 rotation, Int3 origin, out string reason)
    {
        tier = PartDef.Of(kind).ClampTier(tier);
        if (!CanPlace(kind, tier, rotation, origin, out reason)) return null;
        if (Supply != null && !Supply.TryTake(kind, 1, tier)) { reason = NoneOwned(kind, tier); return null; }
        ShipPart part = Design.Place(kind, tier, rotation, origin, out reason);
        if (part == null) { Supply?.Give(kind, 1, tier); return null; }
        Scaffold(part);
        History.RecordAdded(new[] { part }, "placement");
        return part;
    }

    /// <summary>A part just put in the design waits for a drone to build it, or (Instant) is built already.</summary>
    void Scaffold(ShipPart part)
    {
        if (Instant) return;
        part.Built = false;
        Queue.QueueBuild(part);
    }

    public bool CanPaste(PartGroup group, Int3 origin, out string reason)
    {
        if (!group.CanPlace(Design, Supply, origin, out reason)) return false;
        IReadOnlyList<GroupPart> parts = group.Parts;
        for (int i = 0; i < parts.Count; i++)
            if (!DockedRoom.IsClear(Queue, parts[i].Kind, parts[i].Tier, parts[i].Rotation, parts[i].Origin + origin, out reason)) return false;
        return true;
    }

    /// <summary>Pastes a group as scaffolds (every part taken from the Supply, a drone queued for each). Null, with the reason, if it can't be.</summary>
    public List<ShipPart> Paste(PartGroup group, Int3 origin, out string reason)
    {
        if (!CanPaste(group, origin, out reason)) return null;
        if (Supply != null)
        {
            var taken = new List<KeyValuePair<PartKind, int>>();
            foreach (PartDef def in PartDef.All)
                for (int tier = 1; tier <= def.MaxTier; tier++)
                {
                    int need = group.CountOf(def.Kind, tier);
                    if (need == 0) continue;
                    if (!Supply.TryTake(def.Kind, need, tier))
                    {
                        foreach (KeyValuePair<PartKind, int> t in taken) Supply.Give(t.Key, group.CountOf(t.Key, t.Value), t.Value);
                        reason = $"Need {need} {def.NameAt(tier)}";
                        return null;
                    }
                    taken.Add(new KeyValuePair<PartKind, int>(def.Kind, tier));
                }
        }
        var placed = new List<ShipPart>();
        foreach (GroupPart g in group.PlacementOrder(Design, origin))
        {
            ShipPart part = Design.Place(g.Kind, g.Tier, g.Rotation, g.Origin, out _);
            if (part == null) { Supply?.Give(g.Kind, 1, g.Tier); continue; } // not after CanPlace
            Scaffold(part);
            placed.Add(part);
        }
        History.RecordAdded(placed, "paste");
        return placed;
    }

    /// <summary>
    /// X on a part. A scaffold is cancelled and its part goes back to the Supply at once; a built part is queued for a drone to take off
    /// (it stays in place until then). Instant: a built part goes at once too (Cancelled), and is not given to the Supply. Refused if it
    /// is already queued, is the last part, or removing it (with everything already queued) would split the ship.
    /// </summary>
    public RemoveOutcome Remove(ShipPart part, out string reason)
    {
        if (!Instant && part != null && Queue.IsRemovalQueued(part)) { reason = "Already queued for removal"; return RemoveOutcome.Refused; }
        if (!Design.CanRemove(part, Queue.QueuedRemovals(), out reason)) return RemoveOutcome.Refused;
        RemoveOutcome outcome = RemoveOutcome.Queued;
        if (part.Built && !Instant) Queue.QueueRemoval(part);
        else { TakeOut(part); outcome = RemoveOutcome.Cancelled; }
        History.RecordRemoved(new[] { part });
        return outcome;
    }

    /// <summary>Takes a part out of the design now: any drone on it turns back, and a scaffold's part goes back to the Supply. The caller has checked the rules.</summary>
    void TakeOut(ShipPart part)
    {
        Queue.Drop(part);
        Design.Remove(part, out _);
        if (!part.Built) Supply?.Give(part.Kind, 1, part.Tier);
    }

    /// <summary>
    /// Takes back a removal that is still queued (its drone, if out, turns round) and the part stays. A scaffold that was waiting to be
    /// built is queued to be built again. False if no removal was queued on it.
    /// </summary>
    public bool CancelRemoval(ShipPart part)
    {
        if (!Queue.CancelRemoval(part)) return false;
        if (!part.Built) Queue.QueueBuild(part);
        return true;
    }

    /// <summary>The plan for taking off the picked parts (a box selection) with what is already queued counted in. See ShipRemoval.ForSelection.</summary>
    public RemovalPlan PlanRemoval(IEnumerable<ShipPart> picked) => ShipRemoval.ForSelection(Design, picked, Queue.QueuedRemovals());

    /// <summary>The plan for taking off a part and everything that would be cut off from the anchor without it. See ShipRemoval.WithDependents.</summary>
    public RemovalPlan PlanRemovalWithDependents(ShipPart part) => ShipRemoval.WithDependents(Design, part, Queue.QueuedRemovals());

    /// <summary>
    /// Carries out a plan made just before: built parts are queued for drones in the plan's order (outermost first); a scaffold is cancelled
    /// at once and its part goes back to the Supply, and goes into Cancelled so the caller can drop its look. A scaffold that is holding
    /// parts of the batch on (cancelling it now would cut them off) has a drone take it off like a built part. Instant: every part that
    /// can go does, at once, and goes into Cancelled. Returns how many are queued. The whole batch is one step in History.
    /// </summary>
    public int Remove(RemovalPlan plan, List<ShipPart> cancelled)
    {
        int queued = 0;
        var taken = new List<ShipPart>();
        foreach (ShipPart part in plan.Parts)
        {
            if ((Instant || !part.Built) && Design.CanRemove(part, out _))
            {
                TakeOut(part);
                cancelled?.Add(part);
                taken.Add(part);
                continue;
            }
            if (Instant) continue; // no drones: a part that can't go now stays
            Queue.Drop(part); // a scaffold's own building job
            if (Queue.QueueRemoval(part) == null) continue;
            queued++;
            taken.Add(part);
        }
        History.RecordRemoved(taken);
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
