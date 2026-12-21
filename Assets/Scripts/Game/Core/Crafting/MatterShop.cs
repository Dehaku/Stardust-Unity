using System;
using System.Collections.Generic;

/// <summary>
/// What the Trade station sells besides parts: Propellant and the elements, at their base price times a markup (Economy.MatterMarkup).
/// Made materials aren't sold. Prices are whole credits per purchase. Pure maths over PlayerState and the ship's cargo.
/// </summary>
public static class MatterShop
{
    /// <summary>The kinds for sale: Propellant first, then the elements in enum order.</summary>
    public static readonly IReadOnlyList<Matter> ForSale = MakeList();

    static List<Matter> MakeList()
    {
        var list = new List<Matter> { Matter.Propellant };
        foreach (Matter m in Enum.GetValues(typeof(Matter)))
            if (MatterInfo.Group(m) == MatterGroup.Element) list.Add(m);
        return list;
    }

    public static bool IsForSale(Matter matter) => MatterInfo.Tradeable(matter) && (matter == Matter.Propellant || matter == Matter.Helium3 || MatterInfo.Group(matter) == MatterGroup.Element);

    /// <summary>What 1 Mass costs, before rounding.</summary>
    public static float UnitPrice(Matter matter, float markup = Economy.MatterMarkup) => Economy.BasePrice(matter) * markup;

    /// <summary>What the station charges for Mass of the matter: whole credits, at least 1.</summary>
    public static int Cost(Matter matter, float mass, float markup = Economy.MatterMarkup) => Math.Max(1, Economy.Credits(UnitPrice(matter, markup) * mass));

    /// <summary>The most whole Mass of the matter that Credits pays for (0 when it can't pay for even 1).</summary>
    public static float Affordable(Matter matter, int credits, float markup = Economy.MatterMarkup)
    {
        float unit = UnitPrice(matter, markup);
        if (!(unit > 0f) || credits <= 0) return 0f;
        float mass = (float)Math.Floor((credits + 0.5f) / unit); // Cost rounds to the nearest credit, so Mass costs at most Credits while unit x Mass < Credits + 0.5
        while (mass >= 1f && Cost(matter, mass, markup) > credits) mass--;
        return Math.Max(0f, mass);
    }

    /// <summary>
    /// Buys up to Mass of the matter: no more than the cargo has room for and the credits pay for. Takes the credits and stores it; Bought is
    /// how much came in. With the station's StationTrade it sells only what that has in stock (OutOfStock when none), and the price joins its
    /// credit pool. Changes nothing unless Ok.
    /// </summary>
    public static ShopResult Buy(PlayerState state, IMatterStore storage, Matter matter, float mass, out float bought, float markup = Economy.MatterMarkup, Vec3 from = default, StationTrade trade = null)
    {
        bought = 0f;
        if (trade != null ? !TradeRules.Stockable(matter) : !IsForSale(matter)) return ShopResult.NotForSale;
        if (trade != null)
        {
            int stock = trade.MatterInStock(matter);
            if (stock < 1) return ShopResult.OutOfStock;
            mass = Math.Min(mass, stock);
        }
        float room = (float)Math.Floor(storage.Free);
        mass = Math.Min(mass, room);
        if (!(mass >= 1f)) return ShopResult.NoRoom;
        mass = Math.Min(mass, Affordable(matter, state.Credits, markup));
        if (!(mass >= 1f)) return ShopResult.CannotAfford;
        int cost = Cost(matter, mass, markup);
        bought = storage.Deposit(matter, mass, from);
        if (trade != null)
        {
            // Pay for what really came in.
            cost = Math.Max(1, Cost(matter, bought, markup));
            trade.TakeMatter(matter, Math.Min((int)Math.Ceiling(bought - 1e-3f), trade.MatterInStock(matter)));
            trade.Earn(cost);
            trade.AddTraded(bought);
        }
        state.AddCredits(-cost);
        return ShopResult.Ok;
    }
}
