using System;

/// <summary>Where a cargo bay's doors are in their travel.</summary>
public enum DoorState
{
    Closed,
    Opening,
    Open,
    Closing,
}

/// <summary>
/// One cargo bay's doors as a small machine: they take TravelSeconds to open or close, and they only collide while fully closed (none
/// while moving or open). Open runs from 0 (closed) to 1 (open). Set says which way they should go; Step moves them (the caller only
/// steps while the bay is powered). Plain C#, tested in EditMode.
/// </summary>
public sealed class CargoDoor
{
    /// <summary>Seconds the doors take to go all the way open or closed.</summary>
    public const float TravelSeconds = 1f;

    /// <summary>0 closed to 1 open.</summary>
    public float Open { get; private set; }
    /// <summary>The way they are asked to go: true open, false closed.</summary>
    public bool WantsOpen { get; private set; }

    public bool IsClosed => Open <= 0f;
    public bool IsOpen => Open >= 1f;

    public DoorState State => WantsOpen ? (IsOpen ? DoorState.Open : DoorState.Opening) : (IsClosed ? DoorState.Closed : DoorState.Closing);

    /// <summary>They are heading somewhere they haven't reached.</summary>
    public bool Moving => WantsOpen ? !IsOpen : !IsClosed;

    /// <summary>They block bodies: fully closed and asked to stay so.</summary>
    public bool Collides => IsClosed && !WantsOpen;

    /// <summary>Asks them to open or close from wherever they are.</summary>
    public void Set(bool open) => WantsOpen = open;

    /// <summary>Moves them toward where they are asked to go. True when they reached closed on this step.</summary>
    public bool Step(float dt)
    {
        if (dt <= 0f) return false;
        float step = dt / TravelSeconds;
        if (WantsOpen) { Open = Math.Min(1f, Open + step); return false; }
        if (Open <= 0f) return false;
        Open = Math.Max(0f, Open - step);
        return Open <= 0f;
    }
}
