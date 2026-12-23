using System;

/// <summary>
/// The numbers behind the Ooze beam (PARTS.md): a beam that, on a body, follows the vein of the element it hit and melts just that element out of
/// it into the cargo. A beam's tier is its block count; its reach and rate grow with it.
/// </summary>
public static class OozeRules
{
    /// <summary>How far the beam reaches, in metres (and how far its lock holds).</summary>
    public const float Range = 60f;
    /// <summary>The Mass a one-block beam melts out a second.</summary>
    public const float RatePerBlock = 4f;
    /// <summary>The power a beam draws while melting, per block, in kW (PARTS.md: 500 kW).</summary>
    public const float PowerPerBlockKW = 500f;
    /// <summary>The Organic Goo a beam burns while it melts, per block, a second.</summary>
    public const float GooPerBlockPerSecond = 0.1f;
    /// <summary>Most voxels one lock follows.</summary>
    public const int MaxVoxels = 40000;

    /// <summary>How far from the point it hit the beam follows the vein, in metres (8 at tier 1).</summary>
    public static float ReachFor(int blocks) => 8f * (float)Math.Pow(Math.Max(1, blocks), 1.0 / 3.0);

    /// <summary>The Organic Goo a beam of this many blocks burns in dt seconds of melting.</summary>
    public static float GooUse(int blocks, float dt) => GooPerBlockPerSecond * Math.Max(1, blocks) * Math.Max(0f, dt);

    /// <summary>The Mass a beam of this many blocks melts out a second.</summary>
    public static float RateFor(int blocks) => RatePerBlock * Math.Max(1, blocks);

    /// <summary>
    /// A voxel holds more than the beam can bank (a second's melting): a planet's voxels are 25 m wide and hold 156,250 Mass. It is then paid out as it melts,
    /// and cut out once all of it has been; a smaller one is paid and cut out in one go.
    /// </summary>
    public static bool PaidInParts(float voxelMass, int blocks) => voxelMass > RateFor(blocks);

    /// <summary>How far the lock holds: the beam's reach, and past it half a voxel's corner to corner, since it follows voxel centres and a planet's lie deep.</summary>
    public static float LockRange(float voxelMetres) => Range + 0.87f * Math.Max(0f, voxelMetres);
}
