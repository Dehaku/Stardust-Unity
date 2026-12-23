using System;
using System.Collections.Generic;

/// <summary>
/// The rules of an Exchange station (POIS.md): it takes resources and gives back rare materials. Each one offers 1 to 3 of the four rare
/// materials, chosen from the station's layout id alone. The player pays any matter that has a price (not a rare one): a rare material's
/// whole value times Cut (the station keeps a share) in whatever matter is handed over. Its stock of each offer is limited and comes
/// back over time (ExchangeStock). Plain C#.
/// </summary>
public static class ExchangeRules
{
    /// <summary>The station asks this many times a rare material's value in what it is paid with (placeholder: 1.25, the same as selling to a Trade station at 0.8x).</summary>
    public const float Cut = 1.25f;
    /// <summary>The most of each offered rare material a station holds (Mass).</summary>
    public const float MaxStock = 40f;
    /// <summary>Seconds for a station to get one more Mass of each offer back (placeholder: 40 Mass in 30 minutes).</summary>
    public const float RecoverSeconds = 45f;

    /// <summary>The rare materials an Exchange can offer.</summary>
    public static readonly Matter[] Rares = { Matter.Moovium, Matter.Gravitite, Matter.Helium3, Matter.Cryonite };

    /// <summary>The 1 to 3 different rare materials the station with this layout id offers, in a fixed order.</summary>
    public static Matter[] OffersFor(long stationId)
    {
        var rng = new Rng(SeedHash.Hash(stationId, 0x4F46464552));
        int count = 1 + rng.Range(0, 3);
        var pool = new List<Matter>(Rares);
        var offers = new List<Matter>();
        for (int i = 0; i < count; i++)
        {
            int pick = rng.Range(0, pool.Count);
            offers.Add(pool[pick]);
            pool.RemoveAt(pick);
        }
        offers.Sort();
        return offers.ToArray();
    }

    /// <summary>Whether the station takes this matter as payment: anything with a price, but not a rare material.</summary>
    public static bool CanPayWith(Matter matter) => MatterInfo.Tradeable(matter) && !MatterInfo.IsRare(matter) && Economy.BasePrice(matter) > 0f;

    /// <summary>What a whole unit (1 Mass) of a rare material costs, in credits' worth of value (its price times Cut).</summary>
    public static float ValuePerUnit(Matter rare) => Economy.BasePrice(rare) * Cut;

    /// <summary>The Mass of the payment matter that buys Units of a rare material (rounded up to whole Mass, so the station is never short).</summary>
    public static int PayMass(Matter rare, Matter pay, int units)
    {
        if (units <= 0 || !CanPayWith(pay)) return 0;
        double needed = (double)ValuePerUnit(rare) * units / Economy.BasePrice(pay);
        return (int)Math.Ceiling(needed - 1e-6);
    }

    /// <summary>The most units of a rare material that Have Mass of the payment buys, up to Stock.</summary>
    public static int MaxUnits(Matter rare, Matter pay, float have, float stock)
    {
        if (!CanPayWith(pay)) return 0;
        int cap = (int)Math.Floor(stock + 1e-4f);
        int units = (int)Math.Floor((double)have * Economy.BasePrice(pay) / ValuePerUnit(rare) + 1e-6);
        units = Math.Min(units, cap);
        while (units > 0 && PayMass(rare, pay, units) > have + 1e-4f) units--; // rounding up may cost a little more than Have
        return Math.Max(0, units);
    }

