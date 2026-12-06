using System;

/// <summary>
/// A cell of the ship's grid (or a size or direction in cells). 1 block = 1 m, on an integer grid local to the ship's root.
/// Plain C# so ship building can be tested without Unity.
/// </summary>
public readonly struct Int3 : IEquatable<Int3>
{
    public readonly int X, Y, Z;

    public Int3(int x, int y, int z) { X = x; Y = y; Z = z; }

    public static readonly Int3 Zero = new Int3(0, 0, 0);
    public static readonly Int3 One = new Int3(1, 1, 1);
    /// <summary>+X: the ship's right.</summary>
    public static readonly Int3 Right = new Int3(1, 0, 0);
    /// <summary>+Y: the ship's up.</summary>
    public static readonly Int3 Up = new Int3(0, 1, 0);
    /// <summary>+Z: the ship's forward (toward the grinder's harvest zone).</summary>
    public static readonly Int3 Forward = new Int3(0, 0, 1);

    /// <summary>The component on axis 0 (X), 1 (Y) or 2 (Z).</summary>
    public int this[int axis] => axis == 0 ? X : axis == 1 ? Y : Z;

    /// <summary>A copy with one axis's component replaced.</summary>
    public Int3 With(int axis, int value) => axis == 0 ? new Int3(value, Y, Z) : axis == 1 ? new Int3(X, value, Z) : new Int3(X, Y, value);

    public Int3 Abs() => new Int3(Math.Abs(X), Math.Abs(Y), Math.Abs(Z));
    /// <summary>X * Y * Z (the cell count of a size).</summary>
    public int Volume => X * Y * Z;
    public int Dot(Int3 o) => X * o.X + Y * o.Y + Z * o.Z;
    public Int3 Cross(Int3 o) => new Int3(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);

    public static Int3 operator +(Int3 a, Int3 b) => new Int3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Int3 operator -(Int3 a, Int3 b) => new Int3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Int3 operator -(Int3 a) => new Int3(-a.X, -a.Y, -a.Z);
    public static Int3 operator *(Int3 a, int k) => new Int3(a.X * k, a.Y * k, a.Z * k);
    public static bool operator ==(Int3 a, Int3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;
    public static bool operator !=(Int3 a, Int3 b) => !(a == b);

    public static Int3 Min(Int3 a, Int3 b) => new Int3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    public static Int3 Max(Int3 a, Int3 b) => new Int3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    public bool Equals(Int3 o) => this == o;
    public override bool Equals(object obj) => obj is Int3 o && this == o;
    public override int GetHashCode() => unchecked((X * 73856093) ^ (Y * 19349663) ^ (Z * 83492791));
    public override string ToString() => $"({X}, {Y}, {Z})";
}
