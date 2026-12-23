using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>What happened to a part put to scrap.</summary>
public enum ScrapResult
{
    Ok,
    /// <summary>The cargo doesn't hold the part.</summary>
    NoneHeld,
    /// <summary>It can't be made, so there is no recipe to say what it is made of.</summary>
    NoRecipe,
    /// <summary>Its matter wouldn't all fit, even with the room the part leaves.</summary>
    NoRoom,
}

/// <summary>
/// Scrapping a part held as cargo: the part is gone and all of the matter in its recipe at its tier (PartRecipes: just what a Factory takes to
/// make one) goes into the storage. All or nothing. A part weighs as much as its materials, so it always fits unless the cargo is over its
/// capacity (parts taken off a ship go in even when it is full). Plain C#.
/// </summary>
public static class PartScrap
{
    /// <summary>How much the cargo is over its capacity (0 or less: it isn't): what would be lost by scrapping a part now.</summary>
    public static float Over(IMatterStore cargo) => cargo.Used - cargo.Capacity;

    /// <summary>Adding up a big hold's Masses is a little off: this much over is not over.</summary>
    static float Rounding(IMatterStore cargo) => 0.001f + cargo.Capacity * 1e-6f;

    /// <summary>Whether one of the part can be scrapped now.</summary>
    public static ScrapResult Check(PartType part, IPartStore parts, IMatterStore cargo)
    {
        if (!PartRecipes.CanMake(part.Kind)) return ScrapResult.NoRecipe;
        if (parts == null || cargo == null || parts.PartCount(part) < 1) return ScrapResult.NoneHeld;
        return Over(cargo) <= Rounding(cargo) ? ScrapResult.Ok : ScrapResult.NoRoom;
    }

    /// <summary>Scraps one of the part (from the bays nearest At, its matter into them). Changes nothing unless Ok.</summary>
    public static ScrapResult Scrap(PartType part, IPartStore parts, IMatterStore cargo, Vec3 at)
    {
        ScrapResult check = Check(part, parts, cargo);
        if (check != ScrapResult.Ok) return check;
        float allowed = Rounding(cargo) * 2f + part.Mass * 1e-4f;
        if (!parts.TakePart(part, 1, at)) return ScrapResult.NoneHeld;
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(part.Kind);
        var stored = new float[recipe.Count];
        float total = 0f;
        for (int i = 0; i < stored.Length; i++) total += stored[i] = cargo.Deposit(recipe[i].Matter, recipe[i].Share * part.Mass, at);
        if (part.Mass - total <= allowed) return ScrapResult.Ok;
        // It didn't all go in after all: put everything back as it was.
        for (int i = 0; i < stored.Length; i++) cargo.Take(recipe[i].Matter, stored[i], at);
        parts.DepositPart(part, 1, at, true);
        return ScrapResult.NoRoom;
    }

    /// <summary>What scrapping one (or Count) gives, in words: "5 Titanium Alloy, 5 Carbon Fiber" (empty without a recipe).</summary>
    public static string ReturnsText(PartType part, int count = 1)
    {
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(part.Kind);
        if (recipe == null) return "";
        var sb = new StringBuilder();
        foreach (RecipePart p in recipe)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append((p.Share * part.Mass * count).ToString("#,0.#", CultureInfo.InvariantCulture)).Append(' ').Append(MatterInfo.DisplayName(p.Matter));
        }
        return sb.ToString();
    }
}
