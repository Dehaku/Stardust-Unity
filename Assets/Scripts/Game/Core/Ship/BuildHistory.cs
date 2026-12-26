using System.Collections.Generic;

/// <summary>One part of a recorded step: what it is (kind and tier) and where, enough to find it on the ship again or to put it back.</summary>
public readonly struct StepPart
{
    public readonly PartKind Kind;
    public readonly int Tier;
    public readonly Rot24 Rotation;
    public readonly Int3 Origin;

    public StepPart(ShipPart part) { Kind = part.Kind; Tier = part.Tier; Rotation = part.Rotation; Origin = part.Origin; }

    /// <summary>Whether this part of the ship is the one recorded (the same kind, tier, turn and place; parts put back get new ids).</summary>
    public bool Matches(ShipPart part) => part != null && part.Kind == Kind && part.Tier == Tier && part.Origin == Origin && part.Rotation.Equals(Rotation);
}

/// <summary>
/// One thing the player did: parts placed (Adds; one part, or a pasted group) or parts removed (one, or a batch). Parts are in the order
/// they were done in (placed in the order that keeps each touching the ship; removed outermost first).
/// </summary>
public sealed class BuildStep
{
    public bool Adds { get; }
    /// <summary>What to call it in a message: "placement", "paste" or "removal".</summary>
    public string Label { get; }
    public IReadOnlyList<StepPart> Parts { get; }
    /// <summary>When it was first done, counted over every ship (undoing and redoing keep it): docked ships' steps are taken back in this order (GroupHistory).</summary>
    public long Stamp { get; }

    public BuildStep(bool adds, string label, IReadOnlyList<StepPart> parts, long stamp = 0) { Adds = adds; Label = label; Parts = parts; Stamp = stamp; }
}

/// <summary>
/// What an Undo or Redo did, for the caller to make the looks match: parts it placed (new scaffolds, or built parts in Instant mode), parts
/// it took out at once, parts it queued for a drone to take off, and parts whose removal it cancelled. Message is what to tell the player.
/// </summary>
public sealed class HistoryResult
{
    public readonly List<ShipPart> Placed = new List<ShipPart>();
    public readonly List<ShipPart> Gone = new List<ShipPart>();
    public readonly List<ShipPart> Marked = new List<ShipPart>();
    public readonly List<ShipPart> Kept = new List<ShipPart>();
    /// <summary>How many parts were reversed (0 when there was nothing to do or none could be).</summary>
    public int Done { get; internal set; }
    /// <summary>How many parts of the step were left alone (gone since, blocked, none owned...).</summary>
    public int Skipped { get; internal set; }
    public string Message { get; internal set; }
    /// <summary>The ship's cells changed: stats and the looks need working out again.</summary>
    public bool Changed => Placed.Count > 0 || Gone.Count > 0;
}

/// <summary>
/// The player's last 50 placements, pastes and removals on one ship (Capacity), so Undo and Redo can take them back. A step is recorded by
/// ShipBuilder as the player acts; the history lasts as long as its builder (a new design, or a new game, starts a new one) and is not
/// saved. Damage is not recorded. Undo does the reverse with the usual rules, part by part:
/// - undoing a placement cancels a scaffold (refunded at once) and queues a built part for a drone to take off;
/// - undoing a removal cancels it if it is still queued (the drone turns back), and otherwise places the part again as a scaffold, taking
///   one from the Supply;
/// - a part that is gone, blocked, not owned or would split the ship is skipped, and the message says how many and why.
/// Redo repeats the step the same way. Any new action clears the redo list. Plain C#, tested in EditMode.
/// </summary>
public sealed class BuildHistory
{
    public const int Capacity = 50;

    readonly ShipBuilder builder;
    readonly List<BuildStep> undoSteps = new List<BuildStep>();
    readonly List<BuildStep> redoSteps = new List<BuildStep>();
    bool applying;
    /// <summary>Steps recorded so far on any ship. It only counts up and only the order matters, so carrying on into another game does no harm.</summary>
    static long recorded;

    public BuildHistory(ShipBuilder builder) { this.builder = builder; }

    public int UndoCount => undoSteps.Count;
    public int RedoCount => redoSteps.Count;
    /// <summary>The Stamp of the step Undo would take back (0: none).</summary>
    public long UndoStamp => undoSteps.Count > 0 ? undoSteps[undoSteps.Count - 1].Stamp : 0;
    /// <summary>The Stamp of the step Redo would do again (0: none).</summary>
    public long RedoStamp => redoSteps.Count > 0 ? redoSteps[redoSteps.Count - 1].Stamp : 0;

    public void Clear()
    {
        undoSteps.Clear();
        redoSteps.Clear();
    }

    internal void RecordAdded(IReadOnlyList<ShipPart> parts, string label) => Record(true, label, parts);

    internal void RecordRemoved(IReadOnlyList<ShipPart> parts) => Record(false, "removal", parts);

    void Record(bool adds, string label, IReadOnlyList<ShipPart> parts)
    {
        if (applying || parts.Count == 0) return;
        var list = new List<StepPart>(parts.Count);
        foreach (ShipPart p in parts) list.Add(new StepPart(p));
        Push(undoSteps, new BuildStep(adds, label, list, ++recorded));
        redoSteps.Clear();
    }

    static void Push(List<BuildStep> stack, BuildStep step)
    {
        stack.Add(step);
        if (stack.Count > Capacity) stack.RemoveAt(0);
    }

    /// <summary>Takes back the last step. Done is 0 (and Message says why) when there is nothing to undo or none of it could be.</summary>
    public HistoryResult Undo() => Apply(true);

    /// <summary>Does the last undone step again.</summary>
    public HistoryResult Redo() => Apply(false);

