using System;

/// <summary>What one electricity user is doing, as of the last physics step.</summary>
public enum PowerState
{
    /// <summary>It asked for nothing.</summary>
    Idle,
    /// <summary>It asked and got its power.</summary>
    On,
    /// <summary>It asked and was refused: there wasn't enough.</summary>
    Short,
}

/// <summary>
/// The ship's electricity (PARTS.md): batteries store kJ up to a capacity, generators make kW, and the users (PowerUser) draw kW.
/// Each physics step the users call Draw once, in any order; then Step moves the stored energy by (generation - what was granted) x dt,
/// kept between 0 and the capacity.
///
/// Draw grants a user if the step's generation plus the stored energy can cover it after the users above it in priority
/// (Gyroscopes first, BuilderBays last), so when power is short the lower priorities lose first. Calls come in any order, so a user
/// can't be judged by who has called so far: the power the higher priorities asked for last step is held back for them (reserved)
/// until they call. A user already running may use the stored energy right down to empty; one that was off must find a couple of
/// seconds of its need in store before it starts again, so a dry battery doesn't flicker a user on and off every step.
/// Plain C#, no Unity types, so the rules are tested in EditMode.
/// </summary>
public sealed class PowerGrid : IPowerSource
{
    /// <summary>A user that was off restarts only if the store plus the generation could run it this many seconds.</summary>
    public const float RestartSeconds = 2f;

    static readonly int UserCount = Enum.GetValues(typeof(PowerUser)).Length;

    readonly float[] asked = new float[UserCount];       // kW asked for this step
    readonly float[] given = new float[UserCount];       // kW granted this step
    readonly float[] lastAsked = new float[UserCount];   // what the previous step asked for
    readonly bool[] lastGiven = new bool[UserCount];
    float usedThisStep, stored;
    bool filled;

    /// <summary>What the batteries hold at most, in kJ.</summary>
    public float Capacity { get; private set; }
    /// <summary>What the batteries hold now, in kJ (0 to Capacity).</summary>
    public float Stored { get => stored; set => stored = Math.Max(0f, Math.Min(Capacity, value)); }
    /// <summary>0 to 1: how full the batteries are (0 with none).</summary>
    public float Fraction => Capacity > 0f ? stored / Capacity : 0f;
    /// <summary>What the generators make, in kW.</summary>
    public float Generation { get; set; }
    /// <summary>What was drawn in the last step, in kW.</summary>
    public float Consumption { get; private set; }
    /// <summary>What the users asked for in the last step, in kW (more than Consumption when some were refused).</summary>
    public float Demand { get; private set; }
    /// <summary>The length of the last step, in seconds.</summary>
    public float StepSeconds { get; private set; } = 0.02f;

    /// <summary>
    /// Sets what the ship's parts give: the batteries' capacity (kJ) and the generation (kW, which the caller may change every step).
    /// The first call with a capacity fills the batteries (a new ship starts full); later the stored energy only drops to a smaller capacity.
    /// </summary>
    public void SetSources(float capacity, float generation)
    {
        Capacity = Math.Max(0f, capacity);
        Generation = Math.Max(0f, generation);
        if (!filled && Capacity > 0f) { stored = Capacity; filled = true; }
        stored = Math.Min(stored, Capacity);
    }

    /// <summary>What a user did in the last step.</summary>
    public PowerState StateOf(PowerUser user)
    {
        int i = (int)user;
        return lastAsked[i] <= 0f ? PowerState.Idle : lastGiven[i] ? PowerState.On : PowerState.Short;
    }

    /// <summary>What a user asked for in the last step, in kW.</summary>
    public float AskedBy(PowerUser user) => lastAsked[(int)user];

    /// <summary>Asks for kW this step. True: the user is powered and may run. False: it must stop (or wait). Call once per step while running.</summary>
    public bool Draw(PowerUser user, float kW)
    {
        int i = (int)user;
        if (kW <= 0f) return true;
        if (asked[i] > 0f) return given[i] > 0f; // already asked this step
        asked[i] = kW;

        float horizon = lastGiven[i] ? Math.Max(StepSeconds, 1e-4f) : RestartSeconds;
        float available = Generation + stored / horizon;
        float committed = usedThisStep;
        for (int higher = 0; higher < i; higher++)
            if (asked[higher] <= 0f) committed += lastAsked[higher]; // held back until they call
        if (kW > available - committed + 1e-3f) return false;
        given[i] = kW;
        usedThisStep += kW;
        return true;
    }

    /// <summary>Ends a physics step: moves the stored energy by what was made less what was granted, and starts the next step's books.</summary>
    public void Step(float dt)
    {
        if (dt <= 0f) return;
        StepSeconds = dt;
        Stored = stored + (Generation - usedThisStep) * dt;
        Consumption = usedThisStep;
        float demand = 0f;
        for (int i = 0; i < UserCount; i++)
        {
            lastAsked[i] = asked[i];
            lastGiven[i] = given[i] > 0f;
            demand += asked[i];
            asked[i] = given[i] = 0f;
        }
        Demand = demand;
        usedThisStep = 0f;
    }
}
