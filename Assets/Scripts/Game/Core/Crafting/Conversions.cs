using System;
using System.Collections.Generic;

/// <summary>
/// One recipe of a Fusion or Fission converter: elements in, elements out, as shares of the Mass (each side adds up to 1, so the Mass that goes
/// in equals the Mass that comes out). Not a Recipe on purpose: nothing but the converters may run or plan with it (see Conversions).
/// </summary>
public sealed class Conversion
{
    /// <summary>The part that runs it: PartKind.FusionConverter or PartKind.FissionConverter.</summary>
    public PartKind Converter { get; }
    /// <summary>What a save calls it. Never change one: "fusion:Iron" by what it makes, "fission:Uranium>Lead" by what it splits and its main result.</summary>
    public string Id { get; }
    public IReadOnlyList<RecipePart> Inputs { get; }
    /// <summary>What comes out, the main result first.</summary>
    public IReadOnlyList<RecipePart> Outputs { get; }
    /// <summary>The main result: what the converter's "stop at" limit counts.</summary>
    public Matter Main => Outputs[0].Matter;
    /// <summary>How fast it goes at full power, 0 to 1 of the converter's full speed (Conversions.SpeedOf).</summary>
    public float Speed { get; }
    /// <summary>Short, for a picker: what a fusion makes, what a fission splits (and into what, where one element has two recipes).</summary>
    public string Name
    {
        get
        {
            if (Converter == PartKind.FusionConverter) return MatterInfo.DisplayName(Main);
            string name = MatterInfo.DisplayName(Inputs[0].Matter);
            foreach (Conversion other in Conversions.For(Converter))
                if (other != this && other.Inputs[0].Matter == Inputs[0].Matter) return name + " (" + MatterInfo.DisplayName(Main) + ")";
            return name;
        }
    }

    internal Conversion(PartKind converter, (Matter matter, float atoms)[] inputs, (Matter matter, float atoms)[] outputs)
    {
        Converter = converter;
        Inputs = Shares(inputs);
        Outputs = Shares(outputs);
        Speed = Conversions.SpeedOf(Main);
        Id = converter == PartKind.FusionConverter ? "fusion:" + Main : "fission:" + Inputs[0].Matter + ">" + Main;
    }

    /// <summary>Counts of atoms as shares of the Mass, by atomic weight.</summary>
    static RecipePart[] Shares((Matter matter, float atoms)[] side)
    {
        float total = 0f;
        foreach ((Matter m, float n) in side) total += n * Conversions.AtomicWeight(m);
        var parts = new RecipePart[side.Length];
        for (int i = 0; i < side.Length; i++) parts[i] = new RecipePart(side[i].matter, side[i].atoms * Conversions.AtomicWeight(side[i].matter) / total);
        return parts;
    }

    public override string ToString() => Id;
}

/// <summary>
/// Every recipe of the Fusion and Fission converters. They are kept apart from the crafting recipes (the user, 2026-12-23): only a converter runs
/// one, and only the one picked on its own panel. Crafting orders, stock rules, the other machines, prices and the Celestial Engine read Recipes
/// and PartRecipes, never this table, so none of them ever plans to turn one element into another. Don't add these to Recipes.
/// Written as counts of atoms, turned into shares of the Mass by atomic weight. Plain C#.
/// </summary>
public static class Conversions
{
    /// <summary>The speed of a recipe whose main result is heavier than Iron, and of Platinum, Gold and Uranium, against the full speed of the rest.</summary>
    public const float HeavySpeed = 0.5f, PreciousSpeed = 0.25f;

    static (Matter, float) A(Matter m, float atoms = 1f) => (m, atoms);
    static (Matter, float)[] Side(params (Matter, float)[] side) => side;
    static Conversion Fuse((Matter, float)[] inputs, params (Matter, float)[] outputs) => new Conversion(PartKind.FusionConverter, inputs, outputs);
    static Conversion Split(Matter input, params (Matter, float)[] outputs) => new Conversion(PartKind.FissionConverter, Side(A(input)), outputs);

