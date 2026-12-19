/// <summary>
/// The Specialized producers (PARTS.md): parts that each make one rare material and can't be built, only found (derelict survey ships) or
/// won (Quest station jobs). All is every producer part; ProducerRules has how they work.
/// </summary>
public static class SpecializedProducers
{
    /// <summary>Every Specialized producer part.</summary>
    public static readonly PartKind[] All =
    {
        PartKind.MooviumProducer, PartKind.GravititeProducer, PartKind.Helium3Producer, PartKind.CryoniteProducer,
    };

    /// <summary>The kind is a Specialized producer.</summary>
    public static bool Is(PartKind kind) => System.Array.IndexOf(All, kind) >= 0;

    /// <summary>The rare material a producer makes (Moovium for anything that isn't one).</summary>
    public static Matter MaterialOf(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.GravititeProducer: return Matter.Gravitite;
            case PartKind.Helium3Producer: return Matter.Helium3;
            case PartKind.CryoniteProducer: return Matter.Cryonite;
            default: return Matter.Moovium;
        }
    }

    /// <summary>The producer that makes a rare material, or false when none does.</summary>
    public static bool TryProducerOf(Matter matter, out PartKind kind)
    {
        foreach (PartKind k in All)
            if (MaterialOf(k) == matter) { kind = k; return true; }
        kind = default;
        return false;
    }
}
