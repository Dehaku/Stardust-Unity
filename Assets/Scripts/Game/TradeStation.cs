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

    /// <summary>Sells everything in a ship's storage at this station's rate (credits go to the player).</summary>
    public SaleReceipt Sell(PlayerState state, IMatterStore cargo) => state.SellAll(cargo, buyRate);
}
