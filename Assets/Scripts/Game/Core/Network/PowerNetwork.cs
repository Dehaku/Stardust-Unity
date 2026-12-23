using System;
using System.Collections.Generic;

/// <summary>
/// The electricity of one network (a ship, or ships docked with crossfeed on): the batteries (each keeps its own charge in its PartState),
/// the generation in kW, and the requests of the users. Behaves as PowerGrid does (priority by PowerUser order when short, all-or-nothing
/// grants, restart hysteresis) with two differences: a request is keyed by (PowerUser, requester id) so two drills each get their own
/// answer, and the stored energy is the sum of the included batteries. A battery that is shut down (the caller says so) or switched Off is
/// left out: its charge stays in it.
///
/// Each physics step: BeginBatteries / AddBattery / Generation are set, users call Draw, then Step moves the energy: a surplus charges the
/// batteries in proportion to their free room, a deficit drains them in proportion to their charge. Plain C#, no allocation per step.
/// </summary>
public sealed class PowerNetwork
{
    /// <summary>A user that was off restarts only if the store plus the generation could run it this many seconds.</summary>
    public const float RestartSeconds = PowerGrid.RestartSeconds;

    static readonly int UserCount = Enum.GetValues(typeof(PowerUser)).Length;

    struct Request
    {
        public int User, Id;
        /// <summary>What it asked for; a flexible draw's: what it got.</summary>
        public float Asked;
        public bool Granted;
        /// <summary>A flexible draw (DrawUpTo), what it would have taken, and whether it lives on spare power only.</summary>
        public bool Flexible, Spare;
        public float Wanted;
    }
    struct Battery { public PartState State; public float Capacity; }

    Request[] now = new Request[16], last = new Request[16];
    int nowCount, lastCount;
    Battery[] batteries = new Battery[8];
    int batteryCount;
    float usedThisStep;

    /// <summary>What the batteries included hold at most, in kJ.</summary>
    public float Capacity { get; private set; }
    /// <summary>What the included batteries hold now, in kJ.</summary>
    public float Stored { get; private set; }
    /// <summary>0 to 1: how full the included batteries are (0 with none).</summary>
    public float Fraction => Capacity > 0f ? Stored / Capacity : 0f;
    /// <summary>What the generators make, in kW (set it every step).</summary>
    public float Generation { get; set; }
    /// <summary>What was drawn in the last step, in kW.</summary>
    public float Consumption { get; private set; }
    /// <summary>What was asked for in the last step, in kW.</summary>
    public float Demand { get; private set; }
    /// <summary>The length of the last step, in seconds.</summary>
    public float StepSeconds { get; private set; } = 0.02f;
    public int BatteryCount => batteryCount;

    // ---- sources

    /// <summary>Starts a new list of batteries (call before the AddBattery calls of a rebuild).</summary>
    public void ClearBatteries() { batteryCount = 0; Capacity = 0f; Stored = 0f; }

    /// <summary>
    /// Adds a battery. It is left out when switched Off or when shutDown (too hot). A battery whose charge was never set is filled; a charge
    /// above a lowered capacity is cut to it.
    /// </summary>
    public void AddBattery(PartState state, float capacity, bool shutDown = false)
    {
        if (state == null) return;
        capacity = Math.Max(0f, capacity);
        if (shutDown || !state.On) return;
        if (state.ChargeKJ < 0f) state.ChargeKJ = capacity;
        if (state.ChargeKJ > capacity) state.ChargeKJ = capacity;
        if (batteryCount == batteries.Length) Array.Resize(ref batteries, batteryCount * 2);
        batteries[batteryCount++] = new Battery { State = state, Capacity = capacity };
        Capacity += capacity;
        Stored += state.ChargeKJ;
    }

    void Recount()
    {
        float c = 0f, s = 0f;
        for (int i = 0; i < batteryCount; i++) { c += batteries[i].Capacity; s += batteries[i].State.ChargeKJ; }
        Capacity = c; Stored = s;
    }

    // ---- read-outs

    /// <summary>What a user did in the last step (any requester of that user: On if any got power, else Short if any asked).</summary>
    public PowerState StateOf(PowerUser user)
    {
        bool asked = false;
        for (int i = 0; i < lastCount; i++)
            if (last[i].User == (int)user) { asked = true; if (last[i].Granted) return PowerState.On; }
        return asked ? PowerState.Short : PowerState.Idle;
    }

