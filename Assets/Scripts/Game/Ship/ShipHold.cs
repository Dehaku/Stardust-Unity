using UnityEngine;

/// <summary>
/// A ship's cargo hold: its network's storage bays used as one hold (milestone 18 step 3). The bays of every ship docked with crossfeed on are in it,
/// so a grinder on one ship fills a bay on another when its own are full. Everything is nearest-first: a deposit goes into the bay nearest the part
/// that makes it (the grinder, a machine) with room, then the next nearest; a take empties the nearest bay holding it first. The From positions are
/// ship-local metres; this converts them to the network's frame (the ship's DockGraph pose in it) at each call, so nothing here holds a world position.
/// The ship's own matter is in its record's part states; this is only a view onto the network. Parts are cargo too (IPartStore), and the hold is
/// the ship's part supply in build mode (IPartSupply): placing a part takes it from the bays, taking one off puts it back.
/// </summary>
public sealed class ShipHold : IMatterStore, IPartStore, IPartSupply
{
    readonly Ship ship;
    /// <summary>This ship's frame in the network's (set when the networks are rebuilt).</summary>
    public DockPose Pose = DockPose.Identity;

    public ShipHold(Ship ship) { this.ship = ship; }

    /// <summary>The network's bays (null before the ship has one: nothing is stored then).</summary>
    public BayNetwork Bays { get { ShipNet n = ship.Net; return n != null ? n.Bays : null; } }

    /// <summary>Where a deposit with no position comes from: the ship's centre of mass.</summary>
    Vec3 Default
    {
        get
        {
            ShipStats s = ship.Assembly != null ? ship.Assembly.Stats : null;
            return s != null ? s.Com : Vec3.Zero;
        }
    }

    public float Capacity { get { BayNetwork b = Bays; return b != null ? b.Capacity : 0f; } }
    public float Used { get { BayNetwork b = Bays; return b != null ? b.Used : 0f; } }
    public float Free { get { BayNetwork b = Bays; return b != null ? b.Free : 0f; } }
    public float FreeCapacity => Free;
    public bool IsFull { get { BayNetwork b = Bays; return b == null || b.IsFull; } }
    public bool IsEmpty { get { BayNetwork b = Bays; return b == null || b.IsEmpty; } }
    public float Fraction { get { BayNetwork b = Bays; return b != null ? b.Fraction : 1f; } }
    public void Top(System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Matter, float>> into, int count)
    {
        BayNetwork b = Bays;
        if (b != null) b.Top(into, count); else into.Clear();
    }
    public float Amount(Matter matter) { BayNetwork b = Bays; return b != null ? b.Amount(matter) : 0f; }

    public float Deposit(Matter matter, float amount) => Deposit(matter, amount, Default);

    public float Deposit(Matter matter, float amount, Vec3 from)
    {
        BayNetwork b = Bays;
        return b != null ? b.Deposit(matter, amount, Pose.Apply(from)) : 0f;
    }

    public float Take(Matter matter, float amount)
    {
        BayNetwork b = Bays;
        return b != null ? b.Take(matter, amount) : 0f;
    }

    public float Take(Matter matter, float amount, Vec3 from)
    {
        BayNetwork b = Bays;
        return b != null ? b.Take(matter, amount, Pose.Apply(from)) : 0f;
    }

    // ---- parts

    public int PartCount(PartType part) { BayNetwork b = Bays; return b != null ? b.PartCount(part) : 0; }
    public bool HasRoomFor(PartType part, int count = 1) { BayNetwork b = Bays; return b != null && b.HasRoomFor(part, count); }
    public bool TakePart(PartType part, int count, Vec3 from)
    {
        BayNetwork b = Bays;
        bool ok = b != null && b.TakePart(part, count, Pose.Apply(from));
        if (ok) Changed();
        return ok;
    }
    public bool DepositPart(PartType part, int count, Vec3 from, bool force = false)
    {
        BayNetwork b = Bays;
        bool ok = b != null && b.DepositPart(part, count, Pose.Apply(from), force);
        if (ok) Changed();
        return ok;
    }
    public void PartsHeld(System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<PartType, int>> into)
    {
        BayNetwork b = Bays;
        if (b != null) b.PartsHeld(into); else into.Clear();
    }

    int IPartSupply.Count(PartKind kind, int tier) => PartCount(new PartType(kind, tier));
    bool IPartSupply.TryTake(PartKind kind, int count, int tier) => TakePart(new PartType(kind, tier), count, Default);
    /// <summary>A part taken off goes back into the bays even when they are full (nothing is lost); with no bays at all it waits in the player's part list.</summary>
    void IPartSupply.Give(PartKind kind, int count, int tier)
    {
        if (DepositPart(new PartType(kind, tier), count, Default, true)) return;
        Player.Active?.State?.Parts.Give(kind, count, tier);
    }

    /// <summary>The parts changed: the fleet is saved soon.</summary>
    void Changed() => ship.Fleet?.NoteChanged();

    /// <summary>A part's centre in ship-local metres, for the positioned calls.</summary>
    public static Vec3 Centre(ShipPart part) => part != null ? part.Center : Vec3.Zero;
}

/// <summary>
/// Where a ship's parts come from when it is built on, and go back to: its own hold, which is its whole crossfeed network's. A ship docked to the one
/// the player flies but not sharing storage with it (a link's crossfeed is off) is built from the flown ship's hold instead: that is where the player's
/// parts are. Asked anew each time, so a part a drone brings home goes to the right hold whatever was docked, undocked or switched meanwhile.
/// </summary>
public sealed class BuildSupply : IPartSupply
{
    readonly Ship ship;
    readonly System.Collections.Generic.List<int> group = new System.Collections.Generic.List<int>();

    public BuildSupply(Ship ship) { this.ship = ship; }

    /// <summary>The ship whose hold it is now: this one, or the flown ship it is docked to.</summary>
    public Ship Keeper
    {
        get
        {
            Ship flown = Pilot.Ship;
            if (flown == null || flown == ship || flown.Hold == null) return ship;
            ShipNet net = ship.Net;
            if (net != null && net == flown.Net) return ship; // one storage for both
            DockGroups docks = DockGroups.Active;
            if (docks == null || flown.Record == null) return ship;
            docks.Graph.Group(flown.Id, group);
            return group.Contains(ship.Id) ? flown : ship;
        }
    }

    IPartSupply Hold => Keeper.Hold;

    public int Count(PartKind kind, int tier = 1) => Hold.Count(kind, tier);
    public bool TryTake(PartKind kind, int count = 1, int tier = 1) => Hold.TryTake(kind, count, tier);
    public void Give(PartKind kind, int count = 1, int tier = 1) => Hold.Give(kind, count, tier);

    public string Source
    {
        get
        {
            Ship keeper = Keeper;
            return keeper == ship || ship.Record == null ? null : keeper.Record.Name + "'s hold (crossfeed with " + ship.Record.Name + " is off)";
        }
    }
}
