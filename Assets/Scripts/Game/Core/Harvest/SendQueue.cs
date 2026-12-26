using System;
using System.Collections.Generic;

/// <summary>One matter waiting to be sent to one place by a Transport bay.</summary>
public sealed class SendEntry
{
    public int Id;
    public Matter Matter;
    public UnloadTarget To;
    /// <summary>"Send all": everything there is of it, until none is left.</summary>
    public bool All;
    /// <summary>The Mass still to go (not used with All).</summary>
    public float Amount;
}

/// <summary>
/// What a ship's Transport bays are to send, in the order it was asked for: one entry per matter and target (asking again adds to it). An entry only ever
/// counts on what the entries before it leave of its matter. SendPlanner fills each launch from it. Not saved. Plain C#, tested in EditMode.
/// </summary>
public sealed class SendQueue
{
    /// <summary>Less Mass than this is nothing.</summary>
    public const float Crumb = 0.01f;

    readonly List<SendEntry> entries = new List<SendEntry>();
    int nextId = 1;

    public IReadOnlyList<SendEntry> Entries => entries;
    public int Count => entries.Count;
    /// <summary>Goes up whenever an entry comes, goes or changes.</summary>
    public int Version { get; private set; }

    int IndexOf(Matter matter, UnloadTarget to)
    {
        for (int i = 0; i < entries.Count; i++) if (entries[i].Matter == matter && entries[i].To.Equals(to)) return i;
        return -1;
    }

    /// <summary>Whether all of this matter is queued ("Send all"), to any target.</summary>
    public bool SendsAll(Matter matter)
    {
        for (int i = 0; i < entries.Count; i++) if (entries[i].Matter == matter && entries[i].All) return true;
        return false;
    }

    /// <summary>How much of what is held of this matter isn't queued yet.</summary>
    public float Spare(Matter matter, float held)
    {
        for (int i = 0; i < entries.Count && held > 0f; i++)
            if (entries[i].Matter == matter) held = entries[i].All ? 0f : held - entries[i].Amount;
        return held > Crumb ? held : 0f;
    }

    /// <summary>What the entry at this index will send of what is held (Mass by Matter): its amount, or what the entries before it leave.</summary>
    public float Waiting(int index, float[] held)
    {
        SendEntry e = entries[index];
        float left = held[(int)e.Matter];
        for (int i = 0; i < index; i++)
            if (entries[i].Matter == e.Matter) left = entries[i].All ? 0f : left - entries[i].Amount;
        left = Math.Max(0f, left);
        return e.All ? left : Math.Min(e.Amount, left);
    }

    /// <summary>Queues up to Mass of a matter, as far as what is held isn't queued already. Returns what was added.</summary>
    public float Add(Matter matter, UnloadTarget to, float mass, float held)
    {
        float add = Math.Min(mass, Spare(matter, held));
        if (!(add > Crumb) || to.Kind == UnloadKind.None) return 0f;
        int i = IndexOf(matter, to);
        if (i >= 0) entries[i].Amount += add;
        else entries.Add(new SendEntry { Id = nextId++, Matter = matter, To = to, Amount = add });
        Version++;
        return add;
    }

    /// <summary>Queues all there is of a matter; an entry already there for this target becomes it, in its place.</summary>
    public void AddAll(Matter matter, UnloadTarget to)
    {
        if (to.Kind == UnloadKind.None) return;
        int i = IndexOf(matter, to);
        if (i >= 0) entries[i].All = true;
        else entries.Add(new SendEntry { Id = nextId++, Matter = matter, To = to, All = true });
        Version++;
    }

    public void Remove(int id) => Drop(e => e.Id == id);
    public void Remove(Matter matter) => Drop(e => e.Matter == matter);
    /// <summary>Takes out everything meant for a target (it is gone).</summary>
    public void Remove(UnloadTarget to) => Drop(e => e.To.Equals(to));
    public void Clear() => Drop(e => true);

    int Drop(Predicate<SendEntry> which)
    {
        int gone = entries.RemoveAll(which);
        if (gone > 0) Version++;
        return gone;
    }

