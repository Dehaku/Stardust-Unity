using System;
using System.Collections.Generic;

/// <summary>Why a running transfer ended.</summary>
public enum TransferEnd
{
    /// <summary>Still running.</summary>
    None,
    /// <summary>The source ran dry or the destination filled up.</summary>
    Done,
    /// <summary>The player pressed Stop (or started a new transfer between the same two parts).</summary>
    Stopped,
    /// <summary>A part was destroyed or removed, or the ships are no longer the same ship or docked together.</summary>
    Broken,
}

/// <summary>One transfer that is running between two parts, with who they are (a ship id and a part key each) and the states it moves between.</summary>
public sealed class TransferEntry
{
    public int FromShip, ToShip;
    public PartKey FromKey, ToKey;
    public PartState FromState, ToState;
    public Transfer Transfer;
    /// <summary>What it is moving, for the panels ("all matter", "Iron", "charge").</summary>
    public string What;
    public TransferEnd Ended;
    /// <summary>The parts it runs between (the game uses them to check both are still on their ships).</summary>
    public ShipPart FromPart, ToPart;

    /// <summary>The entry is between these two parts, whichever way it runs.</summary>
    public bool IsBetween(int shipA, PartKey a, int shipB, PartKey b) =>
        (FromShip == shipA && ToShip == shipB && FromKey == a && ToKey == b) || (FromShip == shipB && ToShip == shipA && FromKey == b && ToKey == a);

    /// <summary>The entry touches this part.</summary>
    public bool Involves(int ship, PartKey key) => (FromShip == ship && FromKey == key) || (ToShip == ship && ToKey == key);
}

/// <summary>
/// The transfers that are running (milestone 18 step 5): the scene's runner steps them every physics step at Transfer.MatterRate or ChargeRate. A new
/// transfer between the same two parts (either way round) replaces the old one. A transfer ends when it is done (source empty or destination full), when it
/// is stopped, or when it is no longer valid: the caller's test says whether both parts are still there and the ships are still one ship or docked together.
/// Plain C#, so the rules are tested.
/// </summary>
public sealed class TransferBook
{
    readonly List<TransferEntry> entries = new List<TransferEntry>();

    public IReadOnlyList<TransferEntry> Entries => entries;
    public int Count => entries.Count;

    /// <summary>Raised when an entry ends, by any of the reasons (Ended says which).</summary>
    public event Action<TransferEntry> Ended;

    /// <summary>The running transfer between two parts (either way round), or null.</summary>
    public TransferEntry Find(int shipA, PartKey a, int shipB, PartKey b)
    {
        foreach (TransferEntry e in entries) if (e.IsBetween(shipA, a, shipB, b)) return e;
        return null;
    }

    /// <summary>Starts a transfer. One already running between the same two parts is stopped first.</summary>
    public TransferEntry Start(TransferEntry entry)
    {
        if (entry == null || entry.Transfer == null) return null;
        TransferEntry old = Find(entry.FromShip, entry.FromKey, entry.ToShip, entry.ToKey);
        if (old != null) Finish(old, TransferEnd.Stopped);
        entry.Ended = TransferEnd.None;
        entries.Add(entry);
        return entry;
    }

    /// <summary>Stops the transfer between two parts. False when none ran.</summary>
    public bool Stop(int shipA, PartKey a, int shipB, PartKey b)
    {
        TransferEntry e = Find(shipA, a, shipB, b);
        if (e == null) return false;
        Finish(e, TransferEnd.Stopped);
        return true;
    }

    /// <summary>Stops every transfer that touches this part.</summary>
    public int StopAllOf(int ship, PartKey key)
    {
        int n = 0;
        for (int i = entries.Count - 1; i >= 0; i--)
            if (entries[i].Involves(ship, key)) { Finish(entries[i], TransferEnd.Stopped); n++; }
        return n;
    }

    /// <summary>Steps every transfer by dt seconds. valid says whether an entry may go on (null: all may); the ones that cannot, and the ones that finish, end.</summary>
    public void Step(float dt, Func<TransferEntry, bool> valid)
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (i >= entries.Count) continue;
            TransferEntry e = entries[i];
            if (valid != null && !valid(e)) { Finish(e, TransferEnd.Broken); continue; }
            e.Transfer.Step(dt);
            if (e.Transfer.Done) Finish(e, TransferEnd.Done);
        }
    }

    public void Clear()
    {
        for (int i = entries.Count - 1; i >= 0; i--) Finish(entries[i], TransferEnd.Stopped);
    }

    void Finish(TransferEntry e, TransferEnd why)
    {
        if (!entries.Remove(e)) return;
        e.Ended = why;
        Ended?.Invoke(e);
    }
}
