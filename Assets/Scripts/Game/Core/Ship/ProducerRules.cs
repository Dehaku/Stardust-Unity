using System;

/// <summary>What a Specialized producer is doing now.</summary>
public enum ProducerStatus
{
    /// <summary>It can make material this step.</summary>
    Working,
    /// <summary>The hold lacks some of the material's recipe inputs.</summary>
    NoInputs,
    /// <summary>The hold is over its capacity, so nothing is made.</summary>
    StorageFull,
}

/// <summary>
/// How the Specialized producers work (PARTS.md): a built producer with power that isn't too hot takes its rare material's recipe inputs from
/// the hold and makes MassPerBlockPerSecond of the material per block, so supply is the limit. The inputs are the matter recipe's (Recipes.For),
/// the Mass made equals the Mass taken. It needs PowerPerBlockKW per block while it makes anything and gives off Low heat (PartHeat). Plain C#,
/// tested in EditMode; ShipProducers runs it on a ship.
/// </summary>
public static class ProducerRules
{
    /// <summary>Mass of material a producer makes each second, per block.</summary>
    public const float MassPerBlockPerSecond = 0.1f;
    /// <summary>Electricity a producer draws while it works, per block, in kW.</summary>
    public const float PowerPerBlockKW = 1f;
    /// <summary>Less than this much counts as none.</summary>
    public const float Epsilon = 1e-4f;

    /// <summary>The Mass a producer of this many blocks makes each second at best.</summary>
    public static float RateFor(int blocks) => Math.Max(0, blocks) * MassPerBlockPerSecond;

    /// <summary>
    /// How much Mass of the material the hold's inputs allow in one step of a budget (the most the producer can make): the smallest of the
    /// budget and what the scarcest input covers. Status says why it is less than the budget, or NoInputs/StorageFull when it is none.
    /// </summary>
    public static float Possible(Matter material, float budget, IMatterStore hold, out ProducerStatus status)
    {
        status = ProducerStatus.NoInputs;
        Recipe recipe = Recipes.For(material);
        if (recipe == null || hold == null || !(budget > 0f)) return 0f;
        if (hold.Used > hold.Capacity + Epsilon) { status = ProducerStatus.StorageFull; return 0f; }
        float amount = budget;
        foreach (RecipePart p in recipe.Parts)
            if (p.Share > 0f) amount = Math.Min(amount, hold.Amount(p.Matter) / p.Share);
        if (amount <= Epsilon) return 0f;
        status = ProducerStatus.Working;
        return amount;
    }

    /// <summary>Takes the recipe's inputs for Amount of the material from the hold and puts the material in; returns how much was made.</summary>
    public static float Make(Matter material, float amount, IMatterStore hold, Vec3 at)
    {
        Recipe recipe = Recipes.For(material);
        if (recipe == null || hold == null || !(amount > 0f)) return 0f;
        float taken = 0f;
        var took = new float[recipe.Parts.Count];
        for (int i = 0; i < took.Length; i++) { took[i] = hold.Take(recipe.Parts[i].Matter, amount * recipe.Parts[i].Share, at); taken += took[i]; }
        float put = hold.Deposit(material, taken, at);
        if (put < taken - Epsilon) // no room for all of it (the bays are full in the wrong places): put the rest of the inputs back
        {
            float back = (taken - put) / taken;
            for (int i = 0; i < took.Length; i++) hold.Deposit(recipe.Parts[i].Matter, took[i] * back, at);
        }
        return put;
    }
}
