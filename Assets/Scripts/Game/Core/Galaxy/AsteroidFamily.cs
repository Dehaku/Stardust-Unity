using System;
using System.Collections.Generic;

/// <summary>
/// The parent of one asteroid field. Every asteroid in the field is a child of it: they share its natural material and its elements (so a
/// titanium-rich field is titanium-rich all through), its look, and its bias toward small or big rocks. Each asteroid then varies a little
/// (see AsteroidMakeup). The makeup follows BODIES.md: one natural material (regolith, water ice or basalt) and 2 to 5 elements.
/// </summary>
public sealed class AsteroidFamily
{
    /// <summary>A hash that names the family (the field's own).</summary>
    public readonly ulong Id;
    public readonly Matter Natural;
    /// <summary>The elements, in the order they claim rock (the signature element first, then the rarer ones).</summary>
    public readonly Matter[] Elements;
    /// <summary>How rich each element is: 1 is the ore's usual share; the signature element is about double.</summary>
    public readonly float[] Richness;
    /// <summary>The element the field is known for.</summary>
    public Matter Signature => Elements[0];
    /// <summary>The size spread: Mass has a power-law tail with this exponent (bigger means fewer big rocks), between MinMass and MaxMass.</summary>
    public readonly double SizeAlpha, MinMass, MaxMass;
    /// <summary>-1 for a field of pebbles up to +1 for a field of giants.</summary>
    public readonly double SizeBias;
    /// <summary>The chance a place in the field's dense core holds an asteroid (0 to 1): how tightly packed it is.</summary>
    public readonly double Tightness;
    /// <summary>Scales how lumpy the field's shapes are (1 is typical).</summary>
    public readonly double LumpBias;

    /// <summary>Words for the field, e.g. "Titanium-rich water ice field".</summary>
    public string Name => $"{MatterInfo.DisplayName(Signature)}-rich {MatterInfo.DisplayName(Natural).ToLowerInvariant()} field";

    /// <summary>Chance weights for picking an element: the common ones are much more likely (and so a rare signature means something).</summary>
    static float Commonness(Matter m)
    {
        switch (m)
        {
            case Matter.Iron: return 10f;
            case Matter.Silicon: return 8f;
            case Matter.Nickel: return 6f;
            case Matter.Carbon: return 6f;
            case Matter.Magnesium: return 5f;
            case Matter.Aluminum: return 5f;
            case Matter.Copper: return 3f;
            case Matter.Titanium: return 2.5f;
            case Matter.Gold: return 1f;
            case Matter.Platinum: return 0.7f;
            case Matter.Uranium: return 0.4f;
            default: return 0f;
        }
    }

    /// <summary>Rare elements first: they claim rock before the common ones, otherwise the common ones would leave them nothing.</summary>
    public static int Rarity(Matter m)
    {
        switch (m)
        {
            case Matter.Uranium: return 0;
            case Matter.Platinum: return 1;
            case Matter.Gold: return 2;
            case Matter.Copper: return 3;
            case Matter.Titanium: return 4;
            case Matter.Nickel: return 5;
            case Matter.Magnesium: return 6;
            case Matter.Aluminum: return 7;
            case Matter.Iron: return 8;
            case Matter.Silicon: return 9;
            default: return 10;
        }
    }

    static readonly Matter[] ElementKinds =
    {
        Matter.Iron, Matter.Gold, Matter.Nickel, Matter.Copper, Matter.Titanium, Matter.Platinum, Matter.Silicon, Matter.Carbon,
        Matter.Magnesium, Matter.Aluminum, Matter.Uranium,
    };

    AsteroidFamily(ulong id, Matter natural, Matter[] elements, float[] richness, double sizeBias, double alpha, double minMass, double maxMass, double tightness, double lumpBias)
    {
        Id = id; Natural = natural; Elements = elements; Richness = richness;
        SizeBias = sizeBias; SizeAlpha = alpha; MinMass = minMass; MaxMass = maxMass; Tightness = tightness; LumpBias = lumpBias;
    }

