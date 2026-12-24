using System;
using System.Collections.Generic;

/// <summary>The four machines that process matter on the ship (PARTS.md).</summary>
public enum CraftMachine
{
    /// <summary>Breaks Regolith and Basalt into elements.</summary>
    Refinery,
    /// <summary>Splits Water ice and Ammonia into elements.</summary>
    Electrolysis,
    /// <summary>Makes step 1 materials, from elements only.</summary>
    Fabricator,
    /// <summary>Makes step 2 materials and Builder drones (step 3).</summary>
    Assembler,
    /// <summary>Makes parts (PartRecipes), not matter: it has no matter recipes.</summary>
    Factory,
}

/// <summary>One input or output of a recipe: a kind of matter and its share of the recipe's Mass (0 to 1; a recipe's shares add up to 1).</summary>
public readonly struct RecipePart
{
    public readonly Matter Matter;
    public readonly float Share;
    public RecipePart(Matter matter, float share) { Matter = matter; Share = share; }
}

/// <summary>
/// One recipe, from MATERIALS.md. A Fabricator or Assembler recipe makes a material (Subject) from its Parts, which are the inputs. A Refinery
/// or Electrolysis recipe breaks a natural material (Subject) down into its Parts, which are the outputs. Parts are shares of the Mass, and
/// they add up to 1, so the Mass that goes in always equals the Mass that comes out.
/// </summary>
public sealed class Recipe
{
    public CraftMachine Machine { get; }
    /// <summary>What a Fabricator or Assembler recipe makes, or what a Refinery or Electrolysis recipe breaks down.</summary>
    public Matter Subject { get; }
    /// <summary>The inputs (a making recipe) or the outputs (a breaking recipe), each a share of the Mass.</summary>
    public IReadOnlyList<RecipePart> Parts { get; }

    /// <summary>The recipe breaks a natural material down (Refinery, Electrolysis) instead of making a material.</summary>
    public bool Breaks => Machine == CraftMachine.Refinery || Machine == CraftMachine.Electrolysis;

    public Recipe(CraftMachine machine, Matter subject, params RecipePart[] parts)
    {
        Machine = machine;
        Subject = subject;
        Parts = parts;
    }

    /// <summary>A recipe whose inputs are equal shares.</summary>
    internal static Recipe Equal(CraftMachine machine, Matter subject, params Matter[] inputs)
    {
        var parts = new RecipePart[inputs.Length];
        for (int i = 0; i < inputs.Length; i++) parts[i] = new RecipePart(inputs[i], 1f / inputs.Length);
        return new Recipe(machine, subject, parts);
    }

    /// <summary>Total of the shares: 1 for every recipe in the table.</summary>
    public float TotalShare { get { float t = 0f; foreach (RecipePart p in Parts) t += p.Share; return t; } }

    public override string ToString() => (Breaks ? "Break " : "Make ") + MatterInfo.DisplayName(Subject);
}

/// <summary>The matter recipe table (MATERIALS.md). Matter recipes need no blueprint; parts do (PartRecipes, Blueprints).</summary>
public static class Recipes
{
    static RecipePart P(Matter matter, float share) => new RecipePart(matter, share);

