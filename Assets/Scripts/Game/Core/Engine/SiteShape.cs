using System;
using System.Collections.Generic;

/// <summary>
/// A mesh being put together from simple solids: corners, outward normals, texture places (in tiles) and triangles, in bands that each get a colour. Every
/// triangle is turned to face the way its corners' normals point (clockwise seen from outside, as Unity wants), so no shape can come out inside out.
/// Plain C#, so the engine site's shapes can be checked without Unity.
/// </summary>
public sealed class SiteShape
{
    public readonly List<Vec3> Points = new List<Vec3>(), Normals = new List<Vec3>();
    public readonly List<float> U = new List<float>(), V = new List<float>();
    /// <summary>The tag each corner was added with (the far model: which section it belongs to).</summary>
    public readonly List<int> Tags = new List<int>();
    public readonly List<List<int>> Bands = new List<List<int>>();

    /// <summary>Metres to one tile of the texture.</summary>
    public float Tile = 10f;
    /// <summary>What is added next is turned this far round the up axis (degrees), then moved by Shift, and its corners get this Tag.</summary>
    public float Turn;
    public Vec3 Shift;
    public int Tag;

    /// <summary>A point turned round the up axis as Unity's Euler(0, degrees, 0) turns it: forward (0, 0, 1) goes to (sin, 0, cos).</summary>
    public static Vec3 Turned(Vec3 p, float degrees)
    {
        double a = degrees * Math.PI / 180.0, s = Math.Sin(a), c = Math.Cos(a);
        return new Vec3((float)(p.X * c + p.Z * s), p.Y, (float)(p.Z * c - p.X * s));
    }

    int Corner(Vec3 p, Vec3 normal, float u, float v)
    {
        Points.Add(Turned(p, Turn) + Shift);
        Normals.Add(Turned(normal, Turn).Normalized);
        U.Add(u); V.Add(v); Tags.Add(Tag);
        return Points.Count - 1;
    }

    void Triangle(int band, int a, int b, int c)
    {
        while (Bands.Count <= band) Bands.Add(new List<int>());
        Vec3 face = (Points[b] - Points[a]).Cross(Points[c] - Points[a]);
        if (face.SqrMagnitude < 1e-10f) return; // two of its corners are one (on the axis)
        bool outward = face.Dot(Normals[a] + Normals[b] + Normals[c]) >= 0f;
        List<int> into = Bands[band];
        into.Add(a); into.Add(outward ? b : c); into.Add(outward ? c : b);
    }

    /// <summary>A flat face with corners in order round it (either way), convex.</summary>
    void Face(int band, Vec3 normal, params Vec3[] corners)
    {
        int first = Points.Count;
        foreach (Vec3 p in corners)
        {
            // Laid flat along the two axes the face lies most along.
            float x = Math.Abs(normal.X), y = Math.Abs(normal.Y), z = Math.Abs(normal.Z);
            if (y >= x && y >= z) Corner(p, normal, p.X / Tile, p.Z / Tile);
            else if (x >= z) Corner(p, normal, p.Z / Tile, p.Y / Tile);
            else Corner(p, normal, p.X / Tile, p.Y / Tile);
        }
        for (int i = 2; i < corners.Length; i++) Triangle(band, first, first + i - 1, first + i);
    }

    /// <summary>A place on a ring round the up axis: step s of sides.</summary>
    static Vec3 OnRing(float radius, float y, int s, int sides)
    {
        double a = s % sides * Math.PI * 2.0 / sides;
        return new Vec3((float)(Math.Sin(a) * radius), y, (float)(Math.Cos(a) * radius));
    }

    /// <summary>
    /// A profile turned round the up axis. Each point is (radius, height, the band of the face from here to the next point; under 0 leaves that face out).
    /// It runs counter-clockwise with the radius to the right and height up: the solid is on its left.
    /// </summary>
    public SiteShape Lathe(int sides, params (float r, float y, int band)[] profile)
    {
        for (int p = 0; p + 1 < profile.Length; p++)
        {
            (float r0, float y0, int band) = profile[p];
            (float r1, float y1, _) = profile[p + 1];
            if (band < 0) continue;
            float dr = r1 - r0, dy = y1 - y0, length = (float)Math.Sqrt(dr * dr + dy * dy);
            if (length < 1e-6f) continue;
            float outward = dy / length, up = -dr / length;
            bool flat = Math.Abs(up) > 0.7f;
            float around = Math.Max(1f, (float)Math.Round(Math.PI * (r0 + r1) / Tile)); // whole tiles, so it meets itself
            int first = Points.Count;
            for (int s = 0; s <= sides; s++)
            {
                Vec3 round = OnRing(1f, 0f, s, sides), n = new Vec3(round.X * outward, up, round.Z * outward);
                Vec3 a = OnRing(r0, y0, s, sides), b = OnRing(r1, y1, s, sides);
                float u = around * s / sides;
                Corner(a, n, flat ? a.X / Tile : u, flat ? a.Z / Tile : 0f);
                Corner(b, n, flat ? b.X / Tile : u, flat ? b.Z / Tile : length / Tile);
            }
            for (int s = 0; s < sides; s++)
            {
                int k = first + s * 2;
                Triangle(band, k, k + 2, k + 3);
                Triangle(band, k, k + 3, k + 1);
            }
        }
        return this;
    }

