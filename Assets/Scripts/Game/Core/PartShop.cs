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
    public static ShopResult Buy(PlayerState state, PartKind kind, int tier = 1)
    {
        int price = BuyPrice(kind, tier);
        if (state.Credits < price) return ShopResult.CannotAfford;
        state.AddCredits(-price);
        state.Parts.Give(kind, 1, tier);
        return ShopResult.Ok;
    }

    /// <summary>Buys one part of a tier into a ship's cargo (bays nearest At first). NoRoom when the cargo can't hold it. Changes nothing unless Ok.</summary>
    public static ShopResult Buy(PlayerState state, IPartStore cargo, PartKind kind, int tier, Vec3 at)
    {
        var part = new PartType(kind, tier);
        int price = BuyPrice(kind, part.Tier);
        if (state.Credits < price) return ShopResult.CannotAfford;
        if (cargo == null || !cargo.HasRoomFor(part)) return ShopResult.NoRoom;
        if (!cargo.DepositPart(part, 1, at)) return ShopResult.NoRoom;
        state.AddCredits(-price);
        return ShopResult.Ok;
    }

    /// <summary>Sells one part of a tier from a ship's cargo back. Changes nothing unless Ok.</summary>
    public static ShopResult Sell(PlayerState state, IPartStore cargo, PartKind kind, float buyRate, int tier, Vec3 at)
    {
        var part = new PartType(kind, tier);
        if (cargo == null || !cargo.TakePart(part, 1, at)) return ShopResult.NoneOwned;
        state.AddCredits(SellValue(kind, buyRate, part.Tier));
        return ShopResult.Ok;
    }

    /// <summary>Sells one part of a tier from the inventory back. Changes nothing unless Ok.</summary>
    public static ShopResult Sell(PlayerState state, PartKind kind, float buyRate = Economy.StationBuyRate, int tier = 1)
    {
        if (!state.Parts.TryTake(kind, 1, tier)) return ShopResult.NoneOwned;
        state.AddCredits(SellValue(kind, buyRate, tier));
        return ShopResult.Ok;
    }
}
