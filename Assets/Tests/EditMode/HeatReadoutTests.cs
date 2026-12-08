using NUnit.Framework;

/// <summary>What ShipThermal.Contacts says about a part's contacts: conductance against a plain block's, heat passing, heat Insulation blocks.</summary>
public class HeatReadoutTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipDesign Row(params PartKind[] kinds)
    {
        var d = new ShipDesign();
        for (int i = 0; i < kinds.Length; i++) Assert.IsNotNull(d.Place(kinds[i], Id, new Int3(i, 0, 0)));
        return d;
    }

    [Test]
    public void APlainBlockConductsFullyAndBlocksNothing()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Hull, PartKind.Hull);
        var t = new ShipThermal();
        t.Rebuild(d);
        t.SetTemperature(d.Parts[0], 121f);
        t.Contacts(d.Parts[1], out float g, out float plain, out float passing, out float blocked);
        Assert.AreEqual(2f * ShipThermal.FaceKWPerC, g, 1e-4f);
        Assert.AreEqual(plain, g, 1e-4f);
        Assert.AreEqual(100f, passing, 0.5f, "100 degrees across one face, none across the other (both ambient)");
        Assert.AreEqual(0f, blocked, 1e-4f);
    }

    [Test]
    public void InsulationConductsAFractionAndReportsWhatItBlocksAndItsNeighbourSeesIt()
    {
        ShipDesign d = Row(PartKind.Hull, PartKind.Insulation, PartKind.Hull);
        var t = new ShipThermal();
        t.Rebuild(d);
        t.SetTemperature(d.Parts[0], 121f);
        t.Contacts(d.Parts[1], out float g, out float plain, out float passing, out float blocked);
        Assert.AreEqual(plain * ShipThermal.InsulationFactor, g, 1e-4f);
        Assert.AreEqual(100f * ShipThermal.InsulationFactor, passing, 0.2f);
        Assert.AreEqual(100f * (1f - ShipThermal.InsulationFactor), blocked, 0.5f);
        t.Contacts(d.Parts[0], out g, out plain, out _, out blocked);
        Assert.Less(g, plain, "the hull block beside it is insulated on that face");
        Assert.Greater(blocked, 90f);
    }

    [Test]
    public void APartThatIsNotTrackedHasNoContacts()
    {
        var t = new ShipThermal();
        t.Contacts(null, out float g, out float plain, out float passing, out float blocked);
        Assert.AreEqual(0f, g + plain + passing + blocked);
    }
}