    /// <summary>What one requester did in the last step.</summary>
    public PowerState StateOf(PowerUser user, int id)
    {
        int i = Find(last, lastCount, (int)user, id);
        return i < 0 ? PowerState.Idle : last[i].Granted ? PowerState.On : PowerState.Short;
    }

    /// <summary>What a user (all its requesters) asked for in the last step, in kW.</summary>
    public float AskedBy(PowerUser user)
    {
        float t = 0f;
        for (int i = 0; i < lastCount; i++) if (last[i].User == (int)user) t += last[i].Asked;
        return t;
    }

    /// <summary>What the requesters of a user with ids from MinId to MaxId did in the last step (a ship's own requesters, when the ids are built from the ship's id).</summary>
    public PowerState StateOfIds(PowerUser user, int minId, int maxId)
    {
        bool asked = false;
        for (int i = 0; i < lastCount; i++)
            if (last[i].User == (int)user && last[i].Id >= minId && last[i].Id <= maxId) { asked = true; if (last[i].Granted) return PowerState.On; }
        return asked ? PowerState.Short : PowerState.Idle;
    }

    /// <summary>What the requesters of a user with ids from MinId to MaxId asked for in the last step, in kW.</summary>
    public float AskedByIds(PowerUser user, int minId, int maxId)
    {
        float t = 0f;
        for (int i = 0; i < lastCount; i++) if (last[i].User == (int)user && last[i].Id >= minId && last[i].Id <= maxId) t += last[i].Asked;
        return t;
    }

    /// <summary>What a requester asked for in the last step, in kW (0 when it didn't ask).</summary>
    public float AskedBy(PowerUser user, int id)
    {
        int i = Find(last, lastCount, (int)user, id);
        return i < 0 ? 0f : last[i].Asked;
    }

    static int Find(Request[] list, int count, int user, int id)
    {
        for (int i = 0; i < count; i++) if (list[i].User == user && list[i].Id == id) return i;
        return -1;
    }

    // ---- requests

    /// <summary>
    /// Asks for kW this step as requester id of a user. True: powered, may run. False: it must stop (or wait). Call once per step while running;
    /// a second call by the same (user, id) in a step returns the first answer.
    /// </summary>
    public bool Draw(PowerUser user, int id, float kW)
    {
        if (kW <= 0f) return true;
        int u = (int)user;
        int existing = Find(now, nowCount, u, id);
        if (existing >= 0) return now[existing].Granted;

        int li = Find(last, lastCount, u, id);
        bool wasOn = li >= 0 && last[li].Granted;
        float horizon = wasOn ? Math.Max(StepSeconds, 1e-4f) : RestartSeconds;
        float available = Generation + Stored / horizon;
        float committed = usedThisStep;
        for (int i = 0; i < lastCount; i++)
        {
            if (last[i].User >= u || last[i].Flexible) continue; // a flexible draw makes way
            if (Find(now, nowCount, last[i].User, last[i].Id) < 0) committed += last[i].Asked; // a higher priority that hasn't called yet
        }
        bool ok = kW <= available - committed + 1e-3f;
        if (nowCount == now.Length) Array.Resize(ref now, nowCount * 2);
        now[nowCount++] = new Request { User = u, Id = id, Asked = kW, Granted = ok };
        if (ok) usedThisStep += kW;
        return ok;
    }

    /// <summary>A flexible draw leaves this share of the batteries' charge to everything else.</summary>
    public const float FlexibleReserve = 0.25f;
    /// <summary>Spare power is what is made while the batteries are this full: none under the first, all of it from the second.</summary>
    public const float SpareFromFraction = 0.9f, SpareFullFraction = 0.98f;

