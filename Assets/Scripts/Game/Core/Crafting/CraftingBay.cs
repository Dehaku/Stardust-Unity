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
    /// <summary>It is set to Manual but has no recipe picked.</summary>
    NoRecipe,
    /// <summary>A Factory whose part needs a blueprint the player doesn't own.</summary>
    NoBlueprint,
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

/// <summary>One Refinery, Electrolysis, Fabricator, Assembler or Factory part and what it is doing.</summary>
public sealed class CraftingMachine
{
    public ShipPart Part { get; }
    public CraftMachine Kind { get; }
    /// <summary>The recipe it is working on, or null when it has none.</summary>
    public Recipe Job { get; internal set; }
    public MachineStatus Status { get; internal set; }

    /// <summary>Mass it processes per second: see RateOf.</summary>
    public float Rate { get; }
    /// <summary>It is set to Manual (its own recipe and limits) this step; otherwise it is Auto.</summary>
    public bool Manual { get; internal set; }
    /// <summary>The index of the order its job is for (the order itself or one of its ingredients), or -1 (a stock rule, or Manual).</summary>
    public int ForOrder { get; internal set; } = -1;
    /// <summary>A Factory's part job this step (HasPartJob), and how far along it is (0 to 1).</summary>
    public bool HasPartJob { get; internal set; }
    public PartType PartJob { get; internal set; }
    public float PartProgress { get; internal set; }
    /// <summary>Where a Factory keeps its progress when the bay has no PartStateOf (tests).</summary>
    internal readonly PartState LocalState = new PartState();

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
    readonly List<Recipe> feasible = new List<Recipe>();
    /// <summary>What this step wants made and who works on it: the bay's own, or one it shares with the ships docked to it (CraftingPlan.Step).</summary>
    CraftingWork work = new CraftingWork();
    /// <summary>How deep the orders' ingredients are followed (step 3 parts take step 2 materials, made from step 1, made from elements).</summary>
    const int MaxDepth = 4;

    public IReadOnlyList<CraftingMachine> Machines => machines;
    /// <summary>Goes up each time the machines are picked up again (Sync).</summary>
    public int Revision { get; private set; }

