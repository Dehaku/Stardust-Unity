using System;
using System.Collections.Generic;

/// <summary>The Exchange stations' part of StationBook: each station's stock of its offers, kept per station key.</summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, ExchangeStock> exchanges = new Dictionary<string, ExchangeStock>();

    /// <summary>The stock of the Exchange station with this key and layout id: made full the first time it is asked for.</summary>
    public ExchangeStock ExchangeOf(string key, long stationId)
    {
        if (!exchanges.TryGetValue(key, out ExchangeStock stock))
        {
            stock = new ExchangeStock(ExchangeRules.OffersFor(stationId), Now());
            exchanges[key] = stock;
        }
        return stock;
    }

    partial void SaveExchange(StationBookData data)
    {
        data.exchange = new ExchangeSave[exchanges.Count];
        int i = 0;
        foreach (KeyValuePair<string, ExchangeStock> pair in exchanges)
        {
            var offers = new string[pair.Value.Offers.Length];
            for (int o = 0; o < offers.Length; o++) offers[o] = pair.Value.Offers[o].ToString();
            data.exchange[i++] = new ExchangeSave { key = pair.Key, offers = offers, stock = pair.Value.Raw(), stampTicks = pair.Value.Stamp.Ticks };
        }
    }

    partial void LoadExchange(StationBookData data)
    {
        if (data.exchange == null) return;
        foreach (ExchangeSave s in data.exchange)
        {
            if (s == null || string.IsNullOrEmpty(s.key) || s.offers == null) continue;
            var offers = new List<Matter>();
            foreach (string name in s.offers) if (Enum.TryParse(name, out Matter m) && MatterInfo.IsRare(m)) offers.Add(m);
            if (offers.Count == 0) continue;
            DateTime at = s.stampTicks > 0 ? new DateTime(s.stampTicks, DateTimeKind.Utc) : Now();
            exchanges[s.key] = new ExchangeStock(offers.ToArray(), s.stock, at);
        }
    }

    partial void ClearExchange() => exchanges.Clear();
}

/// <summary>One Exchange station's saved stock.</summary>
[Serializable]
public sealed class ExchangeSave
{
    public string key;
    /// <summary>The offered rare materials, by name.</summary>
    public string[] offers;
    /// <summary>How much of each was on hand at the stamp.</summary>
    public float[] stock;
    /// <summary>When the stock was last brought up to date (UTC ticks).</summary>
    public long stampTicks;
}

public sealed partial class StationBookData
{
    /// <summary>Every Exchange station the player has dealt with.</summary>
    public ExchangeSave[] exchange;
}
