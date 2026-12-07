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
}

/// <summary>
/// The Trade station's part shop: parts are sold at their full price and bought back at the station's buy rate (0.8x). Prices are whole
/// credits. Pure maths over PlayerState.
/// </summary>
public static class PartShop
{
    /// <summary>What the station charges for one part: its price in whole credits, at least 1.</summary>
    public static int BuyPrice(PartKind kind)
    {
        int price = Economy.Credits(PartDef.Of(kind).Price);
        return price < 1 ? 1 : price;
    }

    /// <summary>What the station pays for one part back.</summary>
    public static int SellValue(PartKind kind, float buyRate = Economy.StationBuyRate) => Economy.Credits(PartDef.Of(kind).Price * buyRate);

    public static bool CanAfford(PlayerState state, PartKind kind) => state.Credits >= BuyPrice(kind);

    /// <summary>Buys one part: takes the credits and adds it to the inventory. Changes nothing unless Ok.</summary>
    public static ShopResult Buy(PlayerState state, PartKind kind)
    {
        int price = BuyPrice(kind);
        if (state.Credits < price) return ShopResult.CannotAfford;
        state.AddCredits(-price);
        state.Parts.Give(kind);
        return ShopResult.Ok;
    }

    /// <summary>Sells one part from the inventory back. Changes nothing unless Ok.</summary>
    public static ShopResult Sell(PlayerState state, PartKind kind, float buyRate = Economy.StationBuyRate)
    {
        if (!state.Parts.TryTake(kind)) return ShopResult.NoneOwned;
        state.AddCredits(SellValue(kind, buyRate));
        return ShopResult.Ok;
    }
}
