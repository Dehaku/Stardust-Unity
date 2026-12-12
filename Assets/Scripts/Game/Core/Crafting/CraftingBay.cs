using System;
using System.Collections.Generic;

/// <summary>What a crafting machine is doing.</summary>
public enum MachineStatus
{
    /// <summary>Nothing for it to do (no recipe wants making, or it is switched off).</summary>
    Idle,
    Working,
    /// <summary>It has a job but the ship has no power to spare.</summary>
    NoPower,
    /// <summary>It has shut down for heat (and works again once it cools).</summary>
    TooHot,
    /// <summary>A recipe wants making but the cargo lacks what it needs.</summary>
    NoInputs,
    /// <summary>The cargo is over its capacity, so there is no room for what it would make.</summary>
    StorageFull,
}

/// <summary>
/// Where a recipe stands, for the crafting panel. Declared from least to most active, so the larger of two states is the busier one.
/// </summary>
public enum RecipeState
{
    /// <summary>Switched off (a recipe's own switch, or its machine's).</summary>
    Off,
    /// <summary>It is on, but the ship has no machine that runs it.</summary>
    NoMachine,
    /// <summary>It is wanted but the cargo lacks an input, so the machines skip it and work on something else.</summary>
    NoIngredients,
    /// <summary>The stock is at the max.</summary>
    AtMax,
    /// <summary>On, and waiting for the stock to fall to the min.</summary>
    Idle,
    /// <summary>It is wanted and has its inputs, but every machine is busy on something else.</summary>
    Waiting,
    /// <summary>A machine has it as its job but cannot work (no power, too hot, or the cargo is full).</summary>
    Stalled,
    /// <summary>A machine is working on it now.</summary>
    Crafting,
}

/// <summary>One Refinery, Electrolysis, Fabricator or Assembler part and what it is doing.</summary>
public sealed class CraftingMachine
{
    public ShipPart Part { get; }
    public CraftMachine Kind { get; }
    /// <summary>The recipe it is working on, or null when it has none.</summary>
    public Recipe Job { get; internal set; }
    public MachineStatus Status { get; internal set; }

    /// <summary>Mass it processes per second: see RateOf.</summary>
    public float Rate { get; }

    public CraftingMachine(ShipPart part, CraftMachine kind)
    {
        Part = part;
        Kind = kind;
        Rate = RateOf(kind, part.Footprint.Volume, part.Tier);
    }

    /// <summary>
    /// Mass a machine processes per second: 1 per block (IDEAS.md Crafting speed), except the Refinery, which runs at the Assembler's speed
    /// (a 1 block Assembler: 1 Mass a second) however big it is. With part tiers, a Refinery of a tier runs at the Assembler of that tier.
    /// </summary>
    public static float RateOf(CraftMachine kind, int blocks, int tier = 1) =>
        kind == CraftMachine.Refinery ? PartDef.Of(PartKind.Assembler).SizeAt(tier).Volume : blocks;
}

/// <summary>
/// The ship's crafting machines. Each Refinery, Electrolysis, Fabricator and Assembler works on one job at a time from the cargo, at 1 Mass a
/// second per block: a Fabricator or Assembler on a recipe the auto-production settings want made, a Refinery or Electrolysis (when switched
/// on) on whatever natural matter it can break down. While it works it draws PowerUser.Machines power and makes heat. It stops when it has
/// no power or is too hot. A recipe that lacks an input never holds a machine: the machine works on any other wanted recipe that can run, and
/// when its job runs out of inputs or reaches its max part way through a step, it carries on with the next one in that same step.
/// Plain C#: the MonoBehaviour ShipCrafting calls Step every physics step.
/// </summary>
public sealed class CraftingBay
{
    /// <summary>Less than this much of an input counts as none.</summary>
    const float Epsilon = 1e-4f;
    /// <summary>The most jobs one machine works through in one step (each pass uses up a recipe's inputs or room, so a few cover everything).</summary>
    const int MaxPasses = 6;

    readonly List<CraftingMachine> machines = new List<CraftingMachine>();
    readonly Dictionary<int, CraftingMachine> byPart = new Dictionary<int, CraftingMachine>();
    readonly Dictionary<Recipe, int> load = new Dictionary<Recipe, int>();
    readonly List<Recipe> feasible = new List<Recipe>();