    /// <summary>The family a field with this id has: always the same one for the same id.</summary>
    public static AsteroidFamily Make(ulong id)
    {
        var rng = new Rng(SeedHash.Combine(id, 0x46414D));
        double naturalRoll = rng.NextDouble();
        Matter natural = naturalRoll < 0.5 ? Matter.Regolith : naturalRoll < 0.8 ? Matter.Basalt : Matter.WaterIce;

        double countRoll = rng.NextDouble();
        int count = countRoll < 0.25 ? 2 : countRoll < 0.60 ? 3 : countRoll < 0.85 ? 4 : 5;

        var pool = new List<Matter>(ElementKinds);
        Matter signature = TakeWeighted(pool, ref rng);
        var others = new List<Matter>();
        for (int i = 1; i < count; i++) others.Add(TakeWeighted(pool, ref rng));
        others.Sort((a, b) => Rarity(a).CompareTo(Rarity(b)));

        var elements = new Matter[count];
        var richness = new float[count];
        elements[0] = signature;
        richness[0] = (float)rng.Range(1.8, 2.4);
        for (int i = 1; i < count; i++)
        {
            elements[i] = others[i - 1];
            richness[i] = (float)rng.Range(0.7, 1.3);
        }

        double bias = rng.Range(-1.0, 1.0);
        double alpha = 0.45 - 0.12 * bias;
        double minMass = Math.Pow(10.0, rng.Range(1.0, 1.9));
        double maxMass = Math.Min(GalaxyRules.MaxMass, Math.Pow(10.0, 4.35 + 0.65 * bias));
        double tightness = rng.Range(0.6, 0.95);
        double lump = rng.Range(0.8, 1.25);
        return new AsteroidFamily(id, natural, elements, richness, bias, alpha, minMass, maxMass, tightness, lump);
    }

    /// <summary>
    /// The family of a planet: a much wider mix than an asteroid's. One natural material for the bulk, 4 to 6 elements, and one or two more
    /// natural materials that turn up in veins and pockets (so a planet can have regolith and basalt and ice). Up to 8 in all. It differs
    /// from planet to planet. The size spread, tightness and lumpiness are the typical ones: only the makeup is used.
    /// </summary>
    public static AsteroidFamily MakeWide(ulong id)
    {
        var rng = new Rng(SeedHash.Combine(id, 0x57494445));
        double naturalRoll = rng.NextDouble();
        Matter natural = naturalRoll < 0.4 ? Matter.Regolith : naturalRoll < 0.75 ? Matter.Basalt : Matter.WaterIce;

        double countRoll = rng.NextDouble();
        int elementCount = countRoll < 0.3 ? 4 : countRoll < 0.7 ? 5 : 6;
        int extraNaturals = rng.Chance(0.5) ? 1 : 2;

        var pool = new List<Matter>(ElementKinds);
        Matter signature = TakeWeighted(pool, ref rng);
        var others = new List<Matter>();
        for (int i = 1; i < elementCount; i++) others.Add(TakeWeighted(pool, ref rng));

        var naturals = new List<Matter> { Matter.Regolith, Matter.Basalt, Matter.WaterIce, Matter.Ammonia };
        naturals.Remove(natural);
        for (int i = 0; i < extraNaturals; i++)
        {
            int pick = rng.Range(0, naturals.Count);
            others.Add(naturals[pick]);
            naturals.RemoveAt(pick);
        }
        others.Sort((a, b) => Rarity(a).CompareTo(Rarity(b))); // the natural materials (rarity 10) last: they fill what the elements leave

        int count = 1 + others.Count;
        var elements = new Matter[count];
        var richness = new float[count];
        elements[0] = signature;
        richness[0] = (float)rng.Range(1.8, 2.4);
        for (int i = 1; i < count; i++)
        {
            elements[i] = others[i - 1];
            richness[i] = (float)rng.Range(0.7, 1.3);
        }
        return new AsteroidFamily(id, natural, elements, richness, 0.0, 0.45, GalaxyRules.MinMass, GalaxyRules.MaxMass, 0.8, 1.0);
    }

