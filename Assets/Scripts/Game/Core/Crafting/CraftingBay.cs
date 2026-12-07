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

/// <summary>One Refinery, Electrolysis, Fabricator or Assembler part and what it is doing.</summary>
public sealed class CraftingMachine
{
    public ShipPart Part { get; }
    public CraftMachine Kind { get; }
    /// <summary>The recipe it is working on, or null when it has none.</summary>
    public Recipe Job { get; internal set; }
    public MachineStatus Status { get; internal set; }

    /// <summary>Mass it processes per second: 1 per block (IDEAS.md Crafting speed).</summary>
    public float Rate { get; }

    public CraftingMachine(ShipPart part, CraftMachine kind)
    {
        Part = part;
        Kind = kind;
        Rate = part.Footprint.Volume;
    }
}

/// <summary>
/// The ship's crafting machines. Each Refinery, Electrolysis, Fabricator and Assembler works on one job at a time from the cargo, at 1 Mass a
/// second per block: a Fabricator or Assembler on a recipe the auto-production settings want made, a Refinery or Electrolysis (when switched
/// on) on whatever natural matter it can break down. While it works it draws PowerUser.Machines power and makes heat. It stops when it has
/// no power, is too hot, or runs out of inputs. Plain C#: the MonoBehaviour ShipCrafting calls Step every physics step.
/// </summary>
public sealed class CraftingBay
{
    /// <summary>Less than this much of an input counts as none.</summary>
    const float Epsilon = 1e-4f;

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

    /// <summary>Runs every machine for a step of dt seconds. Power and heat may be null (everything runs, nothing heats).</summary>
    public void Step(float dt, CraftingSettings settings, ShipStorage storage, IPowerSource power, IShipHeat heat)
    {
        settings.Refresh(storage);
        load.Clear();
        foreach (CraftingMachine m in machines)
        {
            m.Job = null;
            if (heat != null && heat.IsShutdown(m.Part)) { m.Status = MachineStatus.TooHot; continue; }
            Run(m, dt, settings, storage, power, heat);
        }
    }

    void Run(CraftingMachine m, float dt, CraftingSettings settings, ShipStorage storage, IPowerSource power, IShipHeat heat)
    {
        m.Status = MachineStatus.Idle;
        if (!settings.MachineOn(m.Kind)) return;
        Recipe job = Choose(m, settings, storage);
        if (job == null) return;
        m.Job = job;
        load[job] = (load.TryGetValue(job, out int n) ? n : 0) + 1;

        float amount = AmountFor(m, job, dt, settings, storage);
        if (amount <= Epsilon) { m.Status = MachineStatus.NoInputs; return; }
        if (storage.Used > storage.Capacity + Epsilon) { m.Status = MachineStatus.StorageFull; return; }
        if (power != null && !power.Draw(PowerUser.Machines, PartDef.Of(m.Part.Kind).PowerUse)) { m.Status = MachineStatus.NoPower; return; }

        float taken = 0f;
        if (job.Breaks)
        {
            taken = storage.Take(job.Subject, amount);
            foreach (RecipePart p in job.Parts) storage.Add(p.Matter, taken * p.Share);
        }
        else
        {
            foreach (RecipePart p in job.Parts) taken += storage.Take(p.Matter, amount * p.Share);
            storage.Add(job.Subject, taken);
        }
        m.Status = MachineStatus.Working;
        heat?.Produce(m.Part, PartHeat.WorkKW(m.Part.Kind) * Math.Min(1f, taken / (m.Rate * dt)));
    }

    /// <summary>
    /// What the machine works on: of the recipes it can run that are wanted and have their inputs, the one the fewest machines work on so far
    /// this step (a lone machine takes them in table order). With nothing that can run, the job is the first wanted recipe that lacks
    /// inputs, so the machine can say so; null when nothing is wanted.
    /// </summary>
    Recipe Choose(CraftingMachine m, CraftingSettings settings, ShipStorage storage)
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

    static bool HasInputs(Recipe r, ShipStorage storage)
    {
        foreach (RecipePart p in r.Parts) if (storage.Amount(p.Matter) <= Epsilon) return false;
        return true;
    }

    /// <summary>The Mass the machine processes this step: its rate, no more than the inputs allow, and for a making recipe no more than is left to the max.</summary>
    static float AmountFor(CraftingMachine m, Recipe job, float dt, CraftingSettings settings, ShipStorage storage)
    {
        float amount = m.Rate * dt;
        if (job.Breaks) return Math.Min(amount, storage.Amount(job.Subject));
        foreach (RecipePart p in job.Parts) amount = Math.Min(amount, storage.Amount(p.Matter) / p.Share);
        return Math.Min(amount, settings.Max(job.Subject) - storage.Amount(job.Subject));
    }
}
