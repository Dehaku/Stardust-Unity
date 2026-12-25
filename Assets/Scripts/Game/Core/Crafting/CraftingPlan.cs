using System;
using System.Collections.Generic;

/// <summary>
/// The orders and stock rules a set of machines works on: one ship's own (CraftingSettings), or those of all the ships docked together with crossfeed on
/// (CraftingPlan). The machines and the Operations window use this, so neither has to know which it is.
/// </summary>
public interface ICraftingPlan
{
    IReadOnlyList<CraftOrder> Orders { get; }
    CraftOrder AddOrder(Matter subject, float amount);
    CraftOrder AddOrder(PartType part, int count);
    void CancelOrder(CraftOrder order);
    void MoveOrder(CraftOrder order, int step);
    float Credit(Matter subject, float made);
    int CreditPart(PartType part, int made);

    IEnumerable<PartType> PartRuleParts { get; }
    PartRule RuleOf(PartType part);
    bool IsOn(PartType part);
    bool IsMaking(PartType part);
    int Room(PartType part, int held);
    void SetOn(PartType part, bool value);
    void SetMin(PartType part, int value);
    void SetMax(PartType part, int value);

    bool IsOn(Matter matter);
    float Min(Matter matter);
    float Max(Matter matter);
    bool IsMaking(Matter matter);
    float Room(Matter matter, float stock);
    void SetOn(Matter matter, bool value);
    void SetMin(Matter matter, float value);
    void SetMax(Matter matter, float value);

    bool MachineOn(CraftMachine machine);
    void SetMachineOn(CraftMachine machine, bool value);
    void Refresh(IMatterStore storage);
}

/// <summary>What one crafting step wants made and which machines are already on it. Ships that craft together share one, so none does another's work twice.</summary>
public sealed class CraftingWork
{
    /// <summary>What the orders still need made, by matter: an order's own matter, and what its ingredients lack.</summary>
    internal readonly float[] Demand = new float[MatterInfo.Count];
    /// <summary>The first order each demand is for (the order index).</summary>
    internal readonly int[] DemandOrder = new int[MatterInfo.Count];
    /// <summary>Stock an earlier order already counts on, while the demand is worked out.</summary>
    internal readonly float[] Claimed = new float[MatterInfo.Count];
    /// <summary>Machines working on each recipe.</summary>
    internal readonly Dictionary<Recipe, int> Load = new Dictionary<Recipe, int>();
    /// <summary>Factories working on each part, by PartType.Slot.</summary>
    internal readonly int[] PartLoad = new int[PartType.SlotCount];

    internal void Clear()
    {
        Load.Clear();
        Array.Clear(PartLoad, 0, PartLoad.Length);
        Array.Clear(Demand, 0, Demand.Length);
        Array.Clear(Claimed, 0, Claimed.Length);
        for (int i = 0; i < DemandOrder.Length; i++) DemandOrder[i] = int.MaxValue;
    }
}

/// <summary>One ship's share of a CraftingPlan: its own orders and rules, its machines, and what they run on.</summary>
public sealed class CraftingMember
{
    public readonly int ShipId;
    public readonly CraftingSettings Settings;
    public readonly CraftingBay Bay;
    public readonly IMatterStore Storage;
    public readonly IPowerSource Power;
    public readonly IShipHeat Heat;
    internal readonly bool[] Has = new bool[Enum.GetValues(typeof(CraftMachine)).Length];

    public CraftingMember(int shipId, CraftingSettings settings, CraftingBay bay, IMatterStore storage, IPowerSource power, IShipHeat heat)
    {
        ShipId = shipId; Settings = settings; Bay = bay; Storage = storage; Power = power; Heat = heat;
    }
}

/// <summary>
/// The crafting of ships that share a storage network (docked together, crossfeed on), as one: any of them can order, and every machine of all of them
/// works on it (the user, 2026-12-24). Nothing is stored here: each order and rule stays in the settings of one ship.
/// - A new order goes to the ship with the machine for it (then the one with most machines, then the lowest id), so it carries on when the ship it was
///   ordered from undocks. The orders are listed ship after ship in that same order, the ship with most machines first.
/// - A stock rule counts only on a ship that has the machine for it, as a rule on a ship without one never did anything (every ship starts with a Propellant
///   rule on, and docking a Tug must not turn on what the player turned off). With no such machine anywhere, the first ship's rules are shown.
/// - A Refinery or Electrolysis follows its own ship's switch.
/// With one ship in it, it is that ship's own settings. Plain C#.
/// </summary>
public sealed class CraftingPlan : ICraftingPlan
{
    readonly List<CraftingMember> members = new List<CraftingMember>();
    readonly bool[] any = new bool[Enum.GetValues(typeof(CraftMachine)).Length];
    readonly CraftingWork work = new CraftingWork();
    List<CraftOrder> orders = new List<CraftOrder>();
    long stamp = -1;

    public CraftingPlan(IEnumerable<CraftingMember> ships) { members.AddRange(ships); Check(); }

