using System;
using System.Collections.Generic;

/// <summary>One recipe's saved auto-production setting.</summary>
[Serializable]
public struct RecipeSetting
{
    /// <summary>The Matter the recipe makes, as its enum index.</summary>
    public int matter;
    public bool on;
    public float min, max;
}

/// <summary>One saved order: the matter by name (a reordered Matter enum doesn't corrupt a save), how much was ordered and how much is made.</summary>
[Serializable]
public struct CraftOrderData
{
    public string matter;
    public float amount, done;
    /// <summary>A part order: the part's kind by name and its tier (matter is then empty; amount and done count parts).</summary>
    public string part;
    public int tier;
}

/// <summary>One saved part stock rule: the part's kind by name, its tier, its switch and its limits (counts of parts).</summary>
[Serializable]
public struct PartRuleData
{
    public string kind;
    public int tier;
    public bool on;
    public int min, max;
}

/// <summary>
/// A one-off job: make Amount Mass of Subject, or (IsPart) Amount of a part, made by Factories. The Auto machines work the orders top
/// first, and make what an order lacks of its ingredients too (a part order's materials as well). Whatever any machine makes of the subject
/// counts toward the oldest order for it; a finished order is dropped.
/// </summary>
public sealed class CraftOrder
{
    /// <summary>The matter ordered (a matter order only: check IsPart first).</summary>
    public Matter Subject { get; }
    /// <summary>A part order: Part is what is ordered and Amount and Done count parts.</summary>
    public bool IsPart { get; }
    public PartType Part { get; }
    public float Amount { get; internal set; }
    public float Done { get; internal set; }
    public float Left => Math.Max(0f, Amount - Done);

    public CraftOrder(Matter subject, float amount, float done = 0f)
    {
        Subject = subject;
        Amount = amount;
        Done = done;
    }

    public CraftOrder(PartType part, int count, int done = 0)
    {
        IsPart = true;
        Part = part;
        Amount = count;
        Done = done;
    }

    /// <summary>What is ordered: "Steel", "Thruster T2".</summary>
    public string Name => IsPart ? Part.Name : MatterInfo.DisplayName(Subject);
}

/// <summary>A part's stock rule: while On, the Auto Factories start making it when the cargo holds Min or fewer and stop at Max.</summary>
public sealed class PartRule
{
    public bool On;
    public int Min = 1, Max = 2;
    public bool Making;
}

/// <summary>The auto-production settings as save data. Saves from before crafting don't have it: Saved is false and the defaults apply.</summary>
[Serializable]
public sealed class CraftingSaveData
{
    public bool saved;
    public RecipeSetting[] recipes;
    public bool refineryOn, electrolysisOn;
    public CraftOrderData[] orders;
    public PartRuleData[] partRules;
}

/// <summary>
/// The player's auto-production setup (IDEAS.md, Crafting menu, simplified): for each recipe a Fabricator or Assembler makes, an on/off
/// switch and a min and a max stock target. Stock at or below the min starts the recipe; it makes it until the stock reaches the max.
/// The Refinery and Electrolysis only have an on/off switch: they break down whatever natural matter is in cargo while on.
/// These are the Auto machines' stock rules; a Manual machine keeps its own (MachineSetup). It also holds the ship's orders.
/// Saved with the ship. Plain C#.
/// </summary>
public sealed class CraftingSettings : ICraftingPlan
{
    /// <summary>The most a stock target can be set to.</summary>
    public const float MaxTarget = 5000f;
    /// <summary>What a click on + or - moves a target by: a right click moves it by FineStep, a Shift click by BigStep.</summary>
    public const float Step = 10f, FineStep = 1f, BigStep = 100f;
    /// <summary>The targets every recipe starts with, except the ones set in Reset.</summary>
    const float DefaultMin = 10f, DefaultMax = 100f;
    /// <summary>The most orders a ship can have waiting.</summary>
    public const int MaxOrders = 20;
    /// <summary>The most parts one order or stock rule can ask for.</summary>
    public const int MaxParts = 999;
    /// <summary>Less than this much left of an order counts as done.</summary>
    const float OrderEpsilon = 1e-3f;

