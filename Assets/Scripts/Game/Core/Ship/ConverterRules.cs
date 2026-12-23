using System;

/// <summary>What a Fusion or Fission converter is set to: its recipe, its power and its stock limits. Saved with its part (PartState.Converter). Plain C#.</summary>
public sealed class ConverterSetup
{
    public const float DefaultStopAt = 100f, DefaultKeep = 10f;

    /// <summary>The recipe's Conversion.Id; null: none picked, so it does nothing (a converter never picks one itself).</summary>
    public string Recipe;
    /// <summary>The most power it takes, 0 to 1 of its full power. 0: only power nothing else on the network wants (the default).</summary>
    public float Power;
    /// <summary>It stops when the hold has this much of the recipe's main result.</summary>
    public float StopAt = DefaultStopAt;
    /// <summary>It always leaves this much of every input in the hold.</summary>
    public float Keep = DefaultKeep;

    /// <summary>It runs on spare power only.</summary>
    public bool OnSpare => !(Power > 0f);
}

/// <summary>What a converter is doing now.</summary>
public enum ConverterStatus
{
    /// <summary>No recipe is picked.</summary>
    NoRecipe,
    Off,
    TooHot,
    Working,
    /// <summary>It works, on less power than it is set to.</summary>
    ShortOfPower,
    /// <summary>It is set to a power and gets none.</summary>
    NoPower,
    /// <summary>It is set to spare power and there is none now.</summary>
    NoSpare,
    /// <summary>The hold has none of an input to take, over what it must keep (ConverterRun.Short).</summary>
    NoInputs,
    /// <summary>The hold has as much of the main result as it was told to make.</summary>
    StockReached,
    /// <summary>The hold is over its capacity.</summary>
    HoldFull,
}

/// <summary>One converter at work: what it owes the hold and what it did in the last step. Not saved (at most a second's work is lost).</summary>
public sealed class ConverterRun
{
    public ConverterStatus Status;
    /// <summary>The input there is too little of, when Status is NoInputs.</summary>
    public Matter Short;
    /// <summary>Mass a second it converted in the last step, and the power it drew for it in kW.</summary>
    public float Rate, PowerKW;
    /// <summary>Mass whose power is paid but that is still to be moved in the hold: it goes in batches, so a trickle isn't lost in rounding.</summary>
    public float Owed;
    internal Conversion Recipe;
    internal float Room, Wanted;
}

/// <summary>
/// How the converters work: element in, element out, for a lot of electricity. At full power (1 GW at tier 1) one converts 5 Mass a second, and its
/// speed follows the power it gets, so any ship can run one slowly: 10 MW is 1% of it, 3 Mass a minute. Heavy results are slower (Conversions.SpeedOf), so
/// they take more energy a Mass. It stops at a stock of the main result and leaves a stock of every input. Mass in equals Mass out. Plain C#, tested in
/// EditMode; ShipConverters runs it on a ship: Want, then the power, then Work, each physics step.
/// </summary>
public static class ConverterRules
{
    /// <summary>A tier 1 converter's electricity at full power, in kW (1 GW).</summary>
    public const float FullPowerKW = 1000000f;
    /// <summary>What a tier 1 converter converts at full power, in Mass a second.</summary>
    public const float FullRate = 5f;
    /// <summary>A tier 1 converter's heat at full power, in kW: about what one tier 1 Cryonite coolant pump carries off.</summary>
    public const float FullHeatKW = 2000f;
    /// <summary>The least Mass moved in the hold at once, and the least room or input worth starting on.</summary>
    public const float Batch = 0.1f;
    /// <summary>A bigger batch holds this many seconds of work.</summary>
    public const float BatchSeconds = 0.5f;

    /// <summary>The power settings a panel steps through, as shares of full power; 0 is spare power only.</summary>
    public static readonly float[] PowerSteps =
    {
        0f, 0.0001f, 0.0002f, 0.0005f, 0.001f, 0.002f, 0.005f, 0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f,
    };

    /// <summary>The stock limits a panel steps through, in Mass.</summary>
    public static readonly float[] StockSteps =
    {
        0f, 10f, 25f, 50f, 100f, 250f, 500f, 1000f, 2500f, 5000f, 10000f, 25000f, 50000f, 100000f, 250000f, 500000f, 1000000f,
    };

    /// <summary>What a converter of this tier converts at full power, in Mass a second (a full-speed recipe).</summary>
    public static float RateAt(PartKind kind, int tier) => FullRate * PartDef.Of(kind).OutputScaleAt(tier);

    /// <summary>Its electricity at full power, in kW.</summary>
    public static float PowerAt(PartKind kind, int tier) => FullPowerKW * PartDef.Of(kind).UseScaleAt(tier);

    /// <summary>The step of a list nearest to a value.</summary>
    public static int Nearest(float[] steps, float value)
    {
        int best = 0;
        for (int i = 1; i < steps.Length; i++) if (Math.Abs(steps[i] - value) < Math.Abs(steps[best] - value)) best = i;
        return best;
    }