    /// <summary>The ships in it: the one with most machines first, then by id.</summary>
    public IReadOnlyList<CraftingMember> Members { get { Check(); return members; } }

    /// <summary>Catches up with machines built or lost and orders added or done since it was last asked. The revisions only go up, so their sum tells.</summary>
    void Check()
    {
        long now = 0;
        for (int i = 0; i < members.Count; i++) now += members[i].Bay.Revision + members[i].Settings.OrdersRevision;
        if (now == stamp) return;
        stamp = now;
        Array.Clear(any, 0, any.Length);
        foreach (CraftingMember m in members)
            for (int k = 0; k < any.Length; k++)
            {
                m.Has[k] = m.Bay.Has((CraftMachine)k);
                any[k] |= m.Has[k];
            }
        members.Sort(ByMachines);
        orders = new List<CraftOrder>(); // a new list: someone may be going through the old one
        foreach (CraftingMember m in members) orders.AddRange(m.Settings.Orders);
    }

    static int ByMachines(CraftingMember a, CraftingMember b)
    {
        int c = b.Bay.Machines.Count.CompareTo(a.Bay.Machines.Count);
        return c != 0 ? c : a.ShipId.CompareTo(b.ShipId);
    }

    /// <summary>Whether a ship's rules for what this machine makes count.</summary>
    bool Counts(int i, CraftMachine kind) => any[(int)kind] ? members[i].Has[(int)kind] : i == 0;

    /// <summary>The ship new orders and rules for this machine go to.</summary>
    CraftingSettings Home(CraftMachine kind)
    {
        Check();
        for (int i = 0; i < members.Count; i++) if (Counts(i, kind)) return members[i].Settings;
        return members[0].Settings;
    }

    static bool TryKind(Matter m, out CraftMachine kind)
    {
        Recipe r = Recipes.For(m);
        kind = r != null ? r.Machine : default;
        return r != null;
    }

    /// <summary>Runs every ship's machines for a step.</summary>
    public void Step(float dt)
    {
        Check();
        if (members.Count == 0) return;
        members[0].Bay.Begin(work, this, members[0].Storage);
        for (int i = 0; i < members.Count; i++)
        {
            CraftingMember m = members[i];
            m.Bay.Run(work, dt, this, m.Settings, m.Storage, m.Power, m.Heat);
        }
    }

    public void Refresh(IMatterStore storage) { for (int i = 0; i < members.Count; i++) members[i].Settings.Refresh(storage); }

    // ------------------------------------------------------------------ orders

    public IReadOnlyList<CraftOrder> Orders { get { Check(); return orders; } }

    public CraftOrder AddOrder(Matter subject, float amount) => TryKind(subject, out CraftMachine kind) ? Home(kind).AddOrder(subject, amount) : null;
    public CraftOrder AddOrder(PartType part, int count) => Home(CraftMachine.Factory).AddOrder(part, count);

    public void CancelOrder(CraftOrder order) { for (int i = 0; i < members.Count; i++) members[i].Settings.CancelOrder(order); }

    /// <summary>The ship an order is kept on, and its place in that ship's list (-1: none has it).</summary>
    CraftingSettings HolderOf(CraftOrder order, out int at)
    {
        for (int i = 0; i < members.Count; i++)
        {
            IReadOnlyList<CraftOrder> list = members[i].Settings.Orders;
            for (at = 0; at < list.Count; at++) if (list[at] == order) return members[i].Settings;
        }
        at = -1;
        return null;
    }

    /// <summary>Moves an order up (negative) or down the whole list. One that passes another ship's order goes to that ship.</summary>
    public void MoveOrder(CraftOrder order, int step)
    {
        Check();
        int i = orders.IndexOf(order), j = Math.Max(0, Math.Min(orders.Count - 1, i + step));
        if (i < 0 || i == j) return;
        CraftOrder passed = orders[j];
        CraftingSettings from = HolderOf(order, out int own), to = HolderOf(passed, out int at);
        if (from == to) { from.MoveOrder(order, at - own); return; }
        from.CancelOrder(order);
        to.InsertOrder(j > i ? at + 1 : at, order);
    }

    public float Credit(Matter subject, float made)
    {
        for (int i = 0; i < members.Count && made > 0f; i++) made = members[i].Settings.Credit(subject, made);
        return made;
    }

    public int CreditPart(PartType part, int made)
    {
        for (int i = 0; i < members.Count && made > 0; i++) made = members[i].Settings.CreditPart(part, made);
        return made;
    }

    // ------------------------------------------------------------------ part stock rules

    public IEnumerable<PartType> PartRuleParts
    {
        get
        {
            Check();
            for (int i = 0; i < members.Count; i++)
            {
                if (!Counts(i, CraftMachine.Factory)) continue;
                foreach (PartType p in members[i].Settings.PartRuleParts)
                {
                    bool seen = false;
                    for (int j = 0; j < i && !seen; j++) seen = Counts(j, CraftMachine.Factory) && members[j].Settings.RuleOf(p) != null;
                    if (!seen) yield return p;
                }
            }
        }
    }

