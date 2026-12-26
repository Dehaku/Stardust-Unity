using System;

/// <summary>
/// Which way a ship points: where its own right (X), up (Y) and forward (Z) are in some outer frame (the world's, or another ship's). Plain C#,
/// so the autopilot's rules and their tests share it; the game turns it from and into a Quaternion at the edge.
/// </summary>
public readonly struct Axes
{
    public readonly Vec3 X, Y, Z;
    public Axes(Vec3 x, Vec3 y, Vec3 z) { X = x; Y = y; Z = z; }
    public static Axes Identity => new Axes(new Vec3(1f, 0f, 0f), new Vec3(0f, 1f, 0f), new Vec3(0f, 0f, 1f));

    /// <summary>One of the 24 grid turns.</summary>
    public static Axes Of(Rot24 r) => new Axes(new Vec3(r.ColumnX), new Vec3(r.ColumnY), new Vec3(r.ColumnZ));

    /// <summary>A direction in the ship's own axes, in the outer frame.</summary>
    public Vec3 Out(Vec3 v) => X * v.X + Y * v.Y + Z * v.Z;

    /// <summary>A direction in the outer frame, in the ship's own axes.</summary>
    public Vec3 In(Vec3 v) => new Vec3(X.Dot(v), Y.Dot(v), Z.Dot(v));

    /// <summary>These axes, given in Inner's frame, in the outer frame Inner is given in.</summary>
    public static Axes Join(in Axes inner, in Axes these) => new Axes(inner.Out(these.X), inner.Out(these.Y), inner.Out(these.Z));

    /// <summary>These axes (outer frame) as seen from inside Frame.</summary>
    public static Axes Within(in Axes frame, in Axes these) => new Axes(frame.In(these.X), frame.In(these.Y), frame.In(these.Z));

    /// <summary>Nose along Forward, the top as near Up as that allows.</summary>
    public static Axes Look(Vec3 forward, Vec3 up)
    {
        Vec3 z = forward.Normalized;
        if (z == Vec3.Zero) return Identity;
        Vec3 x = up.Cross(z);
        if (x.Magnitude < 1e-3f) x = new Vec3(1f, 0f, 0f).Cross(z).Magnitude > 0.1f ? new Vec3(1f, 0f, 0f).Cross(z) : new Vec3(0f, 1f, 0f).Cross(z);
        x = x.Normalized;
        return new Axes(x, z.Cross(x), z);
    }

    /// <summary>The turn from these axes to others, as a rotation vector in the ship's own axes (radians about each).</summary>
    public Vec3 TurnTo(in Axes to)
    {
        // The turn as a matrix in the ship's own axes: its columns are the wanted axes.
        Vec3 c0 = In(to.X), c1 = In(to.Y), c2 = In(to.Z);
        float cos = Math.Max(-1f, Math.Min(1f, (c0.X + c1.Y + c2.Z - 1f) * 0.5f));
        var s = new Vec3(c1.Z - c2.Y, c2.X - c0.Z, c0.Y - c1.X); // 2 sin(angle) times the axis
        float angle = (float)Math.Acos(cos);
        if (angle < 1e-4f) return s * 0.5f;
        if (angle < 3.1f) return s.Normalized * angle;
        // About half a turn: the sine says nothing, the axis comes from the diagonal.
        var a = new Vec3((float)Math.Sqrt(Math.Max(0f, (c0.X + 1f) * 0.5f)), (float)Math.Sqrt(Math.Max(0f, (c1.Y + 1f) * 0.5f)), (float)Math.Sqrt(Math.Max(0f, (c2.Z + 1f) * 0.5f)));
        if (a.X >= a.Y && a.X >= a.Z) a = new Vec3(a.X, c0.Y + c1.X < 0f ? -a.Y : a.Y, c0.Z + c2.X < 0f ? -a.Z : a.Z);
        else if (a.Y >= a.Z) a = new Vec3(c0.Y + c1.X < 0f ? -a.X : a.X, a.Y, c1.Z + c2.Y < 0f ? -a.Z : a.Z);
        else a = new Vec3(c0.Z + c2.X < 0f ? -a.X : a.X, c1.Z + c2.Y < 0f ? -a.Y : a.Y, a.Z);
        a = a.Normalized;
        return (s.Dot(a) < 0f ? -a : a) * angle;
    }

    /// <summary>The angle between two sets of axes, in degrees.</summary>
    public static float Degrees(in Axes a, in Axes b) => a.TurnTo(b).Magnitude * (float)(180.0 / Math.PI);

    /// <summary>The same facing with its axes one long and square to each other again (rounding builds up when they are turned step by step).</summary>
    public Axes Squared() => Look(Z, Y);
}
