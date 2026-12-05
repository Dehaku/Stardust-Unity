using System;

/// <summary>
/// Prices (ECONOMY.md, per 1 Mass, mapped onto our Matter enum) and what stations pay.
/// </summary>
public static class Economy
{
    public const int StartingCredits = 100;
    /// <summary>Stations buy at this share of the price.</summary>
    public const float StationBuyRate = 0.8f;

    /// <summary>The Cargo station pays this share of a whole body's value (POIS.md: the same 0.8x as any station).</summary>
    public const float CargoBuyRate = StationBuyRate;
    /// <summary>A Body delivery quest pays this many times the whole body's value.</summary>
    public const float QuestPayMultiplier = 2f;

    /// <summary>Whole credits for an amount of money (rounded to the nearest credit; bad amounts pay nothing).</summary>
    public static int Credits(float amount)
    {
        if (!(amount > 0f) || float.IsInfinity(amount)) return 0;
        return (int)Math.Round((double)amount, MidpointRounding.AwayFromZero);
    }

    /// <summary>A whole body's value: Mass x base price over everything in it.</summary>
    public static float BodyValue(BodyContents contents) => contents != null ? contents.Value : 0f;

    /// <summary>What the Cargo station pays for a whole body: 0.8 x its value.</summary>
    public static int CargoStationPrice(BodyContents contents) => Credits(BodyValue(contents) * CargoBuyRate);

    /// <summary>What a Body delivery quest pays: 2 x the whole body's value (the caller checks the request is met).</summary>
    public static int QuestPayout(BodyContents contents) => Credits(BodyValue(contents) * QuestPayMultiplier);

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
