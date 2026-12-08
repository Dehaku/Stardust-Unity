using System;

/// <summary>
/// Smooth 3D value noise for the Charge launcher's blasts: the same seed and point always give the same number on every machine, and it
/// depends on nothing but its arguments (never on a Unity position), so a blast looks the same wherever the origin happens to be.
/// </summary>
public static class BlastNoise
{
    /// <summary>A hash of a seed folded to 32 bits, for use as a noise seed.</summary>
    public static uint Fold(ulong seed)
    {
        ulong mixed = SeedHash.Mix(seed);
        return (uint)(mixed ^ (mixed >> 32));
    }

    /// <summary>Noise in [-1, 1], smooth, with one lattice cell per unit. Scale the arguments to set the wavelength.</summary>
    public static float Value(uint seed, float x, float y, float z)
    {
        float fx = (float)Math.Floor(x), fy = (float)Math.Floor(y), fz = (float)Math.Floor(z);
        int ix = (int)fx, iy = (int)fy, iz = (int)fz;
        float tx = Fade(x - fx), ty = Fade(y - fy), tz = Fade(z - fz);

        float c000 = Corner(seed, ix, iy, iz), c100 = Corner(seed, ix + 1, iy, iz);
        float c010 = Corner(seed, ix, iy + 1, iz), c110 = Corner(seed, ix + 1, iy + 1, iz);
        float c001 = Corner(seed, ix, iy, iz + 1), c101 = Corner(seed, ix + 1, iy, iz + 1);
        float c011 = Corner(seed, ix, iy + 1, iz + 1), c111 = Corner(seed, ix + 1, iy + 1, iz + 1);

        float x00 = c000 + (c100 - c000) * tx, x10 = c010 + (c110 - c010) * tx;
        float x01 = c001 + (c101 - c001) * tx, x11 = c011 + (c111 - c011) * tx;
        float y0 = x00 + (x10 - x00) * ty, y1 = x01 + (x11 - x01) * ty;
        return y0 + (y1 - y0) * tz;
    }

    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    static float Corner(uint seed, int x, int y, int z)
    {
        unchecked
        {
            uint h = seed + (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2147483629u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h = (h ^ (h >> 16)) * 2246822519u;
            h ^= h >> 15;
            return (h & 0xFFFFFFu) / 8388607.5f - 1f;
        }
    }
}

/// <summary>
/// Where a local frame sits in another frame: an origin and three perpendicular unit axes (a rigid pose, no scale). Plain data so the
/// Charge launcher's shapes can be placed on a body, and tested, without Unity. A Unity Transform's position, right, up and forward fill it.
/// </summary>
public readonly struct Pose3
{
    public readonly Vec3 Origin, Right, Up, Forward;

    public Pose3(Vec3 origin, Vec3 right, Vec3 up, Vec3 forward) { Origin = origin; Right = right; Up = up; Forward = forward; }

    /// <summary>No move, no turn.</summary>
    public static readonly Pose3 Identity = new Pose3(Vec3.Zero, new Vec3(1f, 0f, 0f), new Vec3(0f, 1f, 0f), new Vec3(0f, 0f, 1f));

    /// <summary>A pose at this point with its Y axis along Up (the other two are any pair that complete it).</summary>
    public static Pose3 Facing(Vec3 origin, Vec3 up)
    {
        Vec3 y = up.Normalized;
        if (y.SqrMagnitude < 0.5f) y = new Vec3(0f, 1f, 0f);
        Vec3 helper = System.Math.Abs(y.Y) < 0.9f ? new Vec3(0f, 1f, 0f) : new Vec3(1f, 0f, 0f);
        Vec3 x = helper.Cross(y).Normalized;
        Vec3 z = y.Cross(x).Normalized;
        return new Pose3(origin, x, y, z);
    }

    /// <summary>A point in this pose's own frame, as it is in the outer frame.</summary>
    public Vec3 ToOuter(Vec3 local) => Origin + Right * local.X + Up * local.Y + Forward * local.Z;

    /// <summary>A point of the outer frame, in this pose's own frame.</summary>
    public Vec3 ToLocal(Vec3 outer)
    {
        Vec3 d = outer - Origin;
        return new Vec3(d.Dot(Right), d.Dot(Up), d.Dot(Forward));
    }

    /// <summary>A direction in this pose's own frame, as it points in the outer frame.</summary>
    public Vec3 DirectionToOuter(Vec3 local) => Right * local.X + Up * local.Y + Forward * local.Z;
}