    /// <summary>
    /// Buys Units of a rare material from the stock, paying with Pay out of Cargo and putting the rare material into Cargo (at Door).
    /// All or nothing: the stock, the payment and the room (the payment's Mass leaves, so room is made) are checked first. Returns the reason
    /// it can't be done, or null when it was.
    /// </summary>
    public static string Buy(ExchangeStock stock, int offer, Matter pay, int units, IMatterStore cargo, Vec3 door, DateTime now)
    {
        if (stock == null || cargo == null || offer < 0 || offer >= stock.Offers.Length) return "Nothing to buy";
        if (units <= 0) return "Nothing to buy";
        Matter rare = stock.Offers[offer];
        if (!CanPayWith(pay)) return "The station won't take " + MatterInfo.DisplayName(pay);
        if (stock.Amount(offer, now) < units - 1e-4f) return "Out of stock: " + MatterInfo.DisplayName(rare) + " comes back over time";
        int cost = PayMass(rare, pay, units);
        if (cargo.Amount(pay) < cost - 1e-4f) return "Not enough " + MatterInfo.DisplayName(pay) + " in the hold: " + cost + " needed";
        float taken = cargo.Take(pay, cost, door);
        if (taken < cost - 1e-4f)
        {
            if (taken > 0f) cargo.Deposit(pay, taken, door);
            return "Couldn't take the payment from the hold";
        }
        float got = cargo.Deposit(rare, units, door);
        if (got < units - 1e-4f)
        {
            if (got > 0f) cargo.Take(rare, got, door);
            cargo.Deposit(pay, taken, door); // undo: the payment goes back
            return "No room in the hold for " + units + " " + MatterInfo.DisplayName(rare);
        }
        stock.Remove(offer, units, now);
        return null;
    }
}

/// <summary>One Exchange station's stock of each offer: it starts full, drops as the player buys and comes back at a steady rate (real UTC).</summary>
public sealed class ExchangeStock
{
    /// <summary>What the station offers, fixed from its id.</summary>
    public readonly Matter[] Offers;
    readonly float[] amounts;
    DateTime stamp;

    /// <summary>A station's stock, full.</summary>
    public ExchangeStock(Matter[] offers, DateTime now)
    {
        Offers = offers;
        amounts = new float[offers.Length];
        for (int i = 0; i < amounts.Length; i++) amounts[i] = ExchangeRules.MaxStock;
        stamp = now;
    }

    /// <summary>Restores a saved stock (the amounts as they were at Stamp). Missing or extra amounts are ignored; a missing one counts as full.</summary>
    public ExchangeStock(Matter[] offers, float[] saved, DateTime savedAt)
    {
        Offers = offers;
        amounts = new float[offers.Length];
        for (int i = 0; i < amounts.Length; i++)
            amounts[i] = saved != null && i < saved.Length ? Math.Max(0f, Math.Min(ExchangeRules.MaxStock, saved[i])) : ExchangeRules.MaxStock;
        stamp = savedAt;
    }

    /// <summary>When the amounts were last brought up to date.</summary>
    public DateTime Stamp => stamp;

    /// <summary>The amounts as of Stamp (for saving).</summary>
    public float[] Raw() => (float[])amounts.Clone();

    /// <summary>Brings the stock up to the time: every offer regains Mass at one per RecoverSeconds, up to the most.</summary>
    public void Recover(DateTime now)
    {
        double seconds = (now - stamp).TotalSeconds;
        if (seconds <= 0.0) { if (seconds < 0.0) stamp = now; return; } // the clock went back: start from here
        float back = (float)(seconds / ExchangeRules.RecoverSeconds);
        for (int i = 0; i < amounts.Length; i++) amounts[i] = Math.Min(ExchangeRules.MaxStock, amounts[i] + back);
        stamp = now;
    }

    /// <summary>How much of an offer is on hand now.</summary>
    public float Amount(int offer, DateTime now)
    {
        Recover(now);
        return (uint)offer < (uint)amounts.Length ? amounts[offer] : 0f;
    }

    /// <summary>Takes Units of an offer out of the stock (the caller checked there is enough).</summary>
    public void Remove(int offer, float units, DateTime now)
    {
        Recover(now);
        if ((uint)offer < (uint)amounts.Length) amounts[offer] = Math.Max(0f, amounts[offer] - units);
    }

    /// <summary>Seconds until one more whole Mass of an offer is on hand (0 when it is full or one is already).</summary>
    public float SecondsToNext(int offer, DateTime now)
    {
        float have = Amount(offer, now);
        if (have >= ExchangeRules.MaxStock || have >= 1f) return 0f;
        return (1f - have) * ExchangeRules.RecoverSeconds;
    }
}
