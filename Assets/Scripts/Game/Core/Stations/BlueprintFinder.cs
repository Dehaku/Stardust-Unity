using System;
using System.Collections.Generic;

/// <summary>One place a blueprint can be bought: a visited Quest station and its line.</summary>
public sealed class BlueprintSource
{
    public QuestRecord Station;
    public StockOffer Offer;
    public PartType Part;
    /// <summary>It can be bought there now (its slot is open).</summary>
    public bool Open;
    /// <summary>The standing level that opens it (1 for an open line).</summary>
    public int NeedLevel;
    /// <summary>The price there now, with the standing's discount.</summary>
    public int Price;
}

/// <summary>Searches what the visited Quest stations sell, and works out how the target blueprint is coming along.</summary>
public static class BlueprintFinder
{
    /// <summary>
    /// The blueprints at visited stations whose part name holds the text (all of them for an empty one), by part name, then tier, then price. Owned ones are
    /// left out when Owned is given.
    /// </summary>
    public static List<BlueprintSource> Find(StationBook book, string text, Blueprints owned = null)
    {
        var found = new List<BlueprintSource>();
        string f = (text ?? "").Trim();
        foreach (QuestRecord q in book.Quests)
        {
            if (!q.Visited) continue;
            StationTrade shop = book.BlueprintShopOf(q.Key, q.Id);
            foreach (StockOffer o in shop.Offers)
            {
                var part = new PartType(o.Part, o.Tier);
                if (f.Length > 0 && part.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (owned != null && owned.Has(part)) continue;
                found.Add(new BlueprintSource { Station = q, Offer = o, Part = part, Open = shop.SellsBlueprint(o.Part, o.Tier), NeedLevel = StandingRules.LevelForSlot(o.Lock), Price = shop.BlueprintPrice(o.Part, o.Tier) });
            }
        }
        found.Sort((a, b) =>
        {
            int c = string.CompareOrdinal(PartDef.Of(a.Part.Kind).Name, PartDef.Of(b.Part.Kind).Name);
            if (c == 0) c = a.Part.Tier.CompareTo(b.Part.Tier);
            if (c == 0) c = a.Price.CompareTo(b.Price);
            return c != 0 ? c : string.CompareOrdinal(a.Station.Key, b.Station.Key);
        });
        return found;
    }

    /// <summary>How the target blueprint stands: false when there is none (or it is owned by now). Text says what is still needed, Fraction 0 to 1 how far.</summary>
    public static bool TargetProgress(PlayerState state, out PartType part, out QuestRecord station, out string text, out float fraction)
    {
        part = default; station = null; text = null; fraction = 0f;
        BlueprintTarget target = state?.Stations.Target;
        if (target == null || state.Blueprints.Has(target.Part)) return false;
        part = target.Part;
        station = state.Stations.QuestOf(target.StationKey);
        StationTrade shop = state.Stations.BlueprintShopOf(station.Key, station.Id);
        StockOffer offer = shop.Offer(TradeRules.BlueprintKey(part.Kind, part.Tier));
        if (offer == null) { text = "not sold there"; return true; }
        int need = StandingRules.LevelForSlot(offer.Lock);
        if (station.Level < need)
        {
            int left = StandingRules.PointsTo(station.Points, need);
            fraction = StandingRules.FractionTo(station.Points, need);
            text = left + " more standing";
            return true;
        }
        int price = shop.BlueprintPrice(part.Kind, part.Tier);
        fraction = price > 0 ? Math.Min(1f, state.Credits / (float)price) : 1f;
        text = state.Credits >= price ? "ready to buy" : (price - state.Credits).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " cr to go";
        return true;
    }

    /// <summary>
    /// How many of the part must be built before its blueprint has paid for itself, against buying each part finished: the price of the blueprint over what
    /// making one saves (its price less its materials at their own prices).
    /// </summary>
    public static int BreakEven(PartType part, int blueprintPrice)
    {
        float price = PartShop.BuyPrice(part.Kind, part.Tier), materials = price / Economy.MadeMarkup;
        float saved = price - materials;
        return saved > 0f ? (int)Math.Ceiling(blueprintPrice / saved) : 0;
    }

    /// <summary>The same when the materials are mined, not bought: making one saves its whole price.</summary>
    public static int BreakEvenMined(PartType part, int blueprintPrice)
    {
        int price = PartShop.BuyPrice(part.Kind, part.Tier);
        return price > 0 ? (int)Math.Ceiling(blueprintPrice / (double)price) : 0;
    }
}