    /// <summary>The part's stock rule: one that is on, before one that is off.</summary>
    public PartRule RuleOf(PartType part)
    {
        Check();
        PartRule off = null;
        for (int i = 0; i < members.Count; i++)
        {
            PartRule r = Counts(i, CraftMachine.Factory) ? members[i].Settings.RuleOf(part) : null;
            if (r != null && r.On) return r;
            if (off == null) off = r;
        }
        return off;
    }

    public bool IsOn(PartType part) => RuleOf(part) is PartRule r && r.On;

    public bool IsMaking(PartType part)
    {
        Check();
        for (int i = 0; i < members.Count; i++) if (Counts(i, CraftMachine.Factory) && members[i].Settings.IsMaking(part)) return true;
        return false;
    }

    public int Room(PartType part, int held)
    {
        Check();
        int room = 0;
        for (int i = 0; i < members.Count; i++) if (Counts(i, CraftMachine.Factory)) room = Math.Max(room, members[i].Settings.Room(part, held));
        return room;
    }

    public void SetOn(PartType part, bool value)
    {
        if (value) { if (!IsOn(part)) Home(CraftMachine.Factory).SetOn(part, true); return; }
        for (int i = 0; i < members.Count; i++) if (members[i].Settings.IsOn(part)) members[i].Settings.SetOn(part, false);
    }

    public void SetMin(PartType part, int value) { for (int i = 0; i < members.Count; i++) if (Counts(i, CraftMachine.Factory)) members[i].Settings.SetMin(part, value); }
    public void SetMax(PartType part, int value) { for (int i = 0; i < members.Count; i++) if (Counts(i, CraftMachine.Factory)) members[i].Settings.SetMax(part, value); }

    // ------------------------------------------------------------------ stock rules

    public bool IsOn(Matter matter)
    {
        Check();
        if (!TryKind(matter, out CraftMachine kind)) return false;
        for (int i = 0; i < members.Count; i++) if (Counts(i, kind) && members[i].Settings.IsOn(matter)) return true;
        return false;
    }

    /// <summary>The highest min of the rules that are on (all off: the home ship's).</summary>
    public float Min(Matter matter) => Limit(matter, false);
    /// <summary>The highest max of the rules that are on (all off: the home ship's).</summary>
    public float Max(Matter matter) => Limit(matter, true);

    float Limit(Matter matter, bool max)
    {
        Check();
        if (!TryKind(matter, out CraftMachine kind)) return 0f;
        float best = -1f;
        for (int i = 0; i < members.Count; i++)
        {
            CraftingSettings s = members[i].Settings;
            if (Counts(i, kind) && s.IsOn(matter)) best = Math.Max(best, max ? s.Max(matter) : s.Min(matter));
        }
        if (best >= 0f) return best;
        CraftingSettings home = Home(kind);
        return max ? home.Max(matter) : home.Min(matter);
    }

    public bool IsMaking(Matter matter)
    {
        Check();
        if (!TryKind(matter, out CraftMachine kind)) return false;
        for (int i = 0; i < members.Count; i++) if (Counts(i, kind) && members[i].Settings.IsMaking(matter)) return true;
        return false;
    }

    public float Room(Matter matter, float stock)
    {
        Check();
        if (!TryKind(matter, out CraftMachine kind)) return 0f;
        float room = 0f;
        for (int i = 0; i < members.Count; i++) if (Counts(i, kind)) room = Math.Max(room, members[i].Settings.Room(matter, stock));
        return room;
    }

    public void SetOn(Matter matter, bool value)
    {
        if (!TryKind(matter, out CraftMachine kind)) return;
        if (value) { if (!IsOn(matter)) Home(kind).SetOn(matter, true); return; }
        Check();
        for (int i = 0; i < members.Count; i++) if (Counts(i, kind)) members[i].Settings.SetOn(matter, false);
    }

    public void SetMin(Matter matter, float value) => SetLimit(matter, value, false);
    public void SetMax(Matter matter, float value) => SetLimit(matter, value, true);

    void SetLimit(Matter matter, float value, bool max)
    {
        if (!TryKind(matter, out CraftMachine kind)) return;
        bool on = IsOn(matter);
        CraftingSettings home = Home(kind);
        for (int i = 0; i < members.Count; i++)
        {
            CraftingSettings s = members[i].Settings;
            if (on ? !(Counts(i, kind) && s.IsOn(matter)) : s != home) continue;
            if (max) s.SetMax(matter, value); else s.SetMin(matter, value);
        }
    }

    public bool MachineOn(CraftMachine machine)
    {
        Check();
        for (int i = 0; i < members.Count; i++) if (Counts(i, machine) && members[i].Settings.MachineOn(machine)) return true;
        return false;
    }

    public void SetMachineOn(CraftMachine machine, bool value)
    {
        Check();
        for (int i = 0; i < members.Count; i++) if (Counts(i, machine)) members[i].Settings.SetMachineOn(machine, value);
    }
}