    /// <summary>
    /// The Mass a recipe may convert before a stock limit stops it: up to the stock of its main result and down to what must stay of each input.
    /// 0 with the reason (and the input that is short) when there is nothing to do.
    /// </summary>
    public static float Room(Conversion recipe, ConverterSetup setup, IMatterStore hold, out ConverterStatus why, out Matter shortOf)
    {
        why = ConverterStatus.Working;
        shortOf = default;
        if (recipe == null || setup == null || hold == null) { why = ConverterStatus.NoRecipe; return 0f; }
        if (hold.Used > hold.Capacity + ProducerRules.Epsilon) { why = ConverterStatus.HoldFull; return 0f; }
        float room = (setup.StopAt - hold.Amount(recipe.Main)) / recipe.Outputs[0].Share;
        if (room < Batch) { why = ConverterStatus.StockReached; return 0f; }
        foreach (RecipePart p in recipe.Inputs)
        {
            float can = (hold.Amount(p.Matter) - setup.Keep) / p.Share;
            if (can < Batch) { why = ConverterStatus.NoInputs; shortOf = p.Matter; return 0f; }
            room = Math.Min(room, can);
        }
        return room;
    }

    /// <summary>
    /// Starts a step: the power it can use now, in kW (0: nothing to do, and the run's Status says why). fullRate and fullKW are the converter's own
    /// (RateAt, PowerAt). Then ask the network for that much and pass what it gave to Work.
    /// </summary>
    public static float Want(ConverterRun run, Conversion recipe, ConverterSetup setup, IMatterStore hold, float fullRate, float fullKW, float dt)
    {
        run.Rate = run.PowerKW = run.Wanted = 0f;
        if (run.Recipe != recipe) { run.Recipe = recipe; run.Owed = 0f; }
        run.Room = Room(recipe, setup, hold, out run.Status, out run.Short);
        float full = recipe != null ? fullRate * recipe.Speed * dt : 0f;
        if (!(run.Room > 0f) || !(full > 0f)) return 0f;
        float share = Math.Min(1f, Math.Max(0f, run.Room - run.Owed) / full);
        run.Wanted = fullKW * Math.Min(share, setup.OnSpare ? 1f : setup.Power);
        return run.Wanted;
    }

    /// <summary>
    /// Ends a step that wanted power: converts as much as kW pays for, moving it in the hold in batches (from and to the bays nearest At). Returns
    /// how hard it ran, 0 to 1 of full power, for its heat.
    /// </summary>
    public static float Work(ConverterRun run, ConverterSetup setup, float kW, IMatterStore hold, Vec3 at, float fullRate, float fullKW, float dt)
    {
        Conversion recipe = run.Recipe;
        if (recipe == null || !(run.Room > 0f) || !(dt > 0f) || !(fullKW > 0f)) return 0f;
        kW = Math.Max(0f, Math.Min(kW, run.Wanted));
        if (run.Wanted > 0f && !(kW > 0f)) { run.Status = setup.OnSpare ? ConverterStatus.NoSpare : ConverterStatus.NoPower; return 0f; }
        run.Status = !setup.OnSpare && kW < run.Wanted * 0.99f ? ConverterStatus.ShortOfPower : ConverterStatus.Working;
        float share = kW / fullKW;
        run.PowerKW = kW;
        run.Rate = fullRate * recipe.Speed * share;
        run.Owed += run.Rate * dt;
        if (run.Owed >= Math.Max(Batch, run.Rate * BatchSeconds) || run.Owed >= run.Room * 0.999f)
        {
            Make(recipe, Math.Min(run.Owed, run.Room), hold, at);
            run.Owed = 0f;
        }
        return share;
    }

    /// <summary>
    /// Converts Amount of Mass in the hold: takes the inputs and puts the outputs in. What doesn't fit is put back as inputs, so no Mass is made or
    /// lost. Returns the Mass of the outputs.
    /// </summary>
    public static float Make(Conversion recipe, float amount, IMatterStore hold, Vec3 at)
    {
        if (recipe == null || hold == null || !(amount > 0f)) return 0f;
        foreach (RecipePart p in recipe.Inputs) amount = Math.Min(amount, hold.Amount(p.Matter) / p.Share);
        if (!(amount > 0f)) return 0f;
        float taken = 0f, put = 0f;
        foreach (RecipePart p in recipe.Inputs) taken += hold.Take(p.Matter, amount * p.Share, at);
        foreach (RecipePart p in recipe.Outputs) put += hold.Deposit(p.Matter, taken * p.Share, at);
        float back = taken - put;
        if (back > ProducerRules.Epsilon) foreach (RecipePart p in recipe.Inputs) hold.Deposit(p.Matter, back * p.Share, at);
        return put;
    }

    /// <summary>A power in words: "250 kW", "10 MW", "1.2 GW".</summary>
    public static string PowerText(float kW) =>
        kW >= 999999f ? PartFacts.Num(kW / 1000000f) + " GW" : kW >= 1000f ? PartFacts.Num(kW / 1000f) + " MW" : PartFacts.Num(kW) + " kW";

    /// <summary>A speed in words, by the second or, for a trickle, by the minute or the hour.</summary>
    public static string RateText(float perSecond) =>
        perSecond >= 0.1f ? PartFacts.Num(perSecond) + " Mass/s" : perSecond >= 0.1f / 60f ? PartFacts.Num(perSecond * 60f) + " Mass/min" : PartFacts.Num(perSecond * 3600f) + " Mass/h";
}
