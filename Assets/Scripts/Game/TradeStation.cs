using UnityEngine;

/// <summary>
/// The Trade station: buys ground cargo, and sells parts, Propellant and elements. Inside Dock Radius and below Max Dock Speed, the ship can sell
/// everything in its storage (Player reads the key) and buy.
/// </summary>
public class TradeStation : Station
{
    [Tooltip("Share of the price the station pays.")]
    [SerializeField, Range(0.1f, 1.5f)] float buyRate = Economy.StationBuyRate;
    [Tooltip("What Propellant and elements cost, as a multiple of their price (the station sells matter above its worth, and buys it back at the rate above).")]
    [SerializeField, Range(1f, 3f)] float matterMarkup = Economy.MatterMarkup;

    public override StationKind Kind => StationKind.Trade;
    public float BuyRate => buyRate;
    public float MatterMarkup => matterMarkup;

    /// <summary>This station's credit pool, stock and trade progress in a player's save (made full the first time it is needed). Null without a player.</summary>
    public StationTrade LedgerFor(PlayerState state) => state != null ? state.Stations.TradeOf(StationKey, GeneratedId) : null;

    /// <summary>The station of that name, among the Trade stations in the scene (null if there is none).</summary>
    public static TradeStation Named(string stationName)
    {
        foreach (Station s in All) if (s is TradeStation t && t.StationName == stationName) return t;
        return null;
    }

    /// <summary>Sells everything in a ship's storage at this station's rate (credits go to the player), as far as the station's credit pool pays.</summary>
    public SaleReceipt Sell(PlayerState state, IMatterStore cargo) => state.SellAll(cargo, buyRate, LedgerFor(state));

    /// <summary>What selling everything in a ship's storage here would pay now, limited by the station's credit pool.</summary>
    public int Quote(PlayerState state, IMatterStore cargo) => PlayerState.QuoteSellAll(cargo, buyRate, LedgerFor(state));
}
