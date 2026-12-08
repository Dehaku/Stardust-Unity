using System;

/// <summary>A vector in doubles: offsets and distances in metres that need more precision than a float (see GalacticPosition).</summary>
public readonly struct Double3 : IEquatable<Double3>
{
    public readonly double X, Y, Z;

    public Double3(double x, double y, double z) { X = x; Y = y; Z = z; }

    public static readonly Double3 Zero = new Double3(0, 0, 0);

    public static Double3 operator +(Double3 a, Double3 b) => new Double3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Double3 operator -(Double3 a, Double3 b) => new Double3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Double3 operator -(Double3 a) => new Double3(-a.X, -a.Y, -a.Z);
    public static Double3 operator *(Double3 a, double s) => new Double3(a.X * s, a.Y * s, a.Z * s);
    public static Double3 operator *(double s, Double3 a) => a * s;
    public static Double3 operator /(Double3 a, double s) => new Double3(a.X / s, a.Y / s, a.Z / s);

    public double SqrLength => X * X + Y * Y + Z * Z;
    public double Length => Math.Sqrt(SqrLength);
    public double Dot(Double3 b) => X * b.X + Y * b.Y + Z * b.Z;
    /// <summary>This vector scaled to length 1, or zero when it has no length.</summary>
    public Double3 Normalized { get { double l = Length; return l > 0 ? this / l : Zero; } }
    /// <summary>The largest of the three components' sizes.</summary>
    public double MaxAbs => Math.Max(Math.Abs(X), Math.Max(Math.Abs(Y), Math.Abs(Z)));

    public bool Equals(Double3 o) => X == o.X && Y == o.Y && Z == o.Z;
    public override bool Equals(object obj) => obj is Double3 o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    public static bool operator ==(Double3 a, Double3 b) => a.Equals(b);
    public static bool operator !=(Double3 a, Double3 b) => !a.Equals(b);
    public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
}

/// <summary>Three 64-bit whole numbers: a sector's index along each axis (see GalacticPosition).</summary>
public readonly struct Long3 : IEquatable<Long3>
{
    public readonly long X, Y, Z;

    public Long3(long x, long y, long z) { X = x; Y = y; Z = z; }

    public static readonly Long3 Zero = new Long3(0, 0, 0);

    public static Long3 operator +(Long3 a, Long3 b) => new Long3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Long3 operator -(Long3 a, Long3 b) => new Long3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public bool Equals(Long3 o) => X == o.X && Y == o.Y && Z == o.Z;
    public override bool Equals(object obj) => obj is Long3 o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    public static bool operator ==(Long3 a, Long3 b) => a.Equals(b);
    public static bool operator !=(Long3 a, Long3 b) => !a.Equals(b);
    public override string ToString() => $"({X}, {Y}, {Z})";
}
