using System.Collections.Generic;

/// <summary>
/// The order a launch by hand offers its targets in (the hold drawer's Send strip and the Cargo tab's Transport block): the nearest Trade station
/// first, then every other ship and station in FleetManager.ManualTargets' order. Also the words both use for a target, a distance and an energy.
/// </summary>
public static class TransportTargets
{
    /// <summary>Fills Into and Names with where the flown ship's Transport bay may send to, the nearest Trade station first.</summary>
    public static void Ordered(FleetManager fleet, List<UnloadTarget> into, List<string> names)
    {
        into.Clear(); names.Clear();
        if (fleet == null) return;
        fleet.ManualTargets(into, names);
        int best = -1;
        double bestMetres = double.MaxValue;
        for (int i = 0; i < into.Count; i++)
        {
            if (into[i].Kind != UnloadKind.Station) continue;
            double metres = fleet.PlanManualLaunch(into[i]).Metres;
            if (metres < bestMetres) { bestMetres = metres; best = i; }
        }
        if (best <= 0) return;
        UnloadTarget t = into[best];
        string n = names[best];
        into.RemoveAt(best); names.RemoveAt(best);
        into.Insert(0, t); names.Insert(0, n);
    }

    /// <summary>The first target to offer: the nearest Trade station, else the nearest ship, else None.</summary>
    public static UnloadTarget Default(FleetManager fleet, List<UnloadTarget> ordered)
    {
        if (fleet == null || ordered.Count == 0) return UnloadTarget.None;
        if (ordered[0].Kind == UnloadKind.Station) return ordered[0];
        UnloadTarget pick = UnloadTarget.None;
        double best = double.MaxValue;
        foreach (UnloadTarget t in ordered)
        {
            double metres = fleet.PlanManualLaunch(t).Metres;
            if (metres < best) { best = metres; pick = t; }
        }
        return pick;
    }

    /// <summary>Whether a launch by hand can still aim at this target (the ship still exists and isn't the flown one; the station is loaded).</summary>
    public static bool Valid(FleetManager fleet, UnloadTarget t)
    {
        if (fleet == null) return false;
        switch (t.Kind)
        {
            case UnloadKind.Vessel: return fleet.Roster.Exists(t.VesselId) && fleet.Roster.Resolve(t.VesselId) != fleet.Roster.PilotedId;
            case UnloadKind.Station: return FleetManager.FindTradeStation(t.StationName) != null;
            default: return false;
        }
    }

    /// <summary>"Trade Station (sell)" with the "(sell)" dim, or the ship's name.</summary>
    public static string Name(FleetManager fleet, UnloadTarget t) =>
        t.Kind == UnloadKind.Station ? t.StationName + Ui.Colored(" (sell)", Ui.HexDim) : fleet != null ? fleet.NameOf(t.VesselId) : "";

    /// <summary>"420 m" or "2.4 km" (and "192 km" far off).</summary>
    public static string Distance(double metres) =>
        metres < 1000.0 ? metres.ToString("0", Ui.Culture) + " m" : metres < 100000.0 ? (metres / 1000.0).ToString("0.0", Ui.Culture) + " km" : (metres / 1000.0).ToString("0", Ui.Culture) + " km";

    /// <summary>"200 kJ" or "1.6 MJ".</summary>
    public static string Energy(float kj) =>
        kj < 1000f ? kj.ToString("0", Ui.Culture) + " kJ" : (kj / 1000f).ToString("0.0", Ui.Culture) + " MJ";

    /// <summary>A target row's cost: "too far" (no battery could pay) or the energy, amber when the batteries hold too little now, else in Soft.</summary>
    public static string Cost(ManualLaunchPlan p, string softHex)
    {
        bool tooFar = p.Why != null && p.Why.StartsWith("Too far");
        if (tooFar) return Ui.Colored("too far", Ui.HexAmber);
        return Ui.Colored(Energy(p.CostKJ), p.StoredKJ < p.CostKJ ? Ui.HexAmber : softHex);
    }

    /// <summary>What a launch would do, for the line above Send: "≈ 120 cr · 180 kJ · 14 s flight", "100 Mass · ...", or why it can't go (amber).</summary>
    public static string Quote(UnloadTarget t, ManualLaunchPlan plan)
    {
        if (t.Kind == UnloadKind.None) return Ui.Colored("No other ship or Trade station to send to", Ui.HexAmber);
        if (!plan.CanLaunch) return Ui.Colored(plan.Why, Ui.HexAmber);
        string worth = t.Kind == UnloadKind.Station ? Ui.Colored("≈ " + plan.SaleCredits.ToString("N0", Ui.Culture) + " cr", Ui.HexGold) : Ui.Num(plan.Mass) + " Mass";
        return worth + Ui.Colored("  ·  " + Energy(plan.CostKJ) + "  ·  " + plan.FlightSeconds.ToString("0", Ui.Culture) + " s flight", Ui.HexDim);
    }
}
