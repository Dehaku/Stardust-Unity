/// <summary>
/// Which ship of a docked group build mode works on, kept steady: where two ships' faces meet the cursor's ray can fall on one and then the other from
/// frame to frame, so another ship has to be under the cursor for a moment before it takes over. Plain C#, tested in EditMode.
/// </summary>
public sealed class SteadyPick
{
    /// <summary>How long another ship is pointed at before it is the one being built on, in seconds.</summary>
    public const float Seconds = 0.12f;

    bool waiting;
    int ship;
    float since;

    /// <summary>The cursor is on the ship being built on, or on none: the wait starts over.</summary>
    public void Reset() => waiting = false;

    /// <summary>
    /// The cursor is on another ship. True when it takes over now: at once when nothing was pointed at just before (nothing can flicker then), else after
    /// Seconds on that same ship without a break.
    /// </summary>
    public bool Switch(int other, bool pointedBefore, float now)
    {
        if (!pointedBefore) { waiting = false; return true; }
        if (!waiting || ship != other || now < since) { waiting = true; ship = other; since = now; return false; }
        if (now - since < Seconds) return false;
        waiting = false;
        return true;
    }
}
