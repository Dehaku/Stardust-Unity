/// <summary>What happened to a buy or sell at a Trade station.</summary>
public enum ShopResult
{
    Ok,
    CannotAfford,
    NoneOwned,
    /// <summary>Matter that the station doesn't sell (made materials).</summary>
    NotForSale,
    /// <summary>The cargo has no room for a whole Mass of it.</summary>
    NoRoom,
    /// <summary>The station has none of it left (or doesn't sell it, or it is a locked slot not yet revealed).</summary>
    OutOfStock,
    /// <summary>The station hasn't the credits to pay for it.</summary>
    StationBroke,
}

/// <summary>
/// The Trade station's part shop: parts are sold at their full price and bought back at the station's buy rate (0.8x). Prices are whole
/// credits. Pure maths over PlayerState.
/// </summary>
public static class PartShop
{
    /// <summary>What the station charges for one part of a tier: the tier 1 price times its blocks, in whole credits, at least 1.</summary>
    public static int BuyPrice(PartKind kind, int tier = 1)
    {
        int price = Economy.Credits(PartDef.Of(kind).PriceAt(tier));
        return price < 1 ? 1 : price;
    }

    /// <summary>What the station pays for one part of a tier back.</summary>
    public static int SellValue(PartKind kind, float buyRate = Economy.StationBuyRate, int tier = 1) => Economy.Credits(PartDef.Of(kind).PriceAt(tier) * buyRate);

    public static bool CanAfford(PlayerState state, PartKind kind, int tier = 1) => state.Credits >= BuyPrice(kind, tier);

    /// <summary>Buys one part of a tier: takes the credits and adds it to that tier's stock. Changes nothing unless Ok.</summary>
    public static ShopResult Buy(PlayerState state, PartKind kind, int tier = 1, StationTrade trade = null)
    {
        int price = BuyPrice(kind, tier);
        if (trade != null && !trade.SellsPart(kind, tier)) return ShopResult.OutOfStock;
        if (state.Credits < price) return ShopResult.CannotAfford;
        if (trade != null && !trade.TakePart(kind, tier)) return ShopResult.OutOfStock;
        state.AddCredits(-price);
        trade?.Earn(price);
        trade?.AddTraded(PartDef.Of(kind).MassAt(tier));
        state.Parts.Give(kind, 1, tier);
        return ShopResult.Ok;
    }

    /// <summary>
    /// Buys one part of a tier into a ship's cargo (bays nearest At first). NoRoom when the cargo can't hold it. With the station's StationTrade,
    /// OutOfStock when it has none (the price joins its credit pool). Changes nothing unless Ok.
    /// </summary>
    public static ShopResult Buy(PlayerState state, IPartStore cargo, PartKind kind, int tier, Vec3 at, StationTrade trade = null)
    {
        var part = new PartType(kind, tier);
        int price = BuyPrice(kind, part.Tier);
        if (trade != null && !trade.SellsPart(kind, part.Tier)) return ShopResult.OutOfStock;
        if (trade != null && trade.PartsInStock(kind, part.Tier) < 1) return ShopResult.OutOfStock;
        if (state.Credits < price) return ShopResult.CannotAfford;
        if (cargo == null || !cargo.HasRoomFor(part)) return ShopResult.NoRoom;
        if (!cargo.DepositPart(part, 1, at)) return ShopResult.NoRoom;
        state.AddCredits(-price);
        if (trade != null) { trade.TakePart(kind, part.Tier); trade.Earn(price); trade.AddTraded(part.Mass); }
        return ShopResult.Ok;
    }

    /// <summary>Sells one part of a tier from a ship's cargo back. With the station's StationTrade it pays from its credit pool: StationBroke when that holds less. Changes nothing unless Ok.</summary>
    public static ShopResult Sell(PlayerState state, IPartStore cargo, PartKind kind, float buyRate, int tier, Vec3 at, StationTrade trade = null)
    {
        var part = new PartType(kind, tier);
        int value = SellValue(kind, buyRate, part.Tier);
        if (cargo == null || cargo.PartCount(part) < 1) return ShopResult.NoneOwned;
        if (trade != null && trade.Credits < value) return ShopResult.StationBroke;
        if (!cargo.TakePart(part, 1, at)) return ShopResult.NoneOwned;
        if (trade != null) { trade.Pay(value); trade.AddTraded(part.Mass); }
        state.AddCredits(value);
        return ShopResult.Ok;
    }

    /// <summary>Sells one part of a tier from the inventory back. Changes nothing unless Ok.</summary>
    public static ShopResult Sell(PlayerState state, PartKind kind, float buyRate = Economy.StationBuyRate, int tier = 1, StationTrade trade = null)
    {
        int value = SellValue(kind, buyRate, tier);
        if (state.Parts.Count(kind, tier) < 1) return ShopResult.NoneOwned;
        if (trade != null && trade.Credits < value) return ShopResult.StationBroke;
        if (!state.Parts.TryTake(kind, 1, tier)) return ShopResult.NoneOwned;
        if (trade != null) { trade.Pay(value); trade.AddTraded(PartDef.Of(kind).MassAt(tier)); }
        state.AddCredits(value);
        return ShopResult.Ok;
    }
}