    /// <summary>The Fusion converter's recipes, lightest result first. Each makes a different element.</summary>
    public static readonly IReadOnlyList<Conversion> Fusion = new[]
    {
        Fuse(Side(A(Matter.Helium)), A(Matter.Beryllium)),
        Fuse(Side(A(Matter.Beryllium), A(Matter.Helium)), A(Matter.Boron), A(Matter.Hydrogen, 2)),
        Fuse(Side(A(Matter.Helium, 2), A(Matter.Hydrogen, 4)), A(Matter.Carbon)),
        Fuse(Side(A(Matter.Carbon), A(Matter.Hydrogen, 2)), A(Matter.Nitrogen)),
        Fuse(Side(A(Matter.Carbon), A(Matter.Helium)), A(Matter.Oxygen)),
        Fuse(Side(A(Matter.Nitrogen), A(Matter.Hydrogen, 5)), A(Matter.Fluorine)),
        Fuse(Side(A(Matter.Oxygen), A(Matter.Helium)), A(Matter.Neon)),
        Fuse(Side(A(Matter.Neon), A(Matter.Helium)), A(Matter.Magnesium)),
        Fuse(Side(A(Matter.Magnesium), A(Matter.Hydrogen, 3)), A(Matter.Aluminum)),
        Fuse(Side(A(Matter.Magnesium), A(Matter.Helium)), A(Matter.Silicon)),
        Fuse(Side(A(Matter.Silicon), A(Matter.Hydrogen, 3)), A(Matter.Phosphorus)),
        Fuse(Side(A(Matter.Silicon), A(Matter.Helium)), A(Matter.Sulfur)),
        Fuse(Side(A(Matter.Sulfur), A(Matter.Hydrogen, 3)), A(Matter.Chlorine)),
        Fuse(Side(A(Matter.Sulfur), A(Matter.Helium, 2)), A(Matter.Argon)),
        Fuse(Side(A(Matter.Chlorine), A(Matter.Helium)), A(Matter.Potassium)),
        Fuse(Side(A(Matter.Potassium), A(Matter.Hydrogen)), A(Matter.Calcium)),
        Fuse(Side(A(Matter.Calcium), A(Matter.Helium, 2)), A(Matter.Titanium)),
        Fuse(Side(A(Matter.Titanium), A(Matter.Helium)), A(Matter.Chromium)),
        Fuse(Side(A(Matter.Chromium), A(Matter.Hydrogen, 3)), A(Matter.Manganese)),
        Fuse(Side(A(Matter.Silicon)), A(Matter.Iron)),
        Fuse(Side(A(Matter.Iron), A(Matter.Helium)), A(Matter.Nickel), A(Matter.Hydrogen)),
        Fuse(Side(A(Matter.Nickel), A(Matter.Hydrogen, 5)), A(Matter.Copper)),
        Fuse(Side(A(Matter.Copper), A(Matter.Hydrogen)), A(Matter.Zinc)),
        Fuse(Side(A(Matter.Nickel), A(Matter.Iron)), A(Matter.Neodymium)),
        Fuse(Side(A(Matter.Nickel, 3), A(Matter.Helium, 2)), A(Matter.Tungsten)),
        Fuse(Side(A(Matter.Tungsten), A(Matter.Boron)), A(Matter.Platinum)),
        Fuse(Side(A(Matter.Platinum), A(Matter.Hydrogen, 2)), A(Matter.Gold)),
        Fuse(Side(A(Matter.Tungsten), A(Matter.Magnesium)), A(Matter.Lead)),
        Fuse(Side(A(Matter.Lead), A(Matter.Phosphorus)), A(Matter.Uranium)),
    };

