using UnityEngine;

/// <summary>
/// A ship's cargo hold: its network's storage bays used as one hold (milestone 18 step 3). The bays of every ship docked with crossfeed on are in it,
/// so a grinder on one ship fills a bay on another when its own are full. Everything is nearest-first: a deposit goes into the bay nearest the part
/// that makes it (the grinder, a machine) with room, then the next nearest; a take empties the nearest bay holding it first. The From positions are
/// ship-local metres; this converts them to the network's frame (the ship's DockGraph pose in it) at each call, so nothing here holds a world position.
/// The ship's own matter is in its record's part states; this is only a view onto the network.
/// </summary>
public sealed class ShipHold : IMatterStore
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

    /// <summary>A part's centre in ship-local metres, for the positioned calls.</summary>
    public static Vec3 Centre(ShipPart part) => part != null ? part.Center : Vec3.Zero;
}
