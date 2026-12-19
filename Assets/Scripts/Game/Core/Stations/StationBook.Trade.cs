using System;
using System.Collections.Generic;

/// <summary>The Trade stations' part of StationBook: each station's credit pool, stock and trade progress, made when first dealt with.</summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, StationTrade> trades = new Dictionary<string, StationTrade>();

    /// <summary>The economy of a Trade station (made full on first use). Key is its StationKey, GeneratedId its layout id (0 for a home station).</summary>
    public StationTrade TradeOf(string key, long generatedId)
    {
        if (!trades.TryGetValue(key, out StationTrade trade)) trades[key] = trade = new StationTrade(key, generatedId);
        return trade;
    }

    partial void SaveTrade(StationBookData data)
    {
        var list = new List<TradeStationData>();
        foreach (StationTrade t in trades.Values) list.Add(t.ToData());
        data.trade = list.ToArray();
    }

    partial void LoadTrade(StationBookData data)
    {
        if (data.trade == null) return;
        foreach (TradeStationData d in data.trade)
        {
            if (d == null || string.IsNullOrEmpty(d.key)) continue;
            TradeOf(d.key, d.id).Apply(d);
        }
    }

    partial void ClearTrade() => trades.Clear();
}

/// <summary>One saved Trade station (StationBookData.trade).</summary>
[Serializable]
public sealed class TradeStationData
{
    public string key;
    public long id;
    /// <summary>The pool at creditTicks.</summary>
    public double credits;
    /// <summary>When the pool was last settled (DateTime ticks, UTC).</summary>
    public long creditTicks;
    public float traded;
    public TradeStockData[] stock;
}

/// <summary>One saved stock line that has changed from full: what is in stock at the time (DateTime ticks, UTC).</summary>
[Serializable]
public sealed class TradeStockData
{
    public string key;
    public float qty;
    public long ticks;
}

public sealed partial class StationBookData
{
    /// <summary>The Trade stations the player has dealt with.</summary>
    public TradeStationData[] trade;
}