    /// <summary>
    /// A draw that takes less when there is less, for a user whose work simply follows its power (the converters): returns the kW it got, 0 to
    /// most, after everything else had its own. It never empties the batteries: it stops drawing on them at FlexibleReserve. spareOnly: it leaves
    /// them alone altogether, and takes only what the generators make beyond every other request once they are about full. Several flexible draws share
    /// what is too little for all of them. Call once per step; a second call by the same (user, id) returns the first answer.
    /// </summary>
    public float DrawUpTo(PowerUser user, int id, float most, bool spareOnly)
    {
        if (!(most > 0f)) return 0f;
        int u = (int)user;
        int existing = Find(now, nowCount, u, id);
        if (existing >= 0) return now[existing].Granted ? now[existing].Asked : 0f;

        // Spoken for: every fixed request, and before a spare draw the set ones too. Rivals: what the other draws of its own sort want, to share with.
        float spokenFor = 0f, waiting = 0f, rivals = 0f;
        void Count(in Request r, bool called)
        {
            if (r.User == u && r.Id == id) return;
            if (r.Flexible && r.Spare == spareOnly) rivals += r.Wanted;
            else if (r.Flexible) { if (spareOnly) spokenFor += r.Wanted; } // a spare draw makes way for a set one
            else if (!called) { spokenFor += r.Asked; waiting += r.Asked; } // refused or not last step: it may need it
            else if (r.Granted) spokenFor += r.Asked;
        }
        for (int i = 0; i < nowCount; i++) Count(now[i], true);
        for (int i = 0; i < lastCount; i++) if (Find(now, nowCount, last[i].User, last[i].Id) < 0) Count(last[i], false); // hasn't called yet this step
        float free = Generation;
        if (!spareOnly) free += Math.Max(0f, Stored - Capacity * FlexibleReserve) / RestartSeconds;
        float left = free - usedThisStep - waiting; // never more than there is, whoever came first
        free -= spokenFor;
        if (spareOnly && Capacity > 0f) free *= Math.Max(0f, Math.Min(1f, (Fraction - SpareFromFraction) / (SpareFullFraction - SpareFromFraction)));
        float share = most + rivals <= free ? most : free * (most / (most + rivals)); // too little for all: each gets its part of it
        float got = Math.Max(0f, Math.Min(share, left));
        if (nowCount == now.Length) Array.Resize(ref now, nowCount * 2);
        now[nowCount++] = new Request { User = u, Id = id, Asked = got, Granted = got > 0f, Flexible = true, Spare = spareOnly, Wanted = most };
        usedThisStep += got;
        return got;
    }

    /// <summary>Takes a lump of energy from the included batteries (proportionally). False, and nothing taken, when they hold less.</summary>
    public bool TrySpend(float kJ)
    {
        if (!(kJ > 0f)) return true;
        if (Stored < kJ) return false;
        Discharge(kJ);
        return true;
    }

    /// <summary>An IPowerSource for one requester id (the old Draw(user, kW) shape): make one per part or system at set-up time.</summary>
    public IPowerSource Port(int id) => new PowerPort(this, id);

    sealed class PowerPort : IPowerSource
    {
        readonly PowerNetwork net; readonly int id;
        public PowerPort(PowerNetwork n, int i) { net = n; id = i; }
        public bool Draw(PowerUser user, float kW) => net.Draw(user, id, kW);
    }

    // ---- the step

    /// <summary>Ends a physics step: moves the batteries by what was made less what was granted and starts the next step's books.</summary>
    public void Step(float dt)
    {
        if (dt <= 0f) return;
        StepSeconds = dt;
        float net = (Generation - usedThisStep) * dt;
        if (net > 0f) Charge(net); else if (net < 0f) Discharge(-net);

        Consumption = usedThisStep;
        float demand = 0f;
        for (int i = 0; i < nowCount; i++) demand += now[i].Asked;
        Demand = demand;
        Request[] t = last; last = now; now = t;
        lastCount = nowCount; nowCount = 0;
        usedThisStep = 0f;
    }

    void Charge(float kJ)
    {
        float room = 0f;
        for (int i = 0; i < batteryCount; i++) room += Math.Max(0f, batteries[i].Capacity - batteries[i].State.ChargeKJ);
        if (!(room > 0f)) return;
        float share = Math.Min(1f, kJ / room);
        for (int i = 0; i < batteryCount; i++)
        {
            PartState s = batteries[i].State;
            float free = Math.Max(0f, batteries[i].Capacity - s.ChargeKJ);
            s.ChargeKJ = Math.Min(batteries[i].Capacity, s.ChargeKJ + free * share);
        }
        Recount();
    }

    void Discharge(float kJ)
    {
        float have = 0f;
        for (int i = 0; i < batteryCount; i++) have += batteries[i].State.ChargeKJ;
        if (!(have > 0f)) return;
        float share = Math.Min(1f, kJ / have);
        for (int i = 0; i < batteryCount; i++)
        {
            PartState s = batteries[i].State;
            s.ChargeKJ = Math.Max(0f, s.ChargeKJ - s.ChargeKJ * share);
        }
        Recount();
    }
}
