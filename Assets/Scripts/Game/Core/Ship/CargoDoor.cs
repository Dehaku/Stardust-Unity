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
/// One cargo bay's doors as a small machine: they take OpenSeconds to open and CloseSeconds to close (the game sets these to its door
/// sounds' lengths), and they only collide while fully closed (none while moving or open). Open runs from 0 (closed) to 1 (open). Set says
/// which way they should go; Step moves them (the caller only steps while the bay is powered). Plain C#, tested in EditMode.
/// </summary>
public sealed class CargoDoor
{
    /// <summary>Seconds the doors take to go all the way open or closed when nothing else is set.</summary>
    public const float DefaultTravelSeconds = 1f;

    /// <summary>Seconds from fully closed to fully open.</summary>
    public float OpenSeconds { get; private set; } = DefaultTravelSeconds;
    /// <summary>Seconds from fully open to fully closed.</summary>
    public float CloseSeconds { get; private set; } = DefaultTravelSeconds;

    /// <summary>Sets the travel times (at least a tenth of a second each).</summary>
    public void SetTimes(float openSeconds, float closeSeconds)
    {
        OpenSeconds = Math.Max(0.1f, openSeconds);
        CloseSeconds = Math.Max(0.1f, closeSeconds);
    }

    /// <summary>How far through its current travel the door is, 0 to 1: Open when opening, 1 - Open when closing.</summary>
    public float TravelDone => WantsOpen ? Open : 1f - Open;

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

    /// <summary>Puts them at once fully open or fully closed (a load: the door was open when the game was saved).</summary>
    public void Snap(bool open) { WantsOpen = open; Open = open ? 1f : 0f; }

    /// <summary>Asks them to open or close from wherever they are.</summary>
    public void Set(bool open) => WantsOpen = open;

    /// <summary>Moves them toward where they are asked to go. True when they reached closed on this step.</summary>
    public bool Step(float dt)
    {
        if (dt <= 0f) return false;
        if (WantsOpen) { Open = Math.Min(1f, Open + dt / OpenSeconds); return false; }
        if (Open <= 0f) return false;
        Open = Math.Max(0f, Open - dt / CloseSeconds);
        return Open <= 0f;
    }
}