    /// <summary>Takes out the entries there is nothing left for (their matter was used up, or went to the ones before). Returns the matter of the first one, or -1.</summary>
    public int RemoveRunOut(float[] held)
    {
        int first = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            if (Waiting(i, held) > Crumb) continue;
            if (first < 0) first = (int)entries[i].Matter;
            entries.RemoveAt(i--);
            Version++;
        }
        return first;
    }

    /// <summary>Another queue's entries go behind these (two ships have come to share a hold).</summary>
    public void Absorb(SendQueue other)
    {
        foreach (SendEntry e in other.entries)
        {
            int i = IndexOf(e.Matter, e.To);
            if (i >= 0) { entries[i].All |= e.All; entries[i].Amount += e.Amount; }
            else entries.Add(new SendEntry { Id = nextId++, Matter = e.Matter, To = e.To, All = e.All, Amount = e.Amount });
        }
        other.Clear();
        Version++;
    }

    /// <summary>A launch has gone: what it carried comes off its entries, and one that gave all there was is done.</summary>
    public void Sent(SendLoad load)
    {
        foreach (SendLoad.Share s in load.Shares)
        {
            int i = entries.FindIndex(e => e.Id == s.EntryId);
            if (i < 0) continue;
            if (!entries[i].All) entries[i].Amount -= s.Mass;
            if (s.Last || (!entries[i].All && !(entries[i].Amount > Crumb))) entries.RemoveAt(i);
        }
        Version++;
    }
}

/// <summary>Why a queued launch waits.</summary>
public enum SendBlock
{
    None,
    /// <summary>The target ship has no room.</summary>
    Full,
    /// <summary>The station can't pay for it now.</summary>
    NoCredits,
    /// <summary>The planet vault is full, and the site takes this matter only into it.</summary>
    VaultFull,
    /// <summary>Even full batteries couldn't pay for the launch.</summary>
    TooFar,
    /// <summary>The batteries hold too little now.</summary>
    Charge,
    /// <summary>There is no battery to launch with.</summary>
    NoBattery,
}

/// <summary>A place queued matter goes to, as it is now.</summary>
public struct SendPlace
{
    public UnloadTarget To;
    public double Metres;
    /// <summary>The Mass a ship has room for, less what drones are bringing it.</summary>
    public float Room;
    /// <summary>It takes no Organic Goo (a station; the Celestial Engine with its vault full).</summary>
    public bool TradeOnly;
    /// <summary>A station's credits, less what drones on their way will ask for (negative: no limit), and the share of the price it pays.</summary>
    public int Credits;
    public float BuyRate;

    /// <summary>A place that takes anything.</summary>
    public static SendPlace Open(UnloadTarget to, double metres) => new SendPlace { To = to, Metres = metres, Room = float.PositiveInfinity, Credits = -1, BuyRate = Economy.StationBuyRate };
}

/// <summary>What a queue waits for, and which target it is about.</summary>
public struct SendWait
{
    public SendBlock Why;
    public UnloadTarget For;
    public float NeedKJ, StoredKJ;

    /// <summary>The reason in words. Name: what the target is called.</summary>
    public string Text(string name)
    {
        switch (Why)
        {
            case SendBlock.Full: return name + " has no room: waiting";
            case SendBlock.NoCredits: return name + " is out of credits: waiting";
            case SendBlock.VaultFull: return "The planet vault is full: waiting for room";
            case SendBlock.TooFar: return "Too far from " + name + ": waiting until you are closer";
            case SendBlock.Charge: return "Waiting for charge: " + Kj(StoredKJ) + " of " + Kj(NeedKJ) + " kJ";
            case SendBlock.NoBattery: return "No working battery to launch with: waiting";
            default: return "";
        }
    }

