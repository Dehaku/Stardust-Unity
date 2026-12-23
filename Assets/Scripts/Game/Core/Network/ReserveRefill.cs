using System;
using System.Collections.Generic;

/// <summary>
/// Docked ships fill their reserves from each other: a ship holding less of a matter than it keeps in reserve pulls it, at a steady rate, out of the
/// bays of ships in the same storage network that hold more than their own reserve. Nobody is taken below their reserve, so nothing goes back and
/// forth. A ship whose bays are full swaps: it hands over something it holds above its own reserve for what it pulls. The network is the
/// crossfeed one (ShipNetworks), so a link with crossfeed off at either end lets nothing through. Plain C#, no allocation after the first step.
/// </summary>
public sealed class ReserveRefill
{
    /// <summary>A shortage or surplus smaller than this is left alone.</summary>
    public const float Crumb = 0.01f;

    readonly List<int> ships = new List<int>();

    /// <summary>
    /// One step: each ship pulls up to MaxPerShip Mass in all. ReserveOf gives what a ship keeps of a matter. Returns the Mass that was pulled
    /// (what was handed back in a swap is not counted).
    /// </summary>
    public float Step(BayNetwork net, Func<int, Matter, float> reserveOf, float maxPerShip)
    {
        ships.Clear();
        for (int i = 0; i < net.Count; i++) if (!ships.Contains(net[i].ShipId)) ships.Add(net[i].ShipId);
        if (ships.Count < 2 || !(maxPerShip > 0f)) return 0f;
        float moved = 0f;
        foreach (int to in ships)
        {
            float left = maxPerShip;
            for (int k = 0; k < ShipStorage.MatterCount && left > Crumb; k++)
            {
                var m = (Matter)k;
                float keep = reserveOf(to, m);
                if (!(keep > 0f)) continue;
                float need = keep - Held(net, to, m);
                if (need < Crumb) continue;
                need = Math.Min(need, left);
                foreach (int from in ships)
                {
                    if (from == to) continue;
                    float spare = Held(net, from, m) - Math.Max(0f, reserveOf(from, m));
                    if (spare < Crumb) continue;
                    float got = Pull(net, from, to, m, Math.Min(need, spare), reserveOf);
                    need -= got; left -= got; moved += got;
                    if (need < Crumb) break;
                }
            }
        }
        return moved;
    }

    static float Pull(BayNetwork net, int from, int to, Matter m, float want, Func<int, Matter, float> reserveOf)
    {
        float got = Move(net, from, to, m, Math.Min(want, Room(net, to)));
        for (int k = 0; k < ShipStorage.MatterCount && want - got >= Crumb; k++)
        {
            var other = (Matter)k;
            if (other == m) continue;
            float swap = Math.Min(want - got, Held(net, to, other) - Math.Max(0f, reserveOf(to, other)));
            if (swap < Crumb) continue;
            // One for one, bay by bay: neither ship ends up holding more than before.
            swap = Take(net, from, m, swap);
            float back = Take(net, to, other, swap);
            Put(net, to, m, swap);
            Put(net, from, other, back);
            got += swap;
        }
        return got;
    }

    static float Move(BayNetwork net, int from, int to, Matter m, float amount)
    {
        if (!(amount > 0f)) return 0f;
        float took = Take(net, from, m, amount);
        Put(net, to, m, took);
        return took;
    }

    /// <summary>What a ship's own bays hold of a matter.</summary>
    public static float Held(BayNetwork net, int ship, Matter m)
    {
        float t = 0f;
        for (int i = 0; i < net.Count; i++) if (net[i].ShipId == ship) t += net[i].State.Amount(m);
        return t;
    }

    static float Room(BayNetwork net, int ship)
    {
        float t = 0f;
        for (int i = 0; i < net.Count; i++) if (net[i].ShipId == ship) t += net[i].Free;
        return t;
    }

    static float Take(BayNetwork net, int ship, Matter m, float amount)
    {
        float left = amount;
        for (int i = 0; i < net.Count && left > 0f; i++)
        {
            if (net[i].ShipId != ship) continue;
            float[] held = net[i].State.Matter;
            if (held == null) continue;
            float got = Math.Min(left, held[(int)m]);
            if (!(got > 0f)) continue;
            held[(int)m] -= got;
            left -= got;
        }
        return amount - left;
    }

    /// <summary>Into the ship's bays with room; what rounding leaves over goes into the last one, so nothing is lost.</summary>
    static void Put(BayNetwork net, int ship, Matter m, float amount)
    {
        int last = -1;
        for (int i = 0; i < net.Count && amount > 0f; i++)
        {
            if (net[i].ShipId != ship) continue;
            last = i;
            float put = Math.Min(net[i].Free, amount);
            if (!(put > 0f)) continue;
            Add(net[i].State, m, put);
            amount -= put;
        }
        if (amount > 0f && last >= 0) Add(net[last].State, m, amount);
    }

    static void Add(PartState s, Matter m, float amount)
    {
        if (s.Matter == null) s.Matter = new float[ShipStorage.MatterCount];
        s.Matter[(int)m] += amount;
    }
}
