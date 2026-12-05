/// <summary>
/// Where a grinder puts what it harvests (the ship's storage). The grinder asks how much room there is before
/// it removes any voxels, so a full sink stops the grinding instead of destroying Mass.
/// </summary>
public interface IHarvestSink
{
    /// <summary>Mass the sink can still take.</summary>
    float FreeCapacity { get; }
    /// <summary>True when there is (practically) no room left: the grinder stops removing voxels.</summary>
    bool IsFull { get; }
    /// <summary>Takes up to Amount of a kind of matter; returns how much was accepted.</summary>
    float Deposit(Matter matter, float amount);
}