    /// <summary>Whether it has a machine of a kind.</summary>
    public bool Has(CraftMachine kind)
    {
        for (int i = 0; i < machines.Count; i++) if (machines[i].Kind == kind) return true;
        return false;
    }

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
        Revision++;
    }

    /// <summary>Says a machine is switched Off (PartState.On): it does nothing, draws nothing and makes no heat. Null: none is.</summary>
    public Func<ShipPart, bool> Off { get; set; }

    /// <summary>A machine's own setup (PartState.Machine), or null: Auto. Null: every machine is Auto.</summary>
    public Func<ShipPart, MachineSetup> SetupOf { get; set; }

    /// <summary>A Factory's saved state (its part in progress). Null: kept on the machine only.</summary>
    public Func<ShipPart, PartState> PartStateOf { get; set; }

    /// <summary>Whether a Factory may make a part (the player owns its blueprint). Null: every part.</summary>
    public Func<PartType, bool> CanBuild { get; set; }
    /// <summary>Told each part a Factory finishes (craft orders count them).</summary>
    public Action<PartType> PartMade { get; set; }

    /// <summary>What the orders still need made of a matter this step (its own order, or as an ingredient of one).</summary>
    public float DemandOf(Matter m) => work.Demand[(int)m];

    /// <summary>Runs every machine for a step of dt seconds. Power and heat may be null (everything runs, nothing heats).</summary>
    public void Step(float dt, ICraftingPlan settings, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        Begin(work, settings, storage);
        Run(work, dt, settings, settings, storage, power, heat);
    }

    /// <summary>Starts a step: which stock rules run, and what the orders need made. The bays that share the step then each Run with the same work.</summary>
    internal void Begin(CraftingWork shared, ICraftingPlan settings, IMatterStore storage)
    {
        work = shared;
        settings.Refresh(storage);
        work.Clear();
        WorkOutDemand(settings, storage);
    }

    /// <summary>
    /// Runs this bay's machines in a step that has begun. Settings has the orders and stock rules to work on; own is this ship's, whose switch its
    /// Refineries and Electrolysis follow.
    /// </summary>
    internal void Run(CraftingWork shared, float dt, ICraftingPlan settings, ICraftingPlan own, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        work = shared;
        foreach (CraftingMachine m in machines)
        {
            m.Job = null;
            m.ForOrder = -1;
            m.HasPartJob = false;
            m.PartProgress = 0f;
            MachineSetup setup = SetupOf?.Invoke(m.Part);
            m.Manual = setup != null && setup.Manual;
            if (Off != null && Off(m.Part)) { m.Status = MachineStatus.Idle; continue; }
            if (heat != null && heat.IsShutdown(m.Part)) { m.Status = MachineStatus.TooHot; continue; }
            if (m.Kind == CraftMachine.Factory) RunFactory(m, dt, settings, storage, power, heat);
            else Run(m, dt, settings, own, storage, power, heat);
        }
    }

    void Run(CraftingMachine m, float dt, ICraftingPlan settings, ICraftingPlan own, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        m.Status = MachineStatus.Idle;
        MachineSetup setup = m.Manual ? SetupOf(m.Part) : null;
        if (setup != null && !setup.HasRecipe) { m.Status = MachineStatus.NoRecipe; return; }
        if (setup == null && !own.MachineOn(m.Kind)) return;
        Recipe job = Choose(m, setup, settings, storage);
        if (job == null) return;
        m.Job = job;
        CountLoad(job);
        float budget = m.Rate * dt;
        if (AmountFor(job, budget, setup, settings, storage) <= Epsilon) { m.Status = MachineStatus.NoInputs; return; }
        if (storage.Used > storage.Capacity + Epsilon) { m.Status = MachineStatus.StorageFull; return; }
        if (power != null && !(power is IPowerRequester req ? req.Draw(PowerUser.Machines, m.Part.Id, m.Part.PowerUse) : power.Draw(PowerUser.Machines, m.Part.PowerUse))) { m.Status = MachineStatus.NoPower; return; }

        // Work through the wanted recipes in turn: a job that runs out of inputs or reaches its max lets go of the machine at once.
        float done = 0f;
        for (int pass = 0; pass < MaxPasses && job != null; pass++)
        {
            float amount = AmountFor(job, budget - done, setup, settings, storage);
            if (amount <= Epsilon) break;
            float made = Process(job, amount, storage, m.Part.Center);
            done += made;
            if (!job.Breaks)
            {
                work.Demand[(int)job.Subject] = Math.Max(0f, work.Demand[(int)job.Subject] - made);
                settings.Credit(job.Subject, made);
            }
            if (budget - done <= Epsilon) break;
            job = Choose(m, setup, settings, storage);
            if (job != null) CountLoad(job);
        }
        m.Status = MachineStatus.Working;
        heat?.Produce(m.Part, PartHeat.WorkKW(m.Part) * Math.Min(1f, done / budget));
    }

    void CountLoad(Recipe job) => work.Load[job] = (work.Load.TryGetValue(job, out int n) ? n : 0) + 1;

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
    /// What the orders need made this step. Each order, top first, wants what is left of it; for each of its ingredients it counts on the
    /// stock no earlier order counts on, and wants made what that stock lacks (followed down to MaxDepth). Breaking recipes are left out:
    /// the Refinery and Electrolysis are not driven by orders.
    /// </summary>
    void WorkOutDemand(ICraftingPlan settings, IMatterStore storage)
    {
        float[] claimed = work.Claimed;
        IReadOnlyList<CraftOrder> orders = settings.Orders;
        for (int i = 0; i < orders.Count; i++)
        {
            CraftOrder o = orders[i];
            if (!o.IsPart) { Want(o.Subject, o.Left, i, 0, storage); continue; }
            // A part order wants its materials: what the cargo lacks of them (after earlier orders' claims) is wanted made.
            IReadOnlyList<RecipePart> recipe = PartRecipes.For(o.Part.Kind);
            if (recipe == null) continue;
            float mass = (float)Math.Ceiling(o.Left - 1e-3f) * o.Part.Mass;
            foreach (RecipePart p in recipe)
            {
                float need = mass * p.Share;
                float free = Math.Max(0f, storage.Amount(p.Matter) - claimed[(int)p.Matter]);
                float use = Math.Min(need, free);
                claimed[(int)p.Matter] += use;
                if (need - use > Epsilon && Recipes.For(p.Matter) != null) Want(p.Matter, need - use, i, 1, storage);
            }
        }
    }

    // ------------------------------------------------------------------ Factories

    /// <summary>
    /// A Factory works on one part at a time: Rate Mass of work a second until the work reaches the part's Mass, and only while the cargo holds
    /// every material for the whole part. Then it takes the materials and puts the part in the cargo (if there is room for it; otherwise it
    /// waits, done, with the materials left where they are). Manual: its own part, kept between its min and max count. Auto: the part orders
    /// top first, then the part stock rules; it keeps the part it has started while that is still wanted. It needs the part's blueprint.
    /// </summary>
    void RunFactory(CraftingMachine m, float dt, ICraftingPlan settings, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        m.Status = MachineStatus.Idle;
        PartState state = PartStateOf?.Invoke(m.Part) ?? m.LocalState;
        var parts = storage as IPartStore;
        MachineSetup setup = m.Manual ? SetupOf(m.Part) : null;
        if (setup != null && !setup.TryPart(out _)) { m.Status = MachineStatus.NoRecipe; state.JobSlot = -1; state.JobDone = 0f; return; }
        if (parts == null || !ChoosePart(m, setup, settings, storage, parts, state, out PartType part, out int order))
        {
            state.JobSlot = -1; state.JobDone = 0f;
            return;
        }
        if (state.JobSlot != part.Slot) { state.JobSlot = part.Slot; state.JobDone = 0f; }
        work.PartLoad[part.Slot]++;
        m.HasPartJob = true;
        m.PartJob = part;
        m.ForOrder = order;
        float mass = part.Mass;
        m.PartProgress = mass > 0f ? Math.Min(1f, state.JobDone / mass) : 1f;
        if (CanBuild != null && !CanBuild(part)) { m.Status = MachineStatus.NoBlueprint; return; }
        if (PartRecipes.MakeableFrom(part, storage) < 1) { m.Status = MachineStatus.NoInputs; return; }
        if (power != null && !(power is IPowerRequester req ? req.Draw(PowerUser.Machines, m.Part.Id, m.Part.PowerUse) : power.Draw(PowerUser.Machines, m.Part.PowerUse))) { m.Status = MachineStatus.NoPower; return; }

        float before = state.JobDone;
        state.JobDone = Math.Min(mass, state.JobDone + m.Rate * dt);
        m.Status = MachineStatus.Working;
        heat?.Produce(m.Part, PartHeat.WorkKW(m.Part) * (m.Rate * dt > 0f ? Math.Min(1f, (state.JobDone - before) / (m.Rate * dt)) : 0f));
        m.PartProgress = mass > 0f ? state.JobDone / mass : 1f;
        if (state.JobDone < mass - Epsilon) return;

        // Done: the materials become the part.
        Vec3 at = m.Part.Center;
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(part.Kind);
        var taken = new float[recipe.Count];
        for (int i = 0; i < recipe.Count; i++) taken[i] = storage.Take(recipe[i].Matter, mass * recipe[i].Share, at);
        if (!parts.DepositPart(part, 1, at))
        {
            for (int i = 0; i < recipe.Count; i++) storage.Deposit(recipe[i].Matter, taken[i], at);
            m.Status = MachineStatus.StorageFull;
            return;
        }
        state.JobSlot = -1;
        state.JobDone = 0f;
        m.PartProgress = 1f;
        settings.CreditPart(part, 1);
        PartMade?.Invoke(part);
    }

    /// <summary>The part the Factory works on, and the order it is for (-1: a stock rule or Manual). False when nothing is wanted.</summary>
    bool ChoosePart(CraftingMachine m, MachineSetup setup, ICraftingPlan settings, IMatterStore storage, IPartStore parts, PartState state, out PartType part, out int order)
    {
        order = -1;
        if (setup != null)
        {
            setup.TryPart(out part);
            int held = parts.PartCount(part);
            if (held <= setup.Min) setup.Making = true;
            else if (held >= setup.Max) setup.Making = false;
            return setup.Making && setup.Max - held > Epsilon;
        }

        // Keep a part already under way (some work done) while it is still wanted and can go on, so no work is lost. One that can't go on (its
        // materials ran out) gives way to the first order or rule that can, so a blocked order never holds up the ones below it.
        bool started = PartType.TryFromSlot(state.JobSlot, out PartType current) && PartWanted(current, settings, parts, out order) > 0;
        if (started && state.JobDone > Epsilon && Ready(current, storage)) { part = current; return true; }
        int currentOrder = order;
        order = -1;

        // The orders top first, then the stock rules. A part that can't be made now (no blueprint, no materials) is only taken when nothing can:
        // then the one under way (its work kept), else the most urgent.
        PartType fallback = default; int fallbackOrder = -1; bool hasFallback = false;
        IReadOnlyList<CraftOrder> orders = settings.Orders;
        for (int i = 0; i < orders.Count; i++)
        {
            CraftOrder o = orders[i];
            if (!o.IsPart || PartWanted(o.Part, settings, parts, out int first) <= 0 || first != i) continue;
            if (Ready(o.Part, storage)) { part = o.Part; order = i; return true; }
            if (!hasFallback) { fallback = o.Part; fallbackOrder = i; hasFallback = true; }
        }
        foreach (PartType p in settings.PartRuleParts)
        {
            if (!settings.IsMaking(p) || PartWanted(p, settings, parts, out _) <= 0) continue;
            if (Ready(p, storage)) { part = p; return true; }
            if (!hasFallback) { fallback = p; fallbackOrder = -1; hasFallback = true; }
        }
        if (started && state.JobDone > Epsilon) { part = current; order = currentOrder; return true; }
        part = fallback; order = fallbackOrder;
        return hasFallback;
    }

    bool Ready(PartType p, IMatterStore storage) => (CanBuild == null || CanBuild(p)) && PartRecipes.MakeableFrom(p, storage) >= 1;

    /// <summary>How many more of a part are wanted than Factories are already making this step: the orders' parts left, or the stock rule's room to its max.</summary>
    int PartWanted(PartType p, ICraftingPlan settings, IPartStore parts, out int firstOrder)
    {
        firstOrder = -1;
        int ordered = 0;
        IReadOnlyList<CraftOrder> orders = settings.Orders;
        for (int i = 0; i < orders.Count; i++)
            if (orders[i].IsPart && orders[i].Part == p) { ordered += (int)Math.Ceiling(orders[i].Left - 1e-3f); if (firstOrder < 0) firstOrder = i; }
        return Math.Max(ordered, settings.Room(p, parts.PartCount(p))) - work.PartLoad[p.Slot];
    }

    void Want(Matter m, float amount, int order, int depth, IMatterStore storage)
    {
        if (amount <= Epsilon) return;
        float[] claimed = work.Claimed;
        work.Demand[(int)m] += amount;
        if (order < work.DemandOrder[(int)m]) work.DemandOrder[(int)m] = order;
        Recipe r = Recipes.For(m);
        if (r == null || depth >= MaxDepth) return;
        foreach (RecipePart p in r.Parts)
        {
            float need = amount * p.Share;
            float free = Math.Max(0f, storage.Amount(p.Matter) - claimed[(int)p.Matter]);
            float use = Math.Min(need, free);
            claimed[(int)p.Matter] += use;
            if (need - use > Epsilon && Recipes.For(p.Matter) != null) Want(p.Matter, need - use, order, depth + 1, storage);
        }
    }

    /// <summary>How far an Auto machine's making recipe is from what is wanted of it: the room to its stock rule's max while the rule runs, or the orders' demand, whichever is more.</summary>
    float Wanted(Recipe r, ICraftingPlan settings, IMatterStore storage) =>
        Math.Max(settings.Room(r.Subject, storage.Amount(r.Subject)), work.Demand[(int)r.Subject]);

    /// <summary>
    /// What the machine works on. A Manual machine: its own recipe while its stock runs from its min up to its max (a breaking recipe while
    /// there is some to break). An Auto machine: of the recipes it can run that are wanted and have their inputs, those for the first order
    /// come first, then the next order's, then the stock rules'; among equals, the one the fewest machines work on so far this step (a lone
    /// machine takes them in table order). A wanted recipe that lacks an input is never chosen over one that can run; only with nothing that
    /// can run is the job the most urgent wanted recipe that lacks inputs, so the machine can say so. Null when nothing is wanted.
    /// </summary>
    Recipe Choose(CraftingMachine m, MachineSetup setup, ICraftingPlan settings, IMatterStore storage)
    {
        IReadOnlyList<Recipe> recipes = Recipes.ForMachine(m.Kind);
        if (setup != null)
        {
            Recipe own = null;
            for (int i = 0; i < recipes.Count; i++) if ((int)recipes[i].Subject == setup.Recipe) { own = recipes[i]; break; }
            if (own == null) { m.Status = MachineStatus.NoRecipe; return null; }
            if (own.Breaks) return own;
            float stock = storage.Amount(own.Subject);
            if (stock <= setup.Min) setup.Making = true;
            else if (stock >= setup.Max) setup.Making = false;
            return setup.Making && setup.Max - stock > Epsilon ? own : null;
        }

        feasible.Clear();
        Recipe lacking = null;
        int lackingRank = int.MaxValue;
        for (int i = 0; i < recipes.Count; i++)
        {
            Recipe r = recipes[i];
            if (r.Breaks)
            {
                if (storage.Amount(r.Subject) > Epsilon) feasible.Add(r);
                continue;
            }
            if (Wanted(r, settings, storage) <= Epsilon) continue;
            if (HasInputs(r, storage)) feasible.Add(r);
            else if (lacking == null || Rank(r) < lackingRank) { lacking = r; lackingRank = Rank(r); }
        }
        if (feasible.Count == 0)
        {
            if (lacking != null) m.ForOrder = OrderOf(lacking);
            return lacking;
        }
        Recipe best = feasible[0];
        int bestRank = Rank(best), bestLoad = work.Load.TryGetValue(best, out int first) ? first : 0;
        for (int i = 1; i < feasible.Count; i++)
        {
            int rank = Rank(feasible[i]);
            int n = work.Load.TryGetValue(feasible[i], out int other) ? other : 0;
            if (rank < bestRank || (rank == bestRank && n < bestLoad)) { best = feasible[i]; bestRank = rank; bestLoad = n; }
        }
        m.ForOrder = OrderOf(best);
        return best;
    }

    /// <summary>Which order a recipe is wanted for (its index), or -1 when only a stock rule (or nothing) wants it.</summary>
    int OrderOf(Recipe r) => !r.Breaks && work.Demand[(int)r.Subject] > Epsilon ? work.DemandOrder[(int)r.Subject] : -1;

    /// <summary>How urgent a recipe is: its order's index, or after every order for a stock rule.</summary>
    int Rank(Recipe r) { int o = OrderOf(r); return o >= 0 ? o : int.MaxValue; }

    /// <summary>Whether the cargo has something of every input of a making recipe, or of the matter a breaking recipe takes down.</summary>
    public static bool HasInputs(Recipe r, IMatterStore storage)
    {
        if (r.Breaks) return storage.Amount(r.Subject) > Epsilon;
        foreach (RecipePart p in r.Parts) if (storage.Amount(p.Matter) <= Epsilon) return false;
        return true;
    }

    /// <summary>
    /// The Mass the machine can process of a job out of Budget: no more than the inputs allow, and for a making recipe no more than is
    /// wanted (a Manual machine: up to its own max; an Auto one: see Wanted).
    /// </summary>
    float AmountFor(Recipe job, float budget, MachineSetup setup, ICraftingPlan settings, IMatterStore storage)
    {
        float amount = budget;
        if (job.Breaks) return Math.Min(amount, storage.Amount(job.Subject));
        foreach (RecipePart p in job.Parts) amount = Math.Min(amount, storage.Amount(p.Matter) / p.Share);
        float wanted = setup != null ? setup.Max - storage.Amount(job.Subject) : Wanted(job, settings, storage);
        return Math.Min(amount, wanted);
    }

    /// <summary>How much of a making recipe the cargo has the inputs for now (0 for a breaking recipe or a missing input).</summary>
    public static float MaxFrom(Recipe r, IMatterStore storage)
    {
        if (r == null || r.Breaks) return 0f;
        float amount = float.MaxValue;
        foreach (RecipePart p in r.Parts) amount = Math.Min(amount, storage.Amount(p.Matter) / p.Share);
        return amount;
    }

    /// <summary>Where a recipe stands now, from the machines' last step: for a making recipe its own switch and stock targets, for a breaking recipe its machine's switch.</summary>
    public RecipeState StateOf(Recipe r, ICraftingPlan settings, IMatterStore storage)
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
    public RecipeState StateOfBreaking(CraftMachine machine, ICraftingPlan settings, IMatterStore storage)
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