    public IReadOnlyList<CraftingMachine> Machines => machines;

    /// <summary>Picks up the built machine parts of a design; a machine that is still there keeps its job.</summary>
    public void Sync(IEnumerable<ShipPart> parts)
    {
        var found = new List<CraftingMachine>();
        foreach (ShipPart p in parts)
        {
            if (!p.Built || !Recipes.TryMachine(p.Kind, out CraftMachine kind)) continue;
            if (!byPart.TryGetValue(p.Id, out CraftingMachine machine) || machine.Part != p) machine = new CraftingMachine(p, kind);
            found.Add(machine);
        }
        machines.Clear();
        byPart.Clear();
        foreach (CraftingMachine m in found) { machines.Add(m); byPart[m.Part.Id] = m; }
    }

    /// <summary>Says a machine is switched Off (PartState.On): it does nothing, draws nothing and makes no heat. Null: none is.</summary>
    public Func<ShipPart, bool> Off { get; set; }

    /// <summary>Runs every machine for a step of dt seconds. Power and heat may be null (everything runs, nothing heats).</summary>
    public void Step(float dt, CraftingSettings settings, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        settings.Refresh(storage);
        load.Clear();
        foreach (CraftingMachine m in machines)
        {
            m.Job = null;
            if (Off != null && Off(m.Part)) { m.Status = MachineStatus.Idle; continue; }
            if (heat != null && heat.IsShutdown(m.Part)) { m.Status = MachineStatus.TooHot; continue; }
            Run(m, dt, settings, storage, power, heat);
        }
    }

    void Run(CraftingMachine m, float dt, CraftingSettings settings, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        m.Status = MachineStatus.Idle;
        if (!settings.MachineOn(m.Kind)) return;
        Recipe job = Choose(m, settings, storage);
        if (job == null) return;
        m.Job = job;
        CountLoad(job);
        float budget = m.Rate * dt;
        if (AmountFor(m, job, budget, settings, storage) <= Epsilon) { m.Status = MachineStatus.NoInputs; return; }
        if (storage.Used > storage.Capacity + Epsilon) { m.Status = MachineStatus.StorageFull; return; }
        if (power != null && !(power is IPowerRequester req ? req.Draw(PowerUser.Machines, m.Part.Id, m.Part.PowerUse) : power.Draw(PowerUser.Machines, m.Part.PowerUse))) { m.Status = MachineStatus.NoPower; return; }

        // Work through the wanted recipes in turn: a job that runs out of inputs or reaches its max lets go of the machine at once.
        float done = 0f;
        for (int pass = 0; pass < MaxPasses && job != null; pass++)
        {
            float amount = AmountFor(m, job, budget - done, settings, storage);
            if (amount <= Epsilon) break;
            done += Process(job, amount, storage, m.Part.Center);
            if (budget - done <= Epsilon) break;
            job = Choose(m, settings, storage);
            if (job != null) CountLoad(job);
        }
        m.Status = MachineStatus.Working;
        heat?.Produce(m.Part, PartHeat.WorkKW(m.Part) * Math.Min(1f, done / budget));
    }

    void CountLoad(Recipe job) => load[job] = (load.TryGetValue(job, out int n) ? n : 0) + 1;

    /// <summary>Makes or breaks down Amount of the recipe's Mass, and returns how much it took from the cargo.</summary>
    static float Process(Recipe job, float amount, IMatterStore storage, Vec3 at)
    {
        float taken = 0f;
        if (job.Breaks)
        {
            taken = storage.Take(job.Subject, amount, at);
            foreach (RecipePart p in job.Parts) storage.Deposit(p.Matter, taken * p.Share, at);
        }
        else
        {
            foreach (RecipePart p in job.Parts) taken += storage.Take(p.Matter, amount * p.Share, at);
            storage.Deposit(job.Subject, taken, at);
        }
        return taken;
    }

