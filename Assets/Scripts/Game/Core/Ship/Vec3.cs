using System;

/// <summary>A float 3-vector for the ship maths (Stardust.Core has no Unity types). Metres, newtons or whatever the caller says.</summary>
public readonly struct Vec3 : IEquatable<Vec3>
{
    public readonly float X, Y, Z;

    public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
    public Vec3(Int3 v) { X = v.X; Y = v.Y; Z = v.Z; }

    public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);

    public float this[int axis] => axis == 0 ? X : axis == 1 ? Y : Z;

    public float Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;
    public Vec3 Cross(Vec3 o) => new Vec3(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
    public float SqrMagnitude => Dot(this);
    public float Magnitude => (float)Math.Sqrt(SqrMagnitude);
    public Vec3 Normalized { get { float m = Magnitude; return m > 1e-9f ? this * (1f / m) : Zero; } }

    public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, float k) => new Vec3(a.X * k, a.Y * k, a.Z * k);
    public static Vec3 operator *(float k, Vec3 a) => a * k;
    public static bool operator ==(Vec3 a, Vec3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;
    public static bool operator !=(Vec3 a, Vec3 b) => !(a == b);

    public bool Equals(Vec3 o) => this == o;
    public override bool Equals(object obj) => obj is Vec3 o && this == o;
    public override int GetHashCode() => unchecked((X.GetHashCode() * 397) ^ (Y.GetHashCode() * 17) ^ Z.GetHashCode());
    public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
}