    readonly bool[] on = new bool[MatterInfo.Count];
    readonly float[] min = new float[MatterInfo.Count];
    readonly float[] max = new float[MatterInfo.Count];
    readonly bool[] making = new bool[MatterInfo.Count];
    readonly bool[] machineOn = new bool[Enum.GetValues(typeof(CraftMachine)).Length];
    readonly List<CraftOrder> orders = new List<CraftOrder>();
    /// <summary>Part stock rules by PartType.Slot.</summary>
    readonly SortedDictionary<int, PartRule> partRules = new SortedDictionary<int, PartRule>();
    // RefreshParts runs every crafting step; enumerating the SortedDictionary there made garbage each time. It walks this copy instead,
    // remade when a rule is added or removed.
    readonly List<KeyValuePair<int, PartRule>> partRuleList = new List<KeyValuePair<int, PartRule>>();
    bool partRuleListDirty = true;

    /// <summary>Goes up each time the list of orders changes (one added, dropped, moved or loaded).</summary>
    public int OrdersRevision { get; private set; }

    /// <summary>A switch or a target changed (not raised as stock moves the recipes on and off).</summary>
    public event Action Changed;

    public CraftingSettings() => Reset();

    /// <summary>Back to the defaults: Propellant on, 50 to 200; Electrolysis on; everything else off.</summary>
    public void Reset()
    {
        Array.Clear(making, 0, making.Length);
        Array.Clear(on, 0, on.Length);
        Array.Clear(machineOn, 0, machineOn.Length);
        orders.Clear();
        OrdersRevision++;
        foreach (Recipe r in Recipes.Making) { min[(int)r.Subject] = DefaultMin; max[(int)r.Subject] = DefaultMax; }
        on[(int)Matter.Propellant] = true;
        min[(int)Matter.Propellant] = 50f;
        max[(int)Matter.Propellant] = 200f;
        machineOn[(int)CraftMachine.Electrolysis] = true;
        partRules.Clear();
        partRuleListDirty = true;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ orders

    /// <summary>The orders, the first worked first.</summary>
    public IReadOnlyList<CraftOrder> Orders => orders;

    /// <summary>Adds an order for Amount Mass of a matter a Fabricator or Assembler makes. Null when it can't be made, the amount isn't positive, or there are MaxOrders already.</summary>
    public CraftOrder AddOrder(Matter subject, float amount)
    {
        if (Recipes.For(subject) == null || !(amount > OrderEpsilon) || orders.Count >= MaxOrders) return null;
        var order = new CraftOrder(subject, Math.Min(amount, MaxTarget));
        orders.Add(order);
        OrdersRevision++;
        Changed?.Invoke();
        return order;
    }

    /// <summary>Adds an order for Count of a part a Factory makes. Null when it can't be made, the count isn't positive, or there are MaxOrders already.</summary>
    public CraftOrder AddOrder(PartType part, int count)
    {
        if (!PartRecipes.CanMake(part.Kind) || count <= 0 || orders.Count >= MaxOrders) return null;
        var order = new CraftOrder(part, Math.Min(count, MaxParts));
        orders.Add(order);
        OrdersRevision++;
        Changed?.Invoke();
        return order;
    }

    public void CancelOrder(CraftOrder order)
    {
        if (!orders.Remove(order)) return;
        OrdersRevision++;
        Changed?.Invoke();
    }

    /// <summary>Moves an order up (negative) or down the list.</summary>
    public void MoveOrder(CraftOrder order, int step)
    {
        int i = orders.IndexOf(order);
        int j = Math.Max(0, Math.Min(orders.Count - 1, i + step));
        if (i < 0 || i == j) return;
        orders.RemoveAt(i);
        orders.Insert(j, order);
        OrdersRevision++;
        Changed?.Invoke();
    }

    /// <summary>Puts an order from another ship in this list, before the place given (CraftingPlan.MoveOrder).</summary>
    internal void InsertOrder(int at, CraftOrder order)
    {
        orders.Insert(Math.Max(0, Math.Min(orders.Count, at)), order);
        OrdersRevision++;
        Changed?.Invoke();
    }

    /// <summary>Counts Mass made of a matter toward the oldest orders for it; a finished order is dropped. Returns what no order here wanted.</summary>
    public float Credit(Matter subject, float made)
    {
        for (int i = 0; i < orders.Count && made > 0f; i++)
        {
            CraftOrder o = orders[i];
            if (o.IsPart || o.Subject != subject) continue;
            float use = Math.Min(made, o.Left);
            o.Done += use;
            made -= use;
            if (o.Left <= OrderEpsilon) { orders.RemoveAt(i); i--; OrdersRevision++; Changed?.Invoke(); }
        }
        return made;
    }

    /// <summary>Counts parts made toward the oldest orders for that part; a finished order is dropped. Returns those no order here wanted.</summary>
    public int CreditPart(PartType part, int made)
    {
        for (int i = 0; i < orders.Count && made > 0; i++)
        {
            CraftOrder o = orders[i];
            if (!o.IsPart || o.Part != part) continue;
            int use = Math.Min(made, (int)Math.Ceiling(o.Left - OrderEpsilon));
            o.Done += use;
            made -= use;
            if (o.Left <= OrderEpsilon) { orders.RemoveAt(i); i--; OrdersRevision++; Changed?.Invoke(); }
        }
        return made;
    }

    // ------------------------------------------------------------------ part stock rules

    /// <summary>The parts that have a stock rule (on or off), in PartType order.</summary>
    public IEnumerable<PartType> PartRuleParts
    {
        get { foreach (var kv in partRules) if (PartType.TryFromSlot(kv.Key, out PartType p)) yield return p; }
    }

    /// <summary>A part's stock rule, or null when it has none.</summary>
    public PartRule RuleOf(PartType part) => partRules.TryGetValue(part.Slot, out PartRule r) ? r : null;

    public bool IsOn(PartType part) => RuleOf(part) is PartRule r && r.On;
    public bool IsMaking(PartType part) => RuleOf(part) is PartRule r && r.On && r.Making;

    /// <summary>How many more of a part its stock rule wants made now, with this many held.</summary>
    public int Room(PartType part, int held) => RuleOf(part) is PartRule r && r.On && r.Making ? Math.Max(0, r.Max - held) : 0;

    /// <summary>Turns a part's stock rule on (made with 1 to 2 when it has none) or off (kept, so turning it back on restores its limits).</summary>
    public void SetOn(PartType part, bool value)
    {
        if (!PartRecipes.CanMake(part.Kind)) return;
        PartRule r = RuleOf(part);
        if (r == null) { if (!value) return; r = new PartRule(); partRules[part.Slot] = r; partRuleListDirty = true; }
        r.On = value;
        if (!value) r.Making = false;
        Changed?.Invoke();
    }

    /// <summary>Drops a part's stock rule altogether.</summary>
    public void RemoveRule(PartType part) { if (partRules.Remove(part.Slot)) { partRuleListDirty = true; Changed?.Invoke(); } }

    public void SetMin(PartType part, int value)
    {
        PartRule r = RuleOf(part);
        if (r == null) return;
        r.Min = Math.Max(0, Math.Min(value, r.Max));
        Changed?.Invoke();
    }

    public void SetMax(PartType part, int value)
    {
        PartRule r = RuleOf(part);
        if (r == null) return;
        r.Max = Math.Max(r.Min, Math.Min(value, MaxParts));
        Changed?.Invoke();
    }

    /// <summary>Starts or stops each part rule from the parts held, as Refresh does for matter.</summary>
    public void RefreshParts(IPartStore parts)
    {
        if (partRuleListDirty)
        {
            partRuleList.Clear();
            foreach (var pair in partRules) partRuleList.Add(pair);
            partRuleListDirty = false;
        }
        for (int i = 0; i < partRuleList.Count; i++)
        {
            var kv = partRuleList[i];
            PartRule r = kv.Value;
            if (!r.On || parts == null || !PartType.TryFromSlot(kv.Key, out PartType p)) { r.Making = false; continue; }
            int held = parts.PartCount(p);
            if (held <= r.Min) r.Making = true;
            else if (held >= r.Max) r.Making = false;
        }
    }

    // ------------------------------------------------------------------ stock rules

    public bool IsOn(Matter matter) => on[(int)matter];
    public float Min(Matter matter) => min[(int)matter];
    public float Max(Matter matter) => max[(int)matter];
    /// <summary>The recipe is running now: its stock fell to the min and has not yet reached the max.</summary>
    public bool IsMaking(Matter matter) => making[(int)matter];
    /// <summary>How much more of a matter its stock rule wants made now, with this much in stock.</summary>
    public float Room(Matter matter, float stock) => making[(int)matter] ? Math.Max(0f, max[(int)matter] - stock) : 0f;

    /// <summary>Whether a Refinery or Electrolysis is switched on. A Fabricator or Assembler has no switch of its own (true).</summary>
    public bool MachineOn(CraftMachine machine) => machine == CraftMachine.Fabricator || machine == CraftMachine.Assembler || machine == CraftMachine.Factory || machineOn[(int)machine];

    /// <summary>Switches a Refinery or Electrolysis on or off.</summary>
    public void SetMachineOn(CraftMachine machine, bool value)
    {
        if (machine == CraftMachine.Fabricator || machine == CraftMachine.Assembler || machineOn[(int)machine] == value) return;
        machineOn[(int)machine] = value;
        Changed?.Invoke();
    }

    public void SetOn(Matter matter, bool value)
    {
        if (Recipes.For(matter) == null || on[(int)matter] == value) return;
        on[(int)matter] = value;
        if (!value) making[(int)matter] = false;
        Changed?.Invoke();
    }

    /// <summary>Sets the min, kept between 0 and the max.</summary>
    public void SetMin(Matter matter, float value)
    {
        if (Recipes.For(matter) == null) return;
        value = Math.Max(0f, Math.Min(value, max[(int)matter]));
        if (value == min[(int)matter]) return;
        min[(int)matter] = value;
        Changed?.Invoke();
    }

    /// <summary>Sets the max, kept between the min and MaxTarget.</summary>
    public void SetMax(Matter matter, float value)
    {
        if (Recipes.For(matter) == null) return;
        value = Math.Max(min[(int)matter], Math.Min(value, MaxTarget));
        if (value == max[(int)matter]) return;
        max[(int)matter] = value;
        Changed?.Invoke();
    }

    /// <summary>
    /// Starts or stops each recipe from the stock: an enabled recipe starts when its stock is at or below the min and stops once it
    /// reaches the max. Between the two it carries on as it was.
    /// </summary>
    public void Refresh(IMatterStore storage)
    {
        IReadOnlyList<Recipe> recipes = Recipes.Making;
        for (int k = 0; k < recipes.Count; k++) // an index loop: foreach over the IReadOnlyList boxed an enumerator every crafting step
        {
            Recipe r = recipes[k];
            int i = (int)r.Subject;
            float stock = storage.Amount(r.Subject);
            if (!on[i]) making[i] = false;
            else if (stock <= min[i]) making[i] = true;
            else if (stock >= max[i]) making[i] = false;
        }
        RefreshParts(storage as IPartStore);
    }

    public CraftingSaveData ToData()
    {
        var recipes = new List<RecipeSetting>();
        foreach (Recipe r in Recipes.Making)
        {
            int i = (int)r.Subject;
            recipes.Add(new RecipeSetting { matter = i, on = on[i], min = min[i], max = max[i] });
        }
        return new CraftingSaveData
        {
            saved = true,
            recipes = recipes.ToArray(),
            refineryOn = machineOn[(int)CraftMachine.Refinery],
            electrolysisOn = machineOn[(int)CraftMachine.Electrolysis],
            orders = OrdersData(),
            partRules = PartRulesData(),
        };
    }

    PartRuleData[] PartRulesData()
    {
        var list = new List<PartRuleData>();
        foreach (var kv in partRules)
            if (PartType.TryFromSlot(kv.Key, out PartType p)) list.Add(new PartRuleData { kind = p.Kind.ToString(), tier = p.Tier, on = kv.Value.On, min = kv.Value.Min, max = kv.Value.Max });
        return list.ToArray();
    }

    CraftOrderData[] OrdersData()
    {
        var list = new CraftOrderData[orders.Count];
        for (int i = 0; i < orders.Count; i++)
        {
            CraftOrder o = orders[i];
            list[i] = o.IsPart
                ? new CraftOrderData { part = o.Part.Kind.ToString(), tier = o.Part.Tier, amount = o.Amount, done = o.Done }
                : new CraftOrderData { matter = o.Subject.ToString(), amount = o.Amount, done = o.Done };
        }
        return list;
    }

    /// <summary>Restores saved settings. Missing data (a save from before crafting) gives the defaults. Entries for unknown recipes are skipped.</summary>
    public void Apply(CraftingSaveData data)
    {
        Reset();
        if (data == null || !data.saved) return;
        if (data.recipes != null)
        {
            foreach (RecipeSetting s in data.recipes)
            {
                if (s.matter < 0 || s.matter >= MatterInfo.Count || Recipes.For((Matter)s.matter) == null) continue;
                int i = s.matter;
                on[i] = s.on;
                max[i] = Math.Max(0f, Math.Min(s.max, MaxTarget));
                min[i] = Math.Max(0f, Math.Min(s.min, max[i]));
            }
        }
        machineOn[(int)CraftMachine.Refinery] = data.refineryOn;
        machineOn[(int)CraftMachine.Electrolysis] = data.electrolysisOn;
        if (data.orders != null)
        {
            foreach (CraftOrderData o in data.orders)
            {
                if (orders.Count >= MaxOrders) break;
                if (!string.IsNullOrEmpty(o.part))
                {
                    if (!PartKindNames.TryParse(o.part, out PartKind pk) || !PartRecipes.CanMake(pk) || float.IsNaN(o.amount) || float.IsNaN(o.done)) continue;
                    int count = (int)Math.Min(Math.Round(o.amount), MaxParts), made = (int)Math.Max(0, Math.Min(Math.Round(o.done), count));
                    if (count - made > 0) orders.Add(new CraftOrder(new PartType(pk, o.tier), count, made));
                    continue;
                }
                if (!Enum.TryParse(o.matter, out Matter m) || !Enum.IsDefined(typeof(Matter), m) || Recipes.For(m) == null) continue;
                if (float.IsNaN(o.amount) || float.IsInfinity(o.amount) || float.IsNaN(o.done) || float.IsInfinity(o.done)) continue;
                float amount = Math.Min(o.amount, MaxTarget), done = Math.Max(0f, Math.Min(o.done, amount));
                if (amount - done > OrderEpsilon) orders.Add(new CraftOrder(m, amount, done));
            }
            OrdersRevision++;
        }
        if (data.partRules != null)
            foreach (PartRuleData r in data.partRules)
            {
                if (!PartKindNames.TryParse(r.kind, out PartKind pk) || !PartRecipes.CanMake(pk)) continue;
                int max = Math.Max(0, Math.Min(r.max, MaxParts));
                partRules[new PartType(pk, r.tier).Slot] = new PartRule { On = r.on, Max = max, Min = Math.Max(0, Math.Min(r.min, max)) };
                partRuleListDirty = true;
            }
    }
}
