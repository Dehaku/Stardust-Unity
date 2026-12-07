/// <summary>Which parts collision damage can destroy (the rules behind ShipDamage). Plain C#, tested in EditMode.</summary>
public static class ShipDamageRules
{
    /// <summary>
    /// Whether a hard hit on a part of this kind destroys it. The reinforced hull is immune: a body can ram it or be rammed by it, and it
    /// takes nothing. So is the cargo bay, whose walls bodies knock against on the way in and out. Damage is worked out contact by contact
    /// on the part touched, so an immune part never adds to a neighbour's damage.
    /// </summary>
    public static bool CanBeDestroyed(PartKind kind) => kind != PartKind.ReinforcedHull && kind != PartKind.CargoBay;
}
