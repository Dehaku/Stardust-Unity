/// <summary>
/// Where placed parts come from and removed parts go: the player's part inventory. ShipAssembly takes a part when it is placed
/// (or pasted), gives it back when a scaffold is cancelled, and gives it back when a drone brings a removed part home. With no
/// supply set (null) parts are free and unlimited (creative).
/// </summary>
public interface IPartSupply
{
    /// <summary>How many of this kind are held.</summary>
    int Count(PartKind kind);
    /// <summary>Takes count of this kind if that many are held; otherwise takes none and returns false.</summary>
    bool TryTake(PartKind kind, int count = 1);
    /// <summary>Adds count of this kind.</summary>
    void Give(PartKind kind, int count = 1);
}

/// <summary>The ship's electricity users, highest priority first: when power runs short the lowest go off first.</summary>
public enum PowerUser
{
    Gyroscopes,
    TractorBeam,
    Grinder,
    BuilderBays,
}

/// <summary>
/// The ship's electricity, for the parts that use it. A user calls Draw once per physics step (FixedUpdate) while it wants to run,
/// with what it draws in kW; true means it is powered this step and may run, false means it must stop (or wait) this step.
/// With no power source set (null) everything runs.
/// </summary>
public interface IPowerSource
{
    bool Draw(PowerUser user, float kW);
}