    /// <summary>A flat ring facing up, of slanted stripes in two bands by turns (sides is even). Its edges meet a Lathe's of as many sides exactly.</summary>
    public SiteShape Stripes(int sides, float inner, float outer, float y, int bandA, int bandB)
    {
        var up = new Vec3(0f, 1f, 0f);
        for (int s = 0; s < sides; s++)
            Face(s % 2 == 0 ? bandA : bandB, up, OnRing(inner, y, s, sides), OnRing(outer, y, s + 1, sides), OnRing(outer, y, s + 2, sides), OnRing(inner, y, s + 1, sides));
        return this;
    }

    public SiteShape Box(int band, Vec3 min, Vec3 max)
    {
        Vec3 At(int x, int y, int z) => new Vec3(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);
        for (int side = 0; side < 2; side++)
        {
            float sign = side * 2 - 1;
            Face(band, new Vec3(sign, 0f, 0f), At(side, 0, 0), At(side, 1, 0), At(side, 1, 1), At(side, 0, 1));
            Face(band, new Vec3(0f, sign, 0f), At(0, side, 0), At(1, side, 0), At(1, side, 1), At(0, side, 1));
            Face(band, new Vec3(0f, 0f, sign), At(0, 0, side), At(1, 0, side), At(1, 1, side), At(0, 1, side));
        }
        return this;
    }

    /// <summary>A convex outline (x, z), in order either way round, standing from Bottom to Top.</summary>
    public SiteShape Prism(int band, float bottom, float top, params (float x, float z)[] outline)
    {
        int n = outline.Length;
        float cx = 0f, cz = 0f;
        foreach ((float x, float z) in outline) { cx += x / n; cz += z / n; }
        var low = new Vec3[n];
        var high = new Vec3[n];
        for (int i = 0; i < n; i++) { low[i] = new Vec3(outline[i].x, bottom, outline[i].z); high[i] = new Vec3(outline[i].x, top, outline[i].z); }
        Face(band, new Vec3(0f, 1f, 0f), high);
        Face(band, new Vec3(0f, -1f, 0f), low);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var normal = new Vec3(outline[j].z - outline[i].z, 0f, outline[i].x - outline[j].x);
            if (normal.X * (outline[i].x - cx) + normal.Z * (outline[i].z - cz) < 0f) normal = -normal;
            Face(band, normal.Normalized, low[i], low[j], high[j], high[i]);
        }
        return this;
    }

    /// <summary>
    /// A grinding wheel along the x axis, as the ship's shredder has: a shaft with cutter discs side by side, each with hooked teeth, every disc turned a
    /// little on from the last. The hooks lead when it turns the negative way about x, which moves its -z side down. Band 0 is steel, band 1 the hooks' edges.
    /// </summary>
    public SiteShape Wheel(float length, float core, float root, float tip, int teeth, float discWide, float discEvery)
    {
        Vec3 Round(float x, double angle, float r) => new Vec3(x, (float)Math.Cos(angle) * r, (float)Math.Sin(angle) * r);
        const int shaftSides = 12;
        float half = length * 0.5f + 0.6f; // the shaft runs on into its bearings
        for (int s = 0; s < shaftSides; s++)
        {
            double a = s * Math.PI * 2.0 / shaftSides, b = (s + 1) % shaftSides * Math.PI * 2.0 / shaftSides, m = (s + 0.5) * Math.PI * 2.0 / shaftSides;
            Face(0, Round(0f, m, 1f), Round(-half, a, core), Round(half, a, core), Round(half, b, core), Round(-half, b, core));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            var end = new Vec3[shaftSides];
            for (int s = 0; s < shaftSides; s++) end[s] = Round(half * side, s * Math.PI * 2.0 / shaftSides, core);
            Face(0, new Vec3(side, 0f, 0f), end);
        }
        int discs = Math.Max(1, (int)Math.Floor((length - discWide) / discEvery + 1e-3) + 1);
        double pitch = Math.PI * 2.0 / teeth;
        for (int d = 0; d < discs; d++)
        {
            float x0 = (d - (discs - 1) * 0.5f) * discEvery - discWide * 0.5f, x1 = x0 + discWide;
            double turned = d * pitch * 0.37;
            // The disc under the teeth, then every tooth: up its front (which leans forward), along its top, and down its back to the foot of the next.
            double Foot(int k) => turned + (k % teeth + 0.12) * pitch;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? x0 : x1;
                var flat = new Vec3(side, 0f, 0f);
                var disc = new Vec3[teeth];
                for (int k = 0; k < teeth; k++) disc[k] = Round(x, Foot(k), root);
                Face(0, flat, disc);
                for (int k = 0; k < teeth; k++) Face(0, flat, Round(x, Foot(k), root), Round(x, turned + k * pitch, tip), Round(x, turned + (k + 0.36) * pitch, tip * 0.96f), Round(x, Foot(k + 1), root));
            }
            for (int k = 0; k < teeth; k++)
            {
                double front = turned + k * pitch, back = turned + (k + 0.36) * pitch;
                Across(1, x0, x1, Round(0f, Foot(k), root), Round(0f, front, tip));
                Across(1, x0, x1, Round(0f, front, tip), Round(0f, back, tip * 0.96f));
                Across(0, x0, x1, Round(0f, back, tip * 0.96f), Round(0f, Foot(k + 1), root));
            }
        }
        return this;
    }

    /// <summary>A face from x0 to x1 over the line from one point to the next (in the y, z plane, going round from y to z: outward is on its right).</summary>
    void Across(int band, float x0, float x1, Vec3 from, Vec3 to)
    {
        var normal = new Vec3(0f, to.Z - from.Z, from.Y - to.Y).Normalized;
        Face(band, normal, new Vec3(x0, from.Y, from.Z), new Vec3(x1, from.Y, from.Z), new Vec3(x1, to.Y, to.Z), new Vec3(x0, to.Y, to.Z));
    }
}
