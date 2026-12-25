using System;
using System.Collections.Generic;

/// <summary>
/// Cuts a part's model into the pieces a Builder drone brings one by one (PartAssembler). A model is made of many separate solids (beams, plates, bolts)
/// joined in one mesh per material; this finds them by their shared corners and groups them, smallest into its nearest neighbour, until there are few enough
/// to watch and none is a stray bolt.
/// </summary>
public static class PieceSplit
{
    /// <summary>The most pieces one mesh (one material of a part) is cut into. A part has up to seven meshes.</summary>
    public const int MostPieces = 10;
    /// <summary>A piece smaller than this share of the mesh joins its neighbour, if there is one near.</summary>
    public const float SmallShare = 0.18f;
    const float NearShare = 0.25f, Weld = 1e-4f;

    sealed class Group
    {
        public Vec3 Min, Max;
        public int Into = -1;
        public Vec3 Centre => (Min + Max) * 0.5f;
        public float Size => (Max - Min).Magnitude;
    }

    /// <summary>The piece (0 to Count - 1) each triangle of the mesh belongs to.</summary>
    public static int[] Split(IReadOnlyList<Vec3> vertices, IReadOnlyList<int> triangles, out int count, int most = MostPieces)
    {
        int faces = triangles.Count / 3;
        var result = new int[faces];
        count = 0;
        if (faces == 0) return result;

        // Corners at the same place are one corner: a flat-shaded model has several there.
        var parent = new int[vertices.Count];
        var seen = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < parent.Length; i++)
        {
            Vec3 v = vertices[i];
            var key = ((int)Math.Round(v.X / Weld), (int)Math.Round(v.Y / Weld), (int)Math.Round(v.Z / Weld));
            if (seen.TryGetValue(key, out int first)) parent[i] = first;
            else { parent[i] = i; seen[key] = i; }
        }
        int Root(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
        for (int f = 0; f < faces; f++)
        {
            int a = Root(triangles[f * 3]);
            parent[Root(triangles[f * 3 + 1])] = a;
            parent[Root(triangles[f * 3 + 2])] = Root(a);
        }

        var solidOf = new Dictionary<int, int>();
        var groups = new List<Group>();
        Vec3 min = vertices[triangles[0]], max = min;
        for (int f = 0; f < faces; f++)
        {
            int root = Root(triangles[f * 3]);
            if (!solidOf.TryGetValue(root, out int solid))
            {
                solidOf[root] = solid = groups.Count;
                Vec3 at = vertices[triangles[f * 3]];
                groups.Add(new Group { Min = at, Max = at });
            }
            result[f] = solid;
            Group g = groups[solid];
            for (int c = 0; c < 3; c++)
            {
                Vec3 v = vertices[triangles[f * 3 + c]];
                g.Min = Least(g.Min, v); g.Max = Most(g.Max, v);
                min = Least(min, v); max = Most(max, v);
            }
        }

        // The smallest joins its nearest, over and over, while there are too many or it is too small to be seen on its own.
        float whole = Math.Max(1e-6f, (max - min).Magnitude);
        var live = new List<int>();
        for (int i = 0; i < groups.Count; i++) live.Add(i);
        var settled = new HashSet<int>();
        while (live.Count > 1)
        {
            bool tooMany = live.Count > Math.Max(1, most);
            int small = -1;
            foreach (int i in live) if ((tooMany || !settled.Contains(i)) && (small < 0 || groups[i].Size < groups[small].Size)) small = i;
            if (small < 0 || (!tooMany && groups[small].Size >= whole * SmallShare)) break;
            int near = -1;
            float best = float.MaxValue;
            foreach (int i in live)
            {
                if (i == small) continue;
                float d = Gap(groups[small], groups[i]) + 0.25f * (groups[small].Centre - groups[i].Centre).Magnitude;
                if (d < best) { best = d; near = i; }
            }
            if (!tooMany && best > whole * NearShare) { settled.Add(small); continue; } // far from everything: it stays a piece of its own
            groups[near].Min = Least(groups[near].Min, groups[small].Min);
            groups[near].Max = Most(groups[near].Max, groups[small].Max);
            groups[small].Into = near;
            live.Remove(small);
            settled.Remove(near);
        }

        var number = new int[groups.Count];
        for (int i = 0; i < live.Count; i++) number[live[i]] = i;
        for (int f = 0; f < faces; f++)
        {
            int g = result[f];
            while (groups[g].Into >= 0) g = groups[g].Into;
            result[f] = number[g];
        }
        count = live.Count;
        return result;
    }

    static Vec3 Least(Vec3 a, Vec3 b) => new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    static Vec3 Most(Vec3 a, Vec3 b) => new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    /// <summary>How far apart two boxes are (0 when they touch).</summary>
    static float Gap(Group a, Group b)
    {
        float Axis(float aMin, float aMax, float bMin, float bMax) => Math.Max(0f, Math.Max(aMin - bMax, bMin - aMax));
        return new Vec3(Axis(a.Min.X, a.Max.X, b.Min.X, b.Max.X), Axis(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y), Axis(a.Min.Z, a.Max.Z, b.Min.Z, b.Max.Z)).Magnitude;
    }

    /// <summary>How long one piece flies from the drone to its place, in seconds, when the whole job takes this long.</summary>
    public static float FlySeconds(float jobSeconds) => Math.Max(0.2f, Math.Min(1.6f, jobSeconds * 0.2f));
}
