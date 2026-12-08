using System;

/// <summary>
/// Hashes whole numbers into well-mixed 64-bit values (SplitMix64). Generation uses this instead of System.Random so the same galaxy seed
/// gives the same galaxy on every machine and every run, and so any cell's values depend only on its own coordinates, never on what was
/// generated before it.
/// </summary>
public static class SeedHash
{
    public static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Folds another number into a hash.</summary>
    public static ulong Combine(ulong hash, long value) => Mix(hash ^ (Mix(unchecked((ulong)value)) + 0x632BE59BD9B4E019UL + (hash << 6) + (hash >> 2)));

    public static ulong Hash(long seed, long a) => Combine(Mix(unchecked((ulong)seed)), a);
    public static ulong Hash(long seed, long a, long b) => Combine(Hash(seed, a), b);
    public static ulong Hash(long seed, long a, long b, long c) => Combine(Hash(seed, a, b), c);
    public static ulong Hash(long seed, long a, long b, long c, long d) => Combine(Hash(seed, a, b, c), d);

    /// <summary>A hash as a number in [0, 1).</summary>
    public static double Unit(ulong hash) => (hash >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>Floor division for whole numbers (rounds toward minus infinity, so sector -1 divides into cell -1, not 0).</summary>
    public static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
    }

    /// <summary>The remainder that goes with FloorDiv: always in [0, b) for a positive b.</summary>
    public static long FloorMod(long a, long b) => a - FloorDiv(a, b) * b;
}

/// <summary>A small deterministic random stream (SplitMix64). Seed it from a SeedHash and draw values in a fixed order.</summary>
public struct Rng
{
    ulong state;

    public Rng(ulong seed) { state = seed; }

    public ulong NextULong()
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A number in [0, 1).</summary>
    public double NextDouble() => SeedHash.Unit(NextULong());

    /// <summary>A number in [min, max).</summary>
    public double Range(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>A whole number in [min, max).</summary>
    public int Range(int min, int max) => min + (int)(NextDouble() * (max - min));

    /// <summary>True with this probability.</summary>
    public bool Chance(double probability) => NextDouble() < probability;

    /// <summary>A random direction (length 1).</summary>
    public Double3 Direction()
    {
        double z = Range(-1.0, 1.0);
        double angle = Range(0.0, 2.0 * Math.PI);
        double r = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
        return new Double3(r * Math.Cos(angle), r * Math.Sin(angle), z);
    }
}
