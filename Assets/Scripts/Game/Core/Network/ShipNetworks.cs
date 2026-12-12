using System;
using System.Collections.Generic;

/// <summary>
/// Groups docked ships into networks. Two ships linked by a docking arm share one power and storage network only when BOTH arms of the
/// link allow crossfeed; a link with either arm off splits them. A ship with no links is a network of its own. Manual transfers ignore
/// crossfeed but need the two ships to be the same or docked together (any chain of links). Plain C#.
/// </summary>
public static class ShipNetworks
{
    /// <summary>Looks up a ship's state for a part (null when the ship or part is unknown: crossfeed then counts as on).</summary>
    public delegate PartStates StatesOf(int shipId);

    /// <summary>True when the link lets power and storage through: both arms' Crossfeed are on.</summary>
    public static bool Flows(DockLink link, StatesOf states)
    {
        return ArmAllows(states, link.ShipA, link.CellA) && ArmAllows(states, link.ShipB, link.CellB);
    }

    static bool ArmAllows(StatesOf states, int ship, Int3 cell)
    {
        PartStates ps = states?.Invoke(ship);
        if (ps == null) return true;
        // the arm is the docking-arm part at this origin cell
        return !ps.TryGet(new PartKey(cell, PartKind.DockingArm), out PartState s) || s.Crossfeed;
    }

    /// <summary>The ships in the same network as this one (itself first), following only links that let power through.</summary>
    public static void NetworkOf(DockGraph graph, int ship, StatesOf states, List<int> into)
    {
        into.Clear(); into.Add(ship);
        IReadOnlyList<DockLink> links = graph.Links;
        for (int i = 0; i < into.Count; i++)
            for (int k = 0; k < links.Count; k++)
            {
                DockLink l = links[k];
                if (!l.Involves(into[i])) continue;
                int other = l.Other(into[i]);
                if (into.Contains(other) || !Flows(l, states)) continue;
                into.Add(other);
            }
    }

    /// <summary>Every network among the given ships: each ship is in exactly one list (ships not in the list but linked to one in it are not added).</summary>
    public static List<List<int>> Groups(DockGraph graph, IReadOnlyList<int> ships, StatesOf states)
    {
        var result = new List<List<int>>();
        var seen = new HashSet<int>();
        foreach (int s in ships)
        {
            if (seen.Contains(s)) continue;
            var g = new List<int>();
            NetworkOf(graph, s, states, g);
            foreach (int m in g) seen.Add(m);
            result.Add(g);
        }
        return result;
    }

    /// <summary>A manual transfer is possible between parts of the same ship or of ships docked together, whatever the crossfeed switches say.</summary>
    public static bool CanTransfer(DockGraph graph, int shipA, int shipB) => shipA == shipB || graph.SameGroup(shipA, shipB);
}