    static Matter TakeWeighted(List<Matter> pool, ref Rng rng)
    {
        double total = 0.0;
        foreach (Matter m in pool) total += Commonness(m);
        double pick = rng.NextDouble() * total;
        for (int i = 0; i < pool.Count; i++)
        {
            pick -= Commonness(pool[i]);
            if (pick < 0.0 || i == pool.Count - 1)
            {
                Matter m = pool[i];
                pool.RemoveAt(i);
                return m;
            }
        }
        throw new InvalidOperationException("no elements left to pick");
    }

    /// <summary>The Mass at a place in the size spread: u from 0 (the smallest) to 1 (the largest). Many small, few big.</summary>
    public double MassAt(double u)
    {
        double a = Math.Pow(MinMass, -SizeAlpha), b = Math.Pow(MaxMass, -SizeAlpha);
        return Math.Pow(a - u * (a - b), -1.0 / SizeAlpha);
    }

    /// <summary>
    /// One asteroid's makeup from this family: the same natural material and elements, each element's richness varied by up to a quarter
    /// each way, and (about one time in seven for each, never the signature) an element left out, though never fewer than two remain.
    /// </summary>
    public AsteroidMakeup MakeupFor(ulong paletteSeed, out byte elementMask)
    {
        var rng = new Rng(SeedHash.Combine(paletteSeed, 0x4D4B));
        int n = Elements.Length;
        var present = new bool[n];
        int kept = 0;
        for (int i = 0; i < n; i++)
        {
            present[i] = i == 0 || rng.Chance(0.86);
            if (present[i]) kept++;
        }
        for (int i = 1; i < n && kept < 2; i++) if (!present[i]) { present[i] = true; kept++; }

        var vary = new double[n];
        for (int i = 0; i < n; i++) vary[i] = rng.Range(0.75, 1.25);

        elementMask = 0;
        var matter = new List<Matter>();
        var richness = new List<float>();
        for (int i = 0; i < n; i++)
        {
            if (!present[i]) continue;
            elementMask |= (byte)(1 << i);
            matter.Add(Elements[i]);
            richness.Add((float)(Richness[i] * vary[i]));
        }
        return new AsteroidMakeup(Natural, matter.ToArray(), richness.ToArray());
    }

    /// <summary>The makeup an element mask and palette seed stand for (the same as MakeupFor gave).</summary>
    public AsteroidMakeup MakeupFor(ulong paletteSeed) => MakeupFor(paletteSeed, out _);
}

/// <summary>What one asteroid is made of: a natural material and 2 to 5 elements, each with how rich it is.</summary>
public sealed class AsteroidMakeup
{
    public readonly Matter Natural;
    /// <summary>In the order they claim rock.</summary>
    public readonly Matter[] Elements;
    public readonly float[] Richness;

    public AsteroidMakeup(Matter natural, Matter[] elements, float[] richness)
    {
        Natural = natural; Elements = elements; Richness = richness;
    }

    /// <summary>Palette order: slot 0 is the natural material, then the elements.</summary>
    public Matter[] Palette()
    {
        var palette = new Matter[Elements.Length + 1];
        palette[0] = Natural;
        Array.Copy(Elements, 0, palette, 1, Elements.Length);
        return palette;
    }

    /// <summary>Richness per palette slot (slot 0, the natural material, fills what is left, so its value is 1).</summary>
    public float[] PaletteRichness()
    {
        var values = new float[Elements.Length + 1];
        values[0] = 1f;
        Array.Copy(Richness, 0, values, 1, Richness.Length);
        return values;
    }
}
