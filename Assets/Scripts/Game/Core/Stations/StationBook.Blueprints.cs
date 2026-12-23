using System;
using System.Collections.Generic;

/// <summary>The Quest stations' part of StationBook: each one's blueprint shop (BlueprintStock) and the Mass handed in there, made when first dealt with.</summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, StationTrade> blueprintShops = new Dictionary<string, StationTrade>();

    /// <summary>The blueprint shop of a Quest station (made on first use). Key is its StationKey, GeneratedId its layout id (0 for the home station).</summary>
    public StationTrade BlueprintShopOf(string key, long generatedId)
    {
        if (!blueprintShops.TryGetValue(key, out StationTrade shop)) blueprintShops[key] = shop = new StationTrade(key, generatedId, true);
        return shop;
    }

    void SaveBlueprintShops(StationBookData data)
    {
        var list = new List<TradeStationData>();
        foreach (StationTrade t in blueprintShops.Values) if (t.TradedMass > 0f) list.Add(t.ToData()); // one only looked at has nothing to keep
        data.blueprintShops = list.ToArray();
    }

    void LoadBlueprintShops(StationBookData data)
    {
        if (data.blueprintShops == null) return;
        foreach (TradeStationData d in data.blueprintShops)
            if (d != null && !string.IsNullOrEmpty(d.key)) BlueprintShopOf(d.key, d.id).Apply(d);
    }
}

public sealed partial class StationBookData
{
    /// <summary>The Quest stations the player has handed Mass in at or bought from (absent in a save from before they sold blueprints).</summary>
    public TradeStationData[] blueprintShops;
}
