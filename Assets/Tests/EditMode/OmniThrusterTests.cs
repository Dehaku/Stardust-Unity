using NUnit.Framework;

/// <summary>The omni-thrusters (push every way, no clear line needed), Moovium and Gravitite, and the recipes that use them.</summary>
public class OmniThrusterTests
{
    static readonly Rot24 Id = Rot24.Identity;

    /// <summary>A hull with the omni-thruster boxed in by hull on every side.</summary>
    static ShipStats Boxed(PartKind omni)
    {
        var d = new ShipDesign();
        Assert.IsNotNull(d.Place(omni, Id, new Int3(0, 0, 0)));
        for (int i = 0; i < ShipDirs.Count; i++) Assert.IsNotNull(d.Place(PartKind.Hull, Id, ShipDirs.Vector(i)));
        return ShipStats.Compute(d);
    }

    [Test]
    public void AMooviumOmniThrusterPushesEveryWayAtAThrustersStrengthOnElectricityEvenBoxedIn()
    {
        ShipStats s = Boxed(PartKind.MooviumOmniThruster);
        Assert.AreEqual(6, s.Thrusters.Count);
        Assert.AreEqual(1, s.PhotonCount);
        Assert.AreEqual(0, s.ChemicalCount);
        Assert.AreEqual(0, s.BlockedThrusters);
        for (int dir = 0; dir < ShipDirs.Count; dir++)
        {
            Assert.AreEqual(PartDef.ThrusterForce, s.ThrustCapacity[dir], 1e-3f, ShipDirs.Name(dir));
            Assert.AreEqual(PartDef.ThrusterForce, s.PhotonCapacity[dir], 1e-3f, "all of it works without propellant");
        }
        foreach (ThrusterSpec t in s.Thrusters)
        {
            Assert.IsTrue(t.Photon);
            Assert.AreEqual(PartDef.PhotonPowerUse, t.PowerKW, 1e-3f);
            Assert.AreEqual(0f, ShipFuel.BurnPerSecond(t, 1f));
        }
    }

    [Test]
    public void APropellantOmniThrusterPushesEveryWayAtAPhotonThrustersStrengthBurningPropellant()
    {
        ShipStats s = Boxed(PartKind.PropellantOmniThruster);
        Assert.AreEqual(6, s.Thrusters.Count);
        Assert.AreEqual(0, s.PhotonCount);
        Assert.AreEqual(1, s.ChemicalCount);
        Assert.AreEqual(0, s.BlockedThrusters);
        for (int dir = 0; dir < ShipDirs.Count; dir++)
        {
            Assert.AreEqual(PartDef.PhotonThrust, s.ThrustCapacity[dir], 1e-3f, ShipDirs.Name(dir));
            Assert.AreEqual(0f, s.PhotonCapacity[dir]);
        }
        foreach (ThrusterSpec t in s.Thrusters)
        {
            Assert.IsFalse(t.Photon);
            Assert.AreEqual(0f, t.PowerKW);
            // A twentieth of a Thruster's push burns a twentieth of its propellant.
            Assert.AreEqual(ShipFuel.FullBurnPerSecond / 20f, ShipFuel.BurnPerSecond(t, 1f), 1e-6f);
        }
    }

    [Test]
    public void TheAllocatorFiresAnOmniThrusterSidewaysAndItMakesNoTurn()
    {
        var d = new ShipDesign();
        d.Place(PartKind.MooviumOmniThruster, Id, new Int3(0, 0, 0));
        ShipStats s = ShipStats.Compute(d);
        var throttles = new float[s.Thrusters.Count];
        var available = new bool[s.Thrusters.Count];
        ShipFuel.Availability(available, s, false, true, null);
        ThrustAllocator.Allocate(s, new Vec3(-1000f, 0f, 0f), throttles, available);
        float left = 0f;
        for (int i = 0; i < throttles.Length; i++) left += throttles[i] * s.Thrusters[i].MaxForce * -s.Thrusters[i].Direction.X;
        Assert.AreEqual(1000f, left, 1f);
        Assert.Less(ThrustAllocator.Torque(s, throttles).Magnitude, 1e-2f, "one block at the centre of mass: no turning");
    }

    [Test]
    public void TheOmniThrustersAreOnTheFlightPage()
    {
        Assert.AreEqual("Flight and power", PalettePages.Get(PalettePages.PageOf(PartKind.MooviumOmniThruster)).Name);
        Assert.AreEqual("Flight and power", PalettePages.Get(PalettePages.PageOf(PartKind.PropellantOmniThruster)).Name);
    }

    [Test]
    public void MooviumAndGravititeAreFabricatedFromTheirElementsAndPricedAtTenTimesTheirRecipe()
    {
        Recipe moo = Recipes.For(Matter.Moovium), grav = Recipes.For(Matter.Gravitite);
        Assert.AreEqual(CraftMachine.Fabricator, moo.Machine);
        Assert.AreEqual(CraftMachine.Assembler, grav.Machine); // it takes Moovium, a made material
        CollectionAssert.AreEquivalent(new[] { Matter.Calcium, Matter.Phosphorus, Matter.Potassium }, System.Linq.Enumerable.Select(moo.Parts, p => p.Matter));
        CollectionAssert.AreEquivalent(new[] { Matter.Neodymium, Matter.Tungsten, Matter.Moovium }, System.Linq.Enumerable.Select(grav.Parts, p => p.Matter));
        Assert.AreEqual(28f, Economy.BasePrice(Matter.Moovium), 0.01f);   // ECONOMY.md
        Assert.AreEqual(164f, Economy.BasePrice(Matter.Gravitite), 0.01f); // (10 + 3 + 28) / 3 x 1.2 x 10
        Assert.AreEqual(MatterGroup.Material, MatterInfo.Group(Matter.Moovium));
        Assert.IsTrue(MatterInfo.IsRare(Matter.Gravitite));
        Assert.IsFalse(MatterInfo.IsRare(Matter.Steel));
    }

    [Test]
    public void TheMooviumPartsCanBeMade()
    {
        CollectionAssert.AreEquivalent(new[] { Matter.Moovium, Matter.Gravitite },
            System.Linq.Enumerable.Select(PartRecipes.For(PartKind.MooviumOmniThruster), p => p.Matter));
        CollectionAssert.AreEquivalent(new[] { Matter.Moovium, Matter.CircuitBoard },
            System.Linq.Enumerable.Select(PartRecipes.For(PartKind.Hyperdrive), p => p.Matter));
        Assert.IsTrue(PartRecipes.CanMake(PartKind.PropellantOmniThruster));
        // Priced like every other part: its materials' price, times the markup, for 10 Mass.
        Assert.AreEqual(1152f, PartDef.Of(PartKind.MooviumOmniThruster).Price, 0.5f); // (28 + 164) / 2 x 1.2 x 10
    }
}
