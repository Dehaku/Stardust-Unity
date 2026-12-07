using UnityEngine;

/// <summary>
/// The Cargo station: buys any whole body at 0.8x its value (every kind of matter in it at its base price, natural
/// materials included). Bring a body inside the dock radius (towed, clamped, in a cargo bay or just floating there) and deliver it with Interact.
/// </summary>
public class CargoStation : Station
{
    public override StationKind Kind => StationKind.Cargo;
    public override bool BuysBodies => true;
    public float BuyRate => Economy.CargoBuyRate;

    public override DeliveryQuote QuoteBody(AsteroidBody body, BodyContents contents)
    {
        DeliveryQuote quote = Begin(body, contents);
        if (quote.State == DeliveryState.Ready) quote.Credits = Economy.CargoStationPrice(contents);
        return quote;
    }

    public override BodyReceipt PayForBody(PlayerState state, AsteroidBody body, BodyContents contents)
    {
        BodyReceipt receipt = BodyDelivery.Cargo(body != null ? body.name : "Body", contents);
        state.Accept(receipt);
        return receipt;
    }
}
