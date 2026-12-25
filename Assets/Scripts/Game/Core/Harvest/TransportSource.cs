using System.Collections.Generic;

/// <summary>One ship's built Transport bays, as the choice of which ship launches sees them.</summary>
public struct BayShip
{
    public int ShipId;
    /// <summary>How many built bays it has (0: it can't launch).</summary>
    public int Bays;
    /// <summary>The Mass all its bays carry together in one launch.</summary>
    public float Load;
    /// <summary>Seconds until its first bay is ready (0: one is).</summary>
    public float Cooldown;
}

/// <summary>Why no Transport bay can send the flown ship's cargo.</summary>
public enum NoBayReason
{
    /// <summary>The ship is alone and has none.</summary>
    Alone,
    /// <summary>Neither it nor any ship docked with it has one.</summary>
    Docked,
    /// <summary>There is one, but it isn't built yet.</summary>
    BeingBuilt,
    /// <summary>A docked ship has one, but an arm between them has crossfeed off, so they don't share a hold.</summary>
    NotShared,
    /// <summary>Another ship of the fleet has one, but it isn't docked with this one.</summary>
    Elsewhere,
}

/// <summary>
/// Which ship's Transport bays send the cargo when ships share a hold (docked, with crossfeed on at both arms), and what to say when none can. The
/// flown ship's own bays go first; while they cool down another ship's ready ones are used. Plain C#, tested in EditMode.
/// </summary>
public static class TransportSource
{
    /// <summary>The index of the ship to launch from, or -1 when none has a bay: a ready one before a cooling one, the flown ship first, then the biggest load (or, all cooling, the soonest ready), then the lowest id.</summary>
    public static int Pick(IReadOnlyList<BayShip> ships, int flownId)
    {
        int best = -1;
        for (int i = 0; i < ships.Count; i++)
            if (ships[i].Bays > 0 && (best < 0 || Before(ships[i], ships[best], flownId))) best = i;
        return best;
    }

    static bool Before(BayShip a, BayShip b, int flownId)
    {
        bool readyA = !(a.Cooldown > 0f), readyB = !(b.Cooldown > 0f);
        if (readyA != readyB) return readyA;
        if (!readyA && a.Cooldown != b.Cooldown) return a.Cooldown < b.Cooldown;
        if ((a.ShipId == flownId) != (b.ShipId == flownId)) return a.ShipId == flownId;
        if (a.Load != b.Load) return a.Load > b.Load;
        return a.ShipId < b.ShipId;
    }

    /// <summary>Why nothing can be sent and what to do about it. Ship: the other ship it is about (null: the flown one). FleetKey: the key that opens the Fleet menu.</summary>
    public static string WhyNone(NoBayReason why, string ship, string fleetKey)
    {
        switch (why)
        {
            case NoBayReason.Docked: return "No ship docked here has a Transport bay. Add one (B) to send cargo.";
            case NoBayReason.BeingBuilt: return (ship == null ? "The" : ship + "'s") + " Transport bay isn't built yet. Builder drones must finish it first.";
            case NoBayReason.NotShared: return ship + " has a Transport bay, but Sharing between your ships is off. Switch it on in the Fleet menu (" + fleetKey + "), Groups tab.";
            case NoBayReason.Elsewhere: return ship + " has a Transport bay. Dock with it to send from here, or add a bay to this ship (B).";
            default: return "Add a Transport bay (B) to send cargo from here";
        }
    }

    /// <summary>How many lines of the hold drawer WhyNone takes.</summary>
    public static int Lines(NoBayReason why) => why == NoBayReason.Alone ? 1 : why == NoBayReason.NotShared ? 3 : 2;
}