    /// <summary>The Fission converter's recipes, lightest input first. Uranium has two, so an input alone doesn't name one.</summary>
    public static readonly IReadOnlyList<Conversion> Fission = new[]
    {
        Split(Matter.Lithium, A(Matter.Helium), A(Matter.Hydrogen, 3)),
        Split(Matter.Boron, A(Matter.Lithium), A(Matter.Helium)),
        Split(Matter.Magnesium, A(Matter.Carbon)),
        Split(Matter.Silicon, A(Matter.Nitrogen)),
        Split(Matter.Sulfur, A(Matter.Oxygen)),
        Split(Matter.Calcium, A(Matter.Potassium), A(Matter.Hydrogen)),
        Split(Matter.Chromium, A(Matter.Potassium), A(Matter.Carbon), A(Matter.Hydrogen)),
        Split(Matter.Manganese, A(Matter.Potassium), A(Matter.Oxygen)),
        Split(Matter.Nickel, A(Matter.Phosphorus), A(Matter.Aluminum), A(Matter.Hydrogen)),
        Split(Matter.Zinc, A(Matter.Phosphorus, 2), A(Matter.Hydrogen, 3)),
        Split(Matter.Platinum, A(Matter.Neodymium), A(Matter.Titanium), A(Matter.Hydrogen, 3)),
        Split(Matter.Lead, A(Matter.Tungsten), A(Matter.Neon), A(Matter.Hydrogen, 3)),
        Split(Matter.Uranium, A(Matter.Lead), A(Matter.Helium, 8)),
        Split(Matter.Uranium, A(Matter.Neodymium), A(Matter.Zinc), A(Matter.Silicon)),
    };

    static readonly Conversion[] none = new Conversion[0];

    /// <summary>The part is a Fusion or Fission converter.</summary>
    public static bool IsConverter(PartKind kind) => kind == PartKind.FusionConverter || kind == PartKind.FissionConverter;

    /// <summary>The recipes a converter runs (none for any other part).</summary>
    public static IReadOnlyList<Conversion> For(PartKind converter) =>
        converter == PartKind.FusionConverter ? Fusion : converter == PartKind.FissionConverter ? Fission : none;

    /// <summary>A converter's recipe by its saved id, or null when it has none of that id.</summary>
    public static Conversion Find(PartKind converter, string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (Conversion c in For(converter)) if (c.Id == id) return c;
        return null;
    }

    /// <summary>The speed of a recipe by its main result: full up to Iron, half above it, a quarter for Platinum, Gold and Uranium.</summary>
    public static float SpeedOf(Matter main)
    {
        if (main == Matter.Platinum || main == Matter.Gold || main == Matter.Uranium) return PreciousSpeed;
        return AtomicWeight(main) > AtomicWeight(Matter.Iron) ? HeavySpeed : 1f;
    }

    /// <summary>An element's atomic weight. 0 for anything that isn't an element a converter deals in.</summary>
    public static float AtomicWeight(Matter m)
    {
        switch (m)
        {
            case Matter.Hydrogen: return 1.008f;
            case Matter.Helium: return 4.003f;
            case Matter.Lithium: return 6.94f;
            case Matter.Beryllium: return 9.012f;
            case Matter.Boron: return 10.81f;
            case Matter.Carbon: return 12.011f;
            case Matter.Nitrogen: return 14.007f;
            case Matter.Oxygen: return 15.999f;
            case Matter.Fluorine: return 18.998f;
            case Matter.Neon: return 20.18f;
            case Matter.Magnesium: return 24.305f;
            case Matter.Aluminum: return 26.982f;
            case Matter.Silicon: return 28.085f;
            case Matter.Phosphorus: return 30.974f;
            case Matter.Sulfur: return 32.06f;
            case Matter.Chlorine: return 35.45f;
            case Matter.Argon: return 39.95f;
            case Matter.Potassium: return 39.098f;
            case Matter.Calcium: return 40.078f;
            case Matter.Titanium: return 47.867f;
            case Matter.Chromium: return 51.996f;
            case Matter.Manganese: return 54.938f;
            case Matter.Iron: return 55.845f;
            case Matter.Nickel: return 58.693f;
            case Matter.Copper: return 63.546f;
            case Matter.Zinc: return 65.38f;
            case Matter.Neodymium: return 144.24f;
            case Matter.Tungsten: return 183.84f;
            case Matter.Platinum: return 195.08f;
            case Matter.Gold: return 196.97f;
            case Matter.Lead: return 207.2f;
            case Matter.Uranium: return 238.03f;
            default: return 0f;
        }
    }

    /// <summary>One side's elements in words, without shares: "Carbon and Helium".</summary>
    public static string Names(IReadOnlyList<RecipePart> side)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < side.Count; i++)
            sb.Append(i == 0 ? "" : i == side.Count - 1 ? " and " : ", ").Append(MatterInfo.DisplayName(side[i].Matter));
        return sb.ToString();
    }
}
