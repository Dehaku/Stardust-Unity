using System;

/// <summary>
/// Prices (ECONOMY.md, per 1 Mass, mapped onto our Matter enum) and what stations pay.
/// </summary>
public static class Economy
{
    public const int StartingCredits = 100;
    /// <summary>Stations buy at this share of the price.</summary>
    public const float StationBuyRate = 0.8f;

    /// <summary>Price of 1 Mass of a kind of matter.</summary>
    public static float BasePrice(Matter matter)
    {
        switch (matter)
        {
            case Matter.Regolith: return 1.1f;
            case Matter.Iron: return 1f;
            case Matter.Gold: return 30f;
            case Matter.Nickel: return 3f;
            case Matter.Copper: return 3f;
            case Matter.Titanium: return 3f;
            case Matter.Platinum: return 10f;
            case Matter.Silicon: return 1f;
            case Matter.Carbon: return 1f;
            case Matter.Magnesium: return 1f;
            case Matter.Aluminum: return 1f;
            case Matter.Uranium: return 10f;
            case Matter.Basalt: return 1f;
            case Matter.WaterIce: return 1f;
            case Matter.Ammonia: return 1f;
            default: return 1f;
        }
    }

    /// <summary>What a station pays for 1 Mass.</summary>
    public static float SellPrice(Matter matter, float buyRate = StationBuyRate) => BasePrice(matter) * buyRate;

    /// <summary>Whole credits paid for Mass of a kind of matter (rounded to the nearest credit).</summary>
    public static int SaleValue(Matter matter, float mass, float buyRate = StationBuyRate)
    {
        if (!(mass > 0f)) return 0;
        return (int)Math.Round((double)mass * BasePrice(matter) * buyRate, MidpointRounding.AwayFromZero);
    }
}
