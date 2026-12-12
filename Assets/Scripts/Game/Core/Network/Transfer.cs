using System;

/// <summary>
/// A manual transfer that runs over time between two parts: matter from one storage bay to another (one Matter or all of them, in Matter
/// order) or charge from one battery to another. Each Step moves at most rate x dt, no more than the source holds and no more than the
/// destination has room for. It is Done when the source is empty, the destination full, or nothing moved. Plain C#.
/// </summary>
public sealed class Transfer
{
    /// <summary>Matter moves at this many Mass per second.</summary>
    public const float MatterRate = 25f;
    /// <summary>Charge moves at this many kW.</summary>
    public const float ChargeRate = 500f;
    const float Epsilon = 1e-4f;

    public enum Kind { Matter, Charge }

    public Kind What { get; }
    readonly PartState from, to;
    readonly float fromCapacity, toCapacity;
    readonly int matter; // -1 = all
    public bool Done { get; private set; }
    /// <summary>The total moved so far (Mass or kJ).</summary>
    public float Moved { get; private set; }

    Transfer(Kind kind, PartState from, float fromCapacity, PartState to, float toCapacity, int matter)
    {
        What = kind; this.from = from; this.to = to; this.fromCapacity = fromCapacity; this.toCapacity = toCapacity; this.matter = matter;
    }

    /// <summary>Bay to bay: one matter.</summary>
    public static Transfer OfMatter(PartState from, PartState to, float toCapacity, Matter matter) =>
        new Transfer(Kind.Matter, from, 0f, to, toCapacity, (int)matter);

    /// <summary>Bay to bay: everything, kind after kind in Matter order.</summary>
    public static Transfer OfAllMatter(PartState from, PartState to, float toCapacity) =>
        new Transfer(Kind.Matter, from, 0f, to, toCapacity, -1);

    /// <summary>Battery to battery.</summary>
    public static Transfer OfCharge(PartState from, float fromCapacity, PartState to, float toCapacity) =>
        new Transfer(Kind.Charge, from, fromCapacity, to, toCapacity, -1);

    /// <summary>Moves one step's worth; returns how much moved. Sets Done when it can move no more.</summary>
    public float Step(float dt)
    {
        if (Done) return 0f;
        if (ReferenceEquals(from, to) || !(dt > 0f)) { Done = true; return 0f; }
        float moved = What == Kind.Matter ? StepMatter(MatterRate * dt) : StepCharge(ChargeRate * dt);
        Moved += moved;
        if (moved <= Epsilon) Done = true;
        else if (What == Kind.Matter ? SourceEmptyOrDestinationFull() : ChargeFinished()) Done = true;
        return moved;
    }

    float StepMatter(float budget)
    {
        float room = Math.Max(0f, toCapacity - to.Used);
        budget = Math.Min(budget, room);
        if (!(budget > 0f) || from.Matter == null) return 0f;
        if (to.Matter == null) to.Matter = new float[ShipStorage.MatterCount];
        float movedTotal = 0f;
        int first = matter >= 0 ? matter : 0, last = matter >= 0 ? matter : ShipStorage.MatterCount - 1;
        for (int i = first; i <= last && budget > 0f; i++)
        {
            float got = Math.Min(budget, from.Matter[i]);
            if (got <= 0f) continue;
            from.Matter[i] -= got;
            if (from.Matter[i] < 1e-5f) from.Matter[i] = 0f;
            to.Matter[i] += got;
            budget -= got; movedTotal += got;
        }
        return movedTotal;
    }

    bool SourceEmptyOrDestinationFull()
    {
        bool sourceEmpty = true;
        if (from.Matter != null)
        {
            if (matter >= 0) sourceEmpty = from.Matter[matter] <= 0f;
            else sourceEmpty = from.Used <= 0f;
        }
        return sourceEmpty || toCapacity - to.Used < Epsilon;
    }

    float StepCharge(float budget)
    {
        float have = Math.Max(0f, from.ChargeKJ < 0f ? fromCapacity : from.ChargeKJ);
        if (from.ChargeKJ < 0f) from.ChargeKJ = have;
        if (to.ChargeKJ < 0f) to.ChargeKJ = toCapacity;
        float room = Math.Max(0f, toCapacity - to.ChargeKJ);
        float got = Math.Min(budget, Math.Min(have, room));
        if (!(got > 0f)) return 0f;
        from.ChargeKJ = Math.Max(0f, from.ChargeKJ - got);
        to.ChargeKJ = Math.Min(toCapacity, to.ChargeKJ + got);
        return got;
    }

    bool ChargeFinished() => from.ChargeKJ <= Epsilon || toCapacity - to.ChargeKJ < Epsilon;
}
