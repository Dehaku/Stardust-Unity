using UnityEngine;

/// <summary>
/// The Exchange station (POIS.md): takes resources and gives back rare materials. What it offers (1 to 3 of Moovium, Gravitite, Helium-3 and
/// Cryonite) comes from its layout id (ExchangeRules.OffersFor); how much of each is on hand is kept in the player's StationBook, so it
/// survives a save and comes back over time. The business is done in ExchangePanel, opened by Interact while docked.
/// </summary>
public class ExchangeStation : Station
{
    public override StationKind Kind => StationKind.Exchange;

    /// <summary>What decides the offers: the layout id, or for a hand-placed one a number made from its name.</summary>
    long OfferId => GeneratedId != 0 ? GeneratedId : (long)(DerelictRules.HashOf(StationName) >> 2);

    /// <summary>The offers and what is on hand (the player's book keeps it). Null when there is no player to keep it for.</summary>
    public ExchangeStock Stock
    {
        get
        {
            Player player = Player.Active;
            StationBook book = player != null && player.State != null ? player.State.Stations : null;
            return book?.ExchangeOf(StationKey, OfferId);
        }
    }

    /// <summary>The offers without a book (before the player exists).</summary>
    public Matter[] Offers => ExchangeRules.OffersFor(OfferId);
}
