using System;

/// <summary>
/// One of the 24 orientations reached by turning a part in 90° steps (the rotations that map the grid onto itself).
/// It is a signed permutation matrix with determinant +1, stored by index; index 0 is "no turn". A part is built facing +Z
/// (a thruster pushes along +Z, the grinder's zone and the tractor's beam point along +Z, the solar panel faces +Z); this turns that
/// into the direction it faces on the ship. Plain C#, no Unity types.
/// </summary>
public readonly struct Rot24 : IEquatable<Rot24>
{
    public const int Count = 24;

    public readonly int Index;

    Rot24(int index) { Index = index; }

    public static Rot24 Identity => new Rot24(0);
    /// <summary>The orientation with this index (wrapped into 0 to 23).</summary>
    public static Rot24 FromIndex(int index) => new Rot24(((index % Count) + Count) % Count);

    /// <summary>Where the part's own X axis points on the ship.</summary>
    public Int3 ColumnX => Tables.ColX[Index];
    /// <summary>Where the part's own Y axis points on the ship.</summary>
    public Int3 ColumnY => Tables.ColY[Index];
    /// <summary>Where the part's own Z axis (its facing) points on the ship.</summary>
    public Int3 ColumnZ => Tables.ColZ[Index];

    /// <summary>Turns a vector from the part's own frame into the ship's.</summary>
    public Int3 Rotate(Int3 v) => ColumnX * v.X + ColumnY * v.Y + ColumnZ * v.Z;

    public Vec3 Rotate(Vec3 v) => new Vec3(ColumnX) * v.X + new Vec3(ColumnY) * v.Y + new Vec3(ColumnZ) * v.Z;

    /// <summary>The size a part of this size takes up once turned: whole cells along each of the ship's axes.</summary>
    public Int3 Footprint(Int3 size) => Rotate(size).Abs();

    public Rot24 Inverse => new Rot24(Tables.Inv[Index]);

    /// <summary>This turn, then another: the result of applying this and afterwards <paramref name="next"/>.</summary>
    public Rot24 Then(Rot24 next) => new Rot24(Tables.Compose[Index * Count + next.Index]);

    /// <summary>A turn of quarterTurns x 90° about a ship axis (a unit vector such as +Y or -Z), right-handed.</summary>
    public static Rot24 About(Int3 axis, int quarterTurns)
    {
        int turns = ((quarterTurns % 4) + 4) % 4;
        Rot24 r = Identity;
        for (int i = 0; i < turns; i++) r = r.Then(new Rot24(Tables.Find(Quarter(axis, Int3.Right), Quarter(axis, Int3.Up), Quarter(axis, Int3.Forward))));
        return r;
    }

    /// <summary>The first orientation that makes a part face a ship direction (a unit axis vector), e.g. for placing a thruster that pushes up.</summary>
    public static Rot24 Facing(Int3 direction)
    {
        for (int i = 0; i < Count; i++) if (Tables.ColZ[i] == direction) return new Rot24(i);
        throw new ArgumentException($"{direction} is not an axis direction", nameof(direction));
    }

    /// <summary>This orientation turned a further quarter turn about a ship-frame axis (what the build ghost's rotate keys do).</summary>
    public Rot24 Turned(Int3 axis, int quarterTurns = 1) => Then(About(axis, quarterTurns));

    /// <summary>
    /// This orientation reflected across the ship's left-right plane (X becomes -X). A reflection isn't a turn, so the result is the turn
    /// whose facing (Z) and up (Y) are the reflected facing and up; its own X then comes out the other way round from a true reflection.
    /// That is fine for every part there is (each looks the same either way round). Facing and up are axis directions at right angles,
    /// so such a turn always exists, whichever way the part faces (along X included).
    /// </summary>
    public Rot24 Mirrored()
    {
        Int3 up = MirrorX(ColumnY), forward = MirrorX(ColumnZ);
        return new Rot24(Tables.Find(up.Cross(forward), up, forward));
    }

    static Int3 MirrorX(Int3 v) => new Int3(-v.X, v.Y, v.Z);

    // v turned 90° about the unit axis n, right-handed: n (n.v) + n x v.
    static Int3 Quarter(Int3 n, Int3 v) => n * n.Dot(v) + n.Cross(v);

    public bool Equals(Rot24 o) => Index == o.Index;
    public override bool Equals(object obj) => obj is Rot24 o && Index == o.Index;
    public override int GetHashCode() => Index;
    public static bool operator ==(Rot24 a, Rot24 b) => a.Index == b.Index;
    public static bool operator !=(Rot24 a, Rot24 b) => a.Index != b.Index;
    public override string ToString() => $"Rot24 #{Index} (x->{ColumnX}, y->{ColumnY}, z->{ColumnZ})";

    static class Tables
    {
        public static readonly Int3[] ColX = new Int3[Count];
        public static readonly Int3[] ColY = new Int3[Count];
        public static readonly Int3[] ColZ = new Int3[Count];
        public static readonly int[] Inv = new int[Count];
        public static readonly int[] Compose = new int[Count * Count];

        static Tables()
        {
            // The signed permutation matrices with determinant +1. Even permutations come with an even number of minus signs.
            int[][] perms = { new[] { 0, 1, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 0, 2, 1 }, new[] { 2, 1, 0 }, new[] { 1, 0, 2 } };
            Int3[] axes = { Int3.Right, Int3.Up, Int3.Forward };
            int n = 0;
            for (int p = 0; p < perms.Length; p++)
            {
                bool even = p < 3;
                for (int sx = 1; sx >= -1; sx -= 2)
                for (int sy = 1; sy >= -1; sy -= 2)
                for (int sz = 1; sz >= -1; sz -= 2)
                {
                    bool positive = sx * sy * sz > 0;
                    if (positive != even) continue;
                    ColX[n] = axes[perms[p][0]] * sx;
                    ColY[n] = axes[perms[p][1]] * sy;
                    ColZ[n] = axes[perms[p][2]] * sz;
                    n++;
                }
            }
            if (n != Count) throw new InvalidOperationException("Rot24: expected 24 rotations, made " + n);

            for (int a = 0; a < Count; a++)
            {
                for (int b = 0; b < Count; b++)
                    Compose[a * Count + b] = Find(Apply(b, ColX[a]), Apply(b, ColY[a]), Apply(b, ColZ[a]));
                // The inverse is the transpose: the rotation that brings the ship's axes back.
                Inv[a] = Find(new Int3(ColX[a].X, ColY[a].X, ColZ[a].X), new Int3(ColX[a].Y, ColY[a].Y, ColZ[a].Y), new Int3(ColX[a].Z, ColY[a].Z, ColZ[a].Z));
            }
        }

        static Int3 Apply(int index, Int3 v) => ColX[index] * v.X + ColY[index] * v.Y + ColZ[index] * v.Z;

        public static int Find(Int3 x, Int3 y, Int3 z)
        {
            for (int i = 0; i < Count; i++)
                if (ColX[i] == x && ColY[i] == y && ColZ[i] == z) return i;
            throw new InvalidOperationException($"Rot24: ({x}, {y}, {z}) is not one of the 24 rotations");
        }
    }
}
