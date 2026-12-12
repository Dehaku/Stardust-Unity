/// <summary>
/// Something on a ship that has things to show or do for its parts: put it on a component of the ship and the part panels find it with GetComponents
/// when a panel opens. Describe is called once per opened panel, and adds that panel's rows (read-outs, switches, buttons) for the part when it
/// has any; the rows read live values through the delegates they are given, so nothing here caches state. Several sources may describe one part
/// (the heat read-outs of every part come from ShipHeat, a battery's from ShipPower): PanelOrder sorts them, lowest first.
/// </summary>
public interface IPartPanelSource
{
    /// <summary>Where this source's rows go among the others' (lowest first).</summary>
    int PanelOrder => 0;

    /// <summary>Adds the rows this source has for the part (nothing when the part is none of its business).</summary>
    void Describe(ShipPart part, PartPanel panel);
}
