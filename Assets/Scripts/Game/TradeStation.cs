using UnityEngine;

/// <summary>
/// The Trade station: buys ground cargo. Inside Dock Radius and below Max Dock Speed, the ship can sell everything in its
/// storage (PlayerShip reads the key).
/// </summary>
public class TradeStation : Station
{
    [Tooltip("Share of the price the station pays.")]
    [SerializeField, Range(0.1f, 1.5f)] float buyRate = Economy.StationBuyRate;

    public override StationKind Kind => StationKind.Trade;
    public float BuyRate => buyRate;

    /// <summary>Sells everything in the player's storage at this station's rate.</summary>
    public SaleReceipt Sell(PlayerState state) => state.SellAll(buyRate);
}