    static string Kj(float v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>What one launch carries, and which entries it came from. Kept and filled again.</summary>
public sealed class SendLoad
{
    public struct Share
    {
        public int EntryId;
        public float Mass;
        /// <summary>It is all there was for the entry.</summary>
        public bool Last;
    }

    public UnloadTarget To = UnloadTarget.None;
    public readonly float[] Cargo = new float[ShipStorage.MatterCount];
    public float Mass, CostKJ;
    public readonly List<Share> Shares = new List<Share>();

    public void Clear()
    {
        To = UnloadTarget.None;
        Array.Clear(Cargo, 0, Cargo.Length);
        Mass = CostKJ = 0f;
        Shares.Clear();
    }
}

/// <summary>
/// Fills the next launch from a queue. It goes to the first queued target that can take something, with every entry for that target that fits in the load, in
/// queue order (a part of the last one when it doesn't all fit), so small amounts of several matters share one launch. A target that is full, can't pay or is
/// too far is passed over, and its entries wait; too little charge holds the whole queue, or a cheap launch would keep taking the charge a dear one waits for.
/// </summary>
public static class SendPlanner
{
    /// <summary>A ship with room for less than this share of a load is waited for, unless all that waits fits: no drone for a crumb at a time.</summary>
    public const float MinRoomShare = 0.1f;
    /// <summary>A station with fewer credits than this, and too few for the load, is waited for.</summary>
    public const int MinPay = 100;

    /// <summary>
    /// Fills Into with the next launch. Places: one for each target still there. Held: Mass by Matter. Load: what the bays carry. True when it can go now (but
    /// for the bays' cooldown). Wait: why the first target passed over, or the launch itself, waits.
    /// </summary>
    public static bool Next(SendQueue queue, IReadOnlyList<SendPlace> places, float[] held, float load, float storedKJ, float capacityKJ, SendLoad into, out SendWait wait)
    {
        wait = default;
        for (int first = 0; first < queue.Count; first++)
        {
            UnloadTarget to = queue.Entries[first].To;
            if (Earlier(queue, first, to) || !Find(places, to, out SendPlace place)) continue;
            SendBlock why = Fill(queue, first, place, held, load, into);
            if (why == SendBlock.None)
            {
                if (!(into.Mass > SendQueue.Crumb)) continue;
                into.CostKJ = TransportRules.CostKJ(place.Metres, into.Mass, load);
                if (!(capacityKJ > 0f)) why = SendBlock.NoBattery;
                else if (capacityKJ < into.CostKJ) why = SendBlock.TooFar;
                else if (storedKJ < into.CostKJ) why = SendBlock.Charge;
                else return true;
            }
            if (wait.Why == SendBlock.None || why == SendBlock.Charge || why == SendBlock.NoBattery)
                wait = new SendWait { Why = why, For = to, NeedKJ = into.CostKJ, StoredKJ = storedKJ };
            if (why == SendBlock.Charge || why == SendBlock.NoBattery) break;
        }
        into.Clear();
        return false;
    }

    static bool Earlier(SendQueue queue, int index, UnloadTarget to)
    {
        for (int i = 0; i < index; i++) if (queue.Entries[i].To.Equals(to)) return true;
        return false;
    }

    static bool Find(IReadOnlyList<SendPlace> places, UnloadTarget to, out SendPlace place)
    {
        for (int i = 0; i < places.Count; i++) if (places[i].To.Equals(to)) { place = places[i]; return true; }
        place = default;
        return false;
    }

    static SendBlock Fill(SendQueue queue, int first, SendPlace place, float[] held, float load, SendLoad into)
    {
        into.Clear();
        into.To = place.To;
        float room = Math.Min(load, place.Room), wanted = 0f;
        bool refused = false;
        for (int i = first; i < queue.Count; i++)
        {
            SendEntry e = queue.Entries[i];
            if (!e.To.Equals(place.To)) continue;
            if (place.TradeOnly && !MatterInfo.Tradeable(e.Matter)) { refused = true; continue; }
            float waiting = queue.Waiting(i, held);
            wanted += waiting;
            float take = Math.Min(waiting, room - into.Mass);
            if (!(take > 0f)) continue;
            into.Cargo[(int)e.Matter] += take;
            into.Mass += take;
            into.Shares.Add(new SendLoad.Share { EntryId = e.Id, Mass = take, Last = waiting - take <= SendQueue.Crumb });
        }
        if (!(wanted > SendQueue.Crumb)) return refused ? SendBlock.VaultFull : SendBlock.None;
        if (place.Room < Math.Min(wanted, load * MinRoomShare)) return SendBlock.Full;
        if (place.Credits >= 0 && place.Credits < Math.Min(MinPay, CargoSale.Quote(into.Cargo, place.BuyRate))) return SendBlock.NoCredits;
        return SendBlock.None;
    }
}
