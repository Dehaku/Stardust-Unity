using System;
using System.Collections.Generic;

/// <summary>
/// Prices (ECONOMY.md, per 1 Mass, mapped onto our Matter enum) and what stations pay.
/// </summary>
public static class Economy
{
    public const int StartingCredits = 100;
    /// <summary>Stations buy at this share of the price.</summary>
    public const float StationBuyRate = 0.8f;

    /// <summary>The Mining station pays this share of a whole body's value (POIS.md: the same 0.8x as any station).</summary>
    public const float CargoBuyRate = StationBuyRate;
    /// <summary>A Body delivery quest pays this many times the whole body's value.</summary>
    public const float QuestPayMultiplier = 2f;

    /// <summary>Whole credits for an amount of money (rounded to the nearest credit; bad amounts pay nothing).</summary>
    public static int Credits(float amount)
    {
        if (!(amount > 0f) || float.IsInfinity(amount)) return 0;
        if (amount >= int.MaxValue) return int.MaxValue; // a planet's worth
        return (int)Math.Round((double)amount, MidpointRounding.AwayFromZero);
    }

    /// <summary>A whole body's value: Mass x base price over everything in it.</summary>
    public static float BodyValue(BodyContents contents) => contents != null ? contents.Value : 0f;

    /// <summary>What the Mining station pays for a whole body: 0.8 x its value.</summary>
    public static int CargoStationPrice(BodyContents contents) => Credits(BodyValue(contents) * CargoBuyRate);

    /// <summary>What a Body delivery quest pays: 2 x the whole body's value (the caller checks the request is met).</summary>
    public static int QuestPayout(BodyContents contents, float multiplier = QuestPayMultiplier) => Credits(BodyValue(contents) * multiplier);

    /// <summary>Each step of making something (a material, then the part made of it) multiplies its price by this: the effort and electricity (ECONOMY.md).</summary>
    public const float MadeMarkup = 1.2f;
    /// <summary>A rare material's price is its recipe's (with the markup) times this (ECONOMY.md: Moovium 28). A rare input counts at its full price, so Gravitite, made with Moovium, is 164.</summary>
    public const float RarePremium = 10f;
    /// <summary>The Trade station sells Propellant and elements at this many times their price: the full price, as with parts (it buys back at 0.8x).</summary>
    public const float MatterMarkup = 1f;
    /// <summary>A Specialized producer (found, no recipe) is worth this much Mass of what it makes.</summary>
    public const float ProducerWorthMass = 100f;

    static readonly float[] prices = BuildPrices();

    /// <summary>Price of 1 Mass of a kind of matter: elements and natural materials by ECONOMY.md's tiers, a made material by its recipe.</summary>
    public static float BasePrice(Matter matter) => (uint)matter < (uint)prices.Length ? prices[(int)matter] : 1f;

    static float[] BuildPrices()
    {
        var table = new float[MatterInfo.Count];
        for (int i = 0; i < table.Length; i++) table[i] = MatterInfo.Group((Matter)i) == MatterGroup.Material ? 0f : ElementPrice((Matter)i);
        for (int i = 0; i < table.Length; i++) MadePrice((Matter)i, table);
        table[(int)Matter.OrganicGoo] = 0f; // untradeable: worth nothing to anyone (MatterInfo.Tradeable)
        return table;
    }

    /// <summary>A made material is the weighted average of its inputs, times the markup. Inputs that are made too are worked out first.</summary>
    static float MadePrice(Matter matter, float[] table)
    {
        if (table[(int)matter] > 0f) return table[(int)matter];
        Recipe recipe = Recipes.For(matter);
        float price = 0f;
        if (recipe != null)
            foreach (RecipePart part in recipe.Parts) price += part.Share * MadePrice(part.Matter, table);
        table[(int)matter] = price > 0f ? price * MadeMarkup * (MatterInfo.IsRare(matter) ? RarePremium : 1f) : 1f;
        return table[(int)matter];
    }

    /// <summary>ECONOMY.md: elements by rarity tier (1, 3, 10 and 30 credits per Mass), and the natural materials by what they break down into.</summary>
    static float ElementPrice(Matter matter)
    {
        switch (matter)
        {
            case Matter.Regolith: return 1.1f;
            case Matter.Gold: return 30f;
            case Matter.Platinum: case Matter.Uranium: case Matter.Fluorine: case Matter.Neodymium: return 10f;
            case Matter.Nickel: case Matter.Copper: case Matter.Titanium: case Matter.Lithium: case Matter.Beryllium: case Matter.Boron:
            case Matter.Neon: case Matter.Phosphorus: case Matter.Chlorine: case Matter.Argon: case Matter.Potassium: case Matter.Chromium:
            case Matter.Manganese: case Matter.Zinc: case Matter.Tungsten: case Matter.Lead:
                return 3f;
            default: return 1f; // common elements, Basalt, Water ice and Ammonia
        }
    }

    /// <summary>
    /// A part's price for its Mass: the materials in its recipe, times the markup for making it. A found part (a Specialized producer) has no
    /// recipe and is worth ProducerWorthMass of what it makes. Worked out, so it can't fall behind a change to a recipe or a part's Mass.
    /// </summary>
    public static float PartPrice(PartKind kind, float mass)
    {
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(kind);
        if (recipe == null) return SpecializedProducers.Is(kind) ? ProducerWorthMass * BasePrice(SpecializedProducers.MaterialOf(kind)) : 0f;
        float perMass = 0f;
        foreach (RecipePart part in recipe) perMass += part.Share * BasePrice(part.Matter);
        return perMass * mass * MadeMarkup;
    }

    /// <summary>What a station pays for 1 Mass.</summary>
    public static float SellPrice(Matter matter, float buyRate = StationBuyRate) => BasePrice(matter) * buyRate;

    /// <summary>Whole credits paid for Mass of a kind of matter (rounded to the nearest credit).</summary>
    public static int SaleValue(Matter matter, float mass, float buyRate = StationBuyRate)
    {
        if (!(mass > 0f) || !MatterInfo.Tradeable(matter)) return 0;
        return (int)Math.Round((double)mass * BasePrice(matter) * buyRate, MidpointRounding.AwayFromZero);
    }
}
