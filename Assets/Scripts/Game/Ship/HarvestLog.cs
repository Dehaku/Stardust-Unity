using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What each ship harvested in the last few seconds (HarvestWindow): the drill, the grinder and the chip collector record what its hold accepted.
/// The HUD's harvest strip shows the total of the ship flown and the ships docked with it.
/// </summary>
public static class HarvestLog
{
    static readonly Dictionary<Ship, HarvestWindow> windows = new Dictionary<Ship, HarvestWindow>();
    static readonly List<Ship> dead = new List<Ship>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { windows.Clear(); TotalHarvested = TotalGround = 0.0; }

    /// <summary>Running totals of what every ship's tools put into holds, since the game started (not saved). The First Hour reads the difference between looks.</summary>
    public static double TotalHarvested, TotalGround;

    /// <summary>A grinder put Amount of Matter into its sink: Record, and it also counts in TotalGround.</summary>
    public static void RecordGround(Ship ship, Matter matter, float amount)
    {
        if (ship != null && amount > 0f) TotalGround += amount;
        Record(ship, matter, amount);
    }

    /// <summary>A ship's tool put Amount of Matter into its hold.</summary>
    public static void Record(Ship ship, Matter matter, float amount)
    {
        if (ship == null || !(amount > 0f)) return;
        TotalHarvested += amount;
        if (!windows.TryGetValue(ship, out HarvestWindow w)) windows[ship] = w = new HarvestWindow();
        w.Add(Time.time, matter, amount);
    }

    /// <summary>Adds up what the flown ship's group (it and the ships docked with it) harvested in the window, into Totals; returns when the last of it came in.</summary>
    public static float CollectGroup(Ship flown, Dictionary<Matter, float> totals)
    {
        totals.Clear();
        float last = float.NegativeInfinity;
        if (flown == null) return last;
        Ship root = HeldLayers.RootOf(flown);
        float now = Time.time;
        dead.Clear();
        foreach (KeyValuePair<Ship, HarvestWindow> pair in windows)
        {
            if (pair.Key == null) { dead.Add(pair.Key); continue; }
            if (HeldLayers.RootOf(pair.Key) != root) { pair.Value.Prune(now); continue; }
            pair.Value.AddTotals(now, totals);
            if (pair.Value.Count > 0 && pair.Value.LastAt > last) last = pair.Value.LastAt;
        }
        foreach (Ship s in dead) windows.Remove(s);
        return last;
    }
}
