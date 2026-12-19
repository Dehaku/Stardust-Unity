/// <summary>
/// The Scoop (PARTS.md): gathers gas into the hold. Its face needs a clear view of space (its exposure, like a Radiator's), and it gathers
/// EnvelopeRules.ScoopPerSecond x its exposure x its size bonus: a trickle of Hydrogen and Helium anywhere, a lot near a star (BodyEnvelope),
/// so the richest scooping is always a trade against the star's heat. Needs no power. Plain C#, tested in EditMode; ShipScoops runs it.
/// </summary>
public static class ScoopRules
{
    /// <summary>Gathered matter waits until there is at least this much of it before it goes into the hold (the trickle is tiny each step).</summary>
    public const float DepositStep = 0.01f;

    /// <summary>How clear the Scoop's face (its facing, the part's +Z turned) is of the ship's own parts, 0 to 1.</summary>
    public static float Exposure(ShipDesign design, ShipPart part) => ShipExposure.OfFace(design, part, part.Facing, new Vec3(part.Facing));

    /// <summary>How many full Scoops' worth one Scoop gathers: its exposure x its size bonus (0 while unbuilt).</summary>
    public static float Strength(ShipDesign design, ShipPart part) => part != null && part.Built ? Exposure(design, part) * part.OutputScale : 0f;
}