    HistoryResult Apply(bool undoing)
    {
        List<BuildStep> from = undoing ? undoSteps : redoSteps;
        List<BuildStep> to = undoing ? redoSteps : undoSteps;
        var result = new HistoryResult();
        if (from.Count == 0) { result.Message = undoing ? "Nothing to undo" : "Nothing to redo"; return result; }

        BuildStep step = from[from.Count - 1];
        bool place = undoing ? !step.Adds : step.Adds; // undoing a removal, or redoing a placement, puts parts on the ship
        var done = new List<StepPart>();
        var skips = new Skips();
        applying = true;
        try
        {
            int n = step.Parts.Count;
            for (int k = 0; k < n; k++)
            {
                StepPart spec = step.Parts[undoing ? n - 1 - k : k]; // undoing runs backwards: the last placed comes off first
                if (place ? PlaceOne(spec, result, skips) : RemoveOne(spec, result, skips)) done.Add(spec);
            }
        }
        finally { applying = false; }

        result.Done = done.Count;
        result.Skipped = skips.Count;
        if (done.Count > 0 || !skips.Retry) from.RemoveAt(from.Count - 1); // nothing done for want of a part still on its way home: keep it to try again
        if (done.Count > 0)
        {
            if (undoing) done.Reverse(); // back to the order the step was first done in
            Push(to, new BuildStep(step.Adds, step.Label, done, step.Stamp));
        }
        result.Message = Say(undoing, step.Label, done, skips);
        return result;
    }

    bool PlaceOne(StepPart spec, HistoryResult result, Skips skips)
    {
        ShipPart there = builder.Design.PartAt(spec.Origin);
        if (spec.Matches(there))
        {
            if (!builder.CancelRemoval(there)) { skips.Add("it is already there"); return false; }
            result.Kept.Add(there);
            return true;
        }
        ShipPart part = builder.Place(spec.Kind, spec.Tier, spec.Rotation, spec.Origin, out string why);
        if (part == null)
        {
            bool carried = builder.Supply != null && builder.Supply.Count(spec.Kind, spec.Tier) < 1 && builder.Queue.IsCarrying(spec.Kind, spec.Tier);
            skips.Add(carried ? "a drone is still carrying it home" : why, carried);
            return false;
        }
        result.Placed.Add(part);
        return true;
    }

    bool RemoveOne(StepPart spec, HistoryResult result, Skips skips)
    {
        ShipPart there = builder.Design.PartAt(spec.Origin);
        if (!spec.Matches(there)) { skips.Add("it is already gone"); return false; }
        switch (builder.Remove(there, out string why))
        {
            case RemoveOutcome.Queued: result.Marked.Add(there); return true;
            case RemoveOutcome.Cancelled: result.Gone.Add(there); return true;
            default: skips.Add(why); return false;
        }
    }

    static string Say(bool undoing, string label, List<StepPart> done, Skips skips)
    {
        string verb = undoing ? "undo" : "redo";
        if (done.Count == 0) return $"Couldn't {verb} the {label}: {skips.Describe()}";
        string what = done.Count == 1 ? PartDef.Of(done[0].Kind).NameAt(done[0].Tier) : done.Count + " parts";
        string text = $"{(undoing ? "Undid" : "Redid")} {label}: {what}";
        return skips.Count > 0 ? text + $" ({skips.Count} skipped: {skips.Describe()})" : text;
    }

    /// <summary>The parts a step could not do, with the reasons (each once, with a count when it came up more than once).</summary>
    sealed class Skips
    {
        readonly List<string> reasons = new List<string>();
        readonly List<int> counts = new List<int>();

        public int Count { get; private set; }
        /// <summary>A part is still on its way (a drone carrying it home): trying again in a moment may work.</summary>
        public bool Retry { get; private set; }

        public void Add(string reason, bool retry = false)
        {
            Count++;
            Retry |= retry;
            int i = reasons.IndexOf(reason);
            if (i < 0) { reasons.Add(reason); counts.Add(1); }
            else counts[i]++;
        }

        public string Describe()
        {
            var parts = new List<string>(reasons.Count);
            for (int i = 0; i < reasons.Count; i++) parts.Add(counts[i] > 1 ? $"{reasons[i]} x{counts[i]}" : reasons[i]);
            return string.Join(", ", parts);
        }
    }
}

/// <summary>
/// Undo and redo over the ships of a docked group as if they had one history: each ship keeps its own steps, and the next one to take back is the
/// newest on any of them. A ship that undocked (or froze) since simply isn't in the list, so its steps wait until it is back. Plain C#, tested in EditMode.
/// </summary>
public static class GroupHistory
{
    /// <summary>The ship whose last step is the newest, as its place in the list; -1 when there is nothing to undo.</summary>
    public static int NextUndo(IReadOnlyList<BuildHistory> ships)
    {
        int best = -1;
        for (int i = 0; i < ships.Count; i++)
            if (ships[i].UndoStamp > 0 && (best < 0 || ships[i].UndoStamp > ships[best].UndoStamp)) best = i;
        return best;
    }

    /// <summary>
    /// The ship whose last undone step is the oldest (the one undone last); -1 when there is nothing to redo. A step older than something done since
    /// on any of the ships can't be redone, as a new action clears the redo list of one ship.
    /// </summary>
    public static int NextRedo(IReadOnlyList<BuildHistory> ships)
    {
        int newest = NextUndo(ships), best = -1;
        long after = newest >= 0 ? ships[newest].UndoStamp : 0;
        for (int i = 0; i < ships.Count; i++)
            if (ships[i].RedoStamp > after && (best < 0 || ships[i].RedoStamp < ships[best].RedoStamp)) best = i;
        return best;
    }
}
