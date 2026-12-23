using System;
using System.Collections.Generic;

/// <summary>
/// The parent of one asteroid field. Every asteroid in the field is a child of it: they share its natural material and its signature element
/// (so a titanium-rich water ice field is titanium-rich water ice all through) and a second ore, its look, and its bias toward small or big
/// rocks: three matters, about 55%, 27% and 10%. The rest of each asteroid's elements are its own, 2 or 3 picked at random in trace amounts
/// (see MakeupFor), so a field also turns up a little of anything. A planet's family (MakeWide) is a wide fixed mix instead.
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
    /// <summary>The second ore every asteroid of the field holds (ENDGAME.md, 2026-12-22), or the signature for a planet, whose mix has none set apart.</summary>
    public readonly Matter Second;
    /// <summary>How rich the second ore is: whatever makes it about SecondShare of the rock the signature leaves (0 for a planet).</summary>
    public readonly float SecondRichness;
    /// <summary>The share of the rock left by the signature that the second ore takes: about a tenth of the whole body.</summary>
    public const float SecondShare = 0.14f;
    /// <summary>The size spread: Mass has a power-law tail with this exponent (bigger means fewer big rocks), between MinMass and MaxMass.</summary>
    public readonly double SizeAlpha, MinMass, MaxMass;
    /// <summary>-1 for a field of pebbles up to +1 for a field of giants.</summary>
    public readonly double SizeBias;
    /// <summary>The chance a place in the field's dense core holds an asteroid (0 to 1): how tightly packed it is.</summary>
    public readonly double Tightness;
    /// <summary>Scales how lumpy the field's shapes are (1 is typical).</summary>
    public readonly double LumpBias;
    /// <summary>A planet's wide mix (MakeWide): every body of it has the family's own elements, none picked at random.</summary>
    public readonly bool Wide;
    /// <summary>A moon's or a planet's family: its bodies can hold the rare materials (Moovium, Gravitite), which asteroids never do.</summary>
    public readonly bool BigBody;
    /// <summary>The richness of a natural material an asteroid or moon holds as a trace (not its bulk), lowest and highest: a small amount.</summary>
    public const float CoverTraceMin = 0.15f, CoverTraceMax = 0.35f;
    /// <summary>The chance an asteroid or moon body holds a trace of a second natural material (water ice, basalt, regolith or ammonia).</summary>
    public const double CoverTraceChance = 0.4;
    /// <summary>The chance a moon body holds a rare material, and the chance a planet's mix does.</summary>
    public const double MoonRareChance = 0.25, PlanetRareChance = 0.5;
    /// <summary>The richness of a trace element of an asteroid (its share against the ore's usual one), lowest and highest.</summary>
    public const float TraceMin = 0.25f, TraceMax = 0.6f;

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
            case Matter.Calcium: return 6f;
            case Matter.Magnesium: return 5f;
            case Matter.Aluminum: return 5f;
            case Matter.Sulfur: return 4f;
            case Matter.Copper: return 3f;
            case Matter.Chromium: return 3f;
            case Matter.Manganese: return 3f;
            case Matter.Titanium: return 2.5f;
            case Matter.Zinc: return 2.5f;
            case Matter.Phosphorus: return 2.5f;
            case Matter.Potassium: return 2.5f;
            case Matter.Lead: return 2f;
            case Matter.Boron: return 1.5f;
            case Matter.Lithium: return 1.5f;
            case Matter.Gold: return 1f;
            case Matter.Tungsten: return 1f;
            case Matter.Beryllium: return 0.8f;
            case Matter.Platinum: return 0.7f;
            case Matter.Neodymium: return 0.5f;
            case Matter.Uranium: return 0.4f;
            case Matter.Moovium: return 0.3f;   // the rare pool: moons and planets only
            case Matter.Gravitite: return 0.3f;
            default: return 0f;
        }
    }

    /// <summary>Rare elements first: they claim rock before the common ones, otherwise the common ones would leave them nothing.</summary>
    public static int Rarity(Matter m)
    {
        int i = Array.IndexOf(RarestFirst, m);
        return i >= 0 ? i : 100; // the natural materials last: they fill what the elements leave
    }

    /// <summary>The element turns up in bodies: as a field's signature and as traces (the Archive says so).</summary>
    public static bool InBodies(Matter m) => Array.IndexOf(ElementKinds, m) >= 0 || Array.IndexOf(RareKinds, m) >= 0;

    /// <summary>The rare pool: materials only moons and planets hold (never asteroids), rarer than any element.</summary>
    public static bool InRarePool(Matter m) => Array.IndexOf(RareKinds, m) >= 0;

    static readonly Matter[] RareKinds = { Matter.Moovium, Matter.Gravitite };

    /// <summary>The natural materials a body can hold as a trace besides its bulk, with Ammonia (never a field's bulk) the likeliest.</summary>
    static readonly Matter[] CoverKinds = { Matter.Ammonia, Matter.WaterIce, Matter.Basalt, Matter.Regolith };
    static readonly float[] CoverWeights = { 2f, 1f, 1f, 1f };

    /// <summary>How often the element is picked for a field or a trace (Commonness): 10 for Iron down to 0.4 for Uranium, 0 for any other.</summary>
    public static float CommonnessOf(Matter m) => Commonness(m);

    /// <summary>Every element bodies hold (MatterInfo.IsOre: none of the gases).</summary>
    static readonly Matter[] ElementKinds =
    {
        Matter.Iron, Matter.Gold, Matter.Nickel, Matter.Copper, Matter.Titanium, Matter.Platinum, Matter.Silicon, Matter.Carbon,
        Matter.Magnesium, Matter.Aluminum, Matter.Uranium,
        Matter.Lithium, Matter.Beryllium, Matter.Boron, Matter.Phosphorus, Matter.Sulfur, Matter.Potassium, Matter.Calcium, Matter.Chromium,
        Matter.Manganese, Matter.Zinc, Matter.Tungsten, Matter.Lead, Matter.Neodymium,
    };

    /// <summary>The elements in the order they claim rock: the rarest first (Rarity).</summary>
    static readonly Matter[] RarestFirst =
    {
        Matter.Gravitite, Matter.Moovium, Matter.Uranium, Matter.Neodymium, Matter.Platinum, Matter.Beryllium, Matter.Gold, Matter.Tungsten, Matter.Lithium, Matter.Boron,
        Matter.Lead, Matter.Copper, Matter.Titanium, Matter.Zinc, Matter.Phosphorus, Matter.Potassium, Matter.Chromium, Matter.Manganese,
        Matter.Nickel, Matter.Magnesium, Matter.Aluminum, Matter.Sulfur, Matter.Calcium, Matter.Iron, Matter.Silicon, Matter.Carbon,
    };

    AsteroidFamily(ulong id, Matter natural, Matter[] elements, float[] richness, double sizeBias, double alpha, double minMass, double maxMass, double tightness, double lumpBias, bool wide = false, bool bigBody = false, Matter? second = null, float secondRichness = 0f)
    {
        Second = second ?? elements[0]; SecondRichness = secondRichness;
        Id = id; Natural = natural; Elements = elements; Richness = richness;
        SizeBias = sizeBias; SizeAlpha = alpha; MinMass = minMass; MaxMass = maxMass; Tightness = tightness; LumpBias = lumpBias; Wide = wide; BigBody = bigBody || wide;
    }

    /// <summary>
    /// The family a field with this id has: always the same one for the same id. A moon is made like an asteroid field (moon: true), but its
    /// bodies can also hold the rare materials (see MakeupFor).
    /// </summary>
    public static AsteroidFamily Make(ulong id, bool moon = false)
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
        Matter second = others[0];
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
        return new AsteroidFamily(id, natural, elements, richness, bias, alpha, minMass, maxMass, tightness, lump, false, moon, second, SecondShare / StandInLook.AbundanceOf(second));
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
        // The rare pool, from a roll of its own: about half of all planets hold Moovium or Gravitite, in place of the last element picked
        // (so a planet still has up to 8 in all).
        var rare = new Rng(SeedHash.Combine(id, 0x52415245));
        if (rare.Chance(PlanetRareChance))
        {
            int last = -1;
            for (int i = 0; i < others.Count; i++) if (!MatterInfo.IsNatural(others[i])) last = i;
            Matter pick = TakeWeighted(new List<Matter>(RareKinds), ref rare);
            if (last >= 0) others[last] = pick; else others.Add(pick);
        }
        others.Sort((a, b) => Rarity(a).CompareTo(Rarity(b))); // the natural materials (rarity 100) last: they fill what the elements leave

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
        return new AsteroidFamily(id, natural, elements, richness, 0.0, 0.45, GalaxyRules.MinMass, GalaxyRules.MaxMass, 0.8, 1.0, true);
    }

    static Matter PickCover(ref Rng rng)
    {
        float total = 0f;
        foreach (float w in CoverWeights) total += w;
        double pick = rng.NextDouble() * total;
        for (int i = 0; i < CoverKinds.Length; i++)
        {
            pick -= CoverWeights[i];
            if (pick < 0.0) return CoverKinds[i];
        }
        return CoverKinds[CoverKinds.Length - 1];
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
    /// One asteroid's makeup from this family. Its three main matters are the family's: the natural material (the bulk), the signature element
    /// and the second ore, their richness varied by up to a quarter each way. Then 2 or 3 trace elements of its own, picked at random (the common ones more
    /// often, rare ones rarely), each at TraceMin to TraceMax of the ore's usual share. ElementMask has bit i set for each of the family's
    /// elements it has. A wide family (a planet's) keeps its own elements instead: see WideMakeup.
    /// </summary>
    public AsteroidMakeup MakeupFor(ulong paletteSeed, out byte elementMask)
    {
        Scratch s = Work(paletteSeed, out elementMask);
        return new AsteroidMakeup(Natural, s.Matter.ToArray(), s.Richness.ToArray());
    }

    /// <summary>Only the element mask of MakeupFor: what the generator needs of every asteroid it makes, without the makeup's arrays.</summary>
    public byte MaskFor(ulong paletteSeed)
    {
        Work(paletteSeed, out byte mask);
        return mask;
    }

    /// <summary>The lists a makeup is worked out in, kept for each thread and used again (new ones per asteroid were a lot of garbage).</summary>
    sealed class Scratch
    {
        public readonly List<Matter> Matter = new List<Matter>(), Pool = new List<Matter>(), Picked = new List<Matter>();
        public readonly List<float> Richness = new List<float>();
    }
    [ThreadStatic] static Scratch scratch;
    static readonly Comparison<Matter> RarestFirstOrder = (a, b) => Rarity(a).CompareTo(Rarity(b));

    /// <summary>Works a makeup out into this thread's lists: Matter and Richness hold it until the next call.</summary>
    Scratch Work(ulong paletteSeed, out byte elementMask)
    {
        Scratch s = scratch ??= new Scratch();
        List<Matter> matter = s.Matter, pool = s.Pool, picked = s.Picked;
        List<float> richness = s.Richness;
        matter.Clear();
        richness.Clear();
        if (Wide) { WideMakeup(paletteSeed, matter, richness, out elementMask); return s; }
        var rng = new Rng(SeedHash.Combine(paletteSeed, 0x54524345));
        matter.Add(Signature);
        richness.Add((float)(Richness[0] * rng.Range(0.75, 1.25)));
        pool.Clear();
        pool.AddRange(ElementKinds);
        pool.Remove(Signature);
        pool.Remove(Second);
        matter.Add(Second);
        richness.Add((float)(SecondRichness * rng.Range(0.75, 1.25)));
        int traces = rng.Chance(0.5) ? 2 : 3;
        picked.Clear();
        for (int i = 0; i < traces; i++) picked.Add(TakeWeighted(pool, ref rng));
        picked.Sort(RarestFirstOrder); // rare ones claim rock first, as in a family
        foreach (Matter m in picked)
        {
            matter.Add(m);
            richness.Add((float)rng.Range(TraceMin, TraceMax));
        }
        // Rolls of their own, so the elements above are the same as before these were added.
        var extra = new Rng(SeedHash.Combine(paletteSeed, 0x434F5652));
        if (BigBody && extra.Chance(MoonRareChance))
        {
            // A moon's rare material claims rock right after the signature (rarest first), at a trace's share.
            pool.Clear();
            pool.AddRange(RareKinds);
            matter.Insert(1, TakeWeighted(pool, ref extra));
            richness.Insert(1, (float)extra.Range(TraceMin, TraceMax));
        }
        if (extra.Chance(CoverTraceChance))
        {
            // A little of a second natural material, last in line (it fills only what the elements leave of its share).
            Matter cover = PickCover(ref extra);
            if (cover != Natural && !matter.Contains(cover))
            {
                matter.Add(cover);
                richness.Add((float)extra.Range(CoverTraceMin, CoverTraceMax));
            }
        }
        elementMask = 0;
        for (int i = 0; i < Elements.Length && i < 8; i++) if (matter.Contains(Elements[i])) elementMask |= (byte)(1 << i);
        return s;
    }

    /// <summary>
    /// A body of a wide family (a planet): the same natural material and elements, each element's richness varied by up to a quarter each
    /// way, and (about one time in seven for each, never the signature) an element left out, though never fewer than two remain.
    /// </summary>
    void WideMakeup(ulong paletteSeed, List<Matter> matter, List<float> richness, out byte elementMask)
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
        for (int i = 0; i < n; i++)
        {
            if (!present[i]) continue;
            elementMask |= (byte)(1 << i);
            matter.Add(Elements[i]);
            richness.Add((float)(Richness[i] * vary[i]));
        }
    }

    /// <summary>The makeup an element mask and palette seed stand for (the same as MakeupFor gave).</summary>
    public AsteroidMakeup MakeupFor(ulong paletteSeed) => MakeupFor(paletteSeed, out _);
}

/// <summary>What one asteroid is made of: a natural material and its elements, each with how rich it is.</summary>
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

    /// <summary>About what share of the body each palette slot is, adding up to 1: each slot claims its abundance times its richness of what the ones before it left (as the voxels do).</summary>
    public float[] Shares()
    {
        var shares = new float[Elements.Length + 1];
        float left = 1f;
        for (int i = 0; i < Elements.Length; i++)
        {
            shares[i + 1] = Math.Min(StandInLook.AbundanceOf(Elements[i]) * Richness[i], 0.6f) * left;
            left -= shares[i + 1];
        }
        shares[0] = left;
        return shares;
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
