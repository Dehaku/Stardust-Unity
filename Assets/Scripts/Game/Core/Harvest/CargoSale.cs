/// <summary>
/// Selling a vessel's cargo at a Trade station: the same sale as the player's own (PlayerState.SellAll), at the station's buy rate, but of any
/// storage or drone's cargo, and the credits go to the player.
/// </summary>
public static class CargoSale
{
    /// <summary>What selling these amounts (per kind of matter, Matter order) would pay.</summary>
    public static int Quote(float[] amounts, float buyRate = Economy.StationBuyRate)
    {
        int total = 0;
        for (int i = 0; i < amounts.Length && i < ShipStorage.MatterCount; i++) total += Economy.SaleValue((Matter)i, amounts[i], buyRate);
        return total;
    }

    /// <summary>Sells every kind of matter in the amounts (and empties them): pays the player and says what was sold.</summary>
    public static SaleReceipt Sell(float[] amounts, PlayerState player, float buyRate = Economy.StationBuyRate)
    {
        var receipt = new SaleReceipt { BuyRate = buyRate };
        for (int i = 0; i < amounts.Length && i < ShipStorage.MatterCount; i++)
        {
            float mass = amounts[i];
            if (!(mass > 0f)) continue;
            int credits = Economy.SaleValue((Matter)i, mass, buyRate);
            receipt.Lines.Add(new SaleReceipt.Line { Matter = (Matter)i, Mass = mass, Credits = credits });
            receipt.TotalMass += mass;
            receipt.TotalCredits += credits;
            amounts[i] = 0f;
        }
        receipt.Lines.Sort((a, b) => b.Credits.CompareTo(a.Credits));
        player?.AddCredits(receipt.TotalCredits);
        return receipt;
    }

    /// <summary>Sells everything in a vessel's storage (and empties it).</summary>
    public static SaleReceipt SellAll(IMatterStore storage, PlayerState player, float buyRate = Economy.StationBuyRate)
    {
        var amounts = new float[ShipStorage.MatterCount];
        for (int i = 0; i < amounts.Length; i++) amounts[i] = storage.Take((Matter)i, storage.Amount((Matter)i));
        return Sell(amounts, player, buyRate);
    }
}
