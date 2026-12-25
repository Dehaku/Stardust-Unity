using System;
using System.Collections.Generic;

/// <summary>
/// What the council gives for the First Hour's craft goal: the tier 1 blueprints of the Sensor Array and the Drill, and the raw elements they are made
/// from (not the finished materials: the Fabricator and the Assembler make those). The amounts follow the recipes, with a little over.
/// </summary>
public static class CouncilGift
{
    public static readonly PartKind[] Parts = { PartKind.SensorArray, PartKind.Drill };

    /// <summary>The machines the parts take: what the goals before it have the player buy and build.</summary>
    public static readonly PartKind[] Machines = { PartKind.Factory, PartKind.Fabricator, PartKind.Assembler };

    /// <summary>How much more than the recipes take is given.</summary>
    public const float Spare = 1.25f;

    /// <summary>The elements to give, each in whole Mass.</summary>
    public static List<KeyValuePair<Matter, float>> Elements()
    {
        var sums = new Dictionary<Matter, float>();
        foreach (PartKind kind in Parts)
            foreach (RecipePart p in PartRecipes.For(kind)) AddRaw(p.Matter, p.Share * new PartType(kind, 1).Mass, sums);
        var list = new List<KeyValuePair<Matter, float>>();
        foreach (KeyValuePair<Matter, float> kv in sums) list.Add(new KeyValuePair<Matter, float>(kv.Key, (float)Math.Ceiling(kv.Value * Spare)));
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        return list;
    }

    /// <summary>The Mass of all of it.</summary>
    public static float Mass()
    {
        float sum = 0f;
        foreach (KeyValuePair<Matter, float> kv in Elements()) sum += kv.Value;
        return sum;
    }

    /// <summary>Adds what a matter is made from, down to what nothing makes.</summary>
    static void AddRaw(Matter m, float mass, Dictionary<Matter, float> into)
    {
        Recipe made = Recipes.For(m);
        if (made == null) { into.TryGetValue(m, out float have); into[m] = have + mass; return; }
        foreach (RecipePart p in made.Parts) AddRaw(p.Matter, mass * p.Share / made.TotalShare, into);
    }
}