    /// <summary>Every recipe a Fabricator or Assembler can run, step 1 first. A material has exactly one.</summary>
    public static readonly IReadOnlyList<Recipe> Making = new[]
    {
        // Fabricator: step 1, made from elements only. Water ice and Ammonia use their breakdown shares.
        new Recipe(CraftMachine.Fabricator, Matter.Propellant, P(Matter.Hydrogen, 0.5f), P(Matter.Oxygen, 0.5f)),
        new Recipe(CraftMachine.Fabricator, Matter.Steel, P(Matter.Iron, 0.98f), P(Matter.Carbon, 0.02f)),
        new Recipe(CraftMachine.Fabricator, Matter.TitaniumAlloy, P(Matter.Titanium, 0.9f), P(Matter.Aluminum, 0.1f)),
        Recipe.Equal(CraftMachine.Fabricator, Matter.CopperWire, Matter.Copper),
        Recipe.Equal(CraftMachine.Fabricator, Matter.Polymer, Matter.Carbon, Matter.Hydrogen),
        Recipe.Equal(CraftMachine.Fabricator, Matter.CeramicTile, Matter.Silicon, Matter.Oxygen, Matter.Aluminum),
        Recipe.Equal(CraftMachine.Fabricator, Matter.Glass, Matter.Silicon, Matter.Oxygen, Matter.Calcium),
        Recipe.Equal(CraftMachine.Fabricator, Matter.Graphite, Matter.Carbon),
        Recipe.Equal(CraftMachine.Fabricator, Matter.ExplosiveCharge, Matter.Nitrogen, Matter.Carbon, Matter.Oxygen),
        Recipe.Equal(CraftMachine.Fabricator, Matter.Aerogel, Matter.Silicon, Matter.Oxygen),
        new Recipe(CraftMachine.Fabricator, Matter.WaterIce, P(Matter.Oxygen, 0.89f), P(Matter.Hydrogen, 0.11f)),
        new Recipe(CraftMachine.Fabricator, Matter.Ammonia, P(Matter.Nitrogen, 0.82f), P(Matter.Hydrogen, 0.18f)),
        // The rare materials (MATERIALS.md): cheap to make, worth ten times as much (Economy.RarePremium).
        Recipe.Equal(CraftMachine.Fabricator, Matter.Moovium, Matter.Calcium, Matter.Phosphorus, Matter.Potassium),
        Recipe.Equal(CraftMachine.Fabricator, Matter.Helium3, Matter.Helium), // rare: Fusion generator fuel
        Recipe.Equal(CraftMachine.Fabricator, Matter.Cryonite, Matter.Helium, Matter.Nitrogen, Matter.Argon), // rare: coolant
        Recipe.Equal(CraftMachine.Fabricator, Matter.Neutronium, Matter.Uranium, Matter.Tungsten), // rare: reactor fuel

        // Assembler: step 2 (made from step 1 materials), then the step 3 Builder drone. Kinetic ammo takes the first of
        // MATERIALS.md's alternatives, Tungsten.
        Recipe.Equal(CraftMachine.Assembler, Matter.CarbonFiber, Matter.Carbon, Matter.Polymer),
        Recipe.Equal(CraftMachine.Assembler, Matter.Gravitite, Matter.Neodymium, Matter.Tungsten, Matter.Moovium), // rare: takes Moovium, a made material
        Recipe.Equal(CraftMachine.Assembler, Matter.Voidglass, Matter.Glass, Matter.Boron), // rare: shields
        Recipe.Equal(CraftMachine.Assembler, Matter.RadiatorPanel, Matter.Aluminum, Matter.Graphite),
        Recipe.Equal(CraftMachine.Assembler, Matter.ArmorPlating, Matter.Steel, Matter.CeramicTile),
        Recipe.Equal(CraftMachine.Assembler, Matter.Bearing, Matter.Steel, Matter.Graphite),
        Recipe.Equal(CraftMachine.Assembler, Matter.RegolithSlug, Matter.Regolith, Matter.Polymer),
        Recipe.Equal(CraftMachine.Assembler, Matter.KineticAmmo, Matter.Tungsten, Matter.Steel),
        Recipe.Equal(CraftMachine.Assembler, Matter.Actuator, Matter.CopperWire, Matter.Steel),
        Recipe.Equal(CraftMachine.Assembler, Matter.SuperconductorCoil, Matter.CopperWire, Matter.TitaniumAlloy, Matter.Helium),
        new Recipe(CraftMachine.Assembler, Matter.CircuitBoard, P(Matter.CopperWire, 0.6f), P(Matter.Silicon, 0.35f), P(Matter.Gold, 0.05f)),
        Recipe.Equal(CraftMachine.Assembler, Matter.BuilderDrone, Matter.CircuitBoard, Matter.Actuator, Matter.CarbonFiber),
    };

    /// <summary>Every breakdown the Refinery and Electrolysis run (MATERIALS.md, Natural material breakdown).</summary>
    public static readonly IReadOnlyList<Recipe> Breaking = new[]
    {
        new Recipe(CraftMachine.Refinery, Matter.Regolith, P(Matter.Oxygen, 0.40f), P(Matter.Silicon, 0.20f), P(Matter.Aluminum, 0.15f),
                   P(Matter.Iron, 0.10f), P(Matter.Calcium, 0.10f), P(Matter.Titanium, 0.05f)),
        new Recipe(CraftMachine.Refinery, Matter.Basalt, P(Matter.Oxygen, 0.45f), P(Matter.Silicon, 0.23f), P(Matter.Iron, 0.12f),
                   P(Matter.Aluminum, 0.08f), P(Matter.Calcium, 0.07f), P(Matter.Magnesium, 0.05f)),
        new Recipe(CraftMachine.Electrolysis, Matter.WaterIce, P(Matter.Oxygen, 0.89f), P(Matter.Hydrogen, 0.11f)),
        new Recipe(CraftMachine.Electrolysis, Matter.Ammonia, P(Matter.Nitrogen, 0.82f), P(Matter.Hydrogen, 0.18f)),
    };

    static readonly Recipe[] makingByMatter = IndexMaking();

    static Recipe[] IndexMaking()
    {
        var index = new Recipe[MatterInfo.Count];
        foreach (Recipe r in Making) index[(int)r.Subject] = r;
        return index;
    }

    /// <summary>The recipe that makes this matter, or null if no machine makes it (ores, elements).</summary>
    public static Recipe For(Matter matter) => (uint)matter < (uint)makingByMatter.Length ? makingByMatter[(int)matter] : null;

    static readonly Recipe[][] byMachine = IndexMachines();

    static Recipe[][] IndexMachines()
    {
        var index = new Recipe[Enum.GetValues(typeof(CraftMachine)).Length][];
        for (int i = 0; i < index.Length; i++)
        {
            var list = new List<Recipe>();
            foreach (Recipe r in Making) if ((int)r.Machine == i) list.Add(r);
            foreach (Recipe r in Breaking) if ((int)r.Machine == i) list.Add(r);
            index[i] = list.ToArray();
        }
        return index;
    }

    /// <summary>The recipes a kind of machine runs.</summary>
    public static IReadOnlyList<Recipe> ForMachine(CraftMachine machine) => byMachine[(int)machine];

    /// <summary>Which machine a part kind is, if it is one.</summary>
    public static bool TryMachine(PartKind kind, out CraftMachine machine)
    {
        switch (kind)
        {
            case PartKind.Refinery: machine = CraftMachine.Refinery; return true;
            case PartKind.Electrolysis: machine = CraftMachine.Electrolysis; return true;
            case PartKind.Fabricator: machine = CraftMachine.Fabricator; return true;
            case PartKind.Assembler: machine = CraftMachine.Assembler; return true;
            case PartKind.Factory: machine = CraftMachine.Factory; return true;
            default: machine = default; return false;
        }
    }
}
