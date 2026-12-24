using System;
using System.Collections.Generic;

/// <summary>
/// The crafting window's Archives tab: every matter and part, with how to get it and what it is for, worked out from the game's own tables
/// (the asteroid families, Recipes, PartRecipes, MatterShop, PartShop, Blueprints), so it can never say something the game doesn't do.
/// Plain text: the window colours it.
/// </summary>
public static class Archive
{
    /// <summary>A link from one entry to another: a matter or a part, and how they are joined ("Fabricator · 50%").</summary>
    public readonly struct Link
    {
        public readonly bool IsPart;
        public readonly Matter Matter;
        public readonly PartKind Part;
        public readonly string How;
        Link(bool isPart, Matter matter, PartKind part, string how) { IsPart = isPart; Matter = matter; Part = part; How = how; }
        public static Link To(Matter m, string how) => new Link(false, m, default, how);
        public static Link To(PartKind k, string how) => new Link(true, default, k, how);
        public string Name => IsPart ? PartDef.Of(Part).Name : MatterInfo.DisplayName(Matter);
    }

    /// <summary>
    /// Every matter and part made with the matter: the materials whose recipes take it (with the machine and its share of the product's
    /// Mass), the parts a Factory makes from it, and what a Refinery or Electrolysis breaks it down into.
    /// </summary>
    public static List<Link> UsedIn(Matter m)
    {
        var links = new List<Link>();
        foreach (Recipe r in Recipes.Making)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) { links.Add(Link.To(r.Subject, $"{r.Machine} · {Percent(p.Share)}")); break; }
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind)))
        {
            IReadOnlyList<RecipePart> recipe = PartRecipes.For(k);
            if (recipe == null) continue;
            foreach (RecipePart p in recipe) if (p.Matter == m) { links.Add(Link.To(k, $"Factory · {Percent(p.Share)}")); break; }
        }
        foreach (Recipe r in Recipes.Breaking)
            if (r.Subject == m)
                foreach (RecipePart p in r.Parts) links.Add(Link.To(p.Matter, $"{r.Machine} · {Percent(p.Share)}"));
        return links;
    }

    /// <summary>What the matter is made from: its making recipe's inputs, or the natural materials a Refinery or Electrolysis gets it from.</summary>
    public static List<Link> MadeFrom(Matter m)
    {
        var links = new List<Link>();
        Recipe made = Recipes.For(m);
        if (made != null) foreach (RecipePart p in made.Parts) links.Add(Link.To(p.Matter, $"{made.Machine} · {Percent(p.Share)}"));
        foreach (Recipe r in Recipes.Breaking)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) links.Add(Link.To(r.Subject, $"{r.Machine} · {Percent(p.Share)}"));
        return links;
    }

    /// <summary>What a Factory makes the part from (none when it can only be bought).</summary>
    public static List<Link> MadeFrom(PartKind kind)
    {
        var links = new List<Link>();
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(kind);
        if (recipe != null) foreach (RecipePart p in recipe) links.Add(Link.To(p.Matter, $"Factory · {Percent(p.Share)}"));
        return links;
    }

    /// <summary>What kind of matter it is, as a heading says it.</summary>
    public static string KindOf(Matter m) => MatterInfo.Group(m) switch
    {
        MatterGroup.Natural => "Natural material",
        MatterGroup.Element => "Element",
        _ => "Made material",
    };

    /// <summary>How common an element is in bodies, in a word (for the ones bodies hold).</summary>
    public static string Rarity(Matter m)
    {
        float c = AsteroidFamily.CommonnessOf(m);
        return c >= 6f ? "common" : c >= 2.5f ? "uncommon" : c >= 1f ? "rare" : "very rare";
    }

    /// <summary>Every way to get the matter, one line each.</summary>
    public static List<string> Sources(Matter m)
    {
        var lines = new List<string>();
        switch (m)
        {
            case Matter.Regolith:
                lines.Add("Asteroids and moons: the bulk of about half of all fields (regolith fields), and a little in some bodies of other fields.");
                lines.Add("Planets: the bulk of about 4 in 10, and in veins and pockets of many others.");
                break;
            case Matter.Basalt:
                lines.Add("Asteroids and moons: the bulk of about 3 fields in 10 (basalt fields), and a little in some bodies of other fields.");
                lines.Add("Planets: the bulk of about 1 in 3, and in veins and pockets of many others.");
                break;
            case Matter.WaterIce:
                lines.Add("Asteroids and moons: the bulk of about 1 field in 5 (water ice fields), and a little in some bodies of other fields.");
                lines.Add("Planets: the bulk of about 1 in 4, and in veins and pockets of many others.");
                break;
            case Matter.Ammonia:
                lines.Add("Planets: in veins and pockets of about half of them.");
                lines.Add("Asteroids and moons: a little of it in some bodies of any field (never a field's bulk).");
                break;
        }
        if (MatterInfo.Group(m) == MatterGroup.Natural)
            lines.Add("Mine it with a Grinder, Drill or Ooze beam. A Sensor Array scan (Scan tab) shows which bodies nearby hold it.");

        if (AsteroidFamily.InBodies(m))
        {
            string name = MatterInfo.DisplayName(m);
            lines.Add(AsteroidFamily.InRarePool(m)
                ? $"Moons and planets only ({Rarity(m)}): about half of all planets hold it or the other rare material, and some moons. No asteroid holds it."
                : $"Asteroids, moons and planets ({Rarity(m)}): the main element of \"{name}-rich\" fields, and a trace in bodies of any field.");
            lines.Add("Mine it with a Grinder, Drill or Ooze beam. A Sensor Array scan (Scan tab) shows which bodies nearby hold it.");
        }

        foreach (Recipe r in Recipes.Breaking)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) lines.Add($"{r.Machine}: {Percent(p.Share)} of the {MatterInfo.DisplayName(r.Subject)} it breaks down.");

        Recipe made = Recipes.For(m);
        if (made != null) lines.Add($"{Article(made.Machine)} {made.Machine} makes it from {Inputs(made.Parts)}.");

        // Said, never planned with: only a converter runs these, on the recipe picked on its panel.
        foreach (Conversion c in Conversions.Fusion) if (c.Main == m) lines.Add($"A Fusion converter makes it from {Conversions.Names(c.Inputs)}.");
        var splits = new List<string>();
        foreach (Conversion c in Conversions.Fission)
            foreach (RecipePart p in c.Outputs) if (p.Matter == m && !splits.Contains(MatterInfo.DisplayName(c.Inputs[0].Matter))) splits.Add(MatterInfo.DisplayName(c.Inputs[0].Matter));
        if (splits.Count > 0) lines.Add($"A Fission converter gets it out of {string.Join(", ", splits)}.");

        if (m == Matter.Neutronium) lines.Add("Scoops gather it at neutron stars, a little at a time.");
        if (m == Matter.Neutronium || m == Matter.Voidglass) lines.Add("About 1 Trade station in 4 sells some.");
        if (MatterShop.IsForSale(m)) lines.Add($"Trade stations sell it: {MatterShop.UnitPrice(m):0.0#} cr a Mass.");

        if (m == Matter.OrganicGoo)
        {
            lines.Add("It's terrifying... A dark green ooze that seeps out of the cargo whenever a warp bubble folds space around it.");
            lines.Add($"Every warp (the Warp Brake too) turns {Percent(WarpRules.GooShare)} of every matter in every storage bay of the warped ships into Organic Goo, Propellant included. Nothing else makes it.");
            lines.Add("No one will buy it, and no station sells it.");
        }

        if (lines.Count == 0) lines.Add("Nothing makes or sells it yet.");
        return lines;
    }

    /// <summary>What the matter is for: the recipes and parts that take it, what it breaks down into, and selling it.</summary>
    public static List<string> Uses(Matter m)
    {
        var lines = new List<string>();
        var makes = new List<string>();
        foreach (Recipe r in Recipes.Making)
            foreach (RecipePart p in r.Parts)
                if (p.Matter == m) { makes.Add($"{MatterInfo.DisplayName(r.Subject)} ({r.Machine})"); break; }
        if (makes.Count > 0) lines.Add("Goes into " + string.Join(", ", makes) + ".");

        var parts = new List<string>();
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind)))
        {
            IReadOnlyList<RecipePart> recipe = PartRecipes.For(k);
            if (recipe == null) continue;
            foreach (RecipePart p in recipe) if (p.Matter == m) { parts.Add(PartDef.Of(k).Name); break; }
        }
        if (parts.Count > 0) lines.Add("A Factory makes " + string.Join(", ", parts) + " with it.");

        foreach (Recipe r in Recipes.Breaking)
            if (r.Subject == m)
            {
                var outs = new List<string>();
                foreach (RecipePart p in r.Parts) outs.Add($"{MatterInfo.DisplayName(p.Matter)} {Percent(p.Share)}");
                lines.Add($"{Article(r.Machine)} {r.Machine} breaks it down into {string.Join(", ", outs)}.");
            }

        var fused = new List<string>();
        foreach (Conversion c in Conversions.Fusion) foreach (RecipePart p in c.Inputs) if (p.Matter == m) { fused.Add(MatterInfo.DisplayName(c.Main)); break; }
        if (fused.Count > 0) lines.Add("A Fusion converter turns it into " + string.Join(", ", fused) + ".");
        foreach (Conversion c in Conversions.Fission) if (c.Inputs[0].Matter == m) lines.Add($"A Fission converter splits it into {Conversions.Names(c.Outputs)}.");

        if (m == Matter.Propellant) lines.Add("Thrusters burn it.");
        if (m == Matter.Neutronium) lines.Add($"A Fission generator burns it when the hold has no Uranium: {ReactorRules.NeutroniumRichness:0}x the heat a Mass.");
        if (m == Matter.OrganicGoo)
        {
            lines.Add($"The Ooze beam runs on it: {OozeRules.GooPerBlockPerSecond:0.##} a second for each block, only while it melts.");
            lines.Add("Untradeable: no Trade station buys it, and it can't go into an exchange.");
            return lines;
        }
        lines.Add($"Sells for {Economy.BasePrice(m) * Economy.StationBuyRate:0.0#} cr a Mass at a Trade station.");
        return lines;
    }

    /// <summary>Every way to get a part, one line each.</summary>
    public static List<string> Sources(PartKind kind)
    {
        var lines = new List<string>();
        PartDef def = PartDef.Of(kind);
        if (def.Findable)
        {
            lines.Add("Can't be built or bought. Derelict ships may hold one, and Quest stations sometimes pay one for a job.");
            lines.Add($"It slowly makes {MatterInfo.DisplayName(SpecializedProducers.MaterialOf(kind))} from its recipe's inputs in the hold.");
            lines.Add($"Trade stations buy it for {PartShop.SellValue(kind):N0} cr at tier 1.");
            return lines;
        }
        if (def.EngineUnlock)
        {
            lines.Add("Comes from the Celestial Engine: the engine site on the home planet gives its blueprint once its section of the Thrust frame is done.");
            lines.Add($"With the blueprint, a Factory makes it from {Inputs(PartRecipes.For(kind))}.");
            lines.Add($"Trade stations don't sell it, but buy it for {PartShop.SellValue(kind):N0} cr at tier 1.");
            return lines;
        }
        if (Conversions.IsConverter(kind) || kind == PartKind.TractorProjector)
            lines.Add($"About 1 Trade station in 4 sells it (tiers 1 to 3, {PartShop.BuyPrice(kind, 1):N0} cr at tier 1).");
        else if (kind == PartKind.ShieldGenerator)
            lines.Add($"The home Trade station and about half the others sell it (tiers 1 to 3, {PartShop.BuyPrice(kind, 1):N0} cr at tier 1).");
        else if (kind == PartKind.WarpDrive)
            lines.Add($"Only about 1 Trade station in 4 sells it (tiers 1 to 3, {PartShop.BuyPrice(kind, 1):N0} cr at tier 1), and about 1 Quest station in 4 its tier 1 blueprint.");
        else
            lines.Add($"Trade stations sell it: {PartShop.BuyPrice(kind, 1):N0} cr at tier 1" + (def.MaxTier > 1 ? $", up to tier {def.MaxTier}." : "."));
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(kind);
        if (recipe != null)
        {
            lines.Add($"A Factory makes it from {Inputs(recipe)}, once you own its blueprint.");
            lines.Add(kind == PartKind.Hull
                ? "You start with its blueprints up to tier 3. Quest stations sell the rest: 10x the part's price at the same tier."
                : $"Blueprints: Quest stations sell them, 10x the part's price at the same tier ({Blueprints.Price(kind, 1):N0} cr for tier 1).");
        }
        else lines.Add("No Factory can make it yet: only bought.");
        lines.Add($"Trade stations buy it back for {PartShop.SellValue(kind):N0} cr at tier 1.");
        return lines;
    }

    static string Inputs(IReadOnlyList<RecipePart> parts)
    {
        var names = new List<string>();
        foreach (RecipePart p in parts) names.Add($"{MatterInfo.DisplayName(p.Matter)} {Percent(p.Share)}");
        return Join(names);
    }

    static string Join(List<string> items) => items.Count <= 1 ? string.Join("", items) : string.Join(", ", items.GetRange(0, items.Count - 1)) + " and " + items[items.Count - 1];

    static string Percent(float share) => $"{Math.Round(share * 100f)}%";

    static string Article(CraftMachine machine) => machine == CraftMachine.Assembler || machine == CraftMachine.Electrolysis ? "An" : "A";
}
