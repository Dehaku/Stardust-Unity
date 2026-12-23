using System;

/// <summary>
/// Selling a vessel's cargo at a Trade station: the same sale as the player's own (PlayerState.SellAll), at the station's buy rate, but of any
/// storage or drone's cargo, and the credits go to the player. With the station's StationTrade, the sale is limited to the credits the station
/// has: it sells the most valuable matter first, a part of the last kind if the pool runs out in it, and leaves the rest unsold (the caller keeps it).
/// What is sold joins the station's stock and counts toward its locked slots. Without one the station pays without limit.
/// </summary>
public static class CargoSale
{
    /// <summary>Credits paid by every sale of matter since the game started (not saved): the trade station, Transport-bay sends and fleet auto-sales all go through Sell. The First Hour reads the difference between looks.</summary>
    public static long TotalCredits;

    /// <summary>What selling these amounts (per kind of matter, Matter order) would pay: the station's whole pool at most, when it is given.</summary>
    public static int Quote(float[] amounts, float buyRate = Economy.StationBuyRate, StationTrade trade = null)
    {
        int total = 0;
        for (int i = 0; i < amounts.Length && i < ShipStorage.MatterCount; i++) total += Economy.SaleValue((Matter)i, amounts[i], buyRate);
        return trade != null ? Math.Min(total, trade.Credits) : total;
    }

    /// <summary>
    /// Works out a sale without making it: which Mass of what would sell for how many credits, given a pool of Pool credits (negative: no limit).
    /// The receipt's Lines are what would sell; CreditsAsked what everything would pay; PoolShort says some stays unsold.
    /// </summary>
    public static SaleReceipt Plan(float[] amounts, float buyRate, int pool)
    {
        var receipt = new SaleReceipt { BuyRate = buyRate };
        var asked = new System.Collections.Generic.List<SaleReceipt.Line>();
        for (int i = 0; i < amounts.Length && i < ShipStorage.MatterCount; i++)
        {
            float mass = amounts[i];
            if (!(mass > 0f) || !MatterInfo.Tradeable((Matter)i)) continue; // Organic Goo stays in the hold
            asked.Add(new SaleReceipt.Line { Matter = (Matter)i, Mass = mass, Credits = Economy.SaleValue((Matter)i, mass, buyRate) });
            receipt.CreditsAsked += asked[asked.Count - 1].Credits;
        }
        asked.Sort((a, b) => b.Credits.CompareTo(a.Credits)); // largest earners first
        int left = pool < 0 ? int.MaxValue : pool;
        foreach (SaleReceipt.Line line in asked)
        {
            SaleReceipt.Line sold = line;
            if (line.Credits > left)
            {
                // Only what the pool covers (to a hundredth of a Mass), if any.
                float unit = Economy.BasePrice(line.Matter) * buyRate;
                sold.Mass = unit > 0f ? (float)Math.Floor(left / (double)unit * 100.0) / 100f : 0f;
                sold.Credits = Math.Min(left, Economy.SaleValue(line.Matter, sold.Mass, buyRate));
                receipt.PoolShort = true;
                if (!(sold.Mass > 0f) || sold.Credits <= 0) continue;
            }
            left -= sold.Credits;
            receipt.Lines.Add(sold);
            receipt.TotalMass += sold.Mass;
            receipt.TotalCredits += sold.Credits;
        }
        return receipt;
    }

    /// <summary>
    /// How much of a matter "Sell all but reserves" may sell: what is held above the reserve and what the jobs still need, both kept (handing in
    /// a job then leaves the reserve whole). A crumb too small to be worth anything is kept too.
    /// </summary>
    public static float Spare(float held, float reserve, float jobNeed)
    {
        float spare = held - Math.Max(0f, reserve) - Math.Max(0f, jobNeed);
        return spare >= 0.01f ? spare : 0f;
    }

    /// <summary>Fills Into (Matter order) with what may be sold of each matter in the cargo, given the Mass of each to keep (Matter order; null: none) and the accepted jobs. Returns whether there is any.</summary>
    public static bool Spare(IMatterStore cargo, float[] reserves, JobLog jobs, float[] into)
    {
        bool any = false;
        for (int i = 0; i < into.Length; i++)
        {
            var m = (Matter)i;
            into[i] = MatterInfo.Tradeable(m) ? Spare(cargo.Amount(m), reserves != null ? reserves[i] : 0f, jobs != null ? jobs.StillWanted(m, out _) : 0f) : 0f;
            any |= into[i] > 0f;
        }
        return any;
    }

    /// <summary>Sells every kind of matter in the amounts: pays the player and says what was sold. What was sold comes out of the amounts, so any left is unsold.</summary>
    public static SaleReceipt Sell(float[] amounts, PlayerState player, float buyRate = Economy.StationBuyRate, StationTrade trade = null)
    {
        SaleReceipt receipt = Plan(amounts, buyRate, trade != null ? trade.Credits : -1);
        foreach (SaleReceipt.Line line in receipt.Lines)
        {
            amounts[(int)line.Matter] = line.Mass >= amounts[(int)line.Matter] ? 0f : amounts[(int)line.Matter] - line.Mass;
            if (trade != null) trade.GiveMatter(line.Matter, line.Mass);
        }
        if (trade != null)
        {
            trade.Pay(receipt.TotalCredits);
            trade.AddTraded(receipt.TotalMass);
            if (receipt.PoolShort) receipt.SecondsToRefill = trade.SecondsUntilCredits(receipt.CreditsAsked);
        }
        if (player != null) { player.AddCredits(receipt.TotalCredits); TotalCredits += receipt.TotalCredits; }
        return receipt;
    }

    /// <summary>Sells everything it can from a vessel's storage: takes what sold out of it, and what the station couldn't pay for stays.</summary>
    public static SaleReceipt SellAll(IMatterStore storage, PlayerState player, float buyRate = Economy.StationBuyRate, StationTrade trade = null)
    {
        var amounts = new float[ShipStorage.MatterCount];
        for (int i = 0; i < amounts.Length; i++) amounts[i] = storage.Amount((Matter)i);
        SaleReceipt receipt = Sell(amounts, player, buyRate, trade);
        foreach (SaleReceipt.Line line in receipt.Lines) storage.Take(line.Matter, line.Mass);
        return receipt;
    }
}