    /// <summary>
    /// What the machine works on: of the recipes it can run that are wanted and have their inputs, the one the fewest machines work on so far
    /// this step (a lone machine takes them in table order). A wanted recipe that lacks an input is never chosen over one that can run; only
    /// with nothing that can run is the job the first wanted recipe that lacks inputs, so the machine can say so. Null when nothing is wanted.
    /// </summary>
    Recipe Choose(CraftingMachine m, CraftingSettings settings, IMatterStore storage)
    {
        feasible.Clear();
        Recipe lacking = null;
        IReadOnlyList<Recipe> recipes = Recipes.ForMachine(m.Kind);
        for (int i = 0; i < recipes.Count; i++)
        {
            Recipe r = recipes[i];
            if (r.Breaks)
            {
                if (storage.Amount(r.Subject) > Epsilon) feasible.Add(r);
                continue;
            }
            if (!settings.IsMaking(r.Subject) || settings.Max(r.Subject) - storage.Amount(r.Subject) <= Epsilon) continue;
            if (HasInputs(r, storage)) feasible.Add(r);
            else if (lacking == null) lacking = r;
        }
        if (feasible.Count == 0) return lacking;
        Recipe best = feasible[0];
        int bestLoad = load.TryGetValue(best, out int first) ? first : 0;
        for (int i = 1; i < feasible.Count; i++)
        {
            int n = load.TryGetValue(feasible[i], out int other) ? other : 0;
            if (n < bestLoad) { best = feasible[i]; bestLoad = n; }
        }
        return best;
    }

    /// <summary>Whether the cargo has something of every input of a making recipe, or of the matter a breaking recipe takes down.</summary>
    public static bool HasInputs(Recipe r, IMatterStore storage)
    {
        if (r.Breaks) return storage.Amount(r.Subject) > Epsilon;
        foreach (RecipePart p in r.Parts) if (storage.Amount(p.Matter) <= Epsilon) return false;
        return true;
    }

    /// <summary>The Mass the machine can process of a job out of Budget: no more than the inputs allow, and for a making recipe no more than is left to the max.</summary>
    static float AmountFor(CraftingMachine m, Recipe job, float budget, CraftingSettings settings, IMatterStore storage)
    {
        float amount = budget;
        if (job.Breaks) return Math.Min(amount, storage.Amount(job.Subject));
        foreach (RecipePart p in job.Parts) amount = Math.Min(amount, storage.Amount(p.Matter) / p.Share);
        return Math.Min(amount, settings.Max(job.Subject) - storage.Amount(job.Subject));
    }

    /// <summary>Where a recipe stands now, from the machines' last step: for a making recipe its own switch and stock targets, for a breaking recipe its machine's switch.</summary>
    public RecipeState StateOf(Recipe r, CraftingSettings settings, IMatterStore storage)
    {
        if (r.Breaks ? !settings.MachineOn(r.Machine) : !settings.IsOn(r.Subject)) return RecipeState.Off;
        bool any = false;
        foreach (CraftingMachine m in machines)
        {
            if (m.Kind != r.Machine) continue;
            any = true;
            if (m.Job != r) continue;
            if (m.Status == MachineStatus.Working) return RecipeState.Crafting;
            return m.Status == MachineStatus.NoInputs ? RecipeState.NoIngredients : RecipeState.Stalled;
        }
        if (!any) return RecipeState.NoMachine;
        if (!r.Breaks)
        {
            if (settings.Max(r.Subject) - storage.Amount(r.Subject) <= Epsilon) return RecipeState.AtMax;
            if (!settings.IsMaking(r.Subject)) return RecipeState.Idle;
        }
        return HasInputs(r, storage) ? RecipeState.Waiting : RecipeState.NoIngredients;
    }

    /// <summary>
    /// Where a Refinery or Electrolysis stands: the busiest state among the things it breaks down (Crafting if it is working on any, and
    /// NoIngredients when the cargo holds none of them).
    /// </summary>
    public RecipeState StateOfBreaking(CraftMachine machine, CraftingSettings settings, IMatterStore storage)
    {
        if (!settings.MachineOn(machine)) return RecipeState.Off;
        RecipeState best = RecipeState.Off;
        foreach (Recipe r in Recipes.ForMachine(machine))
        {
            RecipeState state = StateOf(r, settings, storage);
            if (state == RecipeState.NoMachine) return state;
            if (state > best) best = state;
        }
        return best;
    }
}
