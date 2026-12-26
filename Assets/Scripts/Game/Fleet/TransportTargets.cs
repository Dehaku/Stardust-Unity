using System.Collections.Generic;

/// <summary>
/// The order every list of places to send cargo to is in (launches by hand, a Harvest order's unload target): the Celestial Engine first, once its
/// Survey camp stands, then the nearest Trade station, then every other ship and station. Also the words the lists use for a target, a distance and
/// an energy.
/// </summary>
public static class TransportTargets
{
    /// <summary>What a list with nothing in it says.</summary>
    public const string Nowhere = "No other ship or Trade station to send to";

    /// <summary>Where the Celestial Engine's site is, while it takes deliveries (EngineDropOff.Offered). It needn't be loaded.</summary>
    public static bool EngineAt(out GalacticPosition at)
    {
        EngineRunner runner = EngineRunner.Active;
        bool there = runner != null && runner.PlanetKnown && EngineDropOff.Offered(EngineRunner.Project);
        at = there ? runner.SiteAt : GalacticPosition.Zero;
        return there;
    }

    /// <summary>Fills Into and Names with where the flown ship's cargo may be sent: not to a ship that shares its hold (the cargo is there already).</summary>
    public static void Ordered(FleetManager fleet, List<UnloadTarget> into, List<string> names)
    {
        into.Clear(); names.Clear();
        if (fleet == null) return;
        fleet.ManualTargets(into, names);
        for (int i = into.Count - 1; i >= 0; i--)
            if (into[i].Kind == UnloadKind.Vessel && TransportBays.SharesFlownHold(fleet, into[i].VesselId)) { into.RemoveAt(i); names.RemoveAt(i); }
    }

    /// <summary>Adds the Trade stations and the Celestial Engine to a list of ships, in the order every list has. From: where the cargo starts.</summary>
    public static void AddPlaces(GalacticPosition from, List<UnloadTarget> into, List<string> names)
    {
        int nearest = -1;
        double best = double.MaxValue;
        foreach (Station s in Station.All)
        {
            if (s == null || s.Kind != StationKind.Trade) continue;
            double metres = (WorldOrigin.ToGalactic(s.MarkerPosition) - from).Length;
            if (metres < best) { best = metres; nearest = into.Count; }
            into.Add(UnloadTarget.Station(s.StationName));
            names.Add(s.StationName + " (sell)");
        }
        if (nearest > 0)
        {
            UnloadTarget t = into[nearest];
            string n = names[nearest];
            into.RemoveAt(nearest); names.RemoveAt(nearest);
            into.Insert(0, t); names.Insert(0, n);
        }
        if (!EngineAt(out _)) return;
        into.Insert(0, UnloadTarget.Engine);
        names.Insert(0, EngineDropOff.Label(EngineRunner.Project));
    }

    /// <summary>The target picked until the player picks one: the nearest Trade station, else the nearest ship, else the Celestial Engine, else None.</summary>
    public static UnloadTarget Default(FleetManager fleet, List<UnloadTarget> ordered)
    {
        if (fleet == null) return UnloadTarget.None;
        foreach (UnloadTarget t in ordered) if (t.Kind == UnloadKind.Station) return t; // the nearest is the first of them
        UnloadTarget pick = UnloadTarget.None;
        double best = double.MaxValue;
        foreach (UnloadTarget t in ordered)
        {
            if (t.Kind == UnloadKind.Engine) continue;
            double metres = fleet.PlanManualLaunch(t).Metres;
            if (metres < best) { best = metres; pick = t; }
        }
        return pick.Kind == UnloadKind.None && ordered.Count > 0 ? ordered[0] : pick;
    }

    /// <summary>Whether a launch by hand can still aim at this target (the ship still exists and isn't the flown one; the station is loaded).</summary>
    public static bool Valid(FleetManager fleet, UnloadTarget t)
    {
        if (fleet == null) return false;
        switch (t.Kind)
        {
            case UnloadKind.Vessel: return fleet.Roster.Exists(t.VesselId) && fleet.Roster.Resolve(t.VesselId) != fleet.Roster.PilotedId;
            case UnloadKind.Station: return FleetManager.FindTradeStation(t.StationName) != null;
            case UnloadKind.Engine: return EngineAt(out _);
            default: return false;
        }
    }

    /// <summary>Whether the flown ship's cargo can still be sent to this target: it is valid, and not a ship that has come to share the hold.</summary>
    public static bool Offered(FleetManager fleet, UnloadTarget t) =>
        Valid(fleet, t) && (t.Kind != UnloadKind.Vessel || !TransportBays.SharesFlownHold(fleet, t.VesselId));

    /// <summary>"Trade Station (sell)" or "Celestial Engine (vault)" with the brackets dim, or the ship's name.</summary>
    public static string Name(FleetManager fleet, UnloadTarget t) =>
        t.Kind == UnloadKind.Station ? t.StationName + Ui.Colored(" (sell)", Ui.HexDim)
        : t.Kind == UnloadKind.Engine ? EngineDropOff.SiteName + Ui.Colored(" " + EngineDropOff.Note(EngineRunner.Project), Ui.HexDim)
        : fleet != null ? fleet.NameOf(t.VesselId) : "";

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

    /// <summary>What a launch would do, for the line above Send: "≈ 120 cr · 180 kJ · 14 s flight", "100 Mass · ...", or why it can't go (amber). Cooling bays don't count: the send is queued, and the line over it counts them down.</summary>
    public static string Quote(UnloadTarget t, ManualLaunchPlan plan)
    {
        if (t.Kind == UnloadKind.None) return Ui.Colored(Nowhere, Ui.HexAmber);
        if (!plan.CanLaunch && !plan.Cooling) return Ui.Colored(plan.Why, Ui.HexAmber);
        string pay = Ui.Colored("≈ " + plan.SaleCredits.ToString("N0", Ui.Culture) + " cr", Ui.HexGold);
        string worth = t.Kind == UnloadKind.Station ? pay
                     : t.Kind != UnloadKind.Engine ? Ui.Num(plan.Mass) + " Mass"
                     : plan.VaultMass < 0.01 ? pay
                     : Ui.Num((float)plan.VaultMass) + " Mass to the vault" + (plan.SaleCredits > 0 ? " + " + pay : "");
        return worth + Ui.Colored("  ·  " + Energy(plan.CostKJ) + "  ·  " + plan.FlightSeconds.ToString("0", Ui.Culture) + " s flight", Ui.HexDim);
    }
}
